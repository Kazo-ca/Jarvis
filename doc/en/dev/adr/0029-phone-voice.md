# ADR 0029: the voice on the phone, recorded or in a live call (completes 0005, 0025 and 0028)

## Status

**Accepted** by Benoit on 2026-12-02 ("a", as it stands). Proposed the same day (work item `stage4/adr-0029-phone-voice`), from Benoit's answers of the same day to the
four questions of the work item and to two follow-ups (format of the recording, section 3; call mode, section 4).
Points marked "provisional" are application choices he may change.

- **Source:** Benoit's answers of 2026-12-02 to the four questions of the work item (in French): outside call
  mode, tapping starts recording; then a `send` button and a `cancel` button, and the mp3 file is sent to the
  server; for the rest he agrees with the recommendations; "don't forget the `Live call` mode". Then, to the
  follow-ups: "1. A" (WAV), and a `Phone` icon switches to a call mode, with the same options as the phone's native
  app (speaker, earpiece and Bluetooth); it is important to use the telecommunication mode so that Android Auto and
  other communication devices work; it must be choosable in the app's settings, in the audio source section. Stories US4.5 and
  US4.10; core of US5.1 and US5.2 of the [design document](../plans/design.md).
- **Completes:** [ADR 0005](0005-assistant-state-machine-and-orb-contract.md) (two inputs and one activation
  source more, the turn knows where the voice comes from); [ADR 0025](0025-task-agents-and-their-memories.md),
  section 12 (the "Call" mode started from the phone); [ADR 0028](0028-android-app-and-mobile-web-version.md),
  section 3 (format of the voice sent back to the phone) and section 5 (first native contracts).
- **Does not decide:** always-on listening (US4.9, waits for spike E10); the wake word on the phone; what is left
  of stage 5: Jarvis calling the phone (US5.3 to US5.5), the PIN during a call (US5.6), the call log (US5.8),
  screen off (US5.2); showing the call on the Android Auto screen (section 4); compression outside the local
  network (US4.11).

## Context

The phone is a satellite (ADR 0028): it captures the voice and plays the answer, but transcription, the model and
synthesis stay on the PC. On the PC, a spoken turn goes through three slices that know nothing about the phone:
`Voice/Transcription` reads the PC microphone (`IMicrophoneSource`) and finds the end of the utterance,
`Conversation` answers, `Voice/Speech` plays the voice on the PC output (`IAudioPlayback`). The state machine
(ADR 0005) alone decides when a turn starts, is cancelled or is interrupted.

Benoit wants two ways to speak from the phone: a recorded message, sent when he decides; and a live call, where
the conversation goes on without touching the screen at each sentence.

## Decision

### 1. Outside a call: record, then "Send" or "Cancel"

- Tapping the phone's orb starts recording **on the phone**. The PC knows nothing until something is sent: the PC
  orb stays idle.
- While recording, the screen shows the length and two buttons: **"Send"** and **"Cancel"**. "Cancel" throws the
  recording away. "Send" sends it to the PC as a file.
- The PC transcribes it with Whisper and answers as for a spoken request: the voice comes back on the phone
  (section 5) and the exchange is added to the thread.
- If Jarvis is thinking or speaking when the orb is tapped, it stops (US1.12), then recording starts.
- Sending while Jarvis is busy is refused, like a text (US4.6): the recording stays on the phone and "Send" can be
  tapped again.
- **Provisional:** recording stops by itself after 60 seconds and waits for "Send" or "Cancel".

### 2. In a call: the microphone follows the conversation

- The live call is the "Call" mode of ADR 0025, section 12, started from the phone: the agent keeps the hand from
  one turn to the next and Jarvis listens to what follows without touching the screen, until "goodbye".
- The phone's microphone opens at each listening and the sound goes **live** to the PC, which finds the end of the
  utterance with the same detector as for its own microphone (Silero, otherwise the energy threshold, ADR 0006).
- The microphone closes while Jarvis thinks and speaks, then opens again for the next sentence (otherwise the
  phone would hear itself).
- During the call, tapping the orb does what a left click on the PC orb does (ADR 0027, section 1): while
  listening, listening is cancelled; while Jarvis thinks or speaks, it is cut off and listens again.

### 3. The format of the recording: WAV

- A **WAV** file (Benoit's answer), signed 16-bit PCM, 16 kHz, mono: about 32 KB per
  second, nothing to encode on the phone nor to decode on the PC, the format of Whisper and of the live call.
- Neither Android nor browsers have a built-in MP3 encoder. MP3 would need an encoder added to the app and to the
  web page, and a decoder on the PC. Compression is decided with use over VPN (US4.11).
- The PC refuses a file that is not this WAV, or longer than 2 minutes (provisional).

### 4. The call mode

- A **"Phone"** icon on the phone screen switches to call mode; Jarvis listens at once. A **"Hang up"** button ends
  it, like "goodbye".
- During the call, the screen offers the same outputs as Android's Phone app: **speaker**, **earpiece** and
  **Bluetooth** (greyed out when no Bluetooth device is connected).
- On Android, the call uses the **telecommunication audio mode** (`MODE_IN_COMMUNICATION`, `VOICE_COMMUNICATION`
  microphone with the phone's echo cancellation, `USAGE_VOICE_COMMUNICATION` output): the sound goes through the
  earpiece, the speaker or Bluetooth like a call, which makes it work with the car and other communication devices.
  Outside a call, the recorded message and its answer stay in media mode.
- The app's settings have an **"Audio source"** section: the audio mode of the call (telecommunication by default,
  or media) and the output the call starts on (earpiece by default, speaker, or Bluetooth when connected).
- **Provisional:** showing Jarvis as a call on the Android Auto screen also needs the call declared to Android
  (self-managed call service, `ConnectionService`). It will be a following work item, checked in Benoit's car.
- A call started from the phone listens and speaks on that phone, from one turn to the next. A call started on
  the PC ("Call" button of the conversation window) stays on the PC.
- The phone shows whether a call is going on (US5.7), whether it comes from it or from the PC.
- **Provisional:** Jarvis says no greeting when it picks up (US5.1): it listens at once. The greeting comes with
  stage 5.

### 5. Only the device that listened speaks (US4.10)

- The voice of a turn from the phone, recorded or in a call, plays only on that phone. The PC stays silent and
  shows the state (orb, conversation); so do the other phones.
- The voice of a turn from the PC plays only on the PC. The phones show the state silently.
- **Provisional:** if the phone is no longer reached during the answer, the voice is lost, not played again on the
  PC; the written answer waits for it in the thread.
- The voice goes out as signed **16-bit PCM**, mono, at the engine's rate (22,050 Hz for Piper, 24,000 for Kokoro),
  sentence by sentence (Benoit's answer to question 4).

### 6. The muted PC microphone does not block the phone

- Muting the microphone (US1.13) and the "microphone missing" fault concern the PC microphone. A recording sent
  or a listening from the phone is not refused because of them (Benoit's answer to question 3).
- Muting the PC microphone while the phone is listened to does not cancel it.

### 7. The kernel

- `ActivationRequested` and `TurnStarted` get a `Device` property: the name of the paired device that listens and
  speaks (`IPairedPhones`), `null` for the PC. New source `ActivationSource.Phone` (a tap during the call); the
  `Call` activations that follow a phone turn carry its name.
- New input `RecordingSubmitted` (the samples and the device): at rest, it opens a spoken turn whose `TurnStarted`
  carries the recording; ignored otherwise. Transcription then listens to no microphone: it publishes
  `UtteranceEnded` and transcribes the recording.
- New input `StopRequested`: while listening, cancels it; while Jarvis thinks or speaks, interrupts it (US1.12)
  without opening a listening; ignored at rest.
- Messages `CallStartRequested` (with the device), `CallEndRequested` and `CallStateChanged` (call going on, and on
  which device): the link slice asks, the conversation slice holds the "Call" mode and says what becomes of it.
  No slice references another (ADR 0002).
- New contract `IDeviceAudio` (`Kernel/Audio`): the microphone and the output of a device by its name, `null` when
  it is not reached. The link slice implements it; `Voice/Transcription` reads the microphone of the turn's
  device, `Voice/Speech` plays on its output.

### 8. The link

Messages added to the hub (`PhoneLinkContract`):

| Direction | Message | Role |
| --- | --- | --- |
| Phone → PC | `SubmitRecording(stream)` | The WAV file, in blocks of a SignalR stream. Returns `true` if the PC took it. |
| Phone → PC | `Stop` | Stops Jarvis (section 1). |
| Phone → PC | `StartCall`, `EndCall` | Starts or ends the live call (section 4). |
| Phone → PC | `Activate` | Tapping the orb during the call (section 2). |
| PC → this phone | `ListenNow(turn)` | A turn listens to this phone: it opens its microphone and sends `StreamUtterance`. |
| Phone → PC | `StreamUtterance(turn, stream)` | The live sound: signed 16-bit PCM, 16 kHz, mono, blocks of about 100 ms. Accepted only from the phone whose turn it is, while it listens. |
| PC → this phone | `StopListening(turn)` | Listening is over: it closes its microphone. |
| PC → this phone | `PlayVoice(sentence)` | A sentence to play; the phone's answer arrives once it is played (SignalR client result), so the PC voice queue keeps its pace. |
| PC → this phone | `StopVoice` | Clean stop (US1.12). |
| PC → phones | `CallChanged` | The call starts or ends. |

### 9. The phone's native contracts

Two contracts in `Mobile.UI` (`Mobile/Native/`), following ADR 0028, section 5:

| Contract | Android (`Kazo.Jarvis.Mobile`) | Browser (`Mobile.UI`, JavaScript) | Simulated (`Kazo.Jarvis.Web`) |
| --- | --- | --- | --- |
| `IPhoneMicrophone` | `AudioRecord`, 16 kHz mono, `RECORD_AUDIO` permission asked on the first tap | `getUserMedia` and Web Audio, brought down to 16 kHz | A fixed sound; the simulated detector says when it "speaks" |
| `IPhoneSpeaker` | `AudioTrack` | Web Audio (`AudioContext`) | Counts what is "played", for the tests |
| `IPhoneCallAudio` | `AudioManager`: telecommunication mode, output choice (`setCommunicationDevice`, otherwise speakerphone and Bluetooth SCO before Android 12) | Unavailable: the browser does not choose the output | Keeps the chosen output, for the tests |
| `IPhoneSettings` | Android preferences | Memory of the page | Memory |

- The same microphone serves recording and calls: it gives 16 kHz PCM blocks; the phone makes a WAV of them or
  sends them live. In call mode, Android opens the microphone and the output in telecommunication mode.
- Each contract says whether it is available and why not. Microphone unavailable (permission refused, browser
  without `getUserMedia`, page over HTTP outside `localhost`): the orb stays visible, tapping and calling are greyed
  out and the reason shows under the orb.
- **Provisional:** in the Web host, `/mobile` takes the simulated implementation (Playwright);
  `/mobile?native=browser` the browser one, for a manual try.

## Consequences

- A turn from the phone goes through the same transcription, the same conversation and the same voice queue as
  the PC; in a call, through the same end-of-utterance detection and the same "Call" mode. No rule is copied.
- The state machine grows by two inputs and one source; `ActivationRequested` and `TurnStarted` by one property,
  `null` everywhere else.
- The recording and the voice go out uncompressed: to be revisited before use over VPN.
- Part of US5.1, US5.2 and US5.7 is done in stage 4; stage 5 keeps the rest.
- None of this has run on a real phone: the check (microphone, speaker, delay, call) is done with Benoit.
