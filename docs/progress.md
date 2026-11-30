# Progress

Running log of the build, kept current with every commit so work can
resume from here if the chat's context runs out. Choices to review:
[`decisions.md`](decisions.md). Every error that changed the code:
[`issues-log.md`](issues-log.md). How it all fits: [`architecture.md`](architecture.md). Everything planned, file by file:
[`structure.json`](structure.json) (overview in [`structure.md`](structure.md)).

**State on 27 Nov 2026:** Milestone 1 is complete, the code
is in its final projects (11a-11f), and the hand-off skeleton is in place for
you to fill in (12a-12c). All pushed to `github.com/SunchokePasta/Plannr`
(public); CI is green: build → unit tests → integration tests → deploy
placeholder. 588 unit tests pass (M3 is done, S1-S6; every hand-off TODO is done; M4's C1-C5 are done, the whole loop works end to end, and C6 (Docker) waits until after M5, see `guides/capture-loop.md`; now M6 and M7's server halves, `guides/rest-of-server.md`: R1 (TikTok) done, waiting on one real share through Scalar; R2 (screenshots) done; R3 (groups) done; R4 (plans) done; R5 (live messages) done; R6 (push) done; then the phone app, A1-A11, D60-D63), 165 database tests pass against the local MySQL80, plus
the real-Chromium tests. The data pool (M2) hasn't started. The rest of the
project is laid out as placeholders (`PLANNED` stubs) tracked by `structure.json`.

**The plan, week by week:** [`plan/gantt.png`](plan/gantt.png) (also `.pdf` and `.svg`),
and the plan page `plan/plan.html` with what each stage delivers. Both are drawn
by `plan/gantt.py` from one table: edit it and run `python docs/plan/gantt.py --export`.
How card creation has been tested so far, with screenshots:
[`testing/card-creation-testing.md`](testing/card-creation-testing.md).

## Deadlines

Terms: 5 Oct-12 Dec 2026, 11 Jan-20 Mar 2027, 26 Apr-3 Jul 2027. The P-numbers
are the spec's own; submission times are from the module page (10 Nov).

| Date | What |
|---|---|
| 6 Nov 2026 | P2 requirements; **P3 data pool: 100 links labelled** (now planned for T1 weeks 6-7) |
| Thu 10 Dec 2026, 12 noon | **P4 progress report** (submission) with proof-of-concept accuracy |
| Fri 11 Dec 2026 | **P5 MVP** (your own target): all Musts pass their tests; share → card → group → confirmed date works on Android; **G3** |
| Fri 19 Feb 2027 | P6 user trial (7+ participants) and G1-G4 analysed |
| Fri 26 Feb 2027, 12 noon | **Final report plan** (opens 15 Feb) |
| End of T2 week 7 (for now) | Evaluation Day; the real date isn't known yet |
| Thu 8 Apr 2027, 12 noon | **Final report** and the **project management report** (both open 22 Feb), each with an AI declaration |

## Done

| Change | Commit | What |
|---|---|---|
| 1 + 2 | `c356b0f` | Solution skeleton, `Directory.Build.props`, `.gitignore`; `ErrorReference`, `PlannrLogging`, `AppOptionsBase`, `GetValidated` |
| 2b | `a59618d` | Minimal `Plannr.Api`: exception middleware, `ApiErrorResponse`, `/health`, `.gitattributes` |
| 3 | `eeaf84b` | Core domain: `SourceType`, `RetrievedContent`, `LlmCardFields`, `CardDraft`, `FieldFlag`, interfaces, `CaptureException` family |
| 4a-4d | `3e4ed0a`..`2a114ce` | `LinkClassifier`, `HtmlContentParser`, HTTP fetching + SSRF guard, `WebPageRetriever`, Playwright fallback |
| 5a-5d | `3a2fd34`..`8cb1150` | Groq options/DTOs/Refit client, shared prompt, `GroqLlmExtractor`, `AddPlannrLlm` |
| 6a-6c | `c74a2ab`..`fd28f9d` | `JsonLdEventMapper`, date/price parsers, `CardNormaliser`, `ExtractionPipeline`, `AddPlannrCapture` |
| 7a-7c | `9b88be5`..`8cee99b` | Eval: host and error boundary, `extract`, `models`; README |
| 8a-8b | `fa94a1d`, `3b49bb3` | Synthetic fixture pages; parser/mapper and whole-pipeline tests over them |
| 9a | `b834426` | Pre-push clean-up for the public repo |
| 5e | `5755d2a` | Groq waits/retries brought up to Applr's JobAnalyser rules; Eval waits up to 15 min |
| 9b | `f142d87` | NuGet lock files; SDK pinned in `backend/global.json` |
| 9c | `9736316` | `.github/workflows/ci.yml`: build → unit → integration → deploy placeholder |
| 9d | (push) | First push; run `39766496866` green in ~3 min |
| 10a-10c | `4fc47be`, `5bb230c`, `b73ed6f` | `structure.json` + `StructureManifestTests`; placeholders for backend, data pool, mobile, infra; `structure.md` (CI run `39767569291` green) |
| 5f | `01c65be` | Mangled-key check at startup; `models` 401 message; `qwen/qwen3.8-27b` verified as vision model |
| docs | `aa98c24` | `issues-log.md` (backfilled); your 22 Oct answers recorded (D12, D30, D33-D39); M2 plan (CI run `39770985370` green) |
| 9e | `3ec6eea` | CI runners pinned to `ubuntu-24.04` (D31) (CI run `40117106128` green) |
| docs | `970ebef`..`1afeba3` | `architecture.md`: overview + detail diagrams, glossary, numbered parts (also published as a page); interface rule D40 with 4 planned interface stubs |
| 11a | `58a3049` | `Capture/` folders renamed `Extraction/` (issue #32); `StructureManifestTests` checks the paths stub comments name |
| 11b | `fdd610e` | `Plannr.Data`: entities, DbContext, repositories (placeholders), referenced by the API only (D41) |
| 11c | `53a74af` | `Plannr.Scraping`: page fetching, Chromium, SSRF guard (D12, done early) |
| 11d | `2561476` | Core + Infrastructure merged into `Plannr.Services`, with Applr's folders (D41) |
| 11e | `9dfe350` | `ArchitectureTests`: network calls only in `APIs/`, approved packages, agreed project references (D42) |
| 11f | `aefad92` | Docs for the new layout; D37 decided (nudge and sweep, API owns the database) |
| 12a | `856aed5` | The hand-off skeleton: contracts and Refit clients, `Plannr.Worker`, `TODO(H1.1)`-`(H7.2)`, 43 tests waiting on them (checked against a working version first); fixes #33, #34 |
| 12b | `4b196d5` | `docs/guides/hand-offs.md` linked in; `architecture.md` §1-§7 redrawn for the chosen design (also republished); D43; issues #33-#36 (CI run `42688618858` red: issue #37) |
| 12c | `bdb031c` | The architecture test reads project references correctly on Linux (issue #37) (CI run `42713499672` green) |
| plan | `bf21ddf` | Gantt chart redrawn for the real deadlines, with stages M2-M8 split into sub-tasks tied to the architecture map (`docs/plan/`) |
| plan b | `ac1d03c` | Chart: every week shown, M1 Proof of Concept, CI and CD stages, plain labels (issue #38). Architecture map §12 User accounts and §13 Group planning (page source now in `docs/architecture-page.html`). `testing/card-creation-testing.md` with screenshots and a live flyer check. Open questions moved to D44-D46 |
| notes | `603eb2d` | `notes/` (the private chat log) and `.claude/settings.local.json` git-ignored |
| 13a | `cbbbb54` | H1 done: `WakeSignal`'s nudge and sweep wait; its 5 tests run (stable over 6 runs) |
| 13b | `7d4ff84` | H2 done: constant-time secret check, and `SharedSecretFilter` built through `TypeFilterAttribute` (constructor injection, as in Applr); "How it was built" notes for H1 and H2 in the guide |
| 13c | `5e8c6b1` | H3 done: accepting a link, the fire-and-forget nudge, the claim endpoint; its 7 tests run (stable over 6 runs) |
| 13d | `d40a83a` | H4.1 done: the worker's `WakeController`, guarded by the secret filter now shared from Services (D47); fixes #39, #40 |
| 13e | `cf3f324` | H4.2-H4.5 done: the job loop (slots, the loop, a round of claims, one job). Its filter survives HTTP timeouts, unlike the guide's, with a test proving it; its 10 tests stable over 8 runs |
| 13f | `5a80523` | H4.6-H4.7 done: the job's error boundary and handing back with retries; the worker's side of both hand-offs is complete. The unit run is now 24-32 s (issue T19, open) |
| 13g | `7c02fbc` | H5 done: the result endpoint (safe to repeat) and the announcer; the announcer's filters survive timeouts. The duplicate-card race left open (issue #41) |
| 13h | `98c6e1e` | H6.1-H6.2 done: both programs' hand-off wiring, checked in strict mode; a missing secret stops either program starting. H6.3 (the API's `Program.cs` line) waits for M3 and M4 |
| 13i | `ad79da3` | M3 begins: `docs/guides/server.md` (groups S1-S6, your part for the local database), `TODO(Sx.y)` markers in M3's placeholders, `GuideChecklistTests` covering both guides; D48, D49 |
| 13j | `28ffa5b` | S1 done: MySQL through EF Core 9 (Pomelo), `PlannrUser`, `PlannrDbContext`, `AddPlannrData`; `/health` checks the database; database tests on `plannr_test` and a CI job with a MySQL container. MySqlConnector raised to 2.6.2 (issue #42). The 2 database tests pass against your MySQL80 (set-up hiccups: issue T20) |
| 13k | `447f243` | The local database is set up and both database tests pass here; the guide's set-up steps made clearer (issue T20) |
| 13l | `2d2f7b1` | S2 and H7.2 done: the cards, flags and captures tables (one link, on the card: D50; UK times; limits; how each card was made), the first migration (applied to your `plannr`), migrations by command and checked by `/health` (D51); 8 database tests pass |
| 13m | `7e7dab0` | S3 and H7.1 done: `CardRepository` and `CaptureRepository` on MySQL, the claim with EF methods only (D52), clearer method names (D53), issue #41 fixed; 27 database tests pass, including two claims racing and two copies of a result at once |
| 13n | `9dcde6a` | S4 done: accounts on Identity, sign-up/login/refresh/logout, `GET /me`, JWT access tokens and single-use refresh tokens (migration AddRefreshTokens, applied), every endpoint closed unless marked open (D54); your local signing key set; 41 database tests pass |
| 13o | `f0b6aaa` | S5 done: the card endpoints (wishlist, get, whole-screen edit with ticked flags, repeatable delete; D56), 404/403/409 from the error middleware; M7's sharing design noted (D55); 52 database tests pass |
| 13p | `581650d` | S6 done, so M3 is complete: the API description (OpenAPI 3.1) with the Bearer login, every answer declared, a saved copy in `docs/api/plannr-api.json` checked by a unit test, and Scalar's try-it page on the laptop (D57) |
| 13q | `312d575` | Docker moves to just before M5 (M4's last group, C6); what it will change is listed in D38 and noted at each place it touches |
| 13r | `c15d2ac` | M4 begins: `docs/guides/capture-loop.md` (groups C1-C6, your part), `TODO(Cx.y)` markers including the end-to-end test's placeholder, the checklist test covering the new guide, `backend/tests` and `infra/`; D58 |
| 13s | `8964c26` | C1 done: live updates. `UpdatesHub` at /hubs/updates (login via the token in the address), `SignalRNotificationService`, `CaptureFinishedMessage` in the API description; tested over a real WebSocket |
| 13t | `f722607` | `AddPlannrApiHandOffs` renamed `AddPlannrApiHandOffServices` (your choice) |
| 13u | `db49603` | C2 done: the hand-offs switched on (H6.3), the shared secret in both programs, test servers leave the announcer out; checked live: both programs ran with your secrets and the worker's claim was accepted |
| 13v | `f031177` | C3 done: `POST/GET/DELETE /api/v1/captures` (link found in the shared text, double shares give one capture, placeholders removable) and the share allowance (D59); request limits now in the API description (issue #45); a chance-failing test fixed (issue #44); issue #46 open |
| 13w | `eb45470` | JSON numbers strict for the API (issue #46 fixed); an unreadable request body answers "wrong shape" |
| 13x | `482b15d` | C4 done: kind to websites. A per-site pace and a 15-minute page cache in the scraping library (D10 done), and DNS behind `IHostResolver` (D40's last gap closed); the 5 real-browser tests still pass |
| 13y | `b8b501d` | C5 done: the whole-loop tests (server and worker in memory, a share becomes a card and the app is told; a failed page ends failed) and the laptop walkthrough; issue #47 (the test's requests reached your running server) fixed |
| 13z | `65eb18a` | Docker (C6) moved to after M5 (your call); every note that said "before M5" updated |
| 14a | `9839f23` | The order changed (D60, your call): M6 and M7's server halves first, as one milestone, then the phone app with their phone halves, then Docker. A change from the Gantt chart, noted where the milestones are listed |
| 14b | `0a8e8a3` | The rest of the server planned: `guides/rest-of-server.md`, R1-R7 (D61), with `TODO(Rx.y)` markers in the placeholders and the checklist test; the phone app's plan, A1-A11, recorded (D62) |
| 14c | `eda7b41` | R1 done: TikTok links become cards. Everything from the video's page (caption, posting time, place tag, cover); the tag goes to the AI as a suggestion, since on one of three real pages it was only the area (D63, issue #49). TikTok's embed service no longer gives the caption, so it was removed (issue #48), a change from the spec. Your check: one real TikTok through Scalar |
| 14d | `5cfc3dd` | R2 done: screenshots. `POST /api/v1/captures/image` (PNG, JPEG or WebP, 10 MB, judged by its bytes; one capture per picture), the picture waits in `CaptureImages` and is deleted once read, the worker fetches it and reads it (D64). Migration `AddCaptureImages`, applied to `plannr` |
| 14e | `0cd2912` | R3 done: groups. Create, list, see, join with an 8-character invite code (an allowance of 10 tries refilled each minute), leave, remove (owner only), new code (owner only); at most 50 people (a setting). When the owner leaves, the earliest joiner takes over, to be looked at again (D65); one change at a time per group, so joining twice at once just says OK (a change from D61). Migration `AddGroups`, applied to `plannr` |
| 14f | `2b13667` | R4 done: plans and answers. Send a card to a group for a date, answer yes or no until it's confirmed, the organiser confirms or cancels; only the organiser sees the no's; a card in an open plan can't be deleted, its finished plans go with it; leaving a group cancels your open plans there (D66). Migration `AddPlans`, applied to `plannr`. Also noted: removing someone from a group should replace the invite code (D65, later) |
| 14g | `167b66e` | R5 done: live messages for plans and groups. A new plan, every answer (the organiser), a yes or a yes taken back (the other members: your change), confirmed or cancelled, and joins, leaves, removals and a new owner each reach exactly the right open apps; a message that can't be sent never fails the change (D67). Open issue T22 (one slow test run) logged |
| 14h | (this) | R6 done: push notifications through Expo (checked against its docs). Phones register their push address after login and lose it on logout; card ready, new plans, answers (to the organiser), confirmed or cancelled, removed and new-owner are pushed every time, from a background queue; going changes and joins stay live only; dead addresses are deleted (D68). Migration `AddDeviceTokens`, applied to `plannr`. Proof on a phone waits for A10 |

## What's left, in order

Milestone numbers match `structure.json` and the Gantt chart. On 10 Nov
there are 30 days to the progress report and 31 to the MVP, which is tight:
weeks 6-8 run M2-M5 side by side, and the progress write-up (weeks 8-10)
overlaps M6-M8. What each stage must deliver, and which parts of the
architecture map it builds, is in `plan/plan.html`.

**Order changed (30 Nov, your call, D60):** this differs from the Gantt chart and `plan/plan.html`. The server halves of M6 and M7 are built first, as one milestone; then the phone app (M5), with M6 and M7's phone halves added to it; then Docker (C6); then M8. The table keeps the original milestones, so the rows below say what each feature is, not the order it's built in.

| Milestone | Weeks | What | Needed for |
|---|---|---|---|
| **M2** | T1 wk6-7 | Data pool tooling in Eval: `snapshot` (save pages, which expire), a labels file, `score` (G3 per link type; LLM failures and browser fallbacks reported separately) | P3, P4, G3 |
| **M3** | T1 wk6-7 | API skeleton: EF Core + MySQL (docker-compose), Identity + JWT, `ActivityCard` + flags, `/cards`, OpenAPI document; middleware 404/403/409 arms | Everything after |
| **M4** | T1 wk6-8 | Capture loop: `POST /captures` → Captures table → the two hand-offs (nudge and sweep, D37) → **Plannr.Worker** → card → SignalR; rate limiting and caching (D10); Worker error boundary. Skeleton with TODOs first (`docs/guides/hand-offs.md`) | The share → card flow |
| **M5** | T1 wk7-8 | Mobile shell: Expo dev build (EAS), login (tokens in secure storage; never two refreshes at once, S4), card edits (a date-only start is sent as midnight UK time, S5), live updates (connect to /hubs/updates with the token, reconnect with a fresh one, close it on logout; on CaptureFinished fetch the card, C1), generated API client, wishlist, card view/edit, **share intent** on your phone | The flow on Android |
| **M6** | T1 wk8-9 | TikTok (the video's page: caption and location tag; oEmbed dropped, D63); screenshots end to end from the app | TikTok + screenshot Musts |
| **M7** | T1 wk8-9 | Groups, invites (deep link), plans, yes/no responses, confirm, push notifications. A plan points at its card; members see it read-only; deleting a card in an open plan is a 409 (D55) | Group-planning Musts |
| **M8** | T1 wk10 | Test pass, G3 on the 70-link held-out set, MVP | P5, G3 (11 Dec) |
| **T2** | T2 wk1-3 | Should features: link in bio, YouTube, date ranges, auto date selection, reminders, calendar, search; **AWS deploy** (fills the CI deploy job) | Trial (P6) |

## Verified live (22 Oct)

- **Groq, text:** Eventbrite event with the LLM forced on (structured data won every field; LLM added the category) and Wikipedia's Notting Hill Carnival (LLM did everything: next year's bank holiday weekend, price flagged missing). ~1 s and ~2k tokens per call.
- **Groq, screenshot:** `qwen/qwen3.8-27b` read a drawn event flyer correctly (D36).

## Not verified yet

- **The Playwright fallback on a real JavaScript-only site.** Tested against a local page, locally and in CI.

## Needs you

- **Branch protection:** the ruleset in `architecture.md` §9 (pull request + passing CI; your Merge click is the approval), planned for Term 2 week 2. I commit locally and never push: you push (your rule, 28 Nov).
- **Data pool:** the rules in D44 (what counts as correct, concessions, where saved pages live, CSV, split by type, the second checker), then the links themselves (M2 below).
- **Phone app** (D45, early, before R1: D60): an Expo account, your Android version, and whether you can install an APK. Later, for A10, a free Firebase project (D62). **Network block for unit tests in CI** (D46): now or later.
- **Docker** (D38): after M5 (your call): virtualisation on in the BIOS, WSL 2, Docker Desktop, then M4's last group (C6) adds the images and compose file. D38 lists what changes.
- **Review** `decisions.md` (entries marked `review` or `question`), including D65's open question: how an owner leaving a group should work (options (a)-(c) and what changing would touch) and the open questions in `structure.json`.
- **Applr (separate repo):** its `appsettings.Development.json` is tracked by git and holds a key as an uncommitted change. Untrack it (`git rm --cached`, plus a `.gitignore` rule) before your next Applr commit.

## Next: M2, the data pool (P3 was due 6 Nov; now T1 weeks 6-7)

| Step | What | Waits on you for |
|---|---|---|
| **M2a** | Data pool layout and label format (`DataPoolEntry`, loader, tests): id, URL or image file, link type, dev/held-out set, expected title / start / end / place / price | Where snapshots live; CSV OK? |
| **M2b** | `snapshot <url>`: fetch once and save the raw HTML plus a small record (final URL, fetch method, time), because events expire | |
| **M2c** | Run the pipeline **from snapshots** (a fetcher that serves saved pages), so scoring is offline, repeatable, and never re-hits the sites | |
| **M2d** | `score`: the pipeline over the dev or held-out set, compared with the labels; accuracy per link type (G3 targets: events 90%, web 80%, screenshots 75%, TikTok 60%), plus LLM failures, browser fallbacks and flag counts reported separately; a report file for P4 | The "fully correct" rules |
| **M2e** | First scoring run on the 30-link development set | The links, labelled |

TikTok links can be collected and labelled now but only scored once M6 adds TikTok retrieval.

## Ideas noticed along the way (not started)

- **A new invite code when someone is removed** (your call, 30 Nov; D65): to change later, so a removed person can't rejoin with the old code.
- **Moving a group's plans to another group** (your idea, 30 Nov; D65): for when a group is replaced or split. After R4 builds plans.
- **Cancelled/postponed events:** JSON-LD has `eventStatus`; the mapper ignores it. Flagging those stops users planning for a cancelled event.
- **List pages** (D26): offer a choice of activities.
- **Eventbrite `lowPrice: "0.0"`** (D28): check in the data pool.
- **CI extras:** block network for unit tests (D17); pin actions to commit SHAs + Dependabot; coverage; a Windows matrix job.

## Machine setup notes

- .NET SDK 10.0.400 (pinned by `backend/global.json`).
- Playwright Chromium in `%LOCALAPPDATA%\ms-playwright` (317 MB). Reinstall:
  `powershell backend/src/Plannr.Eval/bin/Debug/net10.0/playwright.ps1 install chromium`
  (an executable project's output; a class library's bin has no Playwright DLL).
- Only Windows PowerShell 5.1 is installed (no `pwsh`); the Playwright script works with it.
- Tests: `dotnet test backend` runs everything; `--filter "Category!=Integration"` skips the browser tests.
- No `gh` CLI: CI results are read from GitHub's public API or the Actions tab.
- No LaTeX. `docs/plan/gantt.py --export` uses Edge (or Chrome) to turn the chart into PNG and PDF.
