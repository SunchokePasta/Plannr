# Building the server and database (M3)

**Done (13i-13p):** S1-S6, with H7.1 and H7.2. What's left of M3's area is H6.3 (turning the hand-offs on), which waits for M4's notifier.

Milestone 3 gives the server (`Plannr.Api`) a real MySQL database and user
accounts. When it's done, you can sign up, log in and list, view, edit or
delete your own cards. The hand-offs (`guides/hand-offs.md`) already talk
to the database through interfaces (`ICaptureRepository`, `ICardRepository`);
M3 builds what's behind them.

It's built in six groups, **S1-S6** ("S" for server), each explained and
signed off before it's written, then built with its tests. The placeholder
files carry `TODO(Sx.y)` markers saying which piece fills them. The last two
hand-off pieces keep their names and are built here, because they need the
real database: **H7.2** inside S2 and **H7.1** inside S3.

**The order matters:** the tables need the database class, the repositories
need the tables, the accounts need the users table, the card endpoints need
both, and the API description describes the finished endpoints.

**The database (D38):** your local MySQL80 for development and tests, with a
`plannr` database and a `plannr` user that can only reach Plannr's databases.
In CI, a MySQL container on GitHub's machine. Docker on the laptop is for
later. Setting it up: [Your part](#your-part-the-local-database).

---

## S1 · Connecting to MySQL

The server learns where the database is and how to talk to it, and `/health`
starts reporting whether MySQL can be reached. No Plannr tables yet (S2).

- **S1.1 the packages and the database class.** Pomelo 9 (MySQL for EF Core 9, D33) and Identity's EF Core 9 package in Plannr.Data. `PlannrUser` (Identity's user plus a display name) and `PlannrDbContext`, built on Identity's `IdentityDbContext<PlannrUser>`, which already declares Identity's tables.
- **S1.2 registering it.** `DatabaseOptions` (`Database:ConnectionString`, `Database:MySqlVersion`) and `AddPlannrData`, called from the server's `Program.cs`. `/health` checks the database too.
- **S1.3 a database for tests.** Tests labelled `Category=Database` run against `plannr_test`, never `plannr`. Locally they read the server's connection string from user-secrets; in CI, a MySQL container. The unit-test run skips them.

**On the map:** §2 (the "3 · Database" box and the Data library), §7 (the database row), §10 (the database tests stage).

**Docker (before M5, D38):** in a container the connection string comes from an environment variable and the database is `mysql`, not `localhost`; the database tests may start their own MySQL container, changing only `TestDatabase`.

**How it was built (13j):**
- The packages: Pomelo 9.0.0 (still the newest), Identity's EF Core package 9.0.23, and the database health check 9.0.23, so EF Core itself resolves to 9.0.23. Pomelo asks for MySqlConnector 2.4.0, which has a known vulnerability, so Plannr.Data asks for 2.6.2 directly (issue #42).
- `PlannrUser` keeps its display name to 50 characters in `PlannrUserConfiguration`, an `internal` class: `ApplyConfigurationsFromAssembly` finds it anyway, and nothing outside Plannr.Data needs to.
- `DatabaseOptions` lives in Plannr.Data, the only project that needs it. A missing connection string, or a MySQL version that isn't one, stops the server starting, with the setting's name in the message.
- `/health` now answers 503 "Unhealthy" when MySQL can't be reached. The two tests that start the real server in memory use `PlannrApiFactory`, which hands the server an address nothing answers at (`UseSetting`), so they need no database.
- `plannr_test` is emptied and recreated once per test run, however many tests ask for it (a `Lazy<Task>`), so two test classes running side by side can't both recreate it at once. Until the first migration (S2.2) it's built straight from the model (`EnsureCreated`).
- CI's database job runs beside the browser tests, with a MySQL 8.0 container GitHub throws away after the run; deploy waits for both.

## S2 · The tables

- **S2.1 cards and their flags.** `ActivityCard` and `CardFieldFlag`, and how they map to tables. Each card records the capture it came from, with a unique index: one capture can only ever make one card (the planned fix for issue #41).
- **H7.2 the Captures table** (hand-offs guide): its mapping and the indexes the claim and the announcer search by.
- **S2.2 the first migration.** A generated script (`dotnet ef migrations add InitialCreate`) that creates every table.

**On the map:** §2 and §3 (3a Captures, 3b Cards), §12 (3c Users).

**Docker (before M5, D38):** migrations get a step of their own in compose, run before the server starts; and the image needs time-zone data, or UK times can't be converted.

**How it was built (13l):**
- **One link between a capture and its card,** stored on the card (`ActivityCard.CaptureId`, unique). The capture's own `CardId` column is gone (D50): `Capture.Card` is filled by EF from the card's link when asked for (`Include`). So `MarkCaptureDoneAsync` no longer takes a card id, and `AddCardFromDraftAsync` takes the capture's id.
- The card also stores how it was made: `UsedLlm`, `HasEventData`, `FetchedWith` (your choice), for the trial's figures.
- **UK times:** `StartsAt` and `EndsAt` are stored as UTC (MySQL has no offset type) and converted back to UK time as they're read (`ActivityCardConfiguration.UtcStoredUkRead`), so every reader gets what the extractor made, and a summer date-only card stays on its day.
- **Limits:** title and place 200 characters, address 300, links 2,048; the description is `mediumtext` (16 MB), so it's never cut in practice. S3.1 cuts any longer title, place or address to fit.
- Enums are stored by name (`varchar(20)`). Deleting an account deletes its captures, cards and flags (cascades, tested on MySQL).
- **Migrations:** `dotnet-ef` 9.0.23 is a local tool (`backend/dotnet-tools.json`), with EF's design package in the server project (not shipped). `InitialCreate` is in `Plannr.Data/Migrations/`, applied to your `plannr` database, and the test database is now built from the migrations. They're applied by command, never at server start (D51); `/health` reports Unhealthy while a database is missing one, and a unit test fails if a table class changes without a migration.

## S3 · The repositories

- **S3.1 `CardRepository`.** Saving a card from a worker's draft, linked to its capture (a capture that already has its card keeps it: a repeat gets the first card's id), plus the wishlist: get a user's cards, get one, delete one, always only that user's. Editing moved to S5.2, where an edit's shape is decided.
- **S3.2 `CaptureRepository`**, everything except the claim: add, get, mark done, mark failed, and the announcer's two methods.
- **H7.1 the claim in one atomic step** (hand-offs guide), tested on real MySQL with two claims racing.

**On the map:** §3 steps ②, ⑤, ⑪, ⑫-⑬ and ⑯; §4; §7 (the database row).

**How it was built (13m):**
- **Names that say what they do** (D53): anything that reads starts with Get. `AddCaptureAsync`, `GetCaptureAsync`, `ClaimNextCaptureAsync`, `MarkCaptureDoneAsync`, `MarkCaptureFailedAsync`, `GetUnannouncedCapturesAsync`, `MarkCaptureAnnouncedAsync`; `AddCardFromDraftAsync`, `GetUserCardsAsync`, `GetUserCardAsync`, `DeleteUserCardAsync`. The hand-off code, its fakes and the guides use the new names.
- **No handwritten SQL anywhere** (D52): everything is EF's LINQ, `ExecuteUpdateAsync` or `ExecuteDeleteAsync`, so the mapping (statuses by name, times in UTC, table names) is always applied for us.
- **"First one wins" is one conditional update** each time: `MarkCaptureDoneAsync` and `MarkCaptureFailedAsync` change a capture only while it's unfinished; the claim takes a capture only while it's still claimable. MySQL checks and changes the row in one step, so of two attempts one changes it and the other changes nothing.
- **Issue #41 is fixed:** `AddCardFromDraftAsync` catches only MySQL's duplicate-entry error, forgets the refused card (or the next save in the request would try it again) and returns the card the capture already has. Two copies at once, or a crash between saving the card and marking the capture Done, end with one card. The result endpoint didn't change.
- **Cutting to fit** (`TextFit`): title, place, address and category are cut at the last word that fits, with "…", never splitting an emoji; a link that doesn't fit is left off (a cut link is broken). The description is never cut.
- Both repositories are `internal`, scoped, registered in `AddPlannrData`, and take a `TimeProvider`, so the claim tests move the clock to expire leases. Reads use `AsNoTracking`.
- The database tests that write rows run one at a time (`[Collection(TestDatabase.Collection)]`), since the claim tests empty the Captures table first.

## S4 · Accounts

- **S4.1 sign-up and login.** `AuthController` on Identity: password rules, unique emails.
- **S4.2 the tokens.** `JwtOptions` and `JwtTokenService`: a short-lived access token, and a refresh token kept in its own table (`RefreshTokens`, D48): stored only as a hash, one per device, swapped for a new one each time it's used, deleted on logout.
- **S4.3 logged in by default.** Every endpoint needs an access token except sign-up, login, `/health` and the hand-off endpoints (which use the shared secret). `GET /me` says who you are.

**On the map:** §12, steps ①-⑤.

**Docker (before M5, D38):** `Jwt:SigningKey` comes from an environment variable (the git-ignored `.env` file), not user-secrets.

**How it was built (13n):**
- **Identity** (`AddIdentityCore`, its EF stores, the sign-in manager) is set up in the server's `AddPlannrAccounts`, with the token settings and the login rules: unique emails as user names, passwords of 8 characters or more with no symbol rules, 5 wrong passwords lock an account for 5 minutes. Login checks with `CheckPasswordSignInAsync(..., lockoutOnFailure: true)`.
- **The tokens:** a 15-minute JWT holding only the user's id (`sub`), signed with `Jwt:SigningKey` (HS256, checked at start-up: set, base64, 32 bytes or more); a 30-day refresh token of 32 random bytes, stored as its SHA-256 hash in `RefreshTokens` (migration AddRefreshTokens), used once, deleted on logout. The token service owns the clock; the repository only stores and deletes.
- **Logged in by default:** a fallback policy means any endpoint that doesn't say otherwise needs a valid token. `AuthController`, `/health` and `HandOffsController` (still behind the shared secret) are the only open ones, and a unit test keeps that list from growing by accident.
- **One error shape:** expected failures (wrong password, taken email, locked out) answer with `ApiErrorResponse` through `ApiErrors.Result`, with no reference since nothing went wrong on the server; so do failed request checks (our own messages only, never a JSON parser's) and the 401 for a missing or bad token.
- **Your local signing key** was generated and saved straight into the server's user-secrets, never shown. The tests use a fixed test key.
- Two pitfalls written down for later: an access token can't be cancelled before its 15 minutes are up, and the app must never refresh twice at once (M5).

## S5 · The card endpoints

- **S5.1 the request and response shapes** (`CardContracts`).
- **S5.2 `CardsController`.** `GET /cards`, and `GET`, `PUT`, `DELETE /cards/{id}`. Editing (the whole edit screen, `PUT`) clears a changed field's flag, and a field ticked as checked loses its flag without changing; the repository's edit method is written here (moved from S3.1).
- **S5.3 the error middleware's new branches:** 404, 403 and 409, with `EntityNotFoundException` and `NotAllowedException` (each case below, as you asked).

**On the map:** §3 steps ⑮ and ⑯; §2 box 2b; §12 ④.

**How it was built (13o):**
- **Shapes:** `CardResponse` (times in UK time, flags as field and reason; how the card was made, confidence scores and the capture stay on the server) and `UpdateCardRequest`. Editing is a `PUT` of the whole edit screen rather than a `PATCH` of changes, so "leave it" and "clear it" can't be confused (D56). Blank text counts as cleared, and text is trimmed.
- **Checks on an edit** answer 400 with our own message: limits (an edit is refused, not cut, so the user knows), prices not negative, a three-letter currency, and, through `IValidatableObject`, end not before start, highest price not below lowest, and a known category.
- **Flags:** `UpdateUserCardAsync` clears a field's flag when its value changes or it's in `CheckedFields`; one flag covers the whole price. Taking a flag out of the card's list is enough: EF deletes it.
- **Deleting is safe to repeat:** a card that's already gone, or was never yours, still answers 204.
- **The rule for errors:** the controller answers directly when it decides (S4's wrong password); code below it throws, and the middleware answers and logs a warning with a reference.

| Status | Exception | Means | M3 cases | Later | Message |
|---|---|---|---|---|---|
| 404 | `EntityNotFoundException` | doesn't exist, or isn't yours (never says which) | a card id that doesn't exist, was deleted or is someone else's | M4: a capture; M7: a group you're not in, its plans, an invite code | "We couldn't find that card." |
| 403 | `NotAllowedException` | you can see it but can't do that | none: a card has one owner | M7: confirming or cancelling a plan you didn't organise, removing someone from a group you don't own | specific: "Only the organiser can confirm this plan." |
| 409 | MySQL's "duplicate entry" | two requests made one unique thing at once | two sign-ups with one email at the same instant | M7: joining a group twice at once; deleting a card in an open plan (D55) | "That already exists." |

  Someone else's card is a 404, not a 403: a 403 would confirm it exists. Any failed save that isn't a duplicate stays a 500. Each exception keeps the `CaptureException` pattern: `UserMessage` is shown, `Message` (with ids) is only logged.

## S6 · The API description (OpenAPI)

- **S6.1** the server publishes a machine-readable list of its endpoints, their request and response shapes and how to log in, and a copy is saved in the repository (`docs/api/plannr-api.json`). M5 generates the phone app's client from that copy.

**Why it stops drift** (your note): every link in the chain is generated or checked. The document is made *from* the server's code; a unit test fails if the saved copy no longer matches it; and in M5 the app's TypeScript types are made from the copy, so a renamed field turns every app line still using the old name into a compile error, instead of a blank on the phone.

**On the map:** §5 (what joins the server to the app) and §10 (the check in the unit tests).

**Docker (before M5, D38):** the description and Scalar only run in Development; compose sets `ASPNETCORE_ENVIRONMENT=Development` locally. Inside the container the server listens on 8080.

**How it was built (13p):**
- .NET's own OpenAPI support (`AddOpenApi`, OpenAPI 3.1) writes the document from the controllers. One class, `LoginTransformer`, adds what .NET can't see: once for the whole document it defines the Bearer login and drops this machine's address; once per endpoint it marks every endpoint that isn't `[AllowAnonymous]` as needing the login, with its 401 (in the `ApiErrorResponse` shape).
- Each endpoint declares its answers (`[ProducesResponseType]`): register can be 409, login 401 or 429, a card 404, an edit 400 or 404. Every answer is JSON only.
- Enums are written as the server sends them, camelCase (`"price"`): the document's generator reads the minimal-API JSON settings, so `PlannrJson` is applied there too.
- The hand-off endpoints stay out (`[ApiExplorerSettings(IgnoreApi = true)]`): the worker shares the C# message classes and has its contract tests.
- The saved copy is checked by a unit test rather than written at build time: building the document starts the server, which needs a database address and a signing key that CI's build job doesn't have; the test supplies both. To update it after changing an endpoint, see "Your part" below.
- 13v: every request's limits are copied into the description (`RequestRulesTransformer`); they'd been missing because our requests are records (issue #45).
- On the laptop only (Development): the document at `/openapi/v1.json` and Scalar's page at `/scalar/v1` (Scalar 2.21.0, the newest release over two weeks old).

---

## Your part: the local database

Plannr gets its own MySQL account, `plannr`, which can only reach Plannr's
two databases. **YOUR_PASSWORD is a new password you make up for that
account** (letters and digits only), not one you already use; the same one
goes in both steps below.

1. In MySQL Workbench, logged in as an admin account (normally `root`), in a query tab. Safe to run again: it only creates what's missing, and always sets the password.
   ```sql
   CREATE DATABASE IF NOT EXISTS plannr;
   CREATE USER IF NOT EXISTS 'plannr'@'localhost' IDENTIFIED BY 'YOUR_PASSWORD';
   ALTER USER 'plannr'@'localhost' IDENTIFIED BY 'YOUR_PASSWORD';
   GRANT ALL PRIVILEGES ON plannr.* TO 'plannr'@'localhost';
   GRANT ALL PRIVILEGES ON plannr_test.* TO 'plannr'@'localhost';
   ```
2. Give the server its connection string (never in a committed file, D13). From any folder, in PowerShell or Command Prompt (double quotes work in both while the password is letters and digits):
   ```bash
   dotnet user-secrets set "Database:ConnectionString" "Server=localhost;Port=3306;Database=plannr;User=plannr;Password=YOUR_PASSWORD" --project C:/Project/Plannr/backend/src/Plannr.Api
   ```
   It's saved outside the repository, in `%APPDATA%/Microsoft/UserSecrets/plannr-api-…/secrets.json`; open that in Notepad to correct it by hand.

The tests read the same setting and swap the database name to `plannr_test`, so they never touch `plannr`.

3. **The signing key for login tokens** (S4). Already set on this laptop; on another machine, in PowerShell (it makes 48 random bytes and saves them without showing them):
   ```powershell
   $b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($b)) --project C:/Project/Plannr/backend/src/Plannr.Api
   ```
   A new key logs everyone out (their tokens were signed with the old one).

**Trying the API in your browser:** start the server, from the repository root:
```bash
dotnet run --project backend/src/Plannr.Api
```
then open http://localhost:5043/scalar/v1. Sign up under `/api/v1/auth/register`, copy the `accessToken` from the answer into the page's Bearer box, and the card endpoints work as you. (There are no cards until the worker makes some, from M4.)

**After changing an endpoint,** rewrite the saved description (from any folder, in PowerShell) and commit it with the change:
```powershell
$env:PLANNR_UPDATE_API_DESCRIPTION = "1"; dotnet test C:/Project/Plannr/backend --filter TheSavedApiDescription_MatchesTheServer; Remove-Item Env:PLANNR_UPDATE_API_DESCRIPTION
```

**When the tables change** (a new migration in `Plannr.Data/Migrations/`), bring your database up to date, from `backend/`:
```bash
dotnet ef database update --project src/Plannr.Data --startup-project src/Plannr.Api
```
Until then the server's `/health` says Unhealthy. Making a migration after changing a table class: `dotnet ef migrations add <Name>` with the same two options.

---

## Checklist

`GuideChecklistTests` keeps this list and the `TODO(Sx.y)` markers in the code in step.

- [x] **S1.1** the packages, `PlannrUser` and `PlannrDbContext`
- [x] **S1.2** `DatabaseOptions`, `AddPlannrData` and the database health check
- [x] **S1.3** the test database and the CI database job
- [x] **S2.1** cards and their flags
- [x] **S2.2** the first migration (after H7.2)
- [x] **S3.1** `CardRepository`
- [x] **S3.2** `CaptureRepository`, all but the claim (H7.1 follows it)
- [x] **S4.1** sign-up and login
- [x] **S4.2** the tokens
- [x] **S4.3** logged in by default, and `GET /me`
- [x] **S5.1** the card shapes
- [x] **S5.2** `CardsController`
- [x] **S5.3** the 404, 403 and 409 branches
- [x] **S6.1** the API description
