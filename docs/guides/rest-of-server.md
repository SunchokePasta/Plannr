# Building the rest of the server (M6 and M7's server halves)

You chose to finish the server before the phone app (D60, a change from
the Gantt chart). This milestone is the server half of M6 (TikTok links and
screenshots) and of M7 (groups, invites, plans, answers, push
notifications), built as one. The phone halves join the app's plan (A1-A11,
D62).

It's built in seven groups, **R1-R7** ("R" for the rest of the server),
each explained and signed off before it's written, then built with its
tests. The placeholder files carry `TODO(Rx.y)` markers.

**The order matters:** R1 and R2 extend the loop that already works, TikTok
first because it's the riskiest (TikTok makes reading its pages hard). R3 to
R6 each need the one before: plans need groups, the plan messages need
plans, and push sends the same messages. R7 needs everything.

**Waits for the app:** the last proof of push (it needs a real phone's push
address), of invite links (the app opens `plannr://join/CODE`) and of
screenshots sent from the phone. Until then their server halves are tested
with stand-ins, as C5 tested the loop (D60).

**Agreed with the plan (D61):** screenshots wait in the database; the
organiser picks a plan's date; always push, and the app hides it while it's
open; invite codes are 8 characters.

---

## R1 · TikTok

- **R1.1 the caption** (`ITikTokOEmbedApi`, `TikTokOEmbedClient`): TikTok's official embed address gives a video's caption, the creator's name and profile link, and a thumbnail. No key, and rarely blocked. Behind an interface, so tests fake it (D40).
- **R1.2 the location tag** (`TikTokPageScraper`): if the creator tagged a place, the video's own page carries it in its hidden data, read through the hidden browser. Where exactly it sits is the open question, so this starts with a look at a few real videos (reading only, nothing saved to the repo, D27); the tests use a made-up page shaped like the real one. TikTok changes its pages without notice: if the tag is missing or blocked, the card is made from the caption alone and the place is flagged.
- **R1.3 the TikTok reader** (`TikTokRetriever`): short links (`vm.tiktok.com`) are followed to the full video address; the caption, the location and the thumbnail become what the AI reads. A caption is free text, so here the AI does most of the work, unlike an event page's hidden event details. The same polite pace and cache as other sites (C4).

Today a TikTok link fails ("no retriever handles TikTok links yet"); after R1 it goes through the same loop as any other link.

**On the map:** §3 steps ⑦ to ⑩; §7.

## R2 · Screenshots

- **R2.1 `POST /api/v1/captures/image`**: the app uploads the picture. It's checked before it's accepted (PNG, JPEG or WebP, up to 10 MB; those checks already exist), uses the same share allowance as links, and answers 202 with a waiting capture, as links do.
- **R2.2 where the picture waits**: a table of its own, one picture per capture, deleted as soon as its card is made or the capture is removed. A capture's link becomes optional, and it records what kind of share it is. One migration.
- **R2.3 the worker reads pictures**: the claim says the job is a picture; the worker fetches it from a new internal endpoint (the shared secret, as the others) and calls the screenshot reading that already exists (D36).

**On the map:** §3 steps ① to ⑩.

## R3 · Groups

- **R3.1 the group tables**: Groups (a name and an invite code) and their members (owner or member). One migration.
- **R3.2 the group endpoints**: create a group (you're its owner), list yours, see one with its members (a 404 if you're not in it), join with an invite code, leave; the owner removes someone (a 403 for anyone else) and can make a new invite code, which stops the old one working. Joining twice at the same instant is a 409; joining a group you're already in just says OK. Joins have an allowance like shares, so codes can't be tried by the thousand.

The invite link itself (`plannr://join/CODE`) is the app's (A8); the server only checks codes. What happens when the owner leaves is decided when R3 is explained.

**On the map:** §13 ①.

## R4 · Plans and answers

- **R4.1 the plan tables**: Plans (the card, the group, the organiser, the date, a respond-by date, the status) and the answers, one per member. One migration.
- **R4.2 the plan endpoints**: send one of your cards to a group you're in, with a date, starting from the card's own (D55: the plan points at the card, nothing is copied); a group's plans; one plan, with the card read-only inside it; answer yes or no, changeable until the plan's confirmed; the organiser confirms or cancels (a 403 for anyone else). Only the organiser sees who said no; others see who said yes. The respond-by date is a soft deadline: answers stay open until the organiser confirms.
- **R4.3 a card in an open plan can't be deleted**: a 409, "This card is in a plan; cancel the plan first" (D55, added to S5's delete).

**On the map:** §13 ② to ④.

## R5 · Telling the members (live)

- **R5.1 the plan messages**, on the same live connection as `CaptureFinished` (C1): a new plan in your group, an answer to your plan (the organiser only, so a "no" stays private), a plan confirmed or cancelled, someone joining your group. Each goes only to the right people, and each is in the API description, so the app's types are generated from it.

**On the map:** §13, the members being told; §3 steps ⑬ and ⑭.

## R6 · Push notifications

- **R6.1 device tokens**: a table, `PUT /api/v1/me/push-token` (the app registers the phone's push address after login) and removing it on logout.
- **R6.2 the Expo push client** (`IExpoPushApi`, `ExpoPushClient`): sends through Expo's push service, which passes it on to Google, which delivers it to Android. Addresses Expo reports as dead are deleted. Behind an interface, so tests use a stand-in (D40).
- **R6.3 what gets pushed**: "card ready" (§3 ⑰ and ⑱) and R5's plan messages, every time; the app hides a push while it's open, since the live message shows it. The server never needs to know whether the app is open, which would break with more than one copy of the server (T2).

**On the map:** §3 steps ⑰ and ⑱; §13.

## R7 · All of it, end to end

- **R7.1 the end-to-end tests and the walkthrough**: like C5, both programs in memory: a TikTok link and a screenshot each become a card; two users, one makes a group, the other joins with its code, a plan is sent, both answer, the organiser confirms, and each hears exactly the right live messages while the stand-in push gets the right ones. Then a Scalar walkthrough for groups and plans, with two accounts.

**On the map:** §3 and §13, all of them.

---

## Your part

- **Early, before R1** (D60): D45's three answers (your Android version, whether your phone lets you install an app from outside the Play Store, an Expo account). I read whether `expo-share-intent` supports the current Expo version. Nothing here waits on them, but a surprise on the phone's side is found now rather than last.
- **R1.2:** nothing to set up. I only read a few public TikTok pages.
- **R7.1:** a second account for the walkthrough, made in Scalar like the first.

---

## Checklist

`GuideChecklistTests` keeps this list and the `TODO(Rx.y)` markers (in `backend/`) in step.

- [ ] **R1.1** the caption (`ITikTokOEmbedApi`, `TikTokOEmbedClient`)
- [ ] **R1.2** the location tag (`TikTokPageScraper`)
- [ ] **R1.3** the TikTok reader (`TikTokRetriever`)
- [ ] **R2.1** `POST /api/v1/captures/image`
- [ ] **R2.2** where the picture waits
- [ ] **R2.3** the worker reads pictures
- [ ] **R3.1** the group tables
- [ ] **R3.2** the group endpoints
- [ ] **R4.1** the plan tables
- [ ] **R4.2** the plan endpoints
- [ ] **R4.3** a card in an open plan can't be deleted
- [ ] **R5.1** the plan messages
- [ ] **R6.1** device tokens
- [ ] **R6.2** the Expo push client
- [ ] **R6.3** what gets pushed
- [ ] **R7.1** the end-to-end tests and the walkthrough
