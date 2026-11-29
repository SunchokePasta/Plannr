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
the worker's own; C5 needs everything; C6 (Docker) comes last, just before
M5, once Docker is on the laptop (D38).

**Out of M4:** screenshots (`POST /captures/image`, M6) and push
notifications for a closed app (Expo, M7).

---

## C1 · Live updates

- **C1.1 `UpdatesHub`** at `/hubs/updates`: a live connection the app keeps open while it's running. It needs the login (the token travels in the connection's address, since live connections can't carry the usual header), and messages are addressed to a user, so every phone they're logged in on hears.
- **C1.2 `SignalRNotificationService`**, the real `INotificationService` the announcer already calls: "capture 42 finished: card 9", or "couldn't read it", with the message. A closed app finds the card when it next opens; push comes in M7.

**On the map:** §3 steps ⑬ and ⑭; §2 box 2e.

## C2 · Switching the hand-offs on

- **H6.3** (hand-offs guide): the server's `Program.cs` calls `AddPlannrApiHandOffs`, so the announcer, the worker nudger and `CaptureService` start running.
- **C2.1 the secrets:** the shared hand-off secret in both programs (the same value), and your Groq key in the worker's user-secrets.

**On the map:** §4.

## C3 · Accepting shared links

- **C3.1 the shapes** (`CaptureContracts`): the link in, a capture's status out.
- **C3.2 `CapturesController`:** `POST /api/v1/captures` saves the link and answers 202 at once; `GET /api/v1/captures/{id}` and `GET /api/v1/captures` give a capture's status and your unfinished and failed ones (the wishlist's "processing" and "couldn't read" cards). The saved API description is updated with it.

**On the map:** §3 steps ①-③.

## C4 · Being kind to websites (D10)

- **C4.1 `HostRateLimiter`:** a few fetches per website per minute at most; extra ones wait their turn.
- **C4.2 `PageFetchCache`:** the same link shared twice in a short time is fetched once.
- **C4.3 `IHostResolver`:** DNS lookups behind an interface, closing D40's last gap.

**On the map:** §3 steps ⑦ and ⑧; §7.

## C5 · The whole loop, end to end

- **C5.1** a test that runs the server and the worker together in memory (a stand-in web page and AI), shares a link and sees the card arrive over the hub; and a short guide to running both programs on your laptop, sharing a real link through Scalar and watching the card appear.

**On the map:** §3, all of it; §4.

## C6 · Docker (just before M5)

- **C6.1 the two images** (`infra/docker/api.Dockerfile`, `worker.Dockerfile`).
- **C6.2 the compose file** (`infra/docker-compose.yml`): MySQL, the server and the worker together, with the changes D38 lists (settings from a `.env` file, service names, a migrations step, time-zone data, logs).

**On the map:** §2; §5.

---

## Your part

Set before C2 (C2.1). The hand-off secret, the same value in both programs: with your OK I generate it and save it into both user-secrets, never shown. **Your Groq key**, which only Eval has so far, goes into the worker's user-secrets; I never handle API keys, so this one is yours, in PowerShell, with your key in place of YOUR_GROQ_KEY:
```powershell
dotnet user-secrets set "Groq:ApiKey" "YOUR_GROQ_KEY" --project C:/Project/Plannr/backend/src/Plannr.Worker
```

---

## Checklist

`GuideChecklistTests` keeps this list and the `TODO(Cx.y)` markers (in `backend/` and `infra/`) in step. H6.3 is ticked in the hand-offs guide.

- [ ] **C1.1** `UpdatesHub`
- [ ] **C1.2** `SignalRNotificationService`
- [ ] **C2.1** the secrets (after H6.3)
- [ ] **C3.1** the capture shapes
- [ ] **C3.2** `CapturesController`
- [ ] **C4.1** `HostRateLimiter`
- [ ] **C4.2** `PageFetchCache`
- [ ] **C4.3** `IHostResolver`
- [ ] **C5.1** the end-to-end test and running both programs
- [ ] **C6.1** the two images
- [ ] **C6.2** the compose file
