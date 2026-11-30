# Repository structure

The whole of Plannr as currently understood: what exists, and what's
planned. **File-level detail for everything planned is in
[`structure.json`](structure.json)**, and is the list to move, rename or
delete from. This page is the overview.

## How the tracking works

| Kind | On disk? | What it is |
|---|---|---|
| **real** | yes | Built code. Not listed in `structure.json`; git tracks it. |
| **stub** | yes | A placeholder whose first line is `PLANNED (M#): purpose`. Comment-only, so `.cs` stubs compile to nothing. |
| **generated** | **no**, on purpose | Created later by a tool (`dotnet new`, `npx create-expo-app`, `dotnet ef`). A placeholder there would block the tool or break the build (an empty `.csproj` or `package.json` is invalid). |
| **folder** | yes | A planned folder that holds stubs. |

`StructureManifestTests` (in the normal unit-test run, so in CI) fails when:
- a file has a `PLANNED` marker but no entry (a **hanging placeholder**);
- a listed stub is missing, or its marker is gone or names a different milestone;
- a `generated` path now exists (the tool ran: remove the entry);
- an entry's `connects` points at something that's neither listed nor in the repo.

**To move, rename or delete something planned:** change the file and its
entry together (and any `connects` that name it); the test confirms nothing
was left behind. **When a stub gets built:** delete its `PLANNED` header
lines and its entry.

**Never put a placeholder in `.github/workflows/`:** GitHub reports a
comment-only workflow file as invalid on every push. The deploy stage is
the placeholder job at the end of `ci.yml`.

## The tree

`●` built · `◐` skeleton: shape built, logic marked TODO (see `guides/hand-offs.md`, `guides/server.md`, `guides/capture-loop.md`, `guides/rest-of-server.md`) · `○` planned (stubs or generated) · milestone in brackets.

```
.github/workflows/ci.yml          ● build → unit tests → integration tests + database tests (real MySQL) → deploy (placeholder)

backend/                          .NET 10 solution (Plannr.slnx, global.json, Directory.Build.props)
  src/
    Plannr.Services/              shared by every program (Applr.Services' folders); no database, no browser
      APIs/                       ● IGroqApi, IPlannrInternalApi, IWorkerWakeApi, IExpoPushApi (R6) (Refit): the only folder that makes network calls
      DTOs/                       ● CardDraft, RetrievedContent, LlmCardFields, FieldFlag, Groq's request/response, the hand-off messages, PlannrJson
      Interfaces/                 ● retriever, LLM, pipeline, link classifier
      Services/                   ● ExtractionPipeline, GroqLlmExtractor, LinkClassifier, ExpoPushClient (R6)
      Extraction/ Llm/            ● JSON-LD mapper, normaliser, date/price parsers · prompt, answer parser, rate-limit rules
      Diagnostics/ Options/       ● ErrorReference, Serilog setup, options classes, GetValidated
      Exceptions/                 ● CaptureException family, EntityNotFound (404), NotAllowed (403) (S5)
      DependencyInjection/        ● AddPlannrLlm, AddPlannrExtraction, the hand-off clients
      HandOffs/                   ● WakeSignal, SharedSecret, the shared secret filter both programs use (H1, H2, D47)
      Planning/                   ○ DateSelector [T2]
    Plannr.Scraping/              page fetching; the Worker and Eval only, never the API
      Retrieval/                  ● HTTP + Playwright fetching, SSRF guard, HTML parser
                                  ● the per-site pace, the page cache, DNS behind IHostResolver (C4)   ● TikTok/ (R1: the video's page: caption, posting time, place tag, cover)   ○ BioLinkResolver, YouTube/ [T2]
      Options/ DependencyInjection/ ● RetrievalOptions · AddPlannrRetrieval, AddPlannrCapture (the whole pipeline)
    Plannr.Data/                  MySQL; the API only (the Worker goes through the API)
      Entities/                   ● Capture, CaptureStatus, PlannrUser (S1), ActivityCard, CardFieldFlag (S2), RefreshToken (S4), Group, GroupMember, GroupRole (R3), Plan, PlanResponse, PlanStatus, PlanAnswer (R4), DeviceToken (R6)   ○ DeviceToken [M7] · date options, Reminder [T2]
      Repositories/               ● cards, captures with the claim, refresh tokens, TextFit (S3, H7.1, S4), groups with invite codes (R3), plans, row locks (R4)
      PlannrDbContext.cs          ● Identity's tables plus Captures, CaptureImages (R2), ActivityCards, CardFieldFlags (S1, S2), Groups, GroupMembers (R3), Plans, PlanResponses (R4)
      Configurations/             ● users, cards (UK times, limits), flags, captures (indexes), refresh tokens (S1, S2, H7.2, S4), groups and members (R3), plans and answers (R4)
      Migrations/                 ● InitialCreate (S2), AddRefreshTokens (S4), AddCaptureImages (R2), AddGroups (R3), AddPlans (R4), AddDeviceTokens (R6), made and applied with dotnet ef (backend/dotnet-tools.json)
      Options/ DependencyInjection/ ● DatabaseOptions, GroupOptions (R3), PushOptions (R6) · AddPlannrData (S1)
    Plannr.Api/                   ● exception middleware, /health (MySQL reachable, no missing migration), HandOffOptions   ● CaptureService, WorkerNudger, the claim and result endpoints, ResultAnnouncer (H3, H5), the wiring (H6.2)   ● the hand-offs switched on (H6.3, C2)
                                  ● accounts: Identity, /auth (register, login, refresh, logout), GET /me, JWTs, logged in by default (S4)   ● cards: wishlist, get, edit (PUT), delete; 404/403/409 answers (S5)   ● the API description (OpenAPI) and, on the laptop, Scalar's try-it page (S6)   ● live updates: /hubs/updates, the SignalR notifier (C1), plan and group messages, GroupService (R5), push queue, PushSender, PushWording, PUT /me/push-token (R6)   ● captures: share (202), list, get, remove; the share allowance (C3)   ● groups: create, list, get, join by code (the join allowance), leave, remove, new code (R3)   ● plans: send, list, get, answer, confirm, cancel; PlanService (R4)
    Plannr.Worker/                second program: ● Controllers/WakeController, the job loop, CaptureJobProcessor (H4), the wiring (H6.1)   ○ reminders [T2]
    Plannr.Eval/                  ● extract, models   ○ snapshot, score, DataPool/ [M2]
  tests/
    Plannr.Tests/                 ● unit + browser integration tests, database tests (plannr_test), the whole-loop test (both programs in memory, C5), fixture pages, structure check, architecture tests

mobile/                           Expo app (React Native, TypeScript), Android first
  app/                            ○ login, (tabs)/wishlist [M5] · (tabs)/groups, plans, join/[code] [M7] · card/[id]/ [M5]
  src/                            ○ api/ (client, ApiError; schema.d.ts generated), auth/, share/, realtime/, diagnostics/ [M5]
                                  ○ notifications/ [M7] · calendar/ [T2] · components/ [M5]
  package.json, app.json, ...     ○ generated by create-expo-app / eas [M5]

infra/                            ○ docker-compose.yml [M3] · docker/api, worker Dockerfiles [M4] · aws/README.md [T2]
data-pool/                        ○ README.md [M2]: the labelled data pool (where snapshots live is an open question)
docs/                             ● progress.md, decisions.md, structure.md (this), structure.json
  api/plannr-api.json             ● the saved API description the app's client is generated from (S6), checked by a unit test
  architecture-page.html          ● the published architecture page (kept in step with architecture.md by hand)
  plan/                           ● gantt.py draws the Gantt chart (svg, png, pdf) and the plan page from one table
  testing/                        ● card-creation-testing.md: how card creation has been tested; capture.py retakes its screenshots
```

## The programs

| Program | Kind | Runs where | Talks to |
|---|---|---|---|
| **Plannr.Api** | ASP.NET Core web API + SignalR hub | ECS Fargate (small) | MySQL (the only program that does), the phone, Expo push, the Worker (a nudge) |
| **Plannr.Worker** [M4] | .NET worker service with one private endpoint | ECS Fargate (~2 GB, Chromium) | the API's internal endpoints (claims jobs, hands back results), shared pages, Groq |
| **Plannr.Eval** | Console tool | Your laptop | Shared pages, Groq, the data pool |
| **mobile** [M5] | Expo / React Native app | Android phone | Plannr.Api (REST + SignalR) |
| **MySQL** [M3] | Database | Docker locally, RDS on AWS | |

Outside services: **Groq** (LLM), **Expo push**, **TikTok** (video pages, R1), **YouTube Data API** [T2], **AWS** (ECR, ECS, RDS, ALB, SSM) [T2].
