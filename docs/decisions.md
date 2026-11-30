# Decisions to review

Choices that go beyond the spec or the agreed plan, or carry some risk.
Each says what was chosen, why, what it costs, and how to undo it.
**Status:** `agreed` = you approved it in chat; `review` = made while
working unattended, waiting for your review.

---

## D1 · `.slnx` solution format · review
- **What:** `backend/Plannr.slnx` (the XML format .NET 10 creates by default) instead of Applr's `.sln`.
- **Why:** default for new .NET 10 solutions; readable diffs.
- **Cost:** tools older than VS 2022 17.13 / Rider 2024.3 can't open it.
- **Undo:** `dotnet sln migrate` works the other way too, or recreate with `dotnet new sln --format sln`.

## D2 · Warnings are errors · review
- **What:** `TreatWarningsAsErrors` in `Directory.Build.props`.
- **Why:** nullable warnings are future NullReferenceExceptions; failing the build stops them accumulating.
- **Cost:** a new package that emits a warning breaks the build until it's dealt with (never by `NoWarn` without discussing it).

## D3 · Exception middleware brought forward into a minimal Plannr.Api · agreed

## D4 · No `EventPage` source type · agreed
Event vs general web page is decided after fetching (`HasEventData`), not from the URL.

## D5 · Screenshots have no retriever · agreed
The pipeline has two entry points, link and image, instead of an `ImageRetriever`.

## D6 · HTTP first, Playwright only for JavaScript shells, never for 403 · agreed
- **Risk:** the "JS shell" rule (no JSON-LD and < 200 chars of text) is a heuristic. A page that renders some text server-side but puts dates in JS would not trigger the browser.
- **Check:** Eval logs `FetchMethod`; the data pool will show how often HTTP alone was enough.

## D7 · Honest User-Agent `PlannrBot/0.1 (+github url)` · review
- **Why:** BCS/ethics section; easy to defend.
- **Cost:** some sites block unknown bots. That shows up as `ContentUnavailableException` (403) in Eval, which is itself a reportable finding.
- **Undo:** `Retrieval:UserAgent` in config.

## D8 · SSRF guard · review
- **What:** `PublicAddressGuard` refuses private, loopback, link-local (AWS metadata), CGNAT and reserved addresses at connection time.
- **Known gap:** Playwright resolves DNS itself, so for browser fetches the check and the connection are two separate lookups. A DNS-rebinding attack could get between them. **Close it at the network level in AWS** (the Worker's security group/egress rules, IMDSv2) in Milestone 4.
- **Also:** a host that resolves to *both* a public and a private address is refused outright.

## D9 · Place/LocalBusiness JSON-LD kept for location · agreed

## D10 · Rate limiting and caching deferred to the Worker · done (C4, 30 Nov)
- **Spec says:** "Requests will be rate-limited and cached".
- **Why deferred:** they protect sites from repeated fetches across many users; Eval fetches each link once and the data pool saves snapshots. **Must be done in Milestone 4**, especially for TikTok.
- **Done in C4 (13x):** a per-site pace (3 at once, then 10 a minute, waiting rather than failing) and a 15-minute page cache, in the scraping library, so the worker and Eval both get them (`docs/guides/capture-loop.md`).

## D11 · Instagram as a subclass of `UnsupportedLinkException` · agreed

## D12 · Scraping moves into its own project · agreed, done (11c)
- **Before:** Plannr.Api referenced Infrastructure, which referenced Playwright, so the API's build output carried Playwright's ~130 MB driver though the API never fetches a page.
- **Done in 11c (24 Oct), earlier than the planned M4,** as part of the layout change (D41): page fetching (HTTP + Playwright, the SSRF guard, the retrievers) is in `Plannr.Scraping`, referenced by the Worker and Eval only. The API keeps `LinkClassifier` (now in Plannr.Services) for its instant "unsupported link" answer.
- **Why:** a smaller, faster-to-deploy API image with fewer packages to keep patched; and the plan's rule that a crashed browser mustn't take the API down becomes something the compiler enforces, since the API can't call the browser code at all.

## D14 · Refit instead of the OpenAI .NET SDK for Groq · review
- **Spec/plan said:** check whether the OpenAI SDK works against Groq with a base-URL change.
- **Chosen:** Refit, as in Applr. Applr already proves it works against Groq, and Refit's `ApiException` exposes what the extractor needs: status code, the `json_validate_failed` body, and `Retry-After` on 429s. The SDK hides those.
- **Cost:** request/response DTOs are ours to maintain (small; ported from Applr).

## D15 · One shared prompt; fixed category list; anti-injection line · review
- **One prompt for every source type**, so G3 compares link types, not prompts. If a type does badly, per-type hints could be added later; that would need re-measuring all types.
- **Fixed categories** (`ActivityCategories`): music, nightlife, food-drink, markets, arts-culture, comedy, film-tv, sports-fitness, outdoors, workshops-classes, community, other. My choice, not from the spec or the requirements survey; revisit after P2.
- **Prompt injection:** shared pages are written by strangers. The system message tells the model to treat content as information, never instructions. That reduces, but doesn't eliminate, the risk; the worst case is a wrong card the user can edit, since the model's answer is only ever parsed as data.

## D16 · `SourceUrl` is nullable · review
A screenshot has no URL, so `RetrievedContent.SourceUrl` (and `CardDraft.SourceUrl` in change 6) are `Uri?`. The `ActivityCards.SourceUrl` column will need to be nullable too.

## D17 · Refit 16 source-generated client (`AddRefitGeneratedClient`) · review
- **Found:** Refit 16 no longer builds clients by reflection unless you add `Refit.Reflection`; Applr's `AddRefitClient` pattern fails at runtime with `NotSupportedException`.
- **Chosen:** the generated client (request code written at build time). Alternative: add `Refit.Reflection` and keep Applr's call.
- **Also found:** the global `ConfigureHttpClientDefaults` hook doesn't reach this client, because Refit sets its own primary handler. My first test using it **sent one request to the real Groq API** with the dummy key `test-key` (401; no real key, only a sample prompt). Fixed by an explicit `configureClient` parameter on `AddPlannrLlm`; the test now provably goes through a stub. CI (change 9) should consider blocking outbound network for unit tests.

## D18 · JSON-LD mapped by code; the LLM only fills gaps · agreed in principle, details review
- **What:** `JsonLdEventMapper` maps well-formed JSON-LD (name, ISO dates, numeric prices with a currency, Place name/address) straight onto the card. This follows the spec's wording ("reads the event details many sites embed; the LLM fills gaps") more closely than my first design did.
- **Strict on purpose:** a price written as text (`"£5 - £10"`) or without `priceCurrency` is **not** mapped; it's left for the LLM, so a guess never gets the "structured, certain" label.
- **Several events on one page:** the first that hasn't started yet is chosen. A "what's on" page with many events may pick the wrong one; the user can edit it, and Eval will show how often it happens.

## D19 · Date-only times are kept as "date, no time" · review
- `CardDraft.StartTimeKnown` / `EndTimeKnown`: a bare date becomes midnight UK time with the flag off, so the app shows "Sat 14 Dec" rather than "00:00". The `ActivityCards` table will need these two columns.
- **Clock changes:** a time that doesn't exist (spring forward) moves an hour later; one that happens twice (fall back) is taken as the first, BST.

## D20 · Price-reading rules · review
- Pence as integers; "From £x" gives a minimum with no maximum.
- Numbers without a currency are ignored when any number has one ("2 for £10" → £10; "Doors 7pm, £5" → £5).
- "Free before 10pm, £5 after" → £0–£5.
- A number with no currency anywhere is assumed GBP **and flagged** (`CurrencyAssumed`).

## D21 · Which fields get flagged, and when · review
- **Missing** is only raised for the fields a plan needs: **title, start, place, price**. Description, end, address and category are often legitimately absent (a hobby, a park), and flagging them would bury the flags that matter.
- **Uncertain** below confidence **0.6** (`Extraction:FlagBelowConfidence`). A field the LLM gave without a confidence counts as **0.5**, so it's flagged.
- **A start date in the past** is flagged Uncertain (an expired listing, or the LLM guessed the wrong year). Note: saved data-pool pages will often be past by the time they're evaluated, which adds flags but doesn't change G3's "fully correct" scoring.
- **Page `<title>` standing in for a title** is flagged (it's often "Event | Venue | Tickets").
- **A price over £2,000** is treated as a misread (`Invalid`).

## D22 · Skip the LLM when JSON-LD is complete · review
- When the page's JSON-LD alone gives a title, a start **with its time**, a place and a price, Groq isn't called. Saves tokens and removes a source of error on the best-structured pages.
- **Cost:** those cards have no `category` (only the LLM sets it). Turn off with `Extraction:SkipLlmWhenStructuredComplete=false`; Eval can compare both.

## D23 · An LLM failure doesn't fail the capture if the page gave something · review
- If Groq fails (`ExtractionFailedException`) but the page had JSON-LD or a title, the pipeline logs a Warning with a reference and returns a partial card with flags. Only when there's nothing at all (or it's a screenshot) does the failure propagate.
- **Why:** the spec says the user completes the card by hand when extraction fails; a half-filled card is a better start than an empty one.
- **For G3:** these cards will mostly score "not fully correct", which is honest. Eval should report LLM failures separately so a Groq outage isn't mistaken for poor extraction.

## D24 · Core takes `Microsoft.Extensions.Logging.Abstractions` · moot since 11d
**No longer applies:** Core merged into Plannr.Services (D41), which has logging packages anyway. Kept for the history.
- Core was meant to have no packages. The pipeline needs to write its one summary line and the LLM-failure warning; the abstractions package is interfaces only (no logging implementation), the standard choice for domain libraries.
- **Alternative:** move `ExtractionPipeline` to Infrastructure, keeping Core package-free; it would then live away from the logic it orchestrates.

## D25 · Screenshots are identified by their bytes · review
`ImageSignature` checks PNG/JPEG/WebP magic numbers and ignores the declared type. GIF, HEIC (iPhone's default) and PDF are refused with a message asking for PNG/JPEG/WebP. **iPhone screenshots are PNG**, so the iOS Could isn't blocked, but photos (HEIC) would be.

## D26 · Pages that list several activities · review (worth a paragraph in the report)
- A listicle ("10 cosy things to do in York") or a venue's "what's on" page holds many activities; a card holds one.
- **Now:** the LLM picks one (the prompt says the first upcoming); with JSON-LD, the mapper picks the first event not yet past. If the LLM gives no description, the page's `og:description` is used, and on a listicle that describes the **article**, not the activity (seen in the blog fixture test).
- **Possible later:** detect list pages and offer the user a choice of activities, or one card per activity. Not in the spec; would be a Could.

## D27 · Synthetic fixtures, not saved real pages, in the repo · review
- The repo is public, and a saved page's text and images belong to its site. The fixtures copy **structure** (checked against a live Eventbrite page) with invented content; `Fixtures/Pages/README.md` says what each models.
- **Real snapshots** belong in the data pool (Milestone 2), stored privately, e.g. a gitignored folder or a private repo. Decide where when building the data-pool tooling.

## D28 · Eventbrite's `lowPrice: "0.0"` · to check in the data pool
The live Eventbrite page (21 Oct) had an AggregateOffer from `"0.0"` to `"79.0"`, so the card says £0–£79. That's either a real free tier or Eventbrite's default for the low end. If the data pool shows the latter is common, the mapper should treat a `0.0` low price beside a non-zero high price as unknown.

## D29 · Groq waits: Applr's JobAnalyser rules, with a ceiling per program · agreed
- **Ported from `CvOptimiser/JobAnalyser.py`:** a 429's wait comes from `Retry-After`, else Groq's message ("try again in 1m30s"), else one minute; daily (TPD/RPD) and per-minute limits are told apart; network failures, our timeout and 5xx are retried with growing waits; a 404 for the model is a setup error naming `Groq:TextModel`/`VisionModel`.
- **Different from JobAnalyser:** it waits until a stop time; Plannr has a ceiling, `Groq:MaxRateLimitWaitSeconds`. A known wait over it fails at once with when the limit resets.
  - Default **30 s**, 5 s/10 s/15 s transient retries: for the Worker, where a person is waiting for a card.
  - **Eval: 900 s (15 min), 10 rate-limit waits, 15 s/30 s/45 s retries** (`src/Plannr.Eval/appsettings.json`): data-pool runs have nobody waiting, like JobAnalyser's overnight runs.
- **Found while doing it:** retry waits on a fake clock hang a test forever unless something moves the clock; the extractor tests now drive it through a helper that *fails* after a simulated limit instead of hanging. Also: Plannr.Api and Plannr.Eval both copy an `appsettings.json` into the test output, one overwriting the other; a test reading Eval's settings now reads its source file.

## D30 · CI as staged jobs, each building for itself · agreed
- **Agreed:** build → unit tests → integration tests → deploy, chained with `needs:` (GitLab-style stages); every push plus PRs into `main`; lock files with `--locked-mode`; SDK pinned by `backend/global.json`; read-only token; timeouts plus `--blame-hang-timeout 2m`.
- **Review:** each job checks out and builds again rather than receiving the build job's output. The test project's output is ~130 MB (mostly Playwright's driver), so moving it between jobs would be slower than the ~30 s cached rebuild. The cost is that the "Build" job is a gate ("does it compile?") rather than the thing that's tested. When deploying arrives, the deployable thing (Docker images) should be built once and passed on: "build once, deploy many".
- **First run** (`39766496866`, 22 Oct): all four jobs green on Linux, 34 s + 34 s + 1 m 10 s + 3 s.

## D31 · CI runner pinned to `ubuntu-24.04` · agreed
GitHub's notice on every job: *"The ubuntu-latest label will migrate to Ubuntu 26 beginning October 19, 2026."* Staying on `ubuntu-latest` means the runner's OS changes underneath us at some point (Playwright's `--with-deps` is the step most likely to notice). Pinning `runs-on: ubuntu-24.04` keeps it fixed until we choose to move. **Done in 9e**; moving to 26 later is a one-line change tried on a branch first.

## D32 · The structure manifest and its test · review
- `docs/structure.json` lists every planned file (stub on disk, generated later, or folder) with milestone, purpose, connections and open questions; `StructureManifestTests` keeps it and the disk in step (see `docs/structure.md`).
- **Its reach:** a backend test reads the whole repository (mobile/, infra/, data-pool/). Simple and already in CI; the alternative is a separate script and CI step.
- **Real files aren't listed**, only planned ones; git tracks the rest. So the list shrinks as things get built.

## D33 · EF Core 9 with Pomelo 9, as in Applr · agreed
Pomelo's MySQL provider for EF Core 10 is the open risk; Applr already runs EF Core 9 + Pomelo 9 on .NET 10. Revisit only if a stable Pomelo 10 is out and something needs it.

## D34 · One repository class per table, as in Applr · agreed
`ICardRepository`, `ICaptureRepository`, ... in Core, EF implementations in Infrastructure. A service that needs two tables uses two repositories.

## D35 · AWS region eu-west-2 (London) · agreed
Meets the spec's "stored in the UK" for user data (UK GDPR section).

## D36 · `qwen/qwen3.8-27b` for both text and screenshots · review
Groq's model list (22 Oct) has no model labelled for images. Qwen 3.8 was tested with a drawn event flyer and read every field correctly in ~1 s, so it is Eval's `Groq:VisionModel` as well as its text model. Re-check with `models` if Groq changes its line-up; a 404 now names the setting to change.

## D37 · How the Worker tells the app a card is ready · agreed (24 Oct): nudge and sweep, and only the API touches the database
**Decided:** neither (a) nor (b) as written below, but a combination you chose after we went through them: **"nudge and sweep"**, with **only Plannr.Api touching MySQL** (D41). It covers both **hand-offs between the server and the worker**:
- **Job hand-off** (a new capture → the worker): the API saves the capture, then *nudges* the worker (a fire-and-forget `POST /internal/wake`). The worker *claims* the job through the API (`POST /internal/jobs/claim`, an atomic `UPDATE ... LIMIT 1`, so two workers can't take the same one). A slow *sweep* (every ~45 s) catches any lost nudge. A claim is a lease: one whose worker went quiet past the lease is claimed again.
- **Result hand-off** (a finished card → your phone): the worker posts the result to the API (`POST /internal/captures/{id}/result`, safe to repeat: a second copy changes nothing). The API saves it and announces it (SignalR, or Expo push when the app is closed); a slow announcement sweep catches anything whose announcement failed.
- Every request between the programs takes milliseconds; the only slow part (the website and Groq) runs inside the worker. The internal endpoints are guarded by a shared secret header, compared in constant time.
- **Why not (b) alone:** up to 2 s of delay and a query every 2 s for ever; the nudge makes the common case instant and the sweep keeps (b)'s "nothing is lost" property. **Why not (a) alone:** a lost call loses the announcement; the sweep fixes that.
- **Cost:** two private endpoints and a secret to configure in each program; the worker listens on one private port.
- **`ICaptureQueue` dropped:** the claim is a method of `ICaptureRepository`, and the worker never sees the database, so moving the queue to Amazon SQS one day would change only the API.
- **Built as a skeleton first (12a):** every class and test exists; the logic is `TODO(H1.1)`-`(H7.2)` for you to write, in the order `docs/guides/hand-offs.md` gives.
- Diagrams: `docs/architecture.md` §3-§4. How to build it, step by step: `docs/guides/hand-offs.md`.

*The original question, as asked:* the phone's live connection (SignalR) is to the **API**; the card is made by the **Worker**, a separate program. Options:
- **(a)** the Worker calls a private API endpoint ("capture 42 done");
- **(b)** the API checks the Captures table every ~2 s for newly finished captures and tells the right user;
- **(c)** a message broker (Redis) that both connect to.

**I now recommend (b)** (I first suggested (a)): nothing new to secure (an internal endpoint on a public API needs its own authentication), it survives either program restarting, and it keeps working with more than one API instance, because each instance tells its own connected phones. The cost is up to ~2 s of delay on top of the extraction itself, and one small query every 2 s.

## D38 · No Docker on this laptop (yet) · agreed: MySQL80 now, Docker after M5
Checked 22 Oct: Docker isn't installed, WSL isn't installed, and the firmware reports hardware virtualisation **disabled**, which Docker Desktop needs. `MySQL80` is installed and running (Applr's).
- **Recommendation:** develop against the local MySQL80 (a separate `plannr` database); in CI, database tests use a MySQL **service container** (GitHub's runners have Docker). Docker locally becomes optional; Docker images are built by CI in T2.
- If you want Docker anyway: enable virtualisation in the BIOS, then install WSL 2 and Docker Desktop (see the walkthrough in chat / progress.md).
- **28 Nov:** going ahead with the recommendation for M3: a `plannr` database and user on MySQL80 (`docs/guides/server.md`), and a MySQL container in CI. Docker on the laptop is your call for later. So the database tests live in Plannr.Tests (`Category=Database`, S1.3), and the separate Testcontainers project planned for M3 (`Plannr.Api.IntegrationTests`) is dropped.
- **29 Nov, your plan:** you set Docker up just before M5 (virtualisation on, WSL 2, Docker Desktop), and M4's last group, C6, adds the two images and the compose file. What changes then, each also noted where it applies:
  1. **Settings come from environment variables, not user-secrets** (those only exist on the laptop): `Database:ConnectionString`, `Jwt:SigningKey`, `HandOffs:Secret`, `Worker:Secret`, `Groq:ApiKey`, from a git-ignored `.env` file that compose reads (D13).
  2. **Addresses:** the database is `mysql`, not `localhost`; the server and worker find each other by service name (`HandOffs:WorkerUrl`, `Worker:ApiUrl`), and listen on 8080 inside their containers, not 5043 and 5044.
  3. **Migrations (D51)** need a step of their own in compose, a one-off "update the database" run before the server starts; `/health` stays the check.
  4. **The database tests** can start their own MySQL container (Testcontainers) when no connection string is set; only `TestDatabase` changes (S1.3). CI keeps its MySQL service.
  5. **The try-it page and the API description** only run in Development, and containers default to Production, so compose sets `ASPNETCORE_ENVIRONMENT=Development` for local use.
  6. **Logs** are written to each program's `logs` folder, which disappears with its container: mount it as a volume, or log to the console as well.
  7. **The base images** must include time-zone data (`Europe/London`, for UK times: S2) and ICU; the smallest ("chiseled", Alpine) images don't. The worker's image is Microsoft's Playwright one, with Chromium.
  8. MySQL80 can stay for everyday development; compose's MySQL is a second option.
- **30 Nov, your call:** Docker moves to **after M5**. Nothing before the deploy needs it: everyday work uses `dotnet run` and MySQL80, CI brings its own Docker, and the phone app reaches the server over your Wi-Fi. The list above still applies, then.

## D39 · Branches: decided in principle, not yet in use · agreed
Feature branches with pull requests once branch protection is on (you set it in GitHub's settings). Until then, and as you chose on 22 Oct, work continues on `main`. Opening PRs from here also needs the GitHub CLI (`gh`), which isn't installed.

## D40 · Every outside connection behind an interface · agreed
Your rule, as in Applr: anything that reaches outside the program (web pages, Chromium, Groq, DNS, MySQL, the job queue, push, TikTok, YouTube, the clock) is used through an interface, registered in `Program.cs` through dependency injection, so tests swap in a fake through the same DI.
- **Already true** for page fetching, Chromium, Groq and the clock (see `docs/architecture.md` §7).
- **The gap in built code is closed (C4.3):** `PublicAddressGuard` and `PlaywrightPageFetcher` used to call `Dns` directly; both now go through `IHostResolver`.
- **Planned Refit interfaces** added to `structure.json`: `IExpoPushApi` (M7), `ITikTokOEmbedApi` (M6), `IYouTubeDataApi` (T2). `ITikTokOEmbedApi` was dropped in R1 (D63): TikTok's video page goes through `IPageFetcher` like any page.

## D41 · Six projects: Services, Scraping, Data, Api, Worker, Eval · agreed (24 Oct)
- **What:** `Plannr.Core` and `Plannr.Infrastructure` merged into **`Plannr.Services`**, laid out like `Applr.Services` (`APIs/`, `DTOs/`, `Interfaces/`, `Services/`, `Options/`, `Exceptions/`, `Diagnostics/`, plus `Extraction/` and `Llm/` for helpers, as Applr has `Cv/` and `Gmail/`). Page fetching is in **`Plannr.Scraping`** (D12). Everything MySQL is in **`Plannr.Data`**, referenced by **`Plannr.Api` only**: the Worker reaches the database through the API's internal endpoints (D37).
- **Who references whom:** Api → Services, Data · Data → Services · Scraping → Services · Worker → Services, Scraping · Eval → Services, Scraping · Services → none of ours. `ArchitectureTests` fails on any other reference (D42).
- **Why:** it's the layout you know from Applr; there's no more "is this Core or Infrastructure?"; and the two dangerous dependencies (MySQL, Chromium) each sit in a project that only the right programs reference, so the compiler stops the Worker opening a database connection or the API starting a browser.
- **Why Data is its own project (one step away from Applr, which keeps its database code inside Applr.RestApi):** the API stays about HTTP and Data about SQL; the `DbContext` can be made `internal`, so controllers *have* to go through the repositories (D34) rather than querying it directly; and the database tests (two workers racing for one job) test Plannr.Data without starting the web server.
- **What the merge gave up:** Core used to be the place where nothing made network calls, enforced by its packages. Inside Services that's now a rule, checked by D42's first test.
- **Cost:** migrations need `--project Plannr.Data --startup-project Plannr.Api`.
- **Undo:** the moves were scripted (11b-11d); the reverse is the same moves backwards.

## D42 · Architecture tests police what the project boundaries can't · agreed (24 Oct)
`tests/Plannr.Tests/Architecture/ArchitectureTests.cs`, in the normal unit-test run (so in CI):
1. **Inside Plannr.Services, only `APIs/` opens network connections** (`HttpClient`, sockets, DNS, ...), plus `DependencyInjection/`, which configures clients without sending anything. Reading a failed call's result (`HttpStatusCode`, `HttpRequestException`, Refit's `ApiException`) is allowed everywhere.
2. **Plannr.Services uses only approved packages**, each listed with why it's safe there, because rule 1 can't see inside a package that makes its own calls.
3. **Project references match D41 exactly**; a new project must be added on purpose.
- **A self-check** runs rule 1 over the test project, where `StubHttpHandler` must be caught, so the rule can't silently stop matching after a library upgrade. Checked by hand as well: a throwaway class calling `new HttpClient()` in `Extraction/` failed the test by name.
- **Library:** `NetArchTest.eNhancedEdition` 1.4.5, the maintained fork of NetArchTest (whose last release was 2021), with the same simple API. It reads the compiled DLL, not the source, so it sees `new`, fields, parameters and lambdas. ArchUnitNET does the same with a heavier API.
- **Limits:** it's a tripwire for honest mistakes, not a defence against tricks (reflection, loading code at runtime), and it trusts approved packages.

## D43 · Enums travel as camelCase names · review
- **What:** the API reads and writes enums as names (`"waiting"`, `"webPage"`), not numbers (`PlannrJson`, applied in the API's `Program.cs`).
- **Why:** the worker's Refit client already writes them that way, and the API refused them (issue #34). Names also read clearly in the phone app's code and in logs, and survive reordering an enum, where a number would silently change meaning.
- **Cost:** a few bytes per enum; renaming an enum member is a breaking change for the phone app (as renaming a property already is).
- **Undo:** drop the converter, and configure Refit to send numbers instead.

## D13 · Secrets never live in tracked files · agreed
This repo is public. Keys and passwords go in `dotnet user-secrets` locally (stored in the user profile, outside the repo) and in SSM Parameter Store on AWS, never in a committed file. `.gitignore` also ignores every `appsettings.Development.json` and `appsettings.*.local.json` as a safety net. Test code uses obviously fake values that don't look like real key formats (so secret scanners don't false-alarm).

## D44 · The data pool's rules · question
Needed before the data pool (M2) can be scored. None of these go on the Gantt chart; they decide how its M2 tasks are done.
- **"Fully correct":** suggested: the title roughly matches, the date and time are exact, the venue matches and the price is exact. Description and category aren't scored.
- **Concessions:** does "Entry £4 · Under-12s free" count as £0–£4 or £4? Suggested £0–£4. Plannr currently says £4 (the flyer check in `testing/card-creation-testing.md`).
- **Where saved pages live:** suggested a git-ignored folder in this repo, with a private backup, and the labels committed. Real pages can't go in the public repo (D27).
- **Label format:** a CSV, exported from a spreadsheet?
- **Split by type:** suggested 25 each of events, web pages, screenshots and TikToks, unless the spec sets a split; 30 development and 70 held out, chosen at random.
- **People and links:** who the second checker is (20 links, 5 of each type), and whether collecting has started.

## D45 · Setting up the phone app · question
Needed before M5 (the phone app):
- An Expo account (free), for EAS to build the app file.
- Your phone's Android version (Settings → About phone).
- Whether your phone lets you install an app file (APK) from outside the Play Store.
- Then I check that `expo-share-intent` supports the Expo SDK version we use.

## D46 · Block internet access during unit tests in CI · question
Unit tests should never reach the internet. One did once, by accident (D17: a test sent one request to the real Groq API). Blocking network access for CI's unit-test step would fail any test that tries, instead of letting it pass quietly. Now, or later?

## D47 · One shared secret filter, in Services; the worker uses a controller · agreed (27 Nov)
- **What:** `SharedSecretFilter` and `[RequireSharedSecret]` live in `Plannr.Services/HandOffs/`, and both programs use them: the API's `HandOffsController` and the worker's `WakeController`, which replaced the skeleton's minimal-API `WakeEndpoint`. The filter reads the secret through `IHasSharedSecret`, implemented by `HandOffOptions` and `WorkerOptions`; each program registers its options as that interface (H6.1, H6.2). The secret still comes only from configuration (D13).
- **Why:** one filter instead of two near-identical copies; the worker is laid out like the API and Applr (controllers); refused wake calls are now logged on the worker too.
- **Cost:** Services gains a framework reference to ASP.NET Core, so everything that uses it (Scraping, Data, Eval) carries ASP.NET too. Harmless with the .NET SDK, but Services is no longer web-free. Knock-ons, both fixed: Services' three `Microsoft.Extensions.*` packages had to go, because the framework provides them (issue #39), and Eval declares its `Program` internal (issue #40). The worker also loads the controller framework (a little memory and start-up time).
- **Undo:** move the two filter files back into the API with `HandOffOptions`, give the worker its own check, drop the framework reference and restore the three packages.

## D48 · Refresh tokens in their own table · agreed (28 Nov)
- **What:** a `RefreshTokens` table (S4.2), not in the original plan. Each row is one device's refresh token, stored only as a hash (like a password), with an expiry. Using one swaps it for a new one; logging out deletes it.
- **Why:** a stolen refresh token works at most once, and one device can be logged out without the others. The alternative, Identity's built-in login endpoints (`MapIdentityApi`), issues tokens that aren't JWTs, which §12 and the M3 plan call for.
- **Undo:** drop the table and keep refresh tokens in Identity's token store (one per user, so one device at a time).

## D49 · M3 built in groups S1-S6, tests written with each group · agreed (28 Nov)
- **What:** M3 follows the hand-offs' explain, sign off, build routine (`docs/guides/server.md`), but its skeleton (13i) is only the guide, its checklist and `TODO(Sx.y)` markers in the placeholders: each group's tests are written when that group is built, not all up front. `PlannrUser` moved from S2 into S1.1 (the database class needs it). H7.1 and H7.2 keep their names and are built inside S3 and S2. `AddPlannrData` stays in Plannr.Data rather than `Program.cs` (you asked): the tests call it too, it grows with S3 and S4, and it lets the repositories be `internal`.
- **Why:** writing every test first would fix every class and method shape before you've seen its group explained.
- **Undo:** write the remaining groups' tests up front, skipped, as the hand-offs did.

## D50 · One link between a capture and its card, stored on the card · agreed (28 Nov)
- **What:** `ActivityCard.CaptureId` (unique) is the only link. The capture's `CardId` column is gone; `Capture.Card` is a navigation EF fills from the card's link. `ICaptureRepository.CompleteAsync` lost its card id, and `ICardRepository.AddFromDraftAsync` gained the capture's id (the result endpoint and the tests' fakes changed with them).
- **Why:** the same fact in two places could disagree, and two tables pointing at each other would make the account-deletion cascade loop. The unique index is also the planned fix for issue #41: MySQL refuses a second card for one capture.
- **Undo:** add `Captures.CardId` back (nullable, set null on delete) and pass the card id to `CompleteAsync` again.

## D51 · Migrations applied by command, checked by /health · agreed (28 Nov)
- **What:** migrations reach a database through `dotnet ef database update` (locally, run as part of the group that adds one; on AWS, a deploy step in T2), never automatically when the server starts. `/health` reports Unhealthy while the database is missing a migration; CI's unit tests fail if a table class changes without a migration, and the database tests build `plannr_test` from the migrations.
- **Why:** two servers starting at once on AWS would both try to change the tables; changing tables should be deliberate; and the running server can then use an account that can't change table structure.
- **Undo:** call `Database.MigrateAsync()` at start-up (Development only, if wanted).

## D52 · No handwritten SQL · agreed (28 Nov, your rule)
- **What:** all database work goes through EF Core and Pomelo's methods (LINQ, `ExecuteUpdateAsync`, `ExecuteDeleteAsync`, generated migrations); no SQL text in the code. The one place that would have used it, the claim (H7.1), uses "look, then take it only if it's still free" instead of `SELECT ... FOR UPDATE SKIP LOCKED`.
- **Why:** the mapping (statuses stored by name, times stored as UTC, table and column names) is applied by EF every time, instead of repeated by hand in SQL that wouldn't notice a change. The claim's cost, a retry when two workers reach for the same capture at once, only shows with many workers.
- **Undo:** write the claim with `FromSql` and `FOR UPDATE SKIP LOCKED` in a transaction, as the one documented exception.

## D53 · Repository method names say what they do · agreed (28 Nov, your rule)
- **What:** reads start with Get, and every name says what it acts on: `AddAsync` became `AddCaptureAsync`, `FindAsync` `GetCaptureAsync`, `TryClaimNextAsync` `ClaimNextCaptureAsync`, `CompleteAsync` `MarkCaptureDoneAsync`, `FailAsync` `MarkCaptureFailedAsync`, `FindUnannouncedAsync` `GetUnannouncedCapturesAsync`, `MarkAnnouncedAsync` `MarkCaptureAnnouncedAsync`, `AddFromDraftAsync` `AddCardFromDraftAsync`; the wishlist's are `GetUserCardsAsync`, `GetUserCardAsync`, `DeleteUserCardAsync`. Older entries here keep the names they were written with.
- **Why:** a name like `CompleteAsync` read as "get complete captures"; these can't be misread.
- **Undo:** rename back (the compiler finds every use).

## D54 · Accounts: Identity with JWTs, closed by default · agreed (28 Nov)
- **What:** Identity's core (no cookies or pages) for users and passwords; passwords of 8+ characters with no symbol rules; 5 wrong passwords lock an account for 5 minutes; 15-minute access tokens and 30-day single-use refresh tokens (D48); every endpoint needs a login unless it's marked `[AllowAnonymous]`. Expected failures, failed request checks and missing-token 401s all answer in the `ApiErrorResponse` shape.
- **Why:** length is what makes passwords hard to guess, and forced symbols mostly give `Password1!`; lockout stops guessing; a short access token limits the harm of one that leaks, since it can't be cancelled early; closed-by-default means a forgotten attribute can't leave an endpoint open; one error shape means the app reads every failure one way.
- **Not yet:** email confirmation (needs an email service) and refresh-token reuse detection.
- **Undo:** the rules are in `AddPlannrAccounts` and `JwtOptions`; removing the fallback policy makes endpoints open unless marked `[Authorize]`.

## D55 · Sending a card to a group is a plan that points at it · agreed in principle, for M7 (28 Nov)
- **What:** a card always has one owner. Sending it to a group creates a **plan** (Plans: card, group, organiser, respond-by date, status, confirmed date) that points at the card; nothing is copied or handed over. One card sent to two groups is two plans.
- **Who sees what:** members see the card read-only *through the plan* (the plans endpoints check they're in the group and return the card's details inside the plan). It never appears in their wishlist: `/cards` stays "your own cards only" (S5). A member has no way to edit someone else's card; `/cards/{id}` gives them a 404.
- **Owner edits** after sending show up for members straight away, since the plan points at the card rather than a copy.
- **Deleting a card that's in an open plan** is refused with a 409 ("This card is in a plan; cancel the plan first") rather than leaving the plan pointing at nothing. Added to S5's delete when M7 builds plans.
- **M7's 403 cases:** confirming or cancelling a plan you didn't organise, removing someone from a group you don't own. (Not "editing a shared card": members never get an edit route.)
- **Maybe later:** "save a copy" for a member who wants the card in their own wishlist.
- **Undo:** copy the card into the plan when it's sent (members would then not see later corrections).

## D56 · Card endpoints: whole-screen edits, ticked flags, repeatable deletes · agreed (28 Nov)
- **What:** editing a card is a `PUT` of every editable field (not a `PATCH` of changes); a flag clears when its field changes or the user ticks it as checked (`CheckedFields`); deleting a card that's already gone still answers 204; not-found and not-allowed are typed exceptions the middleware answers (404, 403), and MySQL's duplicate entry is a 409.
- **Why:** with only-the-changes, a missing field and a cleared one look the same in JSON; a flagged value that's actually right needs a way to be cleared without retyping it; a retried delete after a dropped connection shouldn't show an error for something that worked; one place turns "below the controller" outcomes into answers.
- **Cost:** two phones editing one card at once: the last save wins.
- **Undo:** a `PATCH` with a "fields to clear" list; drop `CheckedFields`; make a missing card's delete a 404.

## D57 · The API description: .NET's OpenAPI, a checked saved copy, Scalar on the laptop · agreed (29 Nov)
- **What:** the server's own OpenAPI support writes the description; `LoginTransformer` adds the Bearer login and which endpoints need it; every answer is declared and JSON-only. A copy is saved in `docs/api/plannr-api.json` and a unit test fails when it's out of date (rewritten with `PLANNR_UPDATE_API_DESCRIPTION=1`). The description and Scalar's try-it page are served in Development only.
- **Why:** the app's client is generated from the copy (M5), so the chain server code, then document, then app types is generated or checked at every link, and drift fails a build instead of reaching the phone. A test rather than build-time generation, because building the document starts the server, which won't start without a database address and a signing key. Scalar lets you use the API from a browser before the app exists.
- **Undo:** remove `AddOpenApi`, the transformer and the test; drop Scalar's package and its two lines.

## D58 · M4 built in groups C1-C6 · agreed (29 Nov)
- **What:** M4 follows M3's routine (`docs/guides/capture-loop.md`): C1 live updates, C2 switching the hand-offs on (H6.3 keeps its name), C3 accepting shared links, C4 being kind to websites (D10), C5 the whole loop end to end, C6 Docker after M5 (D38; moved there on 30 Nov). Screenshots stay in M6 and push notifications in M7. TODO markers can now be in `backend/tests` and `infra/` too, which `GuideChecklistTests` searches.
- **Why:** most of M4 (the hand-offs, the claim) was built ahead of it; what's left is grouped so each piece needs the ones before.

## D59 · Sharing: link in text, double shares, removable placeholders, an allowance · agreed (30 Nov)
- **What:** the app sends the share sheet's text as it is and the server finds the first link; the same link shared again while still waiting or processing gets the same capture; a capture that hasn't made a card can be removed (cancel or dismiss); each user has a share allowance, a token bucket of 50 refilled one every 10 seconds, both settings.
- **Why:** apps rarely share a bare link; a lost answer the app resends, or a double tap, mustn't make two cards; a failed placeholder needs a way out; the allowance stops a script or a broken app, while a person sharing 30 favourites at once never notices it (your in-between, after first preferring no limit).
- **Undo:** take the check out of `CaptureService`; drop `[EnableRateLimiting]` and the share policy in `AddPlannrAllowances` (named `AddPlannrShareAllowance` until R3).

## D60 · Server first: M6 and M7's server halves before the phone app · agreed (30 Nov, your call)
- **What:** a change from the Gantt chart and the original plan (`plan/plan.html`), which built the phone app (M5) and then M6 and M7, each with its server and phone parts together. The new order: the **server halves of M6 and M7 as one milestone** (TikTok, screenshot uploads, groups, invites, plans, answers, push notifications), then **the phone app (M5)** with M6 and M7's phone halves added to it, then Docker (C6, D38), then M8. Milestone numbers stay as they are, so `structure.json`'s tags still say which feature a file belongs to.
- **Why:** one set of tools at a time (C# and the same routine and tests as M3 and M4), and the app is built once, against the finished API description its types are generated from, instead of catching up with endpoints added after it.
- **Cost:** the final proof of some server parts waits for the app: push notifications need a real phone's push token, invite links need the app to open them, and screenshots need the app to send them. Their server halves are tested with stand-ins until then. The phone's own unknowns (D45, and whether `expo-share-intent` supports the Expo version) are checked early, by reading, so a surprise there isn't found last.
- **Undo:** go back to the chart's order; nothing built depends on it.

## D61 · The rest of the server built in groups R1-R7 · agreed (30 Nov)
- **What:** M6 and M7's server halves as one milestone (D60), following M3's routine (`docs/guides/rest-of-server.md`): R1 TikTok, R2 screenshots, R3 groups, R4 plans and answers, R5 the plan messages (live), R6 push notifications, R7 all of it end to end.
- **Agreed with the plan:**
  - **Screenshots wait in the database,** in a table of their own, each deleted once its card is made or its capture removed. Not a folder on the server's disk (lost when a container restarts, and two copies of the server can't share it); Amazon's S3 is possible in T2.
  - **The organiser picks a plan's date** when sending it, starting from the card's own; members answer for that date and confirming fixes it. The respond-by date is a soft deadline: answers stay open until the organiser confirms. Many cards have no date or several ("every Saturday"), and T2's automatic date choice builds on this.
  - **Always push,** and the app hides a push while it's open (the live message shows it), so the server never tracks who's connected, which would break with more than one copy of the server.
  - **Invite codes:** 8 random characters without look-alikes (0/O, 1/l), never expiring, replaceable by the owner; joins have an allowance like shares (D59), so codes can't be tried by the thousand.
- **Why this order:** R1 and R2 extend the loop that works (TikTok first, the riskiest); R3 to R6 each need the one before; R7 needs everything.
- **Waits for the app:** the last proof of push, invite links and screenshots sent from the phone (D60).

## D62 · The phone app built in groups A1-A11 · agreed (30 Nov)
- **What:** M5 with M6 and M7's phone halves (D60), after the rest of the server:
  - **A1** the skeleton: the Expo app (TypeScript, Expo Router, whose screens are files, as the placeholders in `mobile/` are laid out), its tests (jest-expo) and a CI job for it (type check, lint, tests).
  - **A2** on your phone: the EAS development build, the server reachable over Wi-Fi, a first screen that checks `/health`.
  - **A3** talking to the server: types generated from the API description (`docs/api/plannr-api.json`) and checked in CI, a typed client, TanStack Query, `ApiError`, error references made on the phone (program code 04).
  - **A4** accounts: tokens in secure storage, one refresh at a time (S4), log out.
  - **A5** the wishlist and cards: placeholders, flagged fields, edits with the server's limits, a date-only start sent as midnight UK time (S5), times shown in UK time; TikTok cards show the thumbnail and a link to the video, with no creator details (the spec's legal section; corrected in R1, which first said "the creator").
  - **A6** live updates (C1): the token, reconnecting with a fresh one, closing on logout, reloading on return to the app.
  - **A7** sharing links and screenshots from other apps (`expo-share-intent`); a share while logged out is sent after login.
  - **A8** groups: the Groups tab, invite links sent through the share sheet, the `plannr://join/CODE` screen.
  - **A9** plans: the Plans tab, sending a card to a group with a date, answers, confirm or cancel, live updates for plans.
  - **A10** push notifications: permission, the push address registered after login and removed on logout, tapping opens the card or plan, hidden while the app is open.
  - **A11** all of it on your phone: a written checklist, with a second account for groups.
- **Agreed with the plan:** React Native Paper for the look (ready-made Android-style parts: text boxes with errors, buttons, cards, dialogs); the tabs are Wishlist, Groups and Plans (the last two arrive in A8 and A9), with an account button for logging out; the server's address in a git-ignored `mobile/.env`; the server listens on Wi-Fi only through a separate "phone" start profile, with a firewall rule for private networks only; the share sheet offers Plannr for links and screenshots.
- **No emulator:** it needs hardware virtualisation, which is off (D38). Your phone is the test device; the automatic tests cover the logic.
- **Your part:** D45's answers early (D60); for A10, a free Firebase project, since Expo reaches Android phones through Google's Firebase.
- **Its guide** (`docs/guides/phone-app.md`) is written when the app milestone starts, with markers in `mobile/`, which `GuideChecklistTests` then searches.

## D63 · TikTok: everything from the video's page; the place tag is a suggestion · agreed (30 Nov)
- **What:** R1 (`docs/guides/rest-of-server.md`). The caption, the posting time, the place the poster tagged and the cover picture come from the video's own page, read as `PlannrBot`. The caption is what the AI reads; the tag goes with it as a labelled suggestion, with what it is ("Japanese Restaurant", "Residential").
- **A change from the spec:** the spec planned TikTok's embed service (oEmbed) for "the caption and creator's profile link". Its current docs (republished 26 Nov 2026) and a real answer you fetched show neither, only the player, so it isn't used (issue #48). T2's "link in bio" can build the profile link from the video's own address (`tiktok.com/@name/video/...` gives `tiktok.com/@name`).
- **The tag is a suggestion, never event data:** on three real pages the tag was the venue twice (once the only place it was named) and only the area once, where the caption named the restaurant (issue #49). Event data always beats the AI, so the area would have replaced the restaurant. The prompt says: a venue tag is the place unless the content names another; an area tag gives only the area. The data pool (M2) can measure whether venue-type tags are reliable enough for code to trust directly.
- **Agreed with R1:**
  - **When it was posted:** a caption's "this Saturday" is resolved from the day the video was posted, not from today (`RetrievedContent.PostedAt`, a rule in the one prompt).
  - **The cover picture:** the link is kept as TikTok gives it, though it expires within days; the app shows a placeholder when it fails (A5). No copy of TikTok's picture is kept. A fresh link on opening a card is possible later (T2).
  - **Plain download first,** the browser only for a page without its data; a refusal is never retried in the browser.
  - **Nothing to read** (refused, no data, or no caption and no tag): "We couldn't read that TikTok. Share a screenshot of it instead.", the screenshot route (R2) reading what's on screen.
  - **No creator details:** the page's author block is never read (the spec's legal section). D62's "TikTok cards show the creator" was corrected.
- **Robots.txt:** TikTok's asks AI agents, Claude by name, not to read its pages; `PlannrBot` falls under the general rules, which allow video pages. While building, I don't browse TikTok; you saved real pages in your browser for me to read.
- **Undo:** remove the TikTok registrations from `AddPlannrRetrieval`; TikTok links fail as before.

## D64 · Screenshots: checked by their bytes, one capture per picture, kept only until read · agreed (30 Nov)
- **What:** R2 (`docs/guides/rest-of-server.md`). `POST /api/v1/captures/image` takes a PNG, JPEG or WebP of 10 MB at most, judged by its bytes; it waits in `CaptureImages` until the worker has read it.
- **Agreed with R2:**
  - **One capture per picture:** the same picture (by its SHA-256 fingerprint) from the same user, while the first is waiting or processing, gets that capture back, as a link does (D59).
  - **10 MB, PNG, JPEG or WebP:** the worker's existing limit. Checked against Groq's vision page (30 Nov 2026): 20 MB per request with an image, so 10 MB sent as text (about 13.4 MB) fits.
  - **Deleted once read:** done, failed, out of attempts or removed, the picture goes; screenshots often show other people's messages and names (D61).
  - **Fetched on its own:** the worker gets the picture from `GET /internal/captures/{id}/image`, not inside the claim, which workers send every few seconds and should stay small.
- **Undo:** drop the endpoint and the `CaptureImages` table (a migration); captures go back to links only.

## D65 · Groups: the earliest joiner takes over, one change at a time, settings for the limits · agreed (30 Nov), owner leaving marked `review`
- **What:**
  - **Ownership is a member's role** (`Owner` or `Member` on GroupMembers), not an `OwnerId` on Groups as the spec's table had both, so the two can't disagree.
  - **When the owner leaves, the member who joined earliest becomes the owner**; the last person leaving deletes the group (option (c) below, your choice for now: the simplest).
  - **One change at a time per group:** every join, leave or removal first updates the group's row, so MySQL makes a second change to the same group wait. Joining twice at once therefore answers OK both times, a change from D61, which said 409.
  - **Limits are settings** (`Groups` section): at most 50 people (a 409, "This group is full (50 people)."), and a join allowance of 10 tries refilled one a minute.
  - **Every member sees the invite code** and can invite friends; only the owner replaces it. Removing someone doesn't replace it automatically for now (it would break invites already sent). **To change later (your call, 30 Nov): removing someone replaces the code automatically,** so the removed person can't rejoin with the code they know. What it touches: `RemoveGroupMemberAsync` makes a new code when the owner removes someone (not when someone leaves), in the same transaction; the members' next `GET /groups/{id}` shows the new code (and R5 can tell them); invites sent before the removal stop working, so the app should say so after a removal; one more repository test and one endpoint test.
- **Why:** the owner exists for two powers only, removing someone and replacing a leaked code. Without one, either anyone could empty the group or nobody could remove anyone. A group must therefore always have an owner while it has members, and the lock is what guarantees it when two people leave at the same moment.
- **To look at again (`review`): the best process for an owner leaving.** The options, as explained on 30 Nov:
  - **(a) The owner must choose a new owner before leaving.** The server enforces it, not just the app's screen, since an old copy of the app, or anyone calling the API directly, could otherwise leave the group without an owner. Leaving as the owner while others are in the group would be a 409: "You own this group. Choose a new owner before you leave." A new endpoint, `PUT /api/v1/groups/{id}/owner {"userId": ...}`, would let only the owner hand over, to someone in the group (otherwise 404), swapping both roles in one locked transaction, so there's never a moment with two owners or none. The app would show a "choose a new owner" screen listing the members earliest joined first (the server already sends them in that order), then make two calls: hand over, then leave. If the second fails, the person is just an ordinary member still in the group, and taps Leave again. Its cost: an owner who stops using Plannr without handing over leaves the group unable to remove anyone or replace its code.
  - **(b) The group is deleted for everyone.** Simple, but it punishes the people who stayed, and (after R4) takes the group's plans with it.
  - **(c) The earliest joiner takes over automatically** (built). Nothing is needed from anyone and the group is never stuck; the owner can't choose who takes over.
- **What changing to (a) would touch:**
  - **Server:** the owner's leave becomes a 409 when others are in the group (a new 409 exception, or a general group-rule one covering this and "full"); the new hand-over endpoint (owner only, the same lock); `MemberRemoval.LeftAndHandedOver` replaced by a "must hand over first" outcome; the tests for the owner leaving rewritten, and the race test becomes "hand over and the new owner leaving at once". No migration: the role is already stored on each member.
  - **The API description and the app:** the new endpoint and the 409 reach the app's generated types; A8 gains the "choose a new owner" screen and the two calls in order.
  - **R5 (live messages):** "the owner changed" would come from the hand-over endpoint instead of from leaving.
  - **Accounts:** a deleted account can't choose a successor, so (c)'s automatic rule would still be needed for that path, and perhaps a way out of a stuck group (for example, members may claim ownership after the owner has been gone a long time).
- **Idea for later (not started):** moving or copying a group's plans to another group, for example when a group is replaced or split. To think about after R4 builds plans.
- **Undo:** to (a) as above; to drop the lock, remove `LockGroupAsync` and the transaction (two leaves at once could then leave a group without an owner).

## D66 · Plans: one date chosen when sending, private no's, finished plans go with their card · agreed (30 Nov)
- **What:**
  - **The date is fixed once sent;** confirming fixes it in place (one `StartsAt`, not the spec's `ConfirmedStartsAt`). To change it, cancel and send again.
  - **The organiser doesn't answer** and counts as going, first in "going".
  - **Only the organiser sees who said no and who hasn't answered;** everyone else sees who's going and their own answer. A waiting list would let others work out the no's.
  - **One open plan per card per group** (a 409); the same card can go to another group (D55).
  - **Only open plans stop a card being deleted;** its confirmed and cancelled plans are deleted with it. The card link is `Restrict`, so the database never leaves a plan pointing at nothing.
  - **Leaving or being removed from a group** cancels the open plans you organised there and removes your answers on its plans; confirmed plans stay.
  - **A confirmed plan can still be cancelled** (called off); a cancelled one stays cancelled. Confirming and cancelling are safe to repeat.
  - **A group's plans are at `GET /groups/{id}/plans`,** not the spec's `/plans?groupId=`, so the "are you in this group?" check is the same as R3's.
  - **One change at a time per plan and per card,** by updating the row first in a transaction (the plan's `UpdatedAt`; the card's with a change to nothing).
- **Why:** answers given for one date mean nothing for another; nobody is put on the spot about a no (the spec's social section); a double tap mustn't make two plans; an old confirmed plan mustn't block deleting its card forever; a plan nobody in the group can confirm is better cancelled.
- **Undo:** a "move the date" endpoint that clears the answers; drop the one-open-plan check; make the card link `Cascade` (plans vanish with their card even when open) or keep finished plans by copying the card's title into them.

## D67 · Live plan and group messages: who hears what · agreed (30 Nov)
- **What:**
  - **Members hear about answers when "going" changes** (your change): a yes, or a yes taken back, reaches the other members as `PlanGoingChanged`; a first no sends them nothing, so a no stays the organiser's to see (the spec's social section). The organiser hears every answer (`PlanAnswered`).
  - **One `PlanStatusChanged`** with the status, rather than separate confirmed and cancelled messages (the spec listed `PlanConfirmed`); **one `GroupMembersChanged`** with what changed (joined, left, removed, owner changed).
  - **The person who made the change isn't told;** someone removed is.
  - **Sent after the change is saved, to a list of users** built from the database at that moment (`Clients.Users`), not SignalR's own groups, which would need every connection added and removed as people join and leave.
  - **A message that can't be sent never fails the request:** it's logged with a reference.
  - **The services decide who hears; the notifier only delivers,** so R6 adds the push in one place.
- **Why:** a member's going list can only change by a yes being added or taken back, so telling them exactly that shows nothing they couldn't see by opening the plan; a saved change reported as "something went wrong" would make people repeat it.
- **Undo:** stop sending `PlanGoingChanged` (organiser-only answers); split the status message in two.

## D68 · Push notifications: Expo, a queue in memory, only what concerns you · agreed (30 Nov)
- **What:**
  - **Expo's push service** (`IExpoPushApi`, Refit), which passes pushes to Google's Firebase for Android. Checked against Expo's docs (16 Nov 2026).
  - **Pushed:** card ready or failed, a new plan, an answer (to the organiser), confirmed or cancelled, being removed from a group, becoming its owner. **Live only:** going changes, joins and leaves, which in a busy group would buzz every phone all day. Pushed ones go every time (D61); the app hides them while it's open.
  - **A queue in memory,** emptied by a background sender, so Expo is never in a request's way. Lost if the server stops with pushes waiting.
  - **Tickets, not receipts, for now:** `DeviceNotRegistered` in a ticket deletes the token; receipts (15 minutes later, kept 24 hours) wait for T2.
  - **A phone's token moves to whoever registers it last;** at most 10 phones per account (a setting); logout removes the phone's token.
  - **No access token for now** (Expo doesn't require one); it's an optional setting, to turn on with the AWS deploy. No `channelId` or priority until the app defines its channels (A10).
- **Why:** a slow push service must never slow or fail someone's change; a token left on someone else's account would show your plans on their lock screen; receipts need storing ticket ids and a timed job for a small gain now.
- **Undo:** push the live-only messages too (one line each in the notifier); an outbox table instead of the in-memory queue; a receipts job.

