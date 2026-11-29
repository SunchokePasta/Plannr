# Building the hand-offs

The two **hand-offs between the server and the worker** (D37), built with
**nudge and sweep**:

- **Job hand-off:** a link you shared, saved by the server (`Plannr.Api`), gets to the worker (`Plannr.Worker`).
- **Result hand-off:** the card the worker made gets back to the server, which tells your phone.

The skeleton is in place. Every class, method and test exists and builds;
the logic is marked `TODO(Hx.y)` and throws `NotImplementedException` until
you write it. Each TODO's tests are already written (and were checked
against a working version), skipped until you un-skip them. This page gives
the order to write them in, how the pieces connect, and the C# tools each
one needs. Diagrams of the whole flow: [`architecture.md`](../architecture.md) §3-§4.

## The idea in four sentences

1. **The database row is the truth.** A capture's status (*waiting*, *processing*, *done*, *failed*) is only ever in its row, so a crash anywhere loses nothing: the row says what's left to do.
2. **The nudge makes it fast.** Whoever changes a row rings the other side's doorbell (a `WakeSignal`) so it looks *now*.
3. **The sweep makes it safe.** Every loop also looks on a timer, so a lost nudge only costs a few seconds.
4. **Only the server touches the database** (D41). The worker claims jobs and hands back results through the server's private `/internal` endpoints, each a request of a few milliseconds.

## How the pieces connect

Each box is a class; the label in brackets is the TODO that writes it.

```mermaid
flowchart TB
  phone["Phone: POST /captures"] --> cs["CaptureService (H3.1)<br/>classify, save Waiting, nudge"]
  cs --> repo[("ICaptureRepository<br/>the Captures table (H7)")]
  cs --> nudger["WorkerNudger (H3.2)<br/>fire and forget"]
  nudger -->|"POST /internal/wake"| wake["WakeController (H4.1)"]
  wake --> wsig{{"worker's WakeSignal (H1)"}}
  wsig --> loop["JobLoop (H4.2-H4.5)<br/>slots, nudge and sweep"]
  loop -->|"POST /internal/jobs/claim"| claim["HandOffsController.ClaimAsync (H3.3)"]
  claim --> repo
  loop --> proc["CaptureJobProcessor (H4.6-H4.7)<br/>pipeline, error boundary, hand back"]
  proc -->|"POST /internal/captures/{id}/result"| result["HandOffsController.ReportResultAsync (H5.1)<br/>save once, nudge"]
  result --> repo
  result --> asig{{"API's WakeSignal (H1)"}}
  asig --> ann["ResultAnnouncer (H5.2-H5.3)<br/>tell, then mark announced"]
  ann --> notify["INotificationService<br/>SignalR or Expo push (M4)"]
  secret["SharedSecret (H2)<br/>guards every /internal call"] -.- wake
  secret -.- claim
  secret -.- result
```

| Piece | Project, file | TODOs | Its tests |
|---|---|---|---|
| The doorbell | Services `HandOffs/WakeSignal.cs` | H1.1-H1.3 | `WakeSignalTests` |
| The secret check | Services `HandOffs/SharedSecret.cs`, `SharedSecretFilter.cs`, `RequireSharedSecretAttribute.cs`, `IHasSharedSecret.cs` | H2.1, H2.2 | `SharedSecretTests` |
| Accepting a link | Api `Services/CaptureService.cs` | H3.1 | `ApiJobHandOffTests` |
| Nudging the worker | Api `HandOffs/WorkerNudger.cs` | H3.2 | `ApiJobHandOffTests` |
| The claim endpoint | Api `Controllers/HandOffsController.cs` | H3.3 | `ApiJobHandOffTests` |
| The wake endpoint | Worker `Controllers/WakeController.cs` | H4.1 | `WorkerJobHandOffTests` |
| The job loop | Worker `HandOffs/JobLoop.cs` | H4.2-H4.5 | `WorkerJobHandOffTests` |
| One job | Worker `HandOffs/CaptureJobProcessor.cs` | H4.6, H4.7 | `CaptureJobProcessorTests` |
| The result endpoint | Api `Controllers/HandOffsController.cs` | H5.1 | `ApiResultHandOffTests` |
| The announcer | Api `HandOffs/ResultAnnouncer.cs` | H5.2, H5.3 | `ApiResultHandOffTests` |
| The wiring | Worker and Api `HandOffs/HandOffServiceCollectionExtensions.cs`, Api `Program.cs` | H6.1-H6.3 | `HandOffWiringTests` |
| The MySQL claim | Data `Repositories/CaptureRepository.cs`, `Configurations/CaptureConfiguration.cs` | H7.1, H7.2 | (written with M3) |

**Already written for you, so the TODOs have something to stand on:** the
messages (`DTOs/HandOffDtos.cs`), the Refit clients (`APIs/IPlannrInternalApi.cs`,
`APIs/IWorkerWakeApi.cs`, registered in `DependencyInjection/HandOffServiceCollectionExtensions.cs`),
the `Capture` row and `ICaptureRepository`, both programs' options, and
the worker's `Program.cs`. `HandOffContractTests` (not skipped) proves a
message one program sends is one the other can read.

## Working through a TODO

1. Read the TODO comment in the code: it says what to write and with which tools. This page says why.
2. Where it says *make the method async*, add `async` to the signature (and remove the `throw` once you're done).
3. Write it; delete the TODO comment and the `throw new NotImplementedException(...)`.
4. Un-skip its tests: search the tests for its constant (`Todo.H7_1`, say) and delete `(Skip = Todo.H7_1)` from each.
5. Run just those tests, for example:
   ```bash
   dotnet test backend/tests/Plannr.Tests --filter "FullyQualifiedName~WakeSignalTests"
   ```
6. Green: tick it in the checklist at the bottom (`- [x]`). `GuideChecklistTests` checks the two agree: a TODO still in the code must be unticked here, and a ticked one must be gone from the code.

**The order matters:** each step uses the ones before it (the job loop sleeps on the doorbell, the endpoints check the secret), so go H1, H2, ... H6. H7 comes with the database in M3, inside S2 and S3 of [`server.md`](server.md).

The skeleton keeps what each constructor is given in a field (`_captures`,
`_options` ...): use those. (A constructor parameter nobody reads is a
compiler warning, and warnings fail the build here.)

---

## H1 · The doorbell (`WakeSignal`)

**What it's for:** both loops (the worker's job loop, the API's announcer)
spend most of their time waiting. The signal lets them wait for *either*
"someone rang" *or* "the sweep interval passed", whichever comes first.

**Tools:**
- **`Channel<T>`** (`System.Threading.Channels`): a thread-safe queue with waiting built in. One side writes (`Writer.TryWrite`), the other reads (`Reader.TryRead`) or waits for something to read (`Reader.WaitToReadAsync`). **Bounded to 1 with `DropWrite`**: there's room for one item, and a write into a full channel is dropped, so three rings before the loop wakes are one wake. That's right here: a wake means "go and look", and one look sees everything.
- **`Task.WhenAny(a, b)`**: a task that finishes when the first of `a` or `b` does, and hands you back which one it was. This is how you race the doorbell against the timer.
- **`Task.Delay(interval, timeProvider, token)`**: the timer. Passing a `TimeProvider` lets the tests use a fake clock (`FakeTimeProvider.Advance`) instead of really waiting 45 seconds.
- **`CancellationTokenSource.CreateLinkedTokenSource(token)`**: a token that cancels when the caller's token does, *or* when you cancel it yourself. Cancel it once you have a winner, so the losing wait doesn't linger.

**Watch out for:** start the delay before you `await` anything, or the fake
clock can move before the timer exists. And `await` the winner even though
it's finished: if it was cancelled, that's what rethrows the cancellation to
the caller.

**How it was built (13a):**
- Kept this two-wait design over a shorter alternative that waits once with a time limit (a `CancellationTokenSource` that cancels itself after the sweep interval). The alternative raises and catches an exception on every sweep; this one doesn't, and its building blocks come back in H4 and H5.
- Names say what each piece is: `_pendingNudge` (the channel, holding at most one unhandled nudge), `cancelWaits` (the linked switch that stops both waits), `sweepTimer`, `waitForNudge` and `firstToFinish`.
- `cancelWaits` is linked to the caller's token: cancelling it stops the losing wait without touching the caller, and a shutdown still reaches both waits.
- A nudge that lands as the sweep fires stays in the channel, so the next wait returns at once: no nudge is lost.
- The tests involve timing, so they were run 6 times; all passed each time.

## H2 · The shared secret

**What it's for:** `/internal` endpoints are reachable over the network, so
each side refuses a request that doesn't carry the secret both were
configured with.

**Tools:**
- **`CryptographicOperations.FixedTimeEquals(a, b)`** on the UTF-8 bytes (`Encoding.UTF8.GetBytes`). An ordinary `==` stops at the first wrong character, so a fast "no" means the first character was wrong: an attacker can time the answers and guess the secret one character at a time. Fixed-time comparison takes as long whatever matches.
- **An authorization filter** (`IAuthorizationFilter`, H2.2) runs before the action. Setting `context.Result` answers the request there, and the action never runs.
- **`TypeFilterAttribute`**: C# creates attributes itself, so an attribute's constructor can't receive services. `[RequireSharedSecret]` is a `TypeFilterAttribute` that has ASP.NET create the real check, `SharedSecretFilter`, through dependency injection for each request.

**How it was built (13b):**
- The check is its own class, `SharedSecretFilter`, which gets `HandOffOptions` and its logger through its constructor, the way Applr's controllers and middleware get theirs. `RequireSharedSecretAttribute` is a one-line `TypeFilterAttribute` pointing at it. The skeleton's first plan, looking the options up with `RequestServices.GetRequiredService` inside the attribute, would have worked too, but hid the filter's dependencies inside a method.
- The filter's tests build it directly with its options and logger; one more test checks that the attribute creates it from the program's services.
- `FixedTimeEquals` returns false at once for a guess of a different length. That reveals only the secret's length (at least 32 characters), never any of its characters.
- A refused request is logged with its path only, never the presented or expected value.
- `SharedSecret` is in the Services library because both programs use it: the server's filter (H2.2) and the worker's wake endpoint (H4.1).
- **Changed in 13d (H4.1):** the filter and its attribute moved from the server into `Plannr.Services/HandOffs/`, so the worker's `WakeController` uses the same one. It now asks for `IHasSharedSecret`, which both programs' options implement, instead of `HandOffOptions` (D47).

## H3 · Job hand-off, the server's side

- **H3.1 `CaptureService.AcceptLinkAsync`:** classify, save, nudge, **in that order**. Classify first, so a bad link is refused before anything is saved. Nudge last, so the worker never wakes to an empty table.
- **H3.2 `WorkerNudger.Nudge`:** *fire and forget*. The phone's request must never wait for the worker, and must never fail because the worker is down: the capture is safe in the database, and the sweep will find it. `Task.Run(SendAsync)` starts the call on another thread; `_ =` says "I'm deliberately not awaiting this". Because nobody awaits it, `SendAsync` must catch everything itself, or an exception would vanish unseen.
- **H3.3 the claim endpoint:** a thin pass-through. Choosing *which* capture, atomically, is the repository's job (H7.1); the endpoint turns "none" into **204 No Content** and a capture into a `ClaimedCapture`.

**How it was built (13c):**
- H3 never touches a `WakeSignal`. The server can't reach the worker's object in memory, so `WorkerNudger` sends a network call (`POST /internal/wake`), and the worker's wake endpoint (H4.1) turns it into `WakeSignal.Nudge()`. Two methods are called `Nudge`: `IWorkerNudger.Nudge` (a network call) and `WakeSignal.Nudge` (inside one program).
- `_ = _classifier.Classify(link)` keeps only the check: the link's type is thrown away, because the worker works it out again.
- The nudge's `catch (Exception)` is deliberately broad: nothing awaits that task, so anything that escaped would vanish. A failed nudge is a warning, not an error, because the sweep covers it. It logs the exception's message only, since an unreachable worker needs no stack trace.
- The claim is a POST because it changes data (the capture becomes *processing*, leased to this worker).

## H4 · Job hand-off, the worker's side

- **H4.1 the wake endpoint:** a controller, `WakeController`, guarded by `[RequireSharedSecret]` (the same shared filter as the server's internal endpoints). Its one action nudges the job loop's `WakeSignal` and answers **204 No Content**.
- **H4.2 the slots: `SemaphoreSlim`.** A counter of free places. `WaitAsync(0)` takes one *only if one is free now*, and answers true or false; `Release()` gives one back; `CurrentCount` says how many are free. With 2 slots, at most 2 captures (and 2 Chromium pages) run at once.
- **H4.3 the loop: `BackgroundService.ExecuteAsync`.** The host calls it once at start-up and cancels `stoppingToken` at shutdown. The shape is *do a round, then wait for a nudge or the sweep*, for ever. **`catch (Exception e) when (!stoppingToken.IsCancellationRequested)`**: an *exception filter* catches everything unless the worker is shutting down, so the loop survives the API being down and still stops when told. The `finally` waits for running jobs by taking every slot back.
- **H4.4 one round:** claim while a slot is free. Every path out must leave the slot count right: a failed claim gives its slot back before rethrowing (`throw;` keeps the original stack trace), and "nothing waiting" gives it back too. A job keeps its slot; `Task.Run(() => RunJobAsync(...))` starts the job beside the loop instead of inside it.
- **H4.5 one job:** `IServiceScopeFactory.CreateScope()` gives this job its own set of short-lived services, its own processor and HTTP client, which are thrown away when the `using` ends. A long-lived class (the loop lives as long as the program) must never keep short-lived ones itself. `finally` always gives the slot back and rings the doorbell: a slot just came free, so look for more work now.
- **H4.6 the error boundary:** the one place a job's failures become something the user sees. **Catch order matters:** C# uses the first `catch` that fits, so cancellation goes first (shutting down isn't a failure), then `CaptureException` (an expected outcome for some links: show its `UserMessage`, log a warning), then `Exception` (a bug: show a plain message, log an error). Each failure gets an `ErrorReference` that finds this worker's log line.
- **H4.7 handing back, with retries:** the result endpoint ignores a second copy, so **retrying is safe**. Retry what's likely to clear up (couldn't connect, a timeout, a 5xx), not what won't (a 4xx means wrong secret or bad shape: it would fail the same way). Wait a little longer each time. If it never gets through, give up quietly: the lease runs out and the capture runs again. `IsWorthRetrying` is a **switch expression** with type patterns (`HttpRequestException => true`) and a property pattern on Refit's `ApiException`.

**How it was built (13d, H4.1):**
- A controller instead of the skeleton's minimal-API handler (`WakeEndpoint`), so the worker is laid out like the server and Applr (`Controllers/`), and the secret check is the same `[RequireSharedSecret]` filter, not a second copy. The worker's `Program.cs` now calls `AddControllers()` and `MapControllers()`.
- To share the filter, it moved into `Plannr.Services/HandOffs/` and reads the secret through `IHasSharedSecret`, which `HandOffOptions` (server) and `WorkerOptions` (worker) both implement. The secret still lives only in each program's options, filled from user-secrets or SSM (D13).
- Services now references ASP.NET Core (D47). Two knock-on fixes: Services' three `Microsoft.Extensions.*` package references were removed, because the framework provides them (issue #39); and the testing tool declares its `Program` class `internal`, so it can't clash with the server's in the tests (issue #40).
- Refused wake calls are now logged on the worker too, by the shared filter.
- The tests check the controller nudges the job loop, that it carries `[RequireSharedSecret]`, and that the filter refuses a wrong secret using the worker's own options.

**How it was built (13e, H4.2-H4.5):**
- **One change from the plan:** the loop's filter is `when (!stoppingToken.IsCancellationRequested)`, not `when (e is not OperationCanceledException)`. An HTTP timeout calling the API (`ApiTimeoutSeconds`) is also an `OperationCanceledException`, so the original filter would have let one slow API reply end the loop for good. Asking "is the worker shutting down?" logs and retries a timeout, and still stops at shutdown. An extra test, `TheLoop_SurvivesAClaimThatTimesOut`, keeps it that way.
- A scope per claim and per job (`IServiceScopeFactory.CreateScope`): the loop lives for the whole program, and must not keep the short-lived API client or processor itself (a *captive dependency*). Two jobs at once each get their own processor and client, renewed by the HTTP client factory, and disposed when the job ends.
- Every path out of a round leaves the slot count right: a failed claim gives its slot back before rethrowing (`throw;`), "nothing waiting" gives it back, and a job keeps it until its `finally`.
- Jobs start with `Task.Run(..., CancellationToken.None)`, so a job is never skipped as a shutdown begins: one that never started would never give its slot back, and shutdown (which waits for every slot) would hang.
- The slots are a field initialised from the primary-constructor `options` (field initialisers can't read other fields such as `_options`).

**How it was built (13f, H4.6-H4.7):**
- The result stays **one envelope**, `CaptureResult`, with a `Card` slot and a `Failure` slot, made only through `Succeeded(card)` or `Failed(message, reference)`. Two classes (a success type and a failure type) were considered: they can't hold both or neither, but they'd need a type marker in the JSON on both sides and a rewrite of an already contract-tested message. The envelope's weak spot, both slots or neither, is refused by the result endpoint (H5.1).
- The exception never leaves the worker: only a message that's safe to show and the error reference travel to the API. One reference goes into both the log line and the result, so the code the phone shows finds the full exception in the worker's log. A test checks this for bugs as well as for expected failures.
- An expected failure (`CaptureException`) is logged as a warning with its own `UserMessage` for the user; a bug as an error, with `UnexpectedFailureMessage`, because a bug's own message may name internals.
- Handing back retries what usually clears up (couldn't connect, the client's own timeout, a 5xx) and not a 4xx, waiting 2, 4 then 6 s with the defaults (4 attempts, under a minute in all, well inside the 5-minute lease). Its filter asks "is the worker shutting down?", the same lesson as the job loop's. Giving up logs an error and never throws: the lease runs out and the capture runs again.

## H5 · Result hand-off, the server's side

- **H5.1 the result endpoint:** check the shape, find the capture, and if it's already finished answer 200 and change nothing. That's what makes it **idempotent** (safe to repeat): a worker that didn't hear the first answer can simply send again, and "the first result wins". Then save, and ring the announcer.
- **H5.2 the announcer's loop:** the same shape as H4.3, without slots. Its first round runs before its first wait, so anything left unannounced when the API restarted goes out at once.
- **H5.3 one round:** a scope for the repository (as in H4.5), then each finished capture: **tell first, then mark announced**. A crash in between means telling twice, which beats never telling. Each capture in its own `try`/`catch`, so one user's failed push doesn't hold up everyone else's.

**How it was built (13g):**
- Both of the announcer's `catch`es ask "is the server shutting down?" (`when (!token.IsCancellationRequested)`), not "is it an `OperationCanceledException`?", the same change as the job loop's (13e): a push that times out is an `OperationCanceledException` too, and mustn't end the loop or abandon the round.
- `GetRequiredService` stays, inside the round's scope: a background service has to take at least one service out of a scope itself, as ASP.NET does for every request behind the scenes.
- **Left open, at your request: two copies of one result arriving together** can both save a card (issue #41, and "Known limits" below). A lock around saving results was considered and set aside for now.
- The card is saved for the capture's own user (`capture.UserId`), never for anyone the worker names.

## H6 · The wiring

**Lifetimes** (how long dependency injection keeps each thing):
- **Singleton:** one for the whole program. The `WakeSignal` must be one: the endpoint that rings it and the loop that waits on it have to get the *same* object.
- **Scoped:** one per request (or per scope you create). Repositories are scoped: one database context per piece of work. A singleton must never hold a scoped service (`ValidateScopes` in the tests catches it).
- **Transient:** a new one every time it's asked for. The job processor, so each job gets its own.
- **Hosted service** (`AddHostedService<T>`): the host starts it with the program and stops it at shutdown.

- **H6.1** the worker (`AddPlannrWorkerHandOffs`; the worker's `Program.cs` already calls it). Register `WorkerOptions` as `IHasSharedSecret` too, for the filter on `WakeController`.
- **H6.2** the API (`AddPlannrApiHandOffServices`). It needs the repositories (M3) and a notifier (M4) to run for real; its test registers fakes for both. Register `HandOffOptions` as `IHasSharedSecret` too, for the filter on `HandOffsController`.
- **H6.3** the one line in the API's `Program.cs`, once M3 and M4 exist.

**Docker (before M5, D38):** the two programs find each other by service name, not `localhost` (`HandOffs:WorkerUrl` such as `http://worker:8080`, `Worker:ApiUrl` such as `http://api:8080`), and both secrets come from environment variables.

**The secret** (the same value in both programs; never in a committed file).
Make one in PowerShell:
```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```
Then set it in each program, from the repository root:
```bash
dotnet user-secrets set "Worker:Secret" "<the value>" --project backend/src/Plannr.Worker
```
```bash
dotnet user-secrets set "HandOffs:Secret" "<the value>" --project backend/src/Plannr.Api
```

**How it was built (13h, H6.1-H6.2):**
- Each program's options are registered twice, as one object: as themselves (`WorkerOptions`, `HandOffOptions`) for the program's own classes, and as `IHasSharedSecret` for the shared filter in Services, which can't know either program's options class.
- `GetValidated` reads and checks the options while the services are being registered, so a missing or short secret stops the program starting, with the setting's name in the message, instead of every hand-off being refused later. Two tests check this.
- `WakeSignal` is a singleton in each program: the nudging side (the wake endpoint and finished jobs; the result endpoint) and the waiting loop must share one object.
- The clock is `TryAddSingleton(TimeProvider.System)`: "Try" adds it only if nothing has yet, so a test can register a fake clock first. The link classifier is added the same way, as the extraction set-up in Services also registers it.
- `WorkerNudger` is a singleton, not scoped: its nudge runs in the background and can outlive the request that started it, so it mustn't belong to that request's scope (the cost is in "Known limits": `PooledConnectionLifetime`). `CaptureService` is scoped, because it uses the scoped repository; the job processor is transient, made inside each job's scope.
- The tests build both set-ups in strict mode (`ValidateOnBuild`, `ValidateScopes`), which fails on a missing registration or a singleton holding a scoped service. The API's test uses stand-ins for the repositories and the notifier until M3 and M4.
- H6.3 waits: calling `AddPlannrApiHandOffServices` from the API's `Program.cs` now would stop it starting, because nothing registers the repositories (M3) or the notifier (M4) yet.

**How it was built (13u, H6.3, in M4's C2):** the server's `Program.cs` calls `AddPlannrApiHandOffServices` after the repositories, the accounts and C1's notifier, so the announcer, the nudger and `CaptureService` run, and the `/internal` endpoints work. Every hand-off TODO is now done.

## H7 · The MySQL claim (with M3)

- **H7.1 the claim, in one atomic step.** Two workers asking at the same moment must never get the same capture. Built in 13m (server guide, S3) with EF methods only, no SQL (D52): **look, then take it only if it's still free.**
  1. *Look:* the oldest claimable capture: Waiting, or Processing with a lease older than `now - lease`. Two workers may both pick the same one.
  2. *Take:* one conditional update (`ExecuteUpdateAsync`) that repeats the "still claimable?" check and marks it Processing, leased to this worker, with one more attempt. MySQL checks and changes the row in one step, so one worker's update changes it and the other's changes nothing; the loser looks again (up to 5 times).

  A candidate that has already had `maxAttempts` is marked Failed instead ("We couldn't make a card from this link. Try sharing it again."), with an error reference in a logged warning. The usual SQL alternative, `SELECT ... FOR UPDATE SKIP LOCKED`, was set aside: it would mean handwritten SQL repeating the mapping by hand, for a gain that only shows with many workers. Tested on real MySQL with two claims racing, ten rounds: never the same capture.
- **H7.2 the indexes:** `(Status, CreatedAt)` for the claim, `(Status, AnnouncedAt)` for the announcer, so neither reads the whole table. Built in 13l with the Captures mapping (server guide, S2).

## Known limits, for later

- **A job longer than the lease runs twice.** Harmless (the first result wins, so no duplicate card), just wasted work. Fix later by renewing the lease while a job runs.
- **Two copies of the API** would both announce the same capture (two pushes). Fix later by claiming announcements the way jobs are claimed.
- **Screenshots** join in M6: the claim will carry an image instead of a link.
- **The nudger keeps one HTTP connection setup for the life of the server** (it's a singleton holding the wake client), so if the worker's address changed while the server ran, the server wouldn't notice. Fix when deploying to AWS by setting `PooledConnectionLifetime` on the wake client's handler, so connections are renewed every few minutes.

---

## Checklist

`GuideChecklistTests` keeps this in step with the code.

- [x] **H1.1** the channel field
- [x] **H1.2** `Nudge`
- [x] **H1.3** `WaitAsync`
- [x] **H2.1** `SharedSecret.Matches`
- [x] **H2.2** the API's secret filter
- [x] **H3.1** `CaptureService.AcceptLinkAsync`
- [x] **H3.2** `WorkerNudger.Nudge`
- [x] **H3.3** the claim endpoint
- [x] **H4.1** the wake endpoint
- [x] **H4.2** the slots
- [x] **H4.3** the job loop
- [x] **H4.4** one round of claims
- [x] **H4.5** one job
- [x] **H4.6** the error boundary
- [x] **H4.7** handing back, with retries
- [x] **H5.1** the result endpoint
- [x] **H5.2** the announcer's loop
- [x] **H5.3** one round of announcements
- [x] **H6.1** the worker's wiring
- [x] **H6.2** the API's wiring
- [x] **H6.3** the API's `Program.cs` line (after M3 and M4)
- [x] **H7.1** the MySQL claim (with M3)
- [x] **H7.2** the indexes (with M3)
