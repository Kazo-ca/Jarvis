# ADR 0029: the voice on the phone (completes 0005 and 0028)

## Status

Proposed on 2026-12-02 (work item `stage4/adr-0029-phone-voice`). Four questions asked to Benoit the same day;
the ADR is written on the recommendations (sections 1, 4, 3 and 6) while waiting for his answers. Points marked
"provisional" are application choices he may change.

- **Source:** Benoit's answer of 2026-12-02 (in French: "A & B in parallel"): the phone voice work item moves
  forward together with the pairing one. Stories US4.5 and US4.10 of the
  [design document](../plans/design.md).
- **Completes:** [ADR 0005](0005-assistant-state-machine-and-orb-contract.md) (one more activation source, and
  the turn knows where the voice comes from); [ADR 0028](0028-android-app-and-mobile-web-version.md), section 3,
  which left the format of the voice sent back to the phone to the voice work item, and section 5 (first native
  contracts).
- **Does not decide:** always-on listening on the phone (US4.9, waits for spike E10); the wake word on the
  phone; compressing the audio outside the local network (US4.11); the calls of stage 5.

## Context

The phone is a satellite (ADR 0028): it captures the voice and plays the answer, but transcription, the model
and synthesis stay on the PC. On the PC, a spoken turn goes through three slices that know nothing about the
phone: `Voice/Transcription` reads the PC microphone (`IMicrophoneSource`), `Conversation` answers,
`Voice/Speech` plays the voice on the PC output (`IAudioPlayback`). The state machine (ADR 0005) alone decides
when a turn starts, is cancelled or is interrupted.

The goal is to send a turn from the phone down this same path, without copying the end-of-speech detection or
the voice queue, and without the voice coming out of the wrong device (US4.10).

## Decision

### 1. The gesture: tap the orb

- Tapping the phone's orb does what a left click on the PC orb does (ADR 0027, section 1): at rest, Jarvis
  listens to the phone; while listening, listening is cancelled; while Jarvis thinks or speaks, it is
  interrupted and listens to the phone (US1.12).
- The end of the utterance is found by the PC, with the same detector as for its own microphone (Silero,
  otherwise the energy threshold, ADR 0006). The phone decides nothing: it sends sound while the PC listens.
- A text typed on the phone stays a typed turn (US4.6): written answer only, as on the PC.

### 2. The kernel: an activation and a turn that know where the voice comes from

- New source `ActivationSource.Phone`. `ActivationRequested` and `TurnStarted` get a `Device` property: the name
  of the paired device that listens and speaks (`IPairedPhones`), `null` for the PC.
- The transition table of ADR 0005 does not change for the other sources. `Phone` behaves like `Click`, with one
  difference (section 3).
- New kernel contract `IDeviceAudio` (`Kernel/Audio`): the microphone and the output of a device by its name,
  `null` when it is not reached. The link slice (`Features/Mobile/Link`) implements it; the voice slices receive
  it without knowing the phone (ADR 0002: they talk through the kernel).
  - `Voice/Transcription` reads `IDeviceAudio.MicrophoneOf(device)` when the turn has a device, otherwise the PC
    microphone. Same detector, same pre-roll, same Whisper, same guard against a silent microphone (3 s without
    sound: listening ends).
  - `Voice/Speech` plays the voice of the turn on `IDeviceAudio.PlaybackOf(device)` when the turn has a device.

### 3. The muted PC microphone does not block the phone

- Muting the microphone (US1.13) and the "microphone missing" fault concern the PC microphone. An activation
  from the phone is not refused because of them.
- Muting the PC microphone while a turn from the phone is listening does not cancel it.

### 4. Only the device that listened speaks (US4.10)

- The voice of a turn from the phone plays only on that phone. The PC stays silent and shows the state (orb,
  conversation); so do the other phones.
- The voice of a turn from the PC plays only on the PC. The phones show the state silently.
- **Provisional:** if the phone is no longer reached during the answer, the voice is lost, not played again on
  the PC; the written answer waits for it in the thread when it comes back.

### 5. The link: one stream up, one voice down

Messages added to the hub (`PhoneLinkContract`):

| Direction | Message | Role |
| --- | --- | --- |
| Phone → PC | `Activate` | The orb was tapped: the PC publishes `ActivationRequested(Phone)` with the phone's name. |
| PC → this phone | `ListenNow(turn)` | The state machine opened a turn that listens to this phone: it opens its microphone. |
| Phone → PC | `StreamUtterance(turn, stream)` | SignalR stream of a turn: signed 16-bit PCM, 16 kHz, mono, in blocks of about 100 ms. |
| PC → this phone | `StopListening(turn)` | Listening is over (end of utterance, nothing heard, cancelled): it closes its microphone. |
| PC → this phone | `PlayVoice(clip)` | A sentence to play; the phone's answer arrives once it is played (SignalR client result). |
| PC → this phone | `StopVoice` | Clean stop (US1.12): the sound stops and the queue is emptied. |

- The phone opens its microphone only on `ListenNow`: the state machine alone decides (a tap while listening
  cancels, it opens nothing).
- The PC accepts a stream only from the phone whose turn it is, and only while that turn listens.
- `PlayVoice` waits until the phone has played the sentence: the voice queue (one sentence synthesized ahead,
  ADR 0006) and the move to "idle" after the last sentence stay those of the PC.

### 6. The voice format: PCM

- The voice goes out as signed 16-bit PCM, mono, at the engine's rate (22,050 Hz for Piper, 24,000 for Kokoro),
  sentence by sentence. About 45 KB per second: no issue on the local network.
- Compression (Opus or other) is decided with use outside the home (US4.11).

### 7. The phone's native contracts

Two contracts in `Mobile.UI` (`Mobile/Native/`), following ADR 0028, section 5:

| Contract | Android (`Kazo.Jarvis.Mobile`) | Browser (`Mobile.UI`, JavaScript) | Simulated (`Kazo.Jarvis.Web`) |
| --- | --- | --- | --- |
| `IPhoneMicrophone` | `AudioRecord`, 16 kHz mono, `RECORD_AUDIO` permission asked on the first tap | `getUserMedia` and `AudioWorklet`, brought down to 16 kHz | A fixed sound; the end of the utterance comes from the simulated detector |
| `IPhoneSpeaker` | `AudioTrack` | Web Audio (`AudioContext`) | Records what is "played", for the tests |

- Each contract says whether it is available and why not. Microphone unavailable (permission refused, browser
  without `getUserMedia`, page over HTTP outside `localhost`): the orb stays visible, the tap is greyed out and
  the reason shows under the orb.
- **Provisional:** in the Web host, the `/mobile` page takes the simulated implementation (Playwright);
  `/mobile?native=browser` takes the browser one, for a manual try.

## Consequences

- A turn from the phone goes through the same transcription, the same conversation and the same voice queue as
  the PC: no rule is copied.
- The transition table grows by one source; the `ActivationRequested` and `TurnStarted` messages by one
  property, `null` everywhere else.
- The voice goes out uncompressed: to be revisited before use over VPN.
- None of this has run on a real phone: the check (microphone, speaker, delay) is done with Benoit.
