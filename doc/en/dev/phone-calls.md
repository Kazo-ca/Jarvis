# Jarvis calls the phone (stage 5)

Series `stage5`, from [ADR 0032](adr/0032-jarvis-calls-the-phone.md) and the [stage 5 plan](plans/stage-5.md).
Nothing on this page ran on a real phone.

## Work item 1: one silence (`stage5/1-quiet-time`)

Kernel contract `IQuietTime` (`Kernel/Desktop`), implemented by `QuietTime` of `ClaudeCode/Announcements`: the quiet
hours of the "Announcements" page and the "I'm going to sleep" period apply to the announcements and to the calls.

## Work item 2: the call desk (`stage5/2-ring-desk`)

Slice `Mobile/Calls`.

| Piece | Role |
| --- | --- |
| `PhoneRingDesk` | Follows the open request from its notification, rings, takes "Accept" and "Decline", stops the ringing |
| `PhoneCallsSlice` | Registers the desk and the two messages it listens to |
| `PhoneCallOptions` (kernel, `Kernel/PhoneLink`) | Section `Mobile.Calls` of `config.json`, set on the "Phones" page |
| `PhoneNoticeSent` (kernel) | Published by `PhoneNoticeDesk` after each notice sent: the call desk counts its delay from there, without referencing the link slice |
| `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` (kernel, `Messages/Phone`) | What happens to each call, for the log (work item 6) and what follows |
| `Ring`, `CancelRing`, `AnswerCall`, `DeclineCall` (`PhoneLinkContract`) | Hub messages; `PhoneRing` carries the call |

### The flow

1. `PhoneNoticeDesk` sends the request to the phones (after 5 minutes without activity at the PC, ADR 0030) and
   publishes `PhoneNoticeSent`.
2. If it is the open request, the desk notes when to call: 10 minutes later (adjustable).
3. When due, if the request is still open: nothing during the quiet hours (`IQuietTime`), nothing during a call
   (`CallStateChanged`); otherwise `Ringing`: `PhoneLinkBroadcast` sends `Ring` to every open link and returns the
   phones. None: an "unreachable" call (`CallMissed`, `Unreachable`).
4. The first `AnswerCall` takes the call; the other phones get `CancelRing` and a second `AnswerCall` returns `false`.
   `DeclineCall` stops every phone, with no retry.
5. After 30 seconds without answer: `CancelRing` to all, `CallMissed` (`NoAnswer`). A retry only if the setting adds
   some (0 by default).
6. A request closed elsewhere while ringing: `CancelRing` at once, `CallMissed` (`RequestClosed`).

Each decision writes a `Phone calls: …` line to the PC log.

### Paired phones only (US5.9)

The hub closes any connection without a known token (stage 4): an unpaired device never gets `Ring` and cannot call
`AnswerCall`. The test `PhoneServerTests.Jarvis_rings_the_paired_phones_only_and_the_first_to_accept_takes_the_call`
proves it on the real HTTPS server.

### Provisional choices of work item 2

- A call due during the quiet hours is not made later: nothing rings when the range ends.
- A call in progress on the PC (not only on a phone) also prevents ringing: the user is there.
- A phone that connects while the others ring does not ring.
- A decline on one phone stops every phone.
- "Never" is a "Jarvis may call the phone" box rather than a value of the delay.

## Work item 3: the phone rings (`stage5/3-incoming-call`)

| Piece | Role |
| --- | --- |
| `IIncomingCall` (`Mobile.UI`, `Mobile/Native`) | Native contract: `Ring`, `Accept`, `Stop`, `CheckAsync`, and `Answered` when "Accept" or "Decline" is pressed outside the app |
| `SignalRPcLink` | Receives `Ring` and `CancelRing`, keeps the call (`IPcLink.IncomingCall`), answers with `AnswerCall` or `DeclineCall` (`AnswerIncomingCallAsync`); accepted and taken, it opens the call mode |
| `PhoneHome` | "Jarvis is calling" card with the title of the request, "Decline" and "Accept"; a message when another phone already took the call |
| `PhoneSettings` | "Calls from Jarvis" line: can the phone ring in full screen |
| `AndroidIncomingCall` (Android) | Self-managed incoming call on the "Jarvis" account (`TelecomManager.addNewIncomingCall`), ringing through the full-screen notification |
| `JarvisCalls`, `JarvisConnection`, `JarvisConnectionService` (Android) | Incoming connection (`OnCreateIncomingConnection`, `SetRinging`); "Accept" from the car or a headset (`OnAnswer`, `OnReject`); the accepted call becomes the call of the call mode instead of placing a new one |
| `IncomingCallNotice`, `CallActionReceiver` (Android) | "Calls from Jarvis" channel (high importance, repeated call ringtone), `CallStyle.forIncomingCall` notification from Android 12, two buttons before; "Decline" by broadcast, "Accept" opens the app |
| `MainActivity` (Android) | Opened by the ringing screen: shows over the lock screen, "Accept" answers the call |
| `BrowserIncomingCall` | Browser: no ringtone, the card of the page is enough |
| `SimulatedIncomingCall` (Web host) | For the E2E tests: buttons `#simulated-ringing-accept` and `#simulated-ringing-decline`, button `#simulate-ring-now` on the home page |

Permission added: `USE_FULL_SCREEN_INTENT`. The kept service (`JarvisLinkService`) holds the link, so `Ring` arrives
even with the screen closed.

### Provisional choices of work item 3

- When Android refuses the incoming call (Android 7, another call going on), the notification rings alone.
- The notification goes by itself after 40 s (the PC stops the ringing at 30 s).
- "Accept" opens the app over the lock screen; it stops showing there as soon as it goes to the background. Unlocking to
  approve a sensitive action is work item 5.
- An "Accept" pressed after the PC gave the call to another phone stops the ringing and the app says so.

### Checked

Unit tests (`PhoneServerTests`: the native ringing of the phone and the others stopping, on the real HTTPS server) and
E2E (`MobileTests`: decline and accept). The Android code is only compiled by CI; **it never ran on a phone**: to check
at the acceptance (work item 7), locked screen, car and headset included.

### Not done yet

Jarvis does not state the request on an accepted call yet (work item 4).

## Work item 6: the call log (`stage5/6-call-log`)

Slice `Mobile/Calls`, from [ADR 0032, section 7](adr/0032-jarvis-calls-the-phone.md#7-the-call-log-us58).

| Piece | Role |
| --- | --- |
| `PhoneCallLog` | Listens to `CallRingStarted`, `CallAnswered`, `CallDeclined`, `CallMissed` and `CallStateChanged`; writes one line per call; erases one line or all; erases lines older than 90 days at start-up then every day |
| `CallRecord` | A line of the `Mobile.Calls` collection of `jarvis.db`: start, direction, outcome, reason of a missed call, phone (identity and name), phones that rang, length, request (identifier, title, summary), attempt, actions asked |
| `CallLogPage` | "Calls" page of the settings window (`PhoneCallOptions.LogPageKey`, right after "Phones"), also opened by the "Calls" button of the conversation window |
| `CallDirection`, `CallOutcome`, `CallAction`, `PhoneCallLogEntry`, `PhoneCallLogPage` (kernel, `Kernel/PhoneLink`) | What travels to the phone |
| `GetCallLog(page)` (`PhoneLinkContract`) | Hub message: a page of `CallLogPageSize` (30) calls, most recent first |
| `IPairedPhones.NameOf` (kernel) | The name the phone gave at pairing, kept in the line: the log outlives the pairing |
| `PhoneCallsScreen` (`Kazo.Jarvis.Mobile.UI`, `Mobile/Calls`) | "Calls" screen of the app, opened by the icon next to the settings; read through `IPcLink.GetCallLogAsync` |

### What is written

| What happens | Line |
| --- | --- |
| `CallAnswered` | "Jarvis called", answered, phone that took the call. Written at once, without length; when that phone talks with Jarvis (`CallStateChanged` active on it, work item 4) then hangs up, the line is written again with the length |
| `CallDeclined` | "Jarvis called", declined, phone that declined |
| `CallMissed` `NoAnswer` or `RequestClosed` | "Jarvis called", missed, with the reason |
| `CallMissed` `Unreachable` | "Jarvis called", no phone reached (nothing rang) |
| `CallStateChanged` active on a phone, then inactive | "You called", answered, with the length; written when the call ends |

A call from Jarvis starts when the phones began to ring. The summary of the request comes from `IOpenConfirmations`
while it is open. Each line written or erased gives a `Call log: …` line in the PC log, without the request summary.

### Paired phones only (US5.9)

`GetCallLog` goes through the same hub: a connection without a known token is closed before it can ask. The test
`PhoneServerTests.Only_a_paired_phone_reads_the_call_log` proves it on the real HTTPS server.

### Provisional choices of work item 6

- Kept 90 days (ADR 0032), erased at start-up then every 24 hours.
- The "Calls" page is a page of the settings window, opened from the conversation window by a "Calls" button: the
  conversation window has no pages of its own.
- The app screen is read-only: lines are erased on the PC (a single hub message added, as the ADR says).
- A "Call" mode call on the PC (no phone) is not written: it is not a call with the phone.
- The length of a call is the talk time (from accepting to hanging up), not the ringing.
- No clickable link to the conversation: the start and length of the line give its period.

### Not done yet

The actions asked during the call and their answer (`CallRecord.Actions`) stay empty until work item 5; the length of a
call from Jarvis waits for work item 4, which makes the phone that accepted talk.
