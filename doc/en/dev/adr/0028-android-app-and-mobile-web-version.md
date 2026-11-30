# ADR 0028: the Android app, its web version and the bridge to native functions

## Status

Accepted by Benoit on 2026-11-30 (work item `stage4/adr-0028-android-app`): his answer "I agree with your
recommendations" to the six questions asked the same day takes sections 1 to 7 as written. Points marked
"provisional" are application choices he may change.

- **Source:** Benoit's message of 2026-11-30 (in French): start the Android project; reuse the Blazor
  components when possible; if a mobile version is needed, make another `RazorClassLibrary`; have a web
  version so that e2e tests (Playwright) can run on the UI and the agent can see it without an Android
  emulator or a physical phone; some functions will not work in the web version; expect some kind of proxy
  to pass a command from Blazor or JavaScript, as with Xamarin; a mobile web version hosted on the client's
  computer may become a v2 feature, with accepted limitations.
- **Completes:** [ADR 0003](0003-hosts-and-native-services.md), section 4 ("Mobile host"), which left the
  phone's native services and transport to a stage 4 ADR; [ADR 0002](0002-vertical-slices-kernel-and-dependency-rules.md)
  with one exception to "a slice never references another slice" (section 1).
- **Does not decide:** always-on listening on the phone (US4.9, waits for spike E10); the calls of stage 5;
  the rendering (Blazor Server or WebAssembly) of the web version served by the PC in v2; the drawing of the
  phone screens (mock-ups before each screen work item).

## Context

The phone is a **satellite** of the PC (design document, stage 4): the model, the memory, the tools and the
Claude sessions stay on the PC. The phone shows the orb, captures the voice, plays the answer, types, receives
notifications and answers permission requests.

The slices of `Kazo.Jarvis.Features` are made for the PC: their views inject PC services (`IMessageBus`,
`ITaskBoard`, settings…). Several components are already split into a display component that only takes
parameters (`Orb`) and a view wired to those services (`OrbView`).

Benoit also wants a web version of the phone UI: for Playwright and so that the agent sees the UI without an
emulator, then, probably in v2, as a feature served by the PC to the phone's browser.

## Decision

### 1. Three projects

| Project | Kind | Content |
| --- | --- | --- |
| `Kazo.Jarvis.Mobile.UI` | Razor class library (RCL) | The phone slices, laid out like those of `Features`: `Mobile/<Area>/<Slice>/`. No platform dependency. |
| `Kazo.Jarvis.Mobile` | MAUI Blazor Hybrid host, Android | Start-up, `BlazorWebView`, Android implementations of the native contracts, foreground service. |
| `Kazo.Jarvis.Web` (existing) | Web test host | Also serves the phone pages under `/mobile` (section 4). |

- `Mobile.UI` references `Kernel` and `Features`. It never references `Adapters` or a host.
- **Exception to ADR 0002:** a `Mobile.UI` slice may use a **display component** of `Features`: a component
  that injects no PC service, only parameters, texts (`IStringLocalizer`) and `IJSRuntime`. An architecture
  test lists the allowed components. Wired views (`OrbView`, `ConversationWindow`…) are never used by the phone.
- When a component useful to the phone mixes display and services, it is split in two in `Features` (like
  `Orb` and `OrbView`), in the work item that needs it.
- **Later, if the size hurts** (the phone ships all of `Features`), the display components move to a shared
  RCL `Kazo.Jarvis.UI`. Not done now.

### 2. One contract towards the PC: `IPcLink`

- The phone slices talk to the PC only through `IPcLink`, defined in `Mobile.UI` (not in the kernel: the PC
  does not use it). It gives:
  - the assistant state and the sound level in real time (for the orb);
  - sending a text, and the conversation thread;
  - sending an utterance captured by the phone, and receiving the voice to play;
  - the pending requests (permission, confirmation) and the answer to one of them;
  - the link state (connected, reconnecting, PC unreachable, US4.12).
- Implementations: `SignalRPcLink` (the real one, section 3), in `Mobile.UI` since it depends on no platform;
  a simulated one for unit tests.
- The contract grows per work item, when a slice needs it (ADR 0003, section 5).

### 3. Transport: SignalR on a PC server open to the local network

- The PC exposes a **SignalR hub** (WebSocket, automatic fallback) on a **second** Kestrel **listener**,
  separate from the local hook server (ADR 0021, which stays on `127.0.0.1`).
- This second listener is **closed by default** (US4.1). When open, it listens on the local network and the
  VPN address, never on the Internet, and stays **outside the Relais tunnel** (ADR 0013).
- **One token per device**, received when pairing with a QR code (US4.2), kept in the PC vault and in the
  phone's secure storage. No hub method answers without a valid token. Revocation in one click (US4.3).
- The hub is a `Features` slice (`Features/Mobile/Link/`), wired to the kernel messages like the other slices.
  The Windows and Web hosts mount it; it translates kernel messages into hub messages and back, with no logic
  of its own.
- Audio travels as SignalR streams (16 kHz mono PCM for the utterance; voice format set by the voice work
  item, provisional: PCM).
- **Provisional:** encryption (HTTPS with a certificate of the PC, fingerprint received at pairing) is set by
  the pairing work item. Before it, the link only runs in the test host.

### 4. The web version: first for tests, then a v2 feature

- The Web test host serves the `Mobile.UI` pages under `/mobile`. They talk to the simulated Jarvis of the
  same host **through the real `SignalRPcLink`** and the real hub: Playwright tests the phone, the link and the
  PC end to end, in a phone-sized window.
- Native functions take their browser or simulated implementation there (section 5).
- **In v2 (not built):** the Windows host may serve the same pages to the phone's browser, with the accepted
  limits (no foreground service, no notification when the page is closed, microphone over HTTPS only).
  Nothing in `Mobile.UI` may assume the MAUI host: that rule keeps this door open. The choice between Blazor
  Server and WebAssembly is made then.

### 5. The bridge to native functions

- In Blazor Hybrid, the components run in .NET on the phone. The "bridge" is therefore **one C# contract per
  native function**, injected, not a text command passed through JavaScript as with Xamarin.
- Each contract lives in `Mobile.UI` (`Mobile/Native/`) and has three implementations:

| Implementation | Where | How |
| --- | --- | --- |
| Android | `Kazo.Jarvis.Mobile` | Android and MAUI APIs |
| Browser | `Mobile.UI` | JavaScript module (`*.razor.js` or `wwwroot`) called through `IJSRuntime`: `getUserMedia`, Web Audio, Notification API |
| Simulated | `Kazo.Jarvis.Web` | Deterministic, driven by the tests |

- Each contract says whether it is available (`IsAvailable`, and the reason when it is not). The UI **greys
  out** an unavailable function and says why ("Not available in the web version"), instead of hiding it or
  failing on click.
- Starting contracts, added when a slice needs them: microphone capture, voice playback, notifications,
  foreground service, secure token storage, QR code reading.
- A JavaScript-to-.NET call (`DotNetObjectReference`) is allowed only to raise an event of a browser API (an
  audio buffer, a click on a notification).

### 6. Build and tests

- `Kazo.Jarvis.Mobile` is not part of the main Linux build: the Android SDK is not available everywhere (the
  agent's container cannot download it). A separate "Android" CI job installs the `maui-android` workload,
  builds the debug APK and keeps it as an artifact.
- `Mobile.UI` is part of the main build; its unit tests and Playwright tests (`/mobile`) run with the others.
- Checks on a real phone (microphone, speaker, foreground service, battery) are done with Benoit, like the
  Windows checks.

### 7. Branch and first work item

- Series `stage4`, branch `stage4/base`. It starts from `main` once `stage2/base` is merged into `main`, through
  a PR Benoit allows the agent to merge (answer to question 6).
- First work item: the three projects, the MAUI host that starts and shows the orb, the `/mobile` pages with
  the orb fed by the link and sending a text to the PC, the architecture test of section 1, the Android CI job.

## Consequences

- The phone reuses the display components without shipping the PC views; every mixed component useful to the
  phone will be split in two.
- The PC exposes to the phone only a hub of limited size, instead of its kernel services.
- The web version exists from the first work item, with no emulator; what the browser cannot do is visible as
  such, and v2 inherits that rule.
- Three implementations per phone native contract to keep up to date.
- The APK is not built in the agent's container: it needs CI or Benoit's PC.
