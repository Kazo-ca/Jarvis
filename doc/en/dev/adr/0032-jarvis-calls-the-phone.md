# ADR 0032: Jarvis calls the phone, quiet hours, fallback, PIN and call log (completes 0009, 0023, 0025, 0029 and 0030)

*Translated from the [French original](../../../fr/dev/adr/0032-jarvis-calls-the-phone.md).*

## Status

**Accepted** by Benoit on 2026-12-08. Proposed the same day (work item `stage5/adr-0032-calls`), first piece of
the `stage5` series, with six questions (marked "question N"). Benoit's answer: "5. b; for the rest, I agree with
your recommendations": no retry after a missed call (section 5), the recommendations elsewhere. Points marked
"provisional" are implementation choices he can change.

- **Source:** Benoit's request of 2026-12-08 ("c & d in parallel": the stage 5 ADR alongside the rest of the
  projects view). Stories US5.1 to US5.9 of the
  [design document](../plans/design.md#stage-5-calls-between-jarvis-and-the-android-app).
- **Completes:** [ADR 0009](0009-permission-and-confirmation-model.md) (approval during a call);
  [ADR 0023](0023-confirmation-request-in-a-turn.md) (an open request can ring the phone);
  [ADR 0025](0025-task-agents-and-their-memories.md), section 12 (the "Call" mode opened by Jarvis);
  [ADR 0029](0029-phone-voice.md), section 4 (greeting on pick-up, call started from the PC);
  [ADR 0030](0030-phone-service-and-notifications.md) (the notification becomes the first step before the call).
- **Does not decide:** the urgency levels of a task (US3.13, stage 3, not built yet); always-on listening (US4.9,
  spike E10); calling a phone that cannot reach the PC (no external service, ADR 0028).

## Context

Stage 4 did half of the calls: from the phone, the "Phone" icon opens the "Call" mode (ADR 0029), declared to
Android as a self-managed call (`ConnectionService`, stage 4 work item 4); a foreground service keeps the link
and notifies interaction requests after 5 minutes without activity at the PC (ADR 0030).

The other direction is left: Jarvis ringing the phone when a task is blocked on a decision (US5.3), with quiet
hours (US5.4), a fallback when nobody answers (US5.5), protection of sensitive actions during the call (US5.6)
and a call log (US5.8). The only allowed transport is the kept link: ringing a locked phone without an external
notification service is what spike E10 was meant to check.

## Decision

### 1. What rings the phone (question 1)

- An **interaction request** (ADR 0023) already notified to the phone (ADR 0030, section 3) and **still open
  10 minutes after the notification** rings the phone. The notification is the first step, the call the second.
- An announcement (ADR 0024) never rings: it stays a notification.
- A task's "call" level and urgent alerts (US3.13) come with stage 3; they will ring without the 10 minutes.
- **Provisional:** the 10-minute delay is set in the "Phones" section of the PC settings; "never" turns Jarvis's
  calls off.

### 2. How the phone rings

- The PC sends `Ring(call)` through the kept link. The foreground service (ADR 0030) declares a **self-managed
  incoming call** to Android (`TelecomManager.addNewIncomingCall` on the "Jarvis" account of stage 4 work item 4)
  and shows a call notification (`Notification.CallStyle.forIncomingCall`) with a full-screen intent: the phone
  rings with the call ringtone, **full screen even when locked**, with **"Accept"** and **"Decline"**. The car and
  a Bluetooth headset see the incoming call and can take it.
- `USE_FULL_SCREEN_INTENT` permission: allowed to a calling app declared to Android. If Android withdraws it, the
  call notification shows as a heads-up without full screen; the app's settings screen says so.
- **"Accept":** the phone answers `AnswerCall`, opens ADR 0029's "Call" mode on that phone, and Jarvis states the
  situation (the request's summary, who asks, for which project), then listens for the answer.
- **"Decline":** `DeclineCall`; the call is logged "declined", the request stays open and so does the
  notification (no retry after a decline).
- **Provisional:** ringing lasts 30 seconds, then the call is "missed".
- **No spike first (question 2):** we build on this approach, and spike E10 is done during acceptance on
  Benoit's phone, reading the logs (`Telecom:`). If a locked phone does not ring through the kept link, a new ADR
  will say so.

### 3. Which phones ring (question 3)

- **Every paired, reachable phone** rings together. The first to accept takes the call; the others stop ringing
  (`CancelRing`).
- A phone already in a call with Jarvis does not ring: Jarvis tells it about the request in the ongoing call, at
  the next pause of the conversation.

### 4. Quiet hours (question 4)

- **One quiet-hours range** for Jarvis: the announcements one (`ClaudeCode/Announcements`, set today in the
  "Announcements" page and by "I'm going to sleep") also applies to calls. It moves into the kernel (`IQuietTime`
  contract) so the calls slice reads it without referencing the announcements slice (ADR 0002).
- During quiet hours, no call: the request stays a notification (US5.4). The urgent level (stage 3) will bypass
  it.
- A call already in progress is not cut when the range begins.

### 5. Fallback when nobody answers (question 5)

- **One call** per request (Benoit's answer): a missed call (nobody accepted) or an impossible one (no phone
  reachable) **is not retried**.
- After that call, Jarvis does not call again for that request: the notification stays, the task stays waiting
  ("it never decides for the user", ADR 0023).
- A request closed elsewhere (PC, notification) stops the ringing and the retries at once.
- **Provisional:** a setting in the "Phones" section can add retries (0 by default, 5 at most) and their delay
  (5 minutes by default, 1 to 30).

### 6. Protecting sensitive actions during a call (question 6)

- During a call, voice alone is no longer enough to approve a **"Sensitive"** action (write, command, script,
  ADR 0009) or a **"Critical"** one (security home automation): the call can be overheard or taken by someone
  else.
- Jarvis says what it is about to do and asks for the **phone's unlock**: the app shows Android's prompt
  (`BiometricPrompt` with fingerprint, face or the phone's PIN, `BIOMETRIC_STRONG | DEVICE_CREDENTIAL`). Success
  counts as approval through a strong channel (`phone-call` channel, with the phone's name).
- **Three failures** end the call (US5.6); the request stays open and notified. Cancelling the prompt counts as
  refusing the action, not as a failure.
- No Jarvis PIN spoken aloud: it would be overheard and written into the transcript.
- When the screen cannot be touched (car), the action waits: the request stays open and is approved later from
  the phone or the PC.

### 7. The call log (US5.8)

- Every call, in either direction, is written to the SQLite database (ADR 0004): start, direction ("Jarvis calls"
  or "the user calls"), device, duration, outcome (**answered**, **missed**, **declined**, **unreachable**), the
  request that rang, and the actions asked during the call with their approval.
- A **"Calls"** page in the PC's conversation window, and a "Calls" screen in the app, read through the link.
  Each line can be erased, or the whole log (security rule 9).
- **Provisional:** kept 90 days.
- The call's transcript joins the conversation like other turns (US5.7); the log points to it.

### 8. Greeting and the call on the orb (US5.1, US5.7)

- **Provisional:** when the user calls, Jarvis picks up with a short fixed phrase, without the model ("Oui,
  Monsieur ?" / "Yes, sir?"), then listens. When Jarvis calls, it does not greet: it states the request
  (section 2). Replaces the provisional point of ADR 0029, section 4.
- The PC's orb and the phone's show the ongoing call (`CallStateChanged`, ADR 0029); while the phone rings, the
  PC's orb takes ADR 0023's "interaction required" look.

### 9. Kernel and link

- New `IQuietTime` contract (`Kernel/Desktop`): "is it quiet time?". Implemented by `ClaudeCode/Announcements`,
  read by the calls slice.
- New messages `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` (with the device and the request).
- New `Mobile/Calls` slice: the calls desk (when to ring, retries, quiet hours), the log and the "Calls" page.
  `Mobile/Link` stays the only one talking to the hub.
- `IOpenConfirmations` accepts the `ConfirmationChannels.PhoneCall` channel, strong.

Messages added to the hub (`PhoneLinkContract`):

| Direction | Message | Role |
| --- | --- | --- |
| PC → phones | `Ring(call)` | Ring: id, request, title. |
| PC → phones | `CancelRing(id)` | Stop ringing (taken elsewhere, request closed, 30 s elapsed). |
| Phone → PC | `AnswerCall(id)`, `DeclineCall(id)` | "Accept" or "Decline". `AnswerCall` returns `false` if another phone took it. |
| PC → this phone | `ConfirmOnPhone(request)` | Show the unlock prompt for an action during the call. |
| Phone → PC | `ConfirmResult(id, result)` | Succeeded, failed or cancelled. |
| Phone → PC | `GetCallLog(page)` | Read the log for the "Calls" screen. |

### 10. Native contracts of the phone

| Contract | Android | Browser | Simulated |
| --- | --- | --- | --- |
| `IIncomingCall` | `addNewIncomingCall` on the self-managed account, full-screen `CallStyle` notification, call ringtone | Unavailable: the page shows a "Jarvis is calling" card with both buttons, no ringtone | Keeps the call in memory; test buttons |
| `IPhoneUnlock` | `BiometricPrompt` (`BIOMETRIC_STRONG \| DEVICE_CREDENTIAL`) | Unavailable: the action waits for the PC | Succeeds or fails as the test chooses |

## Consequences

- Jarvis can reach the user away from the PC without an external service, as long as the phone reaches the PC.
- One quiet-hours range for all of Jarvis; it leaves the announcements slice for the kernel.
- During a call, no action that writes or touches security happens on voice alone.
- Spike E10 is done during acceptance, not before: if a locked phone fails to ring, part of this decision changes.
- None of this has run on a real phone.
