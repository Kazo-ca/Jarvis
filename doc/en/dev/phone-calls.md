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

### Not done yet

The phone does not react to `Ring` yet (work item 3); Jarvis does not state the request on an accepted call yet (work
item 4).
