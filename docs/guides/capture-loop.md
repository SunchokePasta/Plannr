# Building the capture loop (M4)

Milestone 4 closes the loop in §3 of the map: you share a link, and a card
appears in your wishlist without you refreshing. Most of it is already
built: both hand-offs (`guides/hand-offs.md`, H1-H6.2), the claim (H7.1) and
the server's database and card endpoints (`guides/server.md`, M3). What's
left is the live message back to the app, switching the hand-offs on, the
front door for shared links, being kind to websites, proving the whole
loop, and Docker.

It's built in six groups, **C1-C6** ("C" for capture loop), each explained
and signed off before it's written, then built with its tests. The
placeholder files carry `TODO(Cx.y)` markers. H6.3 keeps its name and is
built in C2.

**The order matters:** the server's hand-off wiring needs a notifier (C1
before C2); the captures endpoint needs that wiring (C2 before C3); C4 is
the worker's own; C5 needs everything; C6 (Docker) waits until after M5 (your call), once Docker is on the laptop (D38).

**Out of M4:** screenshots (`POST /captures/image`, M6) and push
notifications for a closed app (Expo, M7).

---

## C1 · Live updates

- **C1.1 `UpdatesHub`** at `/hubs/updates`: a live connection the app keeps open while it's running. It needs the login (the token travels in the connection's address, since live connections can't carry the usual header), and messages are addressed to a user, so every phone they're logged in on hears.
- **C1.2 `SignalRNotificationService`**, the real `INotificationService` the announcer already calls: "capture 42 finished: card 9", or "couldn't read it", with the message. A closed app finds the card when it next opens; push comes in M7.

**On the map:** §3 steps ⑬ and ⑭; §2 box 2e.

**How it was built (13s):**
- **A typed hub:** `UpdatesHub : Hub<IUpdatesClient>`, so sending is `CaptureFinished(message)`, a call the compiler checks. The app only listens; the hub has no methods of its own. It needs the login like every endpoint.
- **The token in the address:** a WebSocket can't carry the `Authorization` header, so S4's JWT set-up also reads `?access_token=` (only for `/hubs/...`). The request log records paths only, so the token never reaches it.
- **Addressed to a user:** `SubUserIdProvider` tells SignalR the user is the token's `sub`, so `Clients.User(id)` reaches every phone they're logged in on.
- **`SignalRNotificationService`** sends `CaptureFinishedMessage` (capture id, status, card id, or the failure's message and reference). A closed app hears nothing, which isn't an error: the card is in the wishlist next time.
- **SignalR's own JSON settings** get `PlannrJson`, so `status` is `"done"`, as the API writes it.
- **The message is in the API description** (`LiveMessagesTransformer`), so the app's type for it is generated and drift-checked like the rest. The saved copy was updated (S6's check failed until it was, as designed).
- **Tests** connect through a real WebSocket to the server in memory, with the token in the address as the app will: your app hears your capture, a failed one carries its message and reference, someone else's app hears nothing, and no login means no connection.

**Known limits:**
- **A connection outlives its token:** the login is checked when it opens. The app reconnects with a fresh token and closes the connection on logout (M5 notes).
- **A closed app isn't told:** push notifications come in M7.
- **Two copies of the server** (T2): a message from one copy can't reach a phone connected to the other. The fix is a shared relay, added with one line where SignalR is set up (`.AddStackExchangeRedis(...)`, with Redis on AWS); nothing else changes, since everything sends through the hub's context. One copy needs none.

## C2 · Switching the hand-offs on

- **H6.3** (hand-offs guide): the server's `Program.cs` calls `AddPlannrApiHandOffServices`, so the announcer, the worker nudger and `CaptureService` start running.
- **C2.1 the secrets:** the shared hand-off secret in both programs (the same value), and your Groq key in the worker's user-secrets.

**On the map:** §4.

**How it was built (13u):**
- **H6.3:** the server's `Program.cs` calls `AddPlannrApiHandOffServices` (renamed from `...HandOffs` at your request, 13t) after the repositories, the accounts and C1's notifier. A missing `HandOffs:Secret` stops the server starting.
- **The shared secret** was made by a one-off Python command (32 random bytes from `secrets`), saved straight into both programs' user-secrets and cleared, never shown or kept anywhere else; a check confirmed both copies match. You set the worker's Groq key.
- **Test servers leave the announcer's loop out** (`PlannrApiFactory`, unless a test asks for it), since it starts by itself with the server and would log failed rounds with no database, or mark captures as told that another test is checking. Its work is tested directly in the hand-off tests; C5 runs it for real. The factory also supplies a test hand-off secret.
- **Tests:** the real server starts with the hand-offs on (in Development .NET checks every registration at start-up), the notifier is C1's and the nudger the real one; test servers don't run the announcer; no secret, no server.
- **A real check with your secrets:** both programs started on the laptop; the server's `/health` answered 200, the worker's claim was accepted (204, nothing waiting), and a wake call without the secret was refused (401).

## C3 · Accepting shared links

- **C3.1 the shapes** (`CaptureContracts`): the link in, a capture's status out.
- **C3.2 `CapturesController`:** `POST /api/v1/captures` saves the link and answers 202 at once; `GET /api/v1/captures/{id}` and `GET /api/v1/captures` give a capture's status and your unfinished and failed ones (the wishlist's "processing" and "couldn't read" cards). The saved API description is updated with it.

**On the map:** §3 steps ①-③.

**How it was built (13v):**
- **`POST /api/v1/captures`** takes what the share sheet gave (`ShareRequest.SharedText`), finds the first http(s) link in it (`SharedLinks`), and answers **202** with the waiting capture and its address. No link: 400 (`NoLinkSharedException`); a link Plannr can't read (Instagram): its own 400; a link over 2,048 characters: 400 (`LinkTooLongException`). Both new exceptions follow the Instagram one's pattern.
- **Double shares:** `CaptureService` first asks for the user's waiting or processing capture of the exact same link (`GetUserUnfinishedCaptureForLinkAsync`) and hands that back. Done or failed ones don't count, so sharing again after either makes a new capture.
- **`GET /api/v1/captures`** lists your waiting, processing and failed captures, newest first (the wishlist's placeholders); **`GET /api/v1/captures/{id}`** gives one (404 if not yours); **`DELETE`** removes one that hasn't made a card, safe to repeat.
- **The share allowance** (`ShareAllowance`, D59; since R3 part of `Allowances`, beside the join allowance): ASP.NET's rate limiter, a token bucket per user. 50 shares at once, one more every 10 seconds (`Captures:ShareAllowance`, `Captures:ShareRefillSeconds`); an empty bucket answers 429 with when to try again. It runs after the login checks, so each user has their own.
- **The API description** gained the captures endpoints, and now carries every request's limits (`RequestRulesTransformer`): they'd been missing for sign-up and card edits too (issue #45).

**Known limits:**
- **One queue, first come first served:** one person's 50 shares delay everyone else's. Fine for a trial; a fairer queue or a quota if Plannr went public.
- **Two identical shares at the very same instant** can both pass the double-share check: a second card, which can be deleted. Retries come seconds apart, so it's rare.
- **Links must match exactly** to count as the same share (`.../abc/` and `.../abc` differ).
- **The allowance is per account:** several accounts get several allowances (sign-up protection is for later, D54).

## C4 · Being kind to websites (D10)

- **C4.1 `HostRateLimiter`:** a few fetches per website per minute at most; extra ones wait their turn.
- **C4.2 `PageFetchCache`:** the same link shared twice in a short time is fetched once.
- **C4.3 `IHostResolver`:** DNS lookups behind an interface, closing D40's last gap.

**On the map:** §3 steps ⑦ and ⑧; §7.

**How it was built (13x):**
- **The pace** (`HostRateLimiter`): .NET's `PartitionedRateLimiter`, a token bucket per site (its host, with `www.` dropped). 3 at once, then 10 a minute; an empty bucket makes the fetch wait its turn, never fail; a job that's cancelled stops waiting. `WebPageRetriever` waits before the plain download and again before the browser fallback, since each is a visit.
- **The cache** (`PageFetchCache`): pages read successfully in the last 15 minutes, by link, in a `ConcurrentDictionary` (jobs run side by side); at most 500, the oldest going first; failures aren't kept. A cached page skips both the wait and the download. The clock is a `TimeProvider`, so its tests move time.
- **DNS behind an interface** (`IHostResolver`, `DnsHostResolver`), closing D40's last gap: `PublicAddressGuard` is now an ordinary class given the resolver (its checks are unchanged), and the browser's per-request check moved into it (`IsPublicHostAsync`). The HTTP set-up asks dependency injection for the guard.
- **Settings** (`Retrieval`): `PerSiteFetchesPerMinute` 10, `PerSiteBurst` 3, `CacheMinutes` 15, `CacheMaxPages` 500. All one per program; Eval gets the same polite pace.
- **Tests:** the pace on short real timings (a site's 4th fetch waits, another site doesn't, cancelling stops a wait, `www.` shares a bucket); the cache on a test clock (kept 15 minutes, then gone; the oldest dropped over the limit); the retriever (a recent page isn't fetched again; a failure is); DNS through a stand-in (a private address, or a mix, refused; a public one allowed). The 5 real-browser tests still pass.

**Known limits:** each worker copy has its own buckets and cache, so two copies could each fetch a site at the full pace (T2's "two copies" notes); two jobs for the same new link at the same moment both fetch it, since neither has finished to fill the cache.

## C5 · The whole loop, end to end

- **C5.1** a test that runs the server and the worker together in memory (a stand-in web page and AI), shares a link and sees the card arrive over the hub; and a short guide to running both programs on your laptop, sharing a real link through Scalar and watching the card appear.

**On the map:** §3, all of it; §4.

**How it was built (13y):**
- **`CaptureLoopTests`** run the real server and the real worker in memory (`PlannrApiFactory` with its announcer on, and `WebApplicationFactory<JobLoop>`: any public class of the worker's project finds its `Program`). Every web request one makes to the other goes through the other's real pipeline, shared-secret check and JSON, without a network. Only the web page (`IPageFetcher`) and the AI (`ILlmExtractor`) are stand-ins; the extraction pipeline between them is real.
- **The happy path:** sign up, open the live connection, share a link (202), and within 30 seconds the `CaptureFinished` message arrives `done` with its card id; the card has the page's title, its start in UK time and its place; no placeholder is left. **The unhappy path:** a page that can't be opened ends `failed`, with its message and reference, and the failed placeholder is listed.
- **It runs alone, last** (`DisableParallelization`), and starts with no captures: the worker claims any waiting capture in `plannr_test`. It's a database test, so CI runs it in the database job on every push.
- **The first run caught a real trap** (issue #47): the redirect between the two programs used .NET's general client defaults, which Refit's clients replace with their own handler, so the requests went out to whatever listened on `localhost:5043`: your running server, which refused the test secret. The redirect is now added last of all (`PostConfigureAll`), so the test never touches anything outside it.

## C6 · Docker (after M5)

- **C6.1 the two images** (`infra/docker/api.Dockerfile`, `worker.Dockerfile`).
- **C6.2 the compose file** (`infra/docker-compose.yml`): MySQL, the server and the worker together, with the changes D38 lists (settings from a `.env` file, service names, a migrations step, time-zone data, logs).

**On the map:** §2; §5.

---

## Seeing the whole loop on your laptop

1. Two terminals, from `C:\Project\Plannr`, one for each program:
   ```powershell
   dotnet run --project backend/src/Plannr.Api
   ```
   ```powershell
   dotnet run --project backend/src/Plannr.Worker
   ```
2. Open http://localhost:5043/scalar/v1. Sign up (`POST /api/v1/auth/register`), copy the `accessToken` from the answer (without its quotes) into the Authentication box's Bearer field.
3. `POST /api/v1/captures` with a real event link in `sharedText`: 202 and a waiting capture.
4. A few seconds later, `GET /api/v1/cards` lists the card the worker made from the real page, with the real Groq; until then `GET /api/v1/captures` shows it waiting or processing.
5. The worker's log (`backend/src/Plannr.Worker/logs/`) shows each step: the claim, the fetch (or "used the copy" for a link shared again within 15 minutes), the AI, the hand-back.

Scalar can't show the live message (the app will, in M5); the card appearing is the proof. The test runs write to the same log folders, so ignore lines from while tests were running.

## Your part

Set before C2 (C2.1). The hand-off secret, the same value in both programs: with your OK I generate it and save it into both user-secrets, never shown. **Your Groq key**, which only Eval has so far, goes into the worker's user-secrets; I never handle API keys, so this one is yours, in PowerShell, with your key in place of YOUR_GROQ_KEY:
```powershell
dotnet user-secrets set "Groq:ApiKey" "YOUR_GROQ_KEY" --project C:/Project/Plannr/backend/src/Plannr.Worker
```

---

## Checklist

`GuideChecklistTests` keeps this list and the `TODO(Cx.y)` markers (in `backend/` and `infra/`) in step. H6.3 is ticked in the hand-offs guide.

- [x] **C1.1** `UpdatesHub`
- [x] **C1.2** `SignalRNotificationService`
- [x] **C2.1** the secrets (after H6.3)
- [x] **C3.1** the capture shapes
- [x] **C3.2** `CapturesController`
- [x] **C4.1** `HostRateLimiter`
- [x] **C4.2** `PageFetchCache`
- [x] **C4.3** `IHostResolver`
- [x] **C5.1** the end-to-end test and running both programs
- [ ] **C6.1** the two images
- [ ] **C6.2** the compose file
