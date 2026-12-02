# The Android app and its web version

Work item `stage4/1-mobile-skeleton`. Decision: [ADR 0028](adr/0028-android-app-and-mobile-web-version.md).
Stories: US4.4, US4.6 and US4.12 of the [design document](plans/design.md#stage-4-android-mobile-app), in part.

This first work item sets up the phone projects and the link to the PC: the phone shows the PC's orb, sends a text,
receives the written answer and says whether it reaches the PC. Nothing native yet: voice, notifications, pairing
and the foreground service come with the next work items.

## What is built

```
Phone (Kazo.Jarvis.Mobile.UI)                              PC
PhoneHome ── IPcLink ── SignalRPcLink ══ SignalR ══► PhoneLinkHub (Kazo.Jarvis.Mobile.Server)
   │  orb (Orb component of Features)                       │  token checked (IPairedPhones)
   │  thread of exchanges, text field                       ▼
   │                                                   PhoneLinkDesk (Features/Mobile/Link)
   │                                                        │  AssistantStateChanged ─► phone orb
   │                                                        │  TurnAnswered ─► phone exchange
   │                                                        │  phone text ─► TextSubmitted
```

| Project | Content |
| --- | --- |
| `Kazo.Jarvis.Mobile.UI` | `Mobile/Link` (`IPcLink`, `SignalRPcLink`, `PcLinkOptions`), `Mobile/Home` (`PhoneHome`), `Mobile/Texts` (`DeviceLanguage`) |
| `Kazo.Jarvis.Mobile.Server` | `PhoneLinkHub`, `PhoneLinkBroadcast`, `AddJarvisPhoneLinkServer`, `MapJarvisPhoneLink` |
| `Kazo.Jarvis.Mobile` | MAUI Blazor Hybrid host for Android: one `BlazorWebView` showing `PhoneHome` |
| `Kazo.Jarvis.Features` | Slice `Mobile/Link`: `PhoneLinkDesk` |
| `Kazo.Jarvis.Kernel` | `PhoneLink/PhoneLinkContract` (path, methods, `PhoneOrbState`, `PhoneExchange`, `PhoneSnapshot`), `PhoneLink/IPairedPhones`, message `TurnAnswered` |

## Deviation from ADR 0028

The ADR says the hub is a `Features` slice (section 3). The slice exists (`Features/Mobile/Link`), but the SignalR
class `PhoneLinkHub` lives in a small separate project, `Kazo.Jarvis.Mobile.Server`. Reason: the hub depends on
ASP.NET Core (`Microsoft.AspNetCore.App`), and the phone references `Features` for its display components; Android
cannot load a library that depends on ASP.NET Core. The slice keeps everything that is not network; the hub project
only carries.

## New kernel message: `TurnAnswered`

No message carried the written answer of a turn (`TurnRecorded` carries only the user's words, on purpose).
`ConversationEngine` now publishes `TurnAnswered` when an answer is complete, for spoken and typed requests. It is for
showing only: the answer may quote a text from outside, so nobody takes it as an instruction (ADR 0009, principle 2).

## The web version

The Web test host serves the phone under `/mobile` (page `Components/Pages/Mobile.razor`). The `SignalRPcLink` of
that page reaches the hub of the same host with the token of the simulated phone (`SimulatedPairedPhones`): the real
link is tested. To see it: `dotnet run --project src/Kazo.Jarvis.Web`, then http://localhost:5180/mobile in a
browser narrowed to phone size.

Playwright tests: `MobileTests` (412 × 915 window, touch): the phone reaches the PC and shows the orb; a text gets
its written answer; the phone orb follows the PC and a spoken request on the PC shows on the phone. Unit tests:
`PhoneLinkDeskTests`, and `PhoneDisplayComponentsTests` for the rule of ADR 0028, section 1 (allowed display
components: `Orb`, `OrbLight`, `OrbHighQuality`).

## The APK

`Kazo.Jarvis.Mobile` is not in `Kazo.Jarvis.slnx`. The CI job "Build the Android app" installs the `maui-android`
workload, builds the debug APK and keeps it as the `kazo-jarvis-android-debug` artifact (14 days). On the PC:
`dotnet workload install maui-android`, then `dotnet build src/Kazo.Jarvis.Mobile -c Debug`, or Visual Studio with
the MAUI workload.

To try the APK without pairing: run the Web test host on the PC, then the app in the Android emulator, which reaches
the PC at `10.0.2.2`.

## Provisional choices of this work item

1. PC address and token read from the Android preferences (`pc.address`, `pc.token`), by default
   `http://10.0.2.2:5180` and the simulated phone's token, until pairing by QR code (US4.2).
2. Cleartext HTTP allowed on Android (`usesCleartextTraffic`) until HTTPS at pairing.
3. App identity: `ca.kazo.jarvis`, title "Jarvis", provisional icon.
4. Phone orb in the light version, still when idle (battery).
5. Phone texts in the device language (French, otherwise English); in the Web host, the language of the simulated PC.
6. The PC keeps the last 20 exchanges for a phone that connects; stored history comes later.
7. A new attempt every 3 seconds, forever, when the PC does not answer; the text being typed stays in the field.
8. A pending request counts as one decision on the phone orb.
9. The PC server open to the local network (second Kestrel listener, closed by default) is **not yet** in the Windows
   host: it comes with pairing.

## Checks on a real phone

Nothing ran on Android: the agent's container has no Android SDK. To check with Benoit: the CI APK installs, the app
starts, the orb shows and animates, the link reaches the Web test host from the emulator.

## Work item 3: the voice on the phone

Work item `stage4/3-phone-voice`. Decision: [ADR 0029](adr/0029-phone-voice.md). Stories: US4.5 and US4.10, core
of US5.1, US5.2 and US5.7.

- **Recorded message.** Tapping the orb records on the phone; "Send" sends a WAV (16-bit PCM, 16 kHz, mono) to the
  PC through a SignalR stream, "Cancel" throws it away. The PC transcribes it and answers as for a spoken request.
- **Live call.** The "Phone" icon starts the "Call" mode on this phone: the PC sends `ListenNow` at each listening,
  the phone opens its microphone and sends the sound live (`StreamUtterance`), the PC finds the end of the sentence
  with its detector, then `StopListening`. "Hang up" ends the call. During the call, the screen offers earpiece,
  speaker and Bluetooth.
- **Only the device that listened speaks.** The voice of a phone turn goes out sentence by sentence as 16-bit PCM
  (`PlayVoice`); the PC stays silent.
- **"Audio source" settings** (gear): audio mode of the call (telecommunication by default, or media) and the
  starting output (earpiece by default).

| Where | What |
| --- | --- |
| Kernel | `ActivationRequested.Device`, `TurnStarted.Device` and `.Recording`, `ActivationSource.Phone`, inputs `RecordingSubmitted` and `StopRequested`, messages `CallStartRequested`, `CallEndRequested`, `CallStateChanged`, contract `Audio/IDeviceAudio`, `PhoneWav`, `PhonePcm`, `PhoneVoiceClip`, `PhoneCallState` |
| `Features` | `Mobile/Link/PhoneVoiceDesk` (microphone and output of each phone, `IDeviceAudio`), `Conversation/Dialogue/CallDesk`; `UtteranceListener` reads the microphone of the turn's device or the recording; `SpeechPlayer` plays on the output of the turn's device |
| `Mobile.Server` | Hub methods (`SubmitRecording`, `StreamUtterance`, `StartCall`, `EndCall`, `Activate`, `Stop`, `VoicePlayed`), `PhoneConnections`, `PhoneVoiceChannel` |
| `Mobile.UI` | `Mobile/Native` contracts (`IPhoneMicrophone`, `IPhoneSpeaker`, `IPhoneCallAudio`, `IPhoneSettings`) and their browser version (`phone-audio.js`), `Mobile/Voice/PhoneRecording`, `Mobile/Settings/PhoneSettings` |
| `Mobile` (Android) | `Platforms/Android/Audio`: `AudioRecord`, `AudioTrack`, `AudioManager` (`MODE_IN_COMMUNICATION`, `setCommunicationDevice`, otherwise speakerphone and Bluetooth SCO before Android 12), preferences |
| `Web` | `SimulatedPhoneAudio` (simulated microphone, speaker and outputs); `/mobile?native=browser` takes the browser's real microphone |

Playwright tests (`MobileTests`): a message recorded then sent gets its answer, played on the phone and not on the
PC; "Cancel" sends nothing; the "Phone" icon starts a call that listens to the phone and answers without touching
the screen, the outputs can be chosen, "Hang up" ends it; the "Audio source" choices are kept. Unit tests:
`PhoneTurnTransitionsTests`, `PhoneWavTests`, `PhoneVoiceDeskTests`, `CallDeskTests`, `SpeechPlayerDeviceTests`,
and two cases of `UtteranceListenerTests`.

### Provisional choices of work item 3

1. Recording stops by itself after 60 seconds; the PC refuses more than 2 minutes.
2. A phone lost during the answer loses the voice; it is not played again on the PC.
3. Jarvis says no greeting when it picks up: it listens at once.
4. A message sent while Jarvis is busy is refused; the recording stays and "Send" can be tapped again.
5. The phone waits for the end of each sentence before the PC sends the next one (the sentence's length plus
   10 seconds at most).
6. In the browser, the output of the call cannot be chosen (the browser does not allow it): the buttons are greyed
   out.
7. The call is not declared to Android yet (`ConnectionService`): it does not show on the Android Auto screen. It is
   a following work item.

### Checks on a real phone (work item 3)

Nothing has run on Android. To check with Benoit: the microphone permission, a recorded message and its answer in
the phone's speaker, the delay, a call on earpiece, speaker and Bluetooth, echo during the call, and the sound in
the car over Bluetooth (without the Android Auto screen).
