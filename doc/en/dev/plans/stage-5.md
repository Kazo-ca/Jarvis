# Stage 5 series plan: Jarvis calls the phone

2026-12-08 · **Proposed**, waiting for Benoit's validation (work item `stage5/stage-5-plan`).

## Goal

At the end of this series, Jarvis rings the phone when a task is blocked on a decision, respects the quiet
hours, does not insist, protects sensitive actions during the call with the phone's unlock, and keeps a call
log. These are user stories US5.3 to US5.8 of the
[design document](design.md#stage-5-calls-between-jarvis-and-the-android-app), built as
[ADR 0032](../adr/0032-jarvis-calls-the-phone.md) says.

The other direction (the user calls Jarvis, US5.1 and US5.2) was built in stage 4: the "Phone" icon, call
mode ([ADR 0029](../adr/0029-phone-voice.md)), the call declared to Android (`ConnectionService`). US5.9
(paired phones only) holds through the stage 4 pairing; this series adds the tests that prove it for the new
messages.

## What is already decided

| Subject | Decided by | In one sentence |
| --- | --- | --- |
| When to ring, how, which phones, quiet hours, fallback, unlock, log | [ADR 0032](../adr/0032-jarvis-calls-the-phone.md) | Request still open 10 minutes after its notification; every reachable phone; one call only; unlock for "Sensitive" and "Critical" |
| Interaction request, no timeout, Jarvis never decides | [ADR 0023](../adr/0023-confirmation-request-in-a-turn.md) | The request stays open while nobody answers it |
| Phone call mode, voice both ways | [ADR 0029](../adr/0029-phone-voice.md) | `StartCall`, `ListenNow`, `PlayVoice`, `CallChanged` exist |
| Kept service and notifications | [ADR 0030](../adr/0030-phone-service-and-notifications.md) | `PhoneNoticeDesk` notifies after 5 minutes without activity at the PC; the notification is the step before the call |
| Link, native contracts with three implementations, `/mobile` page | [ADR 0028](../adr/0028-android-app-and-mobile-web-version.md) | Android, browser, simulated |

No spike comes first: spike E10 (ringing a locked phone through the kept link alone) is done during the
acceptance, by reading the logs (ADR 0032, section 2, question 2).

## Branches and merging

- Series `stage5`, base branch `stage5/base`, started from `main` on December 8, 2026. ADR 0032 is already in
  it (PR 109).
- One work item per `stage5/<n>-<topic>` branch, one PR per work item into `stage5/base`.
- An agent merges its own PR into `stage5/base` when build and tests are green. Only Benoit merges into
  `main`.
- The Android project (`Kazo.Jarvis.Mobile`) does not build in the container (no Android SDK): its green comes
  from the CI job "Build the Android app".

## What every work item must deliver

The eight points of the [stage 1 plan](stage-1.md#what-every-work-item-must-deliver) and the three of the
[stage 2 plan](stage-2.md#what-every-work-item-must-deliver) apply as they are. Added for this series:

12. Every native phone contract has its three implementations: Android, browser (the Web host's `/mobile`
    page) and simulated (ADR 0028, section 4).
13. Every hub message added has a test proving that an unpaired or revoked device can neither send nor
    receive it (US5.9).
14. Every decision of the work item (ring, do not ring, stop, accept, decline, unlock) writes a line to the PC
    log, and the phone writes its own (read on the PC under `[phone <name>]`), so that the acceptance reads
    from one file.
15. Nothing ran on a real phone until the acceptance is done: the PR says so.

## Overview

| No. | Work item (branch `stage5/…`) | Stories | ADR 0032 | Depends on | Size |
| --- | --- | --- | --- | --- | --- |
| 0 | `adr-0032-calls`: the ADR | — | all | — | done (PR 109) |
| 1 | `1-quiet-time`: quiet hours in the kernel | US5.4 | 4, 9 | — | S |
| 2 | `2-ring-desk`: the call desk on the PC | US5.3, US5.5, US5.9 | 1, 3, 5, 9 | 1 | L |
| 3 | `3-incoming-call`: the phone rings | US5.3 | 2, 10 | 2 | L |
| 4 | `4-call-exposes-request`: Jarvis states the request, greeting, orb | US5.1, US5.3, US5.7 | 2, 3, 8 | 3 | M |
| 5 | `5-phone-unlock`: unlock during the call | US5.6 | 6, 10 | 4 | L |
| 6 | `6-call-log`: call log, PC and phone | US5.8 | 7 | 2 | M |
| 7 | `7-acceptance`: acceptance on Benoit's PC and phone, spike E10 | all | — | 1 to 6 | M |

Work item 6 and work items 3 to 5 do not depend on each other: the log can be built in parallel once work
item 2 is merged.

## Work items in detail

### 1. Quiet hours in the kernel (`stage5/1-quiet-time`)

- New contract `IQuietTime` in `Kernel/Desktop`: "is it quiet time?", "are hours set?", the end of the
  current period, and a `Changed` event.
- `ClaudeCode/Announcements` implements it with its existing `QuietTime` (hours from the settings + "I'm
  going to sleep"); nothing changes for the announcements.
- The setting stays in the `ClaudeCode.Announcements` section and the "Announcements" page (ADR 0032,
  section 4: one range only).
- Tests: the implementation answers as before; the contract is registered by the announcements slice.

### 2. The call desk (`stage5/2-ring-desk`)

- New slice `Mobile/Calls`, with `PhoneRingDesk`: follows the open request (`IOpenConfirmations`) and the
  notification sent by `PhoneNoticeDesk` (the time of the notification travels as a kernel message, not as a
  reference between slices); 10 minutes later, if the request is still open, no quiet time runs
  (`IQuietTime`) and a phone is reachable, it rings.
- One call per request; provisional settings for retries (0 by default, 5 at most) and their delay
  (5 minutes, 1 to 30); delay before the call (10 minutes, "never" turns calls off). Section `Mobile.Calls`
  of `config.json`, set in the "Phones" page.
- Rings for 30 seconds, then "missed"; the first phone to accept wins, the others get `CancelRing`; a request
  closed elsewhere sends `CancelRing` at once; a phone already in a call does not ring (work item 4 states the
  request to it).
- Kernel messages `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed`; hub messages `Ring`,
  `CancelRing`, `AnswerCall`, `DeclineCall` in `PhoneLinkContract`, carried by the hub of
  `Kazo.Jarvis.Mobile.Server` like the notifications.
- Unit tests with `FakeTimeProvider`: delay, quiet hours, no phone ("unreachable"), first to accept, decline,
  ring timeout, request closed while ringing, retries set. Hub test: an unpaired device does not get `Ring`
  and cannot `AnswerCall`.

### 3. The phone rings (`stage5/3-incoming-call`)

- Native contract `IIncomingCall` (`Mobile.UI/Mobile/Native`): Android = `TelecomManager.addNewIncomingCall` on
  the stage 4 self-managed "Jarvis" account, full-screen `CallStyle.forIncomingCall` notification, call
  ringtone; browser = a "Jarvis is calling" card with "Accept" and "Decline", no ringtone; simulated = the call
  kept in memory with test buttons.
- The kept service (`JarvisLinkService`) gets `Ring` even when the app is closed; "Accept" opens the ADR 0029
  call mode on this phone; "Decline" sends `DeclineCall`.
- Permission `USE_FULL_SCREEN_INTENT`: the app's settings screen says when Android took it away.
- Playwright tests on `/mobile`: card, Accept, Decline, card removed by `CancelRing`. The APK builds on CI.

### 4. Jarvis states the request (`stage5/4-call-exposes-request`)

- Call accepted: Jarvis says the summary of the request, who asks and for which project, without a greeting,
  then listens for the answer; "yes" / "no" follow the ADR 0023 request for the "Read" class and for requests
  that are not actions.
- Phone already in a call: the request is stated at the next rest of the conversation.
- Call started by the user: fixed sentence "Oui, Monsieur ?" / "Yes, sir?" without the model (provisional,
  ADR 0032, section 8).
- While the phone rings, the PC orb takes the "interaction required" look; the phone and PC orbs show the call
  in progress (`CallChanged`, already there).

### 5. Unlock during the call (`stage5/5-phone-unlock`)

- Native contract `IPhoneUnlock`: Android = `BiometricPrompt` (`BIOMETRIC_STRONG | DEVICE_CREDENTIAL`);
  browser = unavailable (the action waits for the PC); simulated = success or failure as the test chooses.
- During a call, a "Sensitive" or "Critical" action no longer accepts the voice: Jarvis says what it will do,
  the PC sends `ConfirmOnPhone`, the phone answers `ConfirmResult` (succeeded, failed, cancelled).
- New strong channel `ConfirmationChannels.PhoneCall` (`phone-call`) accepted by `IOpenConfirmations`.
- Three failures end the call; cancelling refuses the action; the request stays open and notified. Screen out
  of reach (car): the action waits.
- Unit tests of the decision point: voice alone refused during a call for "Sensitive" and "Critical",
  accepted for the other classes; three failures; cancel.

### 6. Call log (`stage5/6-call-log`)

- Collection `Mobile.Calls` in `jarvis.db`: start, direction, device, duration, outcome (answered, missed,
  declined, unreachable), request, actions asked with their answer, link to the conversation.
- "Calls" page in the PC conversation window; "Calls" screen in the app, read through `GetCallLog`.
- Delete one line or the whole log; lines older than 90 days deleted at start-up and daily (provisional).
- Unit tests of the log and its lifetime; Playwright for the "Calls" page and the `/mobile` screen.

### 7. Stage acceptance (`stage5/7-acceptance`)

- On Benoit's PC and phone: **spike E10** first, phone locked, screen off, app closed; read the `Telecom:` and
  `[phone <name>]` lines of the PC log. If the phone does not ring, a new ADR says so before going on.
- Then: ringing after the delay (set to 1 minute for the test), Accept, Jarvis states the request, a write
  granted by fingerprint, three failures, Decline, missed call, quiet hours, two phones if Benoit has two,
  log on the PC and in the app, Android Auto if possible.
- `features.md` moves stage 5 to "Available", the project memory says the series is over.
- Benoit merges `stage5/base` into `main`.

## Phone and Windows checks at a glance

| Check | Work item |
| --- | --- |
| Phone locked, screen off, app closed: it rings full screen (E10) | 3, 7 |
| Full screen taken away by Android: the notification stays and the settings screen says so | 3 |
| Accept from the car or a Bluetooth headset | 3, 7 |
| Jarvis states the request, without a greeting; "Yes, sir?" when called | 4 |
| Phone fingerprint, face or PIN; three failures end the call | 5 |
| Call log on the PC and in the app, deletion | 6 |

## Open questions

Asked in the conversation on 2026-12-08, with a recommendation. Benoit's answers will be written here.

1. **Spike E10 earlier.** Ring the locked phone a first time right after work item 3, rather than at the
   acceptance? (Recommended: yes, a short try through the logs, because it is the most uncertain point and
   work items 4 and 5 depend on it.)
2. **Order.** Call log (work item 6) in parallel with work items 3 to 5? (Recommended: yes, after work
   item 2.)

## Out of this series

Task urgency levels and their calls without waiting (US3.13, stage 3). Always-on listening on the phone
(US4.9, spike E10 battery side). Calling a phone that cannot reach the PC (no external service, ADR 0028).
