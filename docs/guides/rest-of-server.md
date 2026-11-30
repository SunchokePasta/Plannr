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

- **R1.1 the caption and picture, from the page** (`TikTokPageData`): the video's own page carries the caption, when it was posted, the place the poster tagged and the cover picture in its data block. TikTok's embed service (oEmbed), which the spec planned to use, no longer returns the caption (its docs, republished 26 Nov 2026, and a real answer show only the player), so it isn't used (D63).
- **R1.2 the page** (`TikTokPageScraper`): downloaded as `PlannrBot`, waiting its turn (C4); following a short link lands on the full address. The hidden browser only for a page that came without its data; a refusal is never retried in the browser. Where the data sits was checked on three real pages you saved.
- **R1.3 the TikTok reader** (`TikTokRetriever`): the caption is what the AI reads; the tag goes with it as a labelled suggestion with what it is ("Japanese Restaurant", "Residential"), never as event data that would override the AI. A profile or hashtag page: "Plannr can read TikTok videos, not profiles or other TikTok pages." A page with nothing to read: "We couldn't read that TikTok. Share a screenshot of it instead."

Until R1, a TikTok link failed ("no retriever handles TikTok links yet"); now it goes through the same loop as any other link.

**On the map:** §3 steps ⑦ to ⑩; §7.

**How it was built (14c):**
- **Robots.txt:** TikTok's asks AI agents, Claude by name, not to read any of its pages. Plannr is `PlannrBot`, which the general rules allow on video pages, but I don't browse TikTok while building: you saved three real pages in your browser and I read those (outside the repo; nothing from them is committed). Before reading robots.txt I had made one request to the embed service; none since.
- **The embed service, built and removed:** R1.1 was first built on TikTok's embed service, from my memory of its older docs, which listed the caption, the creator and a thumbnail. Your real answer and its current docs have none of them (issue #48). Removed: `ITikTokOEmbedApi`, `TikTokVideoInfo`, `TikTokOEmbedClient`, their registration and tests.
- **What three real pages showed** (30 Nov): the data block at `__UNIVERSAL_DATA_FOR_REHYDRATION__` → `webapp.video-detail` → `itemInfo` → `itemStruct`, with `desc` (the caption), `createTime` (written as text), `poi` (the tag: name, address, town and what it is) and `video.cover` (a link that expires within about two days). No caption in `<title>` or in og tags on any of them, so there's no second place to read it. Two tags were the venue, a "Japanese Restaurant" with its full address (once the caption didn't name the venue at all); one was only the area ("Residential", in the wrong borough) while the caption named the restaurant (issue #49).
- **So the tag is a suggestion:** `RetrievedContent.LocationTag`, a "Location tag" part in the AI's input, and a rule in the prompt: a venue tag is the place unless the content names another; an area tag gives only the area. Event data always beats the AI, so as event data the area tag would have replaced the restaurant.
- **When it was posted:** `RetrievedContent.PostedAt`. The AI's prompt gets "Posted on Friday 6 November 2026" (the UK day) and the rule to resolve "this Saturday" and dates without a year from that day; a caption is labelled "Video caption". A start that has already passed was already flagged as uncertain (`CardNormaliser`), for every kind of link.
- **Registered** in `AddPlannrRetrieval`, so the worker and Eval both read TikTok.
- **Tests (52):** the link rules; the page data (two made-up pages shaped like the real ones: a venue tag with a caption that doesn't name the venue, and an area tag with the venue in the caption; no tag; missing, broken or changed data; a cover that isn't https); the tag as one line; the page reader (a short link followed, a refusal kept, the browser only for a page without data, a browser failure logged with a reference); the reader (the tag a suggestion and never event data; refused, empty, or caption-and-tag-less pages point at a screenshot; profiles refused; the cache; **no creator details reach the AI**); the pipeline (the AI's venue stands over an area tag); the prompt (the posting day, the tag's own part and rule).

**Known limits:**
- **Whether TikTok sends its data to `PlannrBot`** (your saved pages came from Chrome) only shows on a real share (Your part). If it doesn't, every TikTok gets the screenshot message.
- TikTok's cover links expire, so a card's picture may stop loading (the app shows a placeholder, A5).
- The video's address holds the creator's handle, as the shared link does; it's the one place it appears.
- Photo posts weren't among the saved pages: they're accepted, and read the same way if their page has the same block.

## R2 · Screenshots

- **R2.1 `POST /api/v1/captures/image`**: the app uploads the picture. It's checked before it's accepted (PNG, JPEG or WebP, up to 10 MB; those checks already exist), uses the same share allowance as links, and answers 202 with a waiting capture, as links do.
- **R2.2 where the picture waits**: a table of its own, one picture per capture, deleted as soon as its card is made or the capture is removed. A capture's link becomes optional, and it records what kind of share it is. One migration.
- **R2.3 the worker reads pictures**: the claim says the job is a picture; the worker fetches it from a new internal endpoint (the shared secret, as the others) and calls the screenshot reading that already exists (D36).

**On the map:** §3 steps ① to ⑩.

**How it was built (14d):**
- **Checked first:** Groq's vision page (30 Nov) allows 20 MB per request with an image for `qwen/qwen3.8-27b`, and up to 3 images. A 10 MB picture sent as text grows to about 13.4 MB, so the 10 MB limit fits.
- **R2.1:** `POST /api/v1/captures/image` takes the form field `image` (`IFormFile`, `multipart/form-data`), with the share allowance and `[RequestSizeLimit]` of 10 MB plus room for the upload's wrapping. `CaptureService.AcceptImageAsync` refuses an over-limit file before reading it, reads it, judges it by its bytes (`ImageSignature`, PNG, JPEG or WebP), and takes its SHA-256 fingerprint: the same picture from the same user while the first is waiting or processing gets that capture back. Refusals are the existing `UnsupportedImageException`, so the middleware answers 400 with its message.
- **R2.2:** `CaptureImage` (table `CaptureImages`): the capture's id as its key, the bytes (`longblob`), the media type and the fingerprint (`binary(32)`, indexed), deleted with its capture by the database. `Capture` gained `Kind` (`Link` or `Image`, stored as text) and its `SourceUrl` became optional. The repository saves a capture and its picture in one `SaveChanges`, and deletes the picture as soon as the capture is done, failed or out of attempts (`ExecuteDeleteAsync`). `CaptureResponse` has `kind`, and `sourceUrl` can be null. Migration `AddCaptureImages`; its generated default for existing rows' `Kind` was `""`, changed to `"Link"` (issue #50).
- **R2.3:** the claim (`ClaimedCapture`) carries `Kind` and an optional link. `GET /internal/captures/{id}/image` (shared secret) answers the bytes with their type, only while the capture is processing. The worker's `IPlannrInternalApi.GetCaptureImageAsync` returns the raw `HttpContent`; `CaptureJobProcessor` reads a picture with the existing `ExtractFromImageAsync` (D36). A picture that's gone (the capture was removed meanwhile) is an expected failure, not a bug.
- **One wording change:** the out-of-attempts message no longer says "link" ("We couldn't make a card from this. Try sharing it again.").
- **Tests (28):** the sharing check (saved with its picture and the worker nudged; one capture for the same picture twice, but separate for another user; a PDF, GIF or empty file refused whatever it claims to be; over 10 MB refused before it's read; the server's limit equals the worker's); the hand-offs (a screenshot claim says "image" with no link; the picture only for a capture being processed; the worker fetches and reads it; a removed one fails quietly; the claim and the picture as the two programs really send them); the repository on MySQL (saved together; links still links; the fingerprint found only while unfinished and only for its owner; the picture only while processing; gone after done, failed, removal or running out of attempts); the endpoint through the real server (202 and in the wishlist; one capture for the same picture twice; a PDF is 400 with its message; no login is 401). The saved API description was updated (S6's check).

**Known limits:**
- The app (A7) should shrink large pictures before sending; until then a phone photo over 10 MB is refused with the size message.
- iPhone photos (HEIC) are refused; screenshots, which are PNG on both iPhone and Android, are fine.
- The whole picture is held in memory while it's checked and saved (10 MB at most).

## R3 · Groups

- **R3.1 the group tables**: Groups (a name and an invite code) and their members (owner or member). One migration.
- **R3.2 the group endpoints**: create a group (you're its owner), list yours, see one with its members (a 404 if you're not in it), join with an invite code, leave; the owner removes someone (a 403 for anyone else) and can make a new invite code, which stops the old one working. Joining twice at the same instant is a 409; joining a group you're already in just says OK. Joins have an allowance like shares, so codes can't be tried by the thousand.

The invite link itself (`plannr://join/CODE`) is the app's (A8); the server only checks codes. When the owner leaves, the member who joined earliest becomes the owner (D65, to look at again later).

**On the map:** §13 ①.

**How it was built (14e):**
- **Checked first:** `RandomNumberGenerator.GetString`, in the .NET 10 reference docs installed on the laptop (10.0.11). Nothing else in R3 uses an outside service.
- **R3.1:** `Groups` (name up to 50 characters, an 8-character invite code with a unique index, when it was made, and `MembersChangedAt`) and `GroupMembers` (key `(GroupId, UserId)`, so the database refuses a second row for the same person; the role as text, `Owner` or `Member`; when they joined; an index on the user for "my groups"). Removing a group removes its members; deleting an account removes its memberships. Who owns a group is stored only as a member's role, not as `OwnerId` on the group as the spec's table had, so the two can't disagree. Migration `AddGroups` (two new tables, nothing else touched).
- **R3.2:** `GroupsController`:
  - `POST /api/v1/groups` (201, you're the owner);
  - `GET /api/v1/groups` (yours, by name, with your role and how many are in each);
  - `GET /api/v1/groups/{id}` (members earliest first, with their display names and never their emails; a 404 if you're not in it);
  - `POST /api/v1/groups/join` (any case, spaces and dashes ignored; already in gives the same 200; an unknown code is 404 "We couldn't find that invite code.");
  - `DELETE /api/v1/groups/{id}/members/{userId}` (your own id leaves, anyone else's is the owner's alone, a 403 for others; someone already gone is still 204);
  - `POST /api/v1/groups/{id}/invite-code` (owner only; the old code stops at once).
- **Invite codes:** `InviteCodes.NewCode` picks 8 of `23456789ABCDEFGHJKMNPQRSTUVWXYZ` (31 characters, no 0/O or 1/I/L) with `RandomNumberGenerator.GetString`, about 852 billion codes. A clash with another group's code is caught by the unique index and retried.
- **One change at a time per group:** joining, leaving and removing run in a transaction whose first statement updates the group's `MembersChangedAt` (`ExecuteUpdateAsync`). MySQL then holds that row's lock until the transaction ends, so a second change to the same group waits and sees what the first did. This is the project's first explicit transaction; no handwritten SQL.
- **The owner leaving:** the member who joined earliest (a tie goes to the lower user id) becomes the owner in the same transaction; the last person out deletes the group. The repository answers with a `MemberRemoval` (`NotInGroup`, `NotOwner`, `AlreadyGone`, `Removed`, `Left`, `LeftAndHandedOver`, `LeftAndGroupDeleted`), which the controller turns into 404, 403 or 204.
- **Settings** (`GroupOptions`, section `Groups`): `MaxMembers` 50 (2-500), `JoinAllowance` 10 and `JoinRefillSeconds` 60. A full group is a 409 through the new `GroupFullException`: "This group is full (50 people)." with the setting's number. `ShareAllowance` became `Allowances`, which registers the share and join buckets and picks the "too many" message by the endpoint's policy: "You've tried a lot of invite codes. Try again in a few minutes."
- **A change from D61:** joining twice at the same moment answers OK both times, not 409: with the lock, the second join waits, sees you're in, and answers as "already in". The database's duplicate-entry 409 stays as a safety net.
- **Tests (41):** codes (length, characters, all different, typed in any case); the settings (defaults, out-of-range values stop the server); the middleware (a full group is 409 with its message); the repository on MySQL (owner on creation; only your groups; members earliest first and not for outsiders; joining once and again; an unknown code; four joins at once give one row; a full group; leaving; **the owner leaving hands over to the earliest joiner**; the last person out deletes the group; **the owner and the earliest joiner leaving at once still leave exactly one owner**, five rounds; only the owner removes; outsiders remove nobody; a new code replaces the old; a deleted account's memberships go); the endpoints through the real server (201 with a code; bad names are 400; a friend joins and both see each other, with no emails; joining again; unknown code 404; only your groups listed; the same 404 for a group you're not in and a missing one; member 403 and owner 204 when removing; the owner leaving; a new code is the owner's alone; a full group 409; the join allowance 429 with its own message, while sharing still works; no login 401). The saved API description was updated.

**Known limits:**
- Removing someone doesn't change the code, so they could rejoin with the code they know. **To change later (your call, 30 Nov):** removing someone replaces the code automatically (D65).
- The join allowance is per account; someone making many accounts gets more tries (sign-up has no allowance of its own yet).
- An owner can't choose who takes over; the earliest joiner does. How an owner leaving should work is to be looked at again (D65 lists the options and what changing would touch).
- What happens to open plans organised by someone who leaves or is removed is decided in R4.
- There's no "delete my account" yet. Deleting an account removes its memberships through the database, which skips the handover: when that endpoint is added, it must leave each group through `RemoveGroupMemberAsync` first.

## R4 · Plans and answers

- **R4.1 the plan tables**: Plans (the card, the group, the organiser, the date, a respond-by date, the status) and the answers, one per member. One migration.
- **R4.2 the plan endpoints**: send one of your cards to a group you're in, with a date, starting from the card's own (D55: the plan points at the card, nothing is copied); a group's plans; one plan, with the card read-only inside it; answer yes or no, changeable until the plan's confirmed; the organiser confirms or cancels (a 403 for anyone else). Only the organiser sees who said no; others see who said yes. The respond-by date is a soft deadline: answers stay open until the organiser confirms.
- **R4.3 a card in an open plan can't be deleted**: a 409, "This card is in a plan; cancel the plan first" (D55, added to S5's delete).

**On the map:** §13 ② to ④.

**How it was built (14f):**
- **Checked first:** nothing outside; EF Core and the same row lock as R3.
- **R4.1:** `Plans` (the card, the group, the organiser, `StartsAt` with `StartTimeKnown` in UK time like cards, an optional `RespondBy`, the status as text `Open`/`Confirmed`/`Cancelled`, `CreatedAt`, `UpdatedAt`) and `PlanResponses` (key `(PlanId, UserId)`, the answer as text `Yes`/`No`, when it was given). A plan's card link is `Restrict`: the database refuses to delete a card a plan points at. A group's plans go with the group, a plan's answers with the plan, and an account's plans and answers with the account. Indexes for a group's plans newest first and for a card's open plans. The spec's `ConfirmedStartsAt` became one `StartsAt` that confirming fixes, since the date is chosen when sending (D61). Migration `AddPlans` (two new tables).
- **R4.2:** `PlansController`, through `PlanService`, which checks the group (`IGroupRepository`) and turns the plan repository's `PlanChange` into 404, 403 or 409:
  - `POST /api/v1/plans` (201; your card, a group you're in; 404 "We couldn't find that card/group."; 409 "This card already has an open plan in this group.");
  - `GET /api/v1/groups/{id}/plans` (newest first, with the card's title, your answer and how many are going, the organiser included);
  - `GET /api/v1/plans/{id}` (`PlanDetailsResponse`: the card read-only without its flags, `going` = the organiser then everyone who said yes; `notGoing` and `waiting` only for the organiser, null for everyone else);
  - `PUT /api/v1/plans/{id}/response` (`{"answer": "yes"}`, changeable while open; 409 once confirmed or cancelled, and for the organiser, who counts as going);
  - `POST /api/v1/plans/{id}/confirm` and `/cancel` (organiser only, a 403 for others; both safe to repeat; a confirmed plan can be cancelled, a cancelled one can't be confirmed).
- **The date rules** are request checks (`CreatePlanRequest.Validate`, with the server's clock), so they answer 400 with their own message like a card edit: a passed date ("That date has already passed."; a date-only plan for today is fine all day), an answer-by date that has passed or comes after the plan.
- **The locks:** an answer, a confirm or a cancel first updates the plan's `UpdatedAt` in a transaction, so an answer and a confirm can't cross. Sending a plan and deleting its card first lock the card's row with an update that changes nothing (`RowLocks.LockUserCardAsync`), so two sends of one card make one plan, and a send can't slip in while the card is deleted.
- **R4.3:** in `CardRepository.DeleteUserCardAsync` rather than the controller, so the check and the delete share the card's lock: a card with an open plan is a 409 through the new `PlanConflictException` ("This card is in a plan; cancel the plan first."); otherwise its confirmed and cancelled plans are deleted with it.
- **Leaving a group (from R3):** `RemoveGroupMemberAsync` cancels the open plans the leaver organised in that group and deletes their answers on its plans, in the same transaction. Confirmed plans stay.
- **Names:** the plan's answer table keeps the spec's name, `PlanResponses` (entity `PlanResponse`), so the API's shapes are `PlanDetailsResponse` and `PlanSummaryResponse`.
- **Tests (36):** the request checks (a passed time; today as a date-only is fine, yesterday isn't; answer-by passed or after the plan) and who sees what (the organiser sees the no and who's waiting, a member only who's going); the repository on MySQL (the plan shows the card's later edits; only the group sees it; someone else's card can't be sent; one open plan per card per group, another group is fine; **four sends at once make one plan**; newest first; one changeable answer each; the organiser doesn't answer, outsiders can't; only the organiser confirms, then answers close; confirmed can be cancelled, cancelled can't be confirmed; **an answer and a confirm at once never leave an answer saved after the confirm**, five rounds; a card in an open plan can't be deleted; deleting a card takes its finished plans and their answers; leaving cancels your open plans and removes your answers; a removed organiser's confirmed plan stays; the last person leaving takes the group's plans); the endpoints with three accounts (201 with the card inside and the organiser going; **only the organiser sees the no**, and a member's answer doesn't contain the name; a member confirming is 403, the organiser 200, a late answer 409; the card isn't in members' wishlists or open to them; deleting the card 409 then 204 once cancelled; the list, and 404 for outsiders; 404 for a group you're not in or someone else's card; a passed date 400; sending again 409; no login 401). The saved API description was updated.

**Known limits:**
- The date can't be changed once sent: cancel and send again (a proper "move the date" can come with T2's date options).
- Deleting an account whose cards are in plans would be refused by the database (the card link is `Restrict`). There's no account deletion yet; when there is, it must cancel and remove those plans first, as well as leave its groups (R3).
- A past confirmed plan stays in the group's list until its card is deleted.
- Nobody was told about a new plan, an answer or a confirm until R5 (14g).

## R5 · Telling the members (live)

- **R5.1 the plan messages**, on the same live connection as `CaptureFinished` (C1): a new plan in your group, an answer to your plan (the organiser only, so a "no" stays private), a plan confirmed or cancelled, someone joining your group. Each goes only to the right people, and each is in the API description, so the app's types are generated from it.

**On the map:** §13, the members being told; §3 steps ⑬ and ⑭.

**How it was built (14g):**
- **Checked first:** SignalR's `Clients.Users(IReadOnlyList<string>)`, in the ASP.NET 10 reference docs on the laptop (10.0.11): every connection of every user listed, found through the existing `SubUserIdProvider`.
- **Five messages** (`UpdateContracts.cs`, in the API description beside `CaptureFinishedMessage`; the hub's `IUpdatesClient` names them):
  - `PlanCreated` to the group's members but the organiser (plan, group and its name, card title, organiser's name, date);
  - `PlanAnswered` to the organiser only, for every answer and change, a no included;
  - **`PlanGoingChanged`** to the other members (not the organiser, not the person answering), **your change from the explanation**: sent only when "going" changes, a yes or a yes taken back, so it never shows more than the going list does; a first no sends nothing;
  - `PlanStatusChanged` (confirmed or cancelled, with `status`) to the members but the organiser, including the plans cancelled because their organiser left;
  - `GroupMembersChanged` (`joined`, `left`, `removed`, `ownerChanged`) to everyone in the group afterwards, and to the person removed, so their app can drop the group; when the owner leaves, "left" then "ownerChanged" with the new owner.
- **Who decides who hears:** `PlanService` and the new `GroupService` (joining, leaving, removing; the controller still reads and creates through the repository). `INotificationService` only delivers, to a list of user ids, so R6 can add the push in one place. The person who made a change isn't told; their app has the answer already.
- **What the repositories now report:** `SaveAnswerAsync` returns the answer it replaced (`PlanAnswerResult`), and the same answer again, or confirming a confirmed plan, is `PlanChange.NoChange`, which tells nobody; `JoinGroupByCodeAsync` returns whether the user is new (`GroupJoin`); `RemoveGroupMemberAsync` returns `MemberRemovalResult` (the group's name, who went, the new owner, everyone still in the group, the plans cancelled).
- **A message is sent only after the change is saved, and never fails the request:** `LiveMessages.SendSafelyAsync` logs a failure as a warning with an error reference; the person still gets their 200.
- **Tests (17):** over real WebSockets with three connected accounts (a new plan reaches the members, not the organiser; the organiser hears every answer, a member hears only yes and yes-taken-back, never a no, and nobody hears their own; the same answer twice sends one message; joins reach the others, joining again sends nothing; a removal reaches the removed person and the rest, not the owner who did it; the owner leaving sends "left" then "ownerChanged"; an organiser leaving sends their open plans as cancelled; a broken notifier still lets joins, plans and answers through). "Heard nothing" is checked without waiting: messages on one connection arrive in order, so once a later message has arrived, anything sent before it has too. Also the safe sending (logged with a reference; a cancelled request still stops), the repositories' new results, and the five message shapes in the API description (updated).

**Known limits:**
- Someone whose app is closed hears nothing until R6 adds push; they see the changes next time they open the app.
- With more than one copy of the server (T2), a message reaches only the apps connected to the copy that sent it, unless SignalR gets a backplane (Redis or Azure SignalR). Noted for the AWS deploy.
- Removing someone doesn't replace the invite code yet (D65, to change later).

## R6 · Push notifications

- **R6.1 device tokens**: a table, `PUT /api/v1/me/push-token` (the app registers the phone's push address after login) and removing it on logout.
- **R6.2 the Expo push client** (`IExpoPushApi`, `ExpoPushClient`): sends through Expo's push service, which passes it on to Google, which delivers it to Android. Addresses Expo reports as dead are deleted. Behind an interface, so tests use a stand-in (D40).
- **R6.3 what gets pushed**: "card ready" (§3 ⑰ and ⑱) and R5's plan messages, every time; the app hides a push while it's open, since the live message shows it. The server never needs to know whether the app is open, which would break with more than one copy of the server (T2).

**On the map:** §3 steps ⑰ and ⑱; §13.

**How it was built (14h):**
- **Checked first:** Expo's "Sending notifications" page (updated 16 Nov 2026) and its FCM credentials page (2 Nov 2026); Expo's robots.txt allows Claude. `POST https://exp.host/--/api/v2/push/send`, an array of up to 100 messages, one ticket back per message in the same order; `DeviceNotRegistered` means stop using the token; back off and retry on network errors, 429 and 5xx, not on other 4xx; 4 KiB per notification; no login unless "enhanced security" is turned on; receipts are recommended 15 minutes later and kept 24 hours. From memory, not checked: Expo's own server library also accepts `ExpoPushToken[...]`, so registering takes both forms.
- **R6.1:** `DeviceTokens` (the user, the token, unique, up to 200 characters, `UpdatedAt`), migration `AddDeviceTokens`. `PUT /api/v1/me/push-token {"token": ...}` (204; "That isn't a push address." for anything but `ExponentPushToken[...]`/`ExpoPushToken[...]`): registering again refreshes it, and a token someone else registered moves to you. At most 10 phones per account (`Push:MaxDevicesPerUser`); one more drops the one registered longest ago. Logout takes `LogoutRequest` (the refresh token and an optional `pushToken`) and removes that phone's address, but only if it belongs to the refresh token's owner.
- **R6.2:** `IExpoPushApi` (Refit, in `APIs/`), `ExpoPushClient` (batches of 100; tickets matched by position; 429 waits as long as Expo's Retry-After says, otherwise 1 s, 2 s, 4 s, never over 30 s; 3 tries (`Expo:MaxAttempts`); other 4xx dropped at once; a notification over 4096 bytes isn't sent; returns the `DeviceNotRegistered` tokens), `AddPlannrExpoPush`, `ExpoOptions` (`Expo:BaseUrl`, an optional `Expo:AccessToken` sent as a Bearer header only when set, `Expo:TimeoutSeconds`). Every test server uses a stand-in (`FakeExpoPushApi`), so no test reaches Expo.
- **R6.3:** the notifier (`SignalRNotificationService`) now sends the live message and puts a push on `PushQueue` (an in-memory channel of 10,000, oldest dropped if it ever fills), every time (D61); `PushSender`, a background service, takes everything waiting, looks up everyone's phones (`IDeviceTokenRepository`), sends through `ExpoPushClient` and deletes the dead tokens. `PushWording` writes each push and its `data` (`type` plus `cardId`, `captureId`, `planId` or `groupId`, for A10's taps), with dates like "Sat 20 Jul, 7pm" in UK time. Pushed: card ready or failed, a new plan, an answer (to the organiser), confirmed or cancelled, being removed, becoming the owner. Live only: going changes, joins and leaves (D68).
- **Tests (46):** the client against the stand-in (batches of 100 in order; the words and data; a dead token found by its position; 429, 500 and 502 retried; a 429 waits for its Retry-After; a 400 not retried; a batch dropped after its last try while the next still goes; over 4 KiB not sent) and through the real Refit client with a stand-in network (Expo's address, an array, no login by default; the access token only when set); the wording (dates, each message, joins and leaves not pushed); the repository on MySQL (register, again, a token moving, the 4th of 3 phones drops the oldest, four registrations at once keep one row, several people's tokens, dead ones deleted, logout removes only your own); through the real server (a bad address 400, a login needed, logout removes the phone, someone else's refresh token can't remove yours, a new plan pushed to the members and not the organiser, a no pushed to the organiser while a going change isn't pushed, a card ready to its owner, a dead token forgotten after a send, a failing Expo doesn't affect the request). The saved API description was updated.

**Known limits:**
- **Not proven on a phone yet** (D60): that waits for A10, with your Firebase project and its key uploaded to Expo.
- Pushes still queued when the server stops are lost (the live message was sent and the change is saved). An outbox table would keep them; worth looking at for the AWS deploy.
- Receipts aren't checked (Expo recommends it): a token that only fails later, in a receipt, keeps getting one wasted send per push until its phone registers again.
- No `channelId` or priority yet: the app defines its Android notification channels (A10).

## R7 · All of it, end to end

- **R7.1 the end-to-end tests and the walkthrough**: like C5, both programs in memory: a TikTok link and a screenshot each become a card; two users, one makes a group, the other joins with its code, a plan is sent, both answer, the organiser confirms, and each hears exactly the right live messages while the stand-in push gets the right ones. Then a Scalar walkthrough for groups and plans, with two accounts.

**On the map:** §3 and §13, all of them.

---

## Your part

- **Early, before R1** (D60): D45's three answers (your Android version, whether your phone lets you install an app from outside the Play Store, an Expo account). I read whether `expo-share-intent` supports the current Expo version. Nothing here waits on them, but a surprise on the phone's side is found now rather than last.
- **R1, done by you:** three real TikTok pages saved from your browser (TikTok's robots.txt names Claude). **Still yours:** share one real TikTok in Scalar with both programs running; the worker's log says whether the page gave its data to `PlannrBot` ("Retrieved TikTok ... caption True, place tagged ..."). Then delete `Downloads\tiktok-check`, which holds the creators' details.
- **R7.1:** a second account for the walkthrough, made in Scalar like the first.

---

## Checklist

`GuideChecklistTests` keeps this list and the `TODO(Rx.y)` markers (in `backend/`) in step.

- [x] **R1.1** the caption and picture, from the page (`TikTokPageData`)
- [x] **R1.2** the page (`TikTokPageScraper`)
- [x] **R1.3** the TikTok reader (`TikTokRetriever`)
- [x] **R2.1** `POST /api/v1/captures/image`
- [x] **R2.2** where the picture waits
- [x] **R2.3** the worker reads pictures
- [x] **R3.1** the group tables
- [x] **R3.2** the group endpoints
- [x] **R4.1** the plan tables
- [x] **R4.2** the plan endpoints
- [x] **R4.3** a card in an open plan can't be deleted
- [x] **R5.1** the plan messages
- [x] **R6.1** device tokens
- [x] **R6.2** the Expo push client
- [x] **R6.3** what gets pushed
- [ ] **R7.1** the end-to-end tests and the walkthrough
