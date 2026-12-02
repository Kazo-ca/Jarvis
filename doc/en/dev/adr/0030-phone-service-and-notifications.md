# ADR 0030: the phone's kept service and its notifications (completes 0009, 0023, 0024 and 0028)

## Status

**Accepted** by Benoit on 2026-12-02 ("a", as it stands). Proposed the same day (work item `stage4/adr-0030-phone-notifications`), from Benoit's answers of the same day to
the four questions of the work item. Points marked "provisional" are application choices he may change.

- **Source:** Benoit's answers of 2026-12-02 (in French): "1. A" (interaction requests and announcements), "2. B"
  (the phone notifies only after 5 minutes without activity at the PC), "3. a" (the service starts when the app is
  launched and stays until "Quit"), "4. A" (everything can be approved from the notification, except security home
  automation, which opens the app). Stories US4.7 and US4.8 of the
  [design document](../plans/design.md).
- **Completes:** [ADR 0009](0009-permission-and-confirmation-model.md) (one more approval channel, the paired phone);
  [ADR 0023](0023-confirmation-request-in-a-turn.md) (the open request also goes to the phone);
  [ADR 0024](0024-announcement-turn.md) (the announcement also goes to the phone);
  [ADR 0028](0028-android-app-and-mobile-web-version.md), section 3 (the link lives in the service, no longer in the
  screen).
- **Does not decide:** always-on listening (US4.9, spike E10); Jarvis ringing the phone (US5.3); the phone's quiet
  hours (US5.4); notifications for a phone that does not reach the PC (no external notification service).

## Context

Today the phone's link lives in the screen: when the app goes to the background or the screen turns off, Android
ends up cutting the connection, and the phone receives nothing more. The PC has things to say when the user is away:
an approval request (ADR 0023) that waits with no timeout, a Claude Code session that ends (ADR 0024). No external
notification service is allowed (ADR 0028): the phone only receives through its own link.

## Decision

### 1. The kept service

- On Android, a **foreground service** keeps the link with the paired PC. It starts **when the app is launched** and
  stays until **"Quit"** in its permanent notification, which closes the link and the app.
- The permanent notification shows the state of the link: "Connected to <PC>", "PC unreachable, trying again…" or
  "Not paired". Tapping it opens the app.
- In the MAUI host the link (`SignalRPcLink`) belongs to the service: the screen attaches to it and detaches from it,
  and no longer closes it. In the Web host and the browser nothing changes (one link per page).
- **Provisional:** service type `specialUse` (link to the user's PC), plus `microphone` during a call or a recording,
  so that the microphone stays open with the screen off.
- **Provisional:** after the phone restarts, the service starts again only once the app has been opened (no start at
  boot).

### 2. What is notified

- Two kinds of notification, in two Android channels the user can set separately:
  - **Interaction request**: the open approval request (ADR 0023), with its summary and who asks.
  - **Announcement**: what ADR 0024 has the PC say (end of a Claude Code session, task done, wait for a
    permission).
- Jarvis's answers are not notified.
- A request closed on the PC (approved, refused, interrupted) removes the notification on every phone.

### 3. When the phone notifies

- The phone notifies only when **the PC has seen no activity for 5 minutes** (Benoit's answer): keyboard, mouse, or
  a Jarvis turn started at the PC.
- A request or an announcement that arrives while the PC is active is sent to the phone once the delay is reached,
  if it is still open (an announcement: if it is less than 30 minutes old, provisional).
- Every paired phone that is reached gets the notification.
- **Provisional:** the 5-minute delay is set in the PC's settings ("Phones" section).
- A turn started on the phone does not count as activity at the PC.

### 4. Answering from the notification

- **Interaction request** of class "Sensitive": **"Approve"** and **"Refuse"** buttons in the notification. The
  answer goes to the PC over the link; the log keeps it with the `phone` channel and the phone's name.
- Class **"Critical"** (security home automation, ADR 0009): no approval button in the notification. Tapping it opens
  the app on the request, with **"Approve"** and **"Refuse"**; approving in the open app is a strong channel, like the
  click on the PC (the phone is paired, its token is its own).
- **Announcement**: an **"Open the conversation"** button.
- An approval that arrives for a request already closed is ignored, like a late click on the PC.
- **Provisional:** a locked screen does not prevent "Refuse", but "Approve" asks to unlock the phone
  (`setAuthenticationRequired`).

### 5. The kernel and the link

- New contract `IUserActivity` (`Kernel/Desktop`): the time since the last activity at the PC. The Windows host reads
  it from Windows (`GetLastInputInfo`); the Web host simulates it.
- The `Mobile/Link` slice gets a notification desk: it follows `IOpenConfirmations` and `AnnouncementToSay`, waits for
  the inactivity, and sends to the phones.
- `IOpenConfirmations` accepts an answer from the phone: new channel `ConfirmationChannels.Phone`.

Messages added to the hub (`PhoneLinkContract`):

| Direction | Message | Role |
| --- | --- | --- |
| PC → phones | `Notify(notice)` | A request or an announcement to notify: id, kind, title, text, class. |
| PC → phones | `Withdraw(id)` | The request is closed: the notification is removed. |
| Phone → PC | `AnswerConfirmation(id, approved)` | "Approve" or "Refuse". Returns `false` if the request is no longer open. |

The link's snapshot (`PhoneSnapshot`) also carries the open request, for the app's screen.

### 6. The phone's native contracts

| Contract | Android | Browser | Simulated |
| --- | --- | --- | --- |
| `IPhoneNotifications` | `NotificationManager`, two channels, actions through a `BroadcastReceiver`; `POST_NOTIFICATIONS` permission asked at first launch (Android 13+) | Unavailable: the page shows the request in the screen | Keeps the notifications in memory, for the tests |
| `IPhoneLinkService` | Foreground service that keeps the link | Not applicable: the link lives with the page | Not applicable |

Notifications refused by the user (permission, channel turned off): the settings screen says so, and the request
stays visible in the open app.

## Consequences

- The phone receives requests and announcements with the screen off, with no external service, as long as it reaches
  the PC.
- A bit more battery used by the kept connection; to be measured during the tests.
- Security home automation gets one more approval channel, the open app on a paired phone; voice stays insufficient.
- None of this has run on a real phone: the check (service killed by Android, screen off, network lost then found)
  is done with Benoit.
