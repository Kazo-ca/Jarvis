# The Android app and its web version

Work items `stage4/1-mobile-skeleton` and `stage4/2-pairing`. Decision: [ADR 0028](adr/0028-android-app-and-mobile-web-version.md).
Stories: US4.1 to US4.3 (pairing), US4.4, US4.6 and US4.12 of the
[design document](plans/design.md#stage-4-android-mobile-app), in part.

This first work item sets up the phone projects and the link to the PC: the phone shows the PC's orb, sends a text,
receives the written answer and says whether it reaches the PC. Nothing native yet: voice, notifications and the
foreground service come with the next work items. The second work item adds pairing by QR code and the PC server
open to the local network (section "Pairing").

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
| `Kazo.Jarvis.Mobile.UI` | `PhoneApp` (pairing screen or home), `Mobile/Link` (`IPcLink`, `SignalRPcLink`, `PinnedCertificate`), `Mobile/Home` (`PhoneHome`), `Mobile/Pairing` (`PhonePairingScreen`, `PcPairingClient`), `Mobile/Native` (`NativeAvailability`, `IPairedPcStore`, `IQrScanner`, `IDeviceName`), `Mobile/Texts` (`DeviceLanguage`) |
| `Kazo.Jarvis.Mobile.Server` | `PhoneLinkHub`, `PhoneLinkBroadcast`, `PhoneConnections`, `PhonePairingEndpoint`, `PhoneServer` (the server of the Windows host), `PhoneServerCertificate`, `PhoneNetwork` |
| `Kazo.Jarvis.Mobile` | MAUI Blazor Hybrid host for Android: one `BlazorWebView` showing `PhoneApp`; `SecurePairedPcStore`, `MauiDeviceName`, `GoogleQrScanner` |
| `Kazo.Jarvis.Features` | Slices `Mobile/Link` (`PhoneLinkDesk`) and `Mobile/Pairing` (`PhoneRegistry`, `PhonePairing`, "Phones" page) |
| `Kazo.Jarvis.Kernel` | `PhoneLink/PhoneLinkContract`, `PhoneLink/PhonePairingContract`, `PhoneLink/IPairedPhones`, `PhoneLink/IPhoneServer`, `PhoneLink/PhoneServerOptions`, message `TurnAnswered` |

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
that page reaches the hub of the same host with the token of the simulated phone (`SimulatedPhone`, added to the real
registry at start): the real link is tested. `/mobile?paired=false` opens the pairing screen; pairing goes through the
real pairing request of the same host, over HTTP (the HTTPS server is tested on its own). To see it: `dotnet run --project src/Kazo.Jarvis.Web`, then http://localhost:5180/mobile in a
browser narrowed to phone size.

Playwright tests: `MobileTests` (412 × 915 window, touch): the phone reaches the PC and shows the orb; a text gets
its written answer; the phone orb follows the PC and a spoken request on the PC shows on the phone. Unit tests:
`PhoneLinkDeskTests`, and `PhoneDisplayComponentsTests` for the rule of ADR 0028, section 1 (allowed display
components: `Orb`, `OrbLight`, `OrbHighQuality`).

## Pairing (work item 2)

```
PC: Settings › Phones                                     Phone: pairing screen
[x] Open the server ──► PhoneServer (Windows)             Scan the QR code (Android) ─┐
    HTTPS, certificate from the vault, LAN and VPN        or typed address + code ────┤
[Pair a phone] ──► QR code:                                                           ▼
    addresses, 6-digit code (5 min), fingerprint ──► POST /phone-pair (code, phone name)
                                                       certificate checked by its fingerprint
PhoneRegistry: SHA-256 of the token in the vault ◄── token of this phone ─► secure storage
List of phones, "Revoke" ──► links closed at once (PhoneConnections)
```

- **PC server** (`PhoneServer`, Windows host): a second Kestrel, separate from the local hook server, **closed by
  default** (`Mobile.Server.Open`), port 47822, configurable. When open it listens on every address of the PC but
  cuts any connection that does not come from the local network, a VPN (100.64.0.0/10, local IPv6 addresses) or the
  PC itself (`PhoneNetwork`). It serves only the hub and the pairing request. A port already taken is told on the
  page, it does not stop Jarvis.
- **Certificate**: made by Jarvis the first time the server opens (ECDSA P-256, 20 years), kept in the vault
  (`Mobile.ServerCertificate`). The phone trusts only the certificate whose SHA-256 it received, for HTTP and for the
  WebSocket (`PinnedCertificate`). An address typed without QR code keeps the certificate seen at the first request.
- **Tokens**: one per phone, drawn at pairing and sent once. The PC keeps only its SHA-256 in the vault
  (`Mobile.Phone.<id>`), compared in fixed time; the list (name, date, last seen) is in `config.json`
  (`Mobile.Phones`). Last seen is written at most once an hour.
- **Code**: 6 digits, valid 5 minutes, one phone, dead after 5 wrong attempts. The pairing request never tells
  whether a code is in force.
- **Revocation** (US4.3): the token opens nothing any more and the open links of that phone close at once.
- **Phone**: `PhoneApp` shows the pairing screen while no PC is kept, then the home screen; the link follows a PC
  paired or forgotten without a restart. The "Change PC" button of the home screen forgets the PC (after a revocation).
- **Native functions**: `IPairedPcStore` (Android: `SecureStorage`; Web: circuit memory), `IQrScanner` (Android: the
  code scanner of Google Play services, no camera permission for the app; Web: unavailable, button greyed with its
  reason), `IDeviceName` (Android: device name).

Tests: `PhonePairingTests` (registry and code), `PhoneServerTests` (real HTTPS server on the machine: closed by
default, kept certificate, pairing, wrong code, wrong certificate refused before the code is sent, revocation,
address filter, port taken), `PcPairingClientTests` (typed address), and Playwright `PhonePairingTests` ("Phones"
page and the phone in a phone-sized window: pairing, revocation, wrong code, greyed scan button).

## The APK

`Kazo.Jarvis.Mobile` is not in `Kazo.Jarvis.slnx`. The CI job "Build the Android app" installs the `maui-android`
workload, builds the debug APK and keeps it as the `kazo-jarvis-android-debug` artifact (14 days). On the PC:
`dotnet workload install maui-android`, then `dotnet build src/Kazo.Jarvis.Mobile -c Debug`, or Visual Studio with
the MAUI workload.

To try the APK with the Web test host: run it on the PC, open its "Phones" page, tick "Open", ask for a code, then in
the Android emulator type the address `http://10.0.2.2:5180` and the code. Cleartext HTTP is allowed in the debug
APK only.

## Provisional choices of this work item

1. ~~PC address and token in the Android preferences~~: replaced by pairing (work item 2).
2. ~~Cleartext HTTP allowed on Android~~: debug APK only since work item 2.
3. App identity: `ca.kazo.jarvis`, title "Jarvis", provisional icon.
4. Phone orb in the light version, still when idle (battery).
5. Phone texts in the device language (French, otherwise English); in the Web host, the language of the simulated PC.
6. The PC keeps the last 20 exchanges for a phone that connects; stored history comes later.
7. A new attempt every 3 seconds, forever, when the PC does not answer; the text being typed stays in the field.
8. A pending request counts as one decision on the phone orb.
9. ~~The PC server is not yet in the Windows host~~: done in work item 2.

## Provisional choices of work item 2

1. Port 47822 by default (next to the local server, 47821).
2. ECDSA P-256 certificate valid 20 years; an unreadable certificate is replaced, and the phones must then be paired
   again.
3. Allowed ranges: 10/8, 172.16/12, 192.168/16, 169.254/16, 100.64/10 (Tailscale and other VPNs), fe80::/10,
   fc00::/7 and the PC itself. A connection from elsewhere is cut without an answer.
4. 6-digit code, 5 minutes, 5 attempts.
5. The phone name comes from the device (60 characters at most); the PC name is its machine name.
6. An address typed without `https://` takes HTTPS and port 47822; without QR code, the first certificate seen is kept.
7. "Change PC" forgets the PC without confirmation.
8. QR code read by the Google Play services scanner (`Xamarin.GooglePlayServices.Code.Scanner`); without Google Play,
   pairing is typed.

## Checks on a real phone

Nothing ran on Android or Windows: the agent's container has neither the Android SDK nor Windows. To check with
Benoit: the CI APK installs, the app starts on the pairing screen, the QR scanner opens and reads the code of the
"Phones" page of the Windows host, the Windows firewall lets port 47822 through (a prompt may show the first time the
server opens), the phone reaches the PC over HTTPS on Wi-Fi then through the VPN, and a revocation cuts it at once.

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
| `Features` | `Mobile/Link/PhoneVoiceDesk` (microphone and output of each phone, `IDeviceAudio`; the PC's `PhoneServer` gives it the way to the phones through `Attach` when it opens), `Conversation/Dialogue/CallDesk`; `UtteranceListener` reads the microphone of the turn's device or the recording; `SpeechPlayer` plays on the output of the turn's device |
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

## Work item 4: the call declared to Android (Android Auto)

Work item `stage4/4-android-auto`. Decision: [ADR 0029](adr/0029-phone-voice.md), section 4 (provisional point
"showing the call on the Android Auto screen").

In telecommunication mode, the call of Jarvis is declared to Android as a self-managed call: a "Jarvis" phone
account and a `ConnectionService`. Android then routes the sound as for a phone call, and the car (Android Auto), a
Bluetooth headset and the other communication devices see it, take the sound and can hang up.

- `Platforms/Android/Telecom`: `JarvisCalls` (account, call placed, wait for the connection, 5 seconds at most),
  `JarvisConnectionService` (service called by Android), `JarvisConnection` (the call as Android sees it: hung up
  elsewhere, route of the sound).
- `AndroidCallAudio` goes through the connection when the call is declared (routes and choice of the output through
  `CallAudioState`), otherwise through `AudioManager` as in work item 3. Android refuses a self-managed call before
  Android 8, during another call, or without a telephony service: the call then goes on with the audio mode alone.
- The `IPhoneCallAudio` contract gets two events: `EndedOutside` (the car, a headset or Android hung up: the screen
  hangs up with the PC too) and `OutputsChanged` (a Bluetooth device comes or goes).
- Permission `MANAGE_OWN_CALLS` (granted at install).
- **Logs:** every decision is written (`Telecom:` and `Call audio:` in the log): Android version, call declared or
  not and why, output chosen, call state, route of the sound, who hung up.

Playwright test: the car takes the sound (the output moves to Bluetooth), then hangs up, and the call ends on the PC
too (test buttons of the Web host's `/mobile` page).

### Provisional choices of work item 4

1. The call is always declared in telecommunication mode, with no setting to turn it off; media mode does not
   declare it.
2. The "number" shown is `sip:jarvis`, the caller name "Jarvis".
3. A wired headset counts as the earpiece, as in Android's Phone app.
4. The call was not tied to the kept service; it is since work item 5 (`microphone` type during the call).

### Checks on a real phone (work item 4)

In the car: the call of Jarvis shows on the Android Auto screen and in Bluetooth, the sound goes through the car, the
car's button hangs up and the PC sees it. Outside the car: a Bluetooth headset takes the call, its button hangs up; a
real incoming call during the call of Jarvis. Look for `Telecom:` in the log.

## Work item 5: the kept service and the notifications

Work item `stage4/5-phone-notifications`. Decision: [ADR 0030](adr/0030-phone-service-and-notifications.md).

**PC side**

- `IUserActivity` (`Kernel/Desktop`): the time since the last activity at the PC. The Windows host reads it from
  Windows (`GetLastInputInfo`, `SystemUserActivity`); the Web host simulates it ("Leave the PC" button of the home
  page).
- `PhoneNoticeDesk` (`Features/Mobile/Link`): follows the open request (`IOpenConfirmations`) and the announcements
  (`AnnouncementToSay`), counts a turn started at the PC as activity (not a turn of the phone, nor an announcement),
  and sends `Notify` to the phones once the PC has been idle for the delay; a closed request goes out as `Withdraw`.
  It checks every 15 seconds.
- The delay is set on the "Phones" page of the PC (section `Mobile.Notifications` of `config.json`, 5 minutes by
  default, 0 notifies at once).
- The hub gains `AnswerConfirmation(id, approved, inApp)`; the snapshot carries the open request.
- **Logs:** `Phone notices:` (request opened, waiting with the idle time and the delay, sent, withdrawn, announcement
  too old, answer from a phone and whether the PC took it).

**Phone side**

- `IPcLink` gains `OpenRequest` and `AnswerConfirmationAsync`; `SignalRPcLink` shows and removes the notifications,
  and sends "Approve" or "Refuse" pressed in a notification to the PC.
- `IPhoneNotifications`: Android (`AndroidPhoneNotifications`, three channels: link, requests, announcements; buttons
  through `NoticeActionReceiver`), browser (none), simulated (the `/mobile` page of the Web host, with the buttons).
- The home screen shows the open request with "Approve" and "Refuse"; the settings screen says when notifications are
  refused.
- Android: `JarvisLinkService`, a foreground service started by `MainActivity`, with the permanent notification
  ("Connected to <PC>", "PC unreachable, trying again…", "Not paired") and "Quit". The link is a singleton that
  belongs to the service, no longer to the screen. Permissions `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_SPECIAL_USE`,
  `FOREGROUND_SERVICE_MICROPHONE`, `POST_NOTIFICATIONS` (asked at first launch on Android 13 and later).
- **Logs:** `Notices:` (link), `Notifications:` (Android), `Kept service:` (service), with the identity of each
  request, to follow it from the PC to the phone and back.

Playwright tests: a request typed on the phone waits while the PC is in use (the app shows it, no notification),
goes to the phone when the user leaves the PC, and is approved from the notification; a critical request has only
"Refuse" in the notification and is approved in the open app.

### Deviations from ADR 0030

1. Two channels in the log rather than one: `phone` (the notification, enough for "Sensitive") and `phone-app` (the
   open app, a strong channel that also approves "Critical"). The decision point checks the channel itself, as for
   the voice (ADR 0023, section 4); a single `phone` channel would have made it trust the confirmation slice.
2. `AnswerConfirmation` carries a third argument, `inApp`.
3. No `IPhoneLinkService` contract: only Android has a service, started by `MainActivity`; the browser and the
   simulated host need none.

### Provisional choices of work item 5

1. The notification of a critical request carries "Refuse" (refusing needs no strong channel); "Approve" is not there.
2. The phone screen shows the open request as soon as it opens, even while the PC is in use: the badge of the orb
   changes and the phone reads the snapshot again. Only the notification waits for the PC to be idle.
3. Every closed request goes out as `Withdraw` to every phone, notified or not, so the app's screen removes it too.
4. A text typed on the phone is taken as a turn of the phone when a turn with the same text starts within 10 seconds.
5. A notification button pressed after Android killed the app is lost (log `Jarvis.Notices`): the request stays open
   on the PC and in the app.
6. "Quit" closes the link, removes the notifications and ends the process of the app.
7. The texts of the Android notifications are in French or English, in the language of the phone.

### Checks on a real phone (work item 5)

The service holds for hours with the screen off and after Wi-Fi is lost and back; Android does not kill it
(especially on phones with aggressive battery saving); the permanent notification says the state of the link;
"Quit" closes everything. A request arrives with the screen off after 5 minutes without activity at the PC;
"Approve" asks to unlock; "Refuse" works locked; a critical request opens the app. The microphone stays open with the
screen off during a call (`microphone` type). Look for `Kept service:`, `Notifications:` and `Notices:` in the
phone's log, `Phone notices:` in the PC's. Measure the battery over a day.

## Diagnostics: the logs (work item `stage4/x-diagnostics`)

Nothing of stage 4 has run on a real phone or on Windows yet. This work item adds no feature: it makes a failed try
say why. A token and a pairing code are never written, on the PC or on the phone; certificate fingerprints are (they
are not secret).

### Where to read

| Where | What |
| --- | --- |
| PC: `%USERPROFILE%\.kazo\jarvis\logs\jarvis-YYYY-MM-DD.log` | The phone server, each connection and its TLS, the pairing, the hub, the voice, **and the lines of the phone** (prefix `[phone <name>]`) as soon as the link is open |
| Phone: gear icon › "Diagnostic log", or the button of the same name at the bottom of the pairing screen | The last 300 lines, the state of the link, the address and the fingerprint of the PC; "Share" sends the whole journal (mail, Drive…) |
| Phone plugged in USB: `adb logcat -s Jarvis` | The same lines live, in Debug and in Release, with what Android says around them |

The journal of the phone (`Mobile/Diagnostics/PhoneJournal`) keeps 2,000 lines in memory and a file of 1 MB at most
(plus the previous one) in the data of the app: an error nobody caught is written there before the app stops, and is
read at the next opening. The link sends the lines to the PC every two seconds (`ReportLog`), including those from
before the connection: one file, the PC's, then tells both sides. The time of each phone line is the phone's.

### Reading a failed try

| What shows | What it means |
| --- | --- |
| PC: no line "The phone server listens on port …" | The server is closed ("Open" box of the "Phones" page), or a line says why it could not open (port taken, certificate) |
| PC: "listens", but no line "Connection … from …" during the try | The phone does not get to Jarvis: wrong address, phone on another network (mobile data, guest Wi-Fi), or the **Windows firewall**. The phone writes "no answer from this address" on its side |
| Phone: "the PC answers but nothing listens on this port" | The PC is reached, the port is closed: server closed, or wrong port |
| PC: "Connection … closed after TLS without asking anything"; phone: "certificate REFUSED: the PC showed … paired with …" | The certificate of the PC is not the one of the pairing (certificate made again, or another PC at this address): pair again |
| PC: "A caller from … was cut" | The address is neither on the local network nor on a VPN (`PhoneNetwork`) |
| PC: "The pairing of « … » was refused: …" | The reason is given: wrong code and number of the try, expired code, no code in force |
| PC: "A phone link from … was refused: its token is unknown"; phone: "closed by the PC" at each connection | Phone revoked, or paired with another PC: "Change PC", then pair |
| Phone: "The microphone permission is refused" | Permission refused; after two refusals Android no longer asks, it is given in the settings of the app |
| Phone: "The microphone is closed … SILENCE" or "NOTHING was read" | The microphone opens but gives no sound: muted, held by another app, or blocked by Android |
| PC: "The microphone stream of … ended … : 0 bytes kept, N dropped" | The sound arrives, but for another turn than the one that listens |
| Phone: "Sentence … plays: usage …, routed to …, volume 0 of …" | The sentence plays, nobody hears it: volume at zero, or an output that is not the expected one (the line names the device) |
| PC: "the phone never said it was played" | The phone did not answer after a sentence: its journal says what the speaker did |
| Phone: "The code scanner failed: …" | No Google Play services, or the scanner module still being fetched: type the address and the code |
| Phone: line `CRT App: An error nobody caught …` | A crash, with its stack |

### What was fixed on the way

1. **An error specific to Android stopped the retries for good.** The link only caught a list of .NET errors; an error
   of another type (Android has its own) escaped `TryConnectAsync` and the phone never tried again. Any error now
   starts a new attempt; the pairing does the same.
2. **A refused certificate is recognised by the check itself** (`PinnedCertificate.Refused`), no longer by the shape
   of the error, which changes from one platform to another.
3. **One TLS stack.** The pairing request and the SignalR negotiation go through `SocketsHttpHandler`, like the
   WebSocket of the link (.NET's TLS), instead of Android's stack, which also checks the host name, while the
   certificate of the PC names none. Connection timeout: 8 seconds.
4. **A sentence that does not play no longer waits.** Any error of the speaker answers "not played" to the PC, instead
   of leaving it waiting for the length of the sentence plus 10 seconds; a track that does not advance is given up
   after the length of the sentence plus 3 seconds; a badly created `AudioTrack` or a refused write are said.
5. **A microphone Android creates without recording** (held by another app) is told "unavailable" instead of giving
   silence; any error while opening the microphone warns the PC, which stops listening.
6. **What the hub starts without waiting** (`ListenNow`, `PlayVoice`) goes through a guard that writes the error.
7. **The PC server** writes any error while opening or closing (a changed setting called it with nobody waiting for
   the result), and the QR code scanner no longer takes the pairing screen down if Google Play throws at opening.

Tests: `PhoneJournalTests`, five cases of `PhoneServerTests` (the log of the PC tells a whole try and receives the
lines of the phone, refused pairing, refused certificate, unknown token, closed port), and Playwright: the journal
opens from the settings and from the pairing screen. None of this has run on Android: the APK is only built by CI.

## Work item 6: the app away from home (US4.11)

Work item `stage4/6-away-from-home`. Decision: [ADR 0028](adr/0028-android-app-and-mobile-web-version.md), section 3
(local network and VPN, nothing on the Internet).

The PC server already accepted the VPN (`PhoneNetwork`, 100.64.0.0/10 and local IPv6), but the phone kept only the
address it paired with: paired over Wi-Fi, it did not reach the PC through Tailscale.

- `PairedPc` keeps every address of the PC (`Others`, at most 8): the rest of the QR code (the VPN after the local
  network), the ones the PC says later, the ones typed by the user. A PC kept before this work item reads back as it
  was.
- `SignalRPcLink` tries the next address when one does not answer, in turn, every 3 seconds. On a PC with more than
  one address, a lost link tries the same address 3 times before the next one; on a PC with one address nothing
  changes (endless tries). The address that answered is tried first afterwards.
- The snapshot of the PC carries its current addresses (`PhoneSnapshot.Addresses`): the phone keeps the ones it does
  not know, for instance Tailscale started after the pairing. An added address does not cut the running link.
- The settings screen of the phone has an "Addresses of the PC" section: the list, the address in use, a field to add
  one (such as `pc.tailnet.ts.net`, HTTPS and the Jarvis port by default) and a button to remove one (never the
  last).
- The pinned certificate is the same on every address: an address that leads elsewhere is refused.
- **Logs:** `Addresses of the PC, in order…`, `… does not answer; next address…`, `The PC is reached at…`,
  `The PC said new addresses…`.

Playwright tests: the page `/mobile?away=true` puts first an address where nothing answers; the phone moves to the
next one and connects. A VPN address typed by hand is added, an invalid one refused, and the added address removed.

### Provisional choices of work item 6

1. Three tries on the same address before the next one, 3 seconds between two addresses.
2. At most 8 addresses per PC; new ones go at the end.
3. The address that answered is remembered only while the app runs (it is not saved).
4. Nothing is set on the PC: it says its addresses by itself, the VPN ones included when the VPN runs.

### Checks on a real phone (work item 6)

Pair at home with Tailscale on the PC and the phone, then turn off the phone's Wi-Fi: the link comes back through
Tailscale within seconds, and back to Wi-Fi on return. Start Tailscale after the pairing: the address shows in
"Addresses of the PC" after the next connection. Add the MagicDNS name by hand. Look for `next address` and
`The PC is reached at` in the phone's log.
