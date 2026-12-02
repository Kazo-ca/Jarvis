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
