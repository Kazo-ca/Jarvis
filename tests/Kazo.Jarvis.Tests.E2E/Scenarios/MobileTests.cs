using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;

namespace Kazo.Jarvis.Tests.E2E.Scenarios;

/// <summary>
/// The phone in a browser (work item stage4/1-mobile-skeleton, ADR 0028, section 4): the /mobile page of the Web host,
/// in a phone-sized window, reaches the simulated Jarvis of the same host through the real SignalR link and hub. The
/// orb follows the PC, a typed text gets its written answer, and what is asked on the PC shows on the phone.
/// </summary>
[TestFixture]
public sealed class MobileTests : PageTest
{
    /// <summary>What the simulated model always answers (<c>SimulatedLlmConnector</c>).</summary>
    private const string SimulatedAnswer = "Ceci est une réponse simulée";

    private ILocator Phone => Page.Locator("[data-phone-home]");

    private ILocator PhoneOrb => Phone.Locator(".orb");

    /// <inheritdoc />
    public override BrowserNewContextOptions ContextOptions() => new()
    {
        ViewportSize = new() { Width = 412, Height = 915 },
        IsMobile = true,
        HasTouch = true,
    };

    [SetUp]
    public async Task OpenPhone()
    {
        await Page.GotoAsync(WebHost.BaseAddress + "mobile");
        await Expect(Phone).ToHaveAttributeAsync("data-link-status", "Connected", new() { Timeout = 15_000 });
    }

    [Test]
    public async Task The_phone_reaches_the_PC_and_shows_the_orb()
    {
        await Expect(Phone.Locator("[data-link-banner]")).ToBeVisibleAsync();
        await Expect(PhoneOrb).ToHaveAttributeAsync("data-look", "Idle");
        await Expect(PhoneOrb).ToHaveAttributeAsync("data-quality", "Light");
    }

    [Test]
    public async Task A_text_typed_on_the_phone_gets_its_written_answer()
    {
        await Expect(Phone.Locator("[data-phone-send]")).ToBeDisabledAsync();
        await Phone.Locator("[data-phone-text]").FillAsync("Bonjour depuis le téléphone.");
        await Expect(Phone.Locator("[data-phone-send]")).ToBeEnabledAsync();
        await Phone.Locator("[data-phone-send]").ClickAsync();

        var exchange = Phone.Locator("[data-phone-exchange]").Last;
        await Expect(exchange.Locator("[data-phone-request]")).ToHaveTextAsync("Bonjour depuis le téléphone.", new() { Timeout = 10_000 });
        await Expect(exchange.Locator("[data-phone-answer]")).ToContainTextAsync(SimulatedAnswer);
        await Expect(Phone.Locator("[data-phone-text]")).ToHaveValueAsync(string.Empty);
        await Expect(Phone.Locator("[data-phone-waiting]")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task The_phone_orb_follows_the_PC_and_shows_what_was_asked_there()
    {
        var pc = await Context.NewPageAsync();
        await pc.GotoAsync(WebHost.BaseAddress.ToString());
        var root = pc.Locator("#jarvis-root");
        await Expect(root).ToHaveAttributeAsync("data-interactive", "true");
        await Expect(root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 15_000 });

        // The PC listens: the phone's orb listens too, then a spoken request is answered on the PC.
        await pc.ClickAsync("#simulate-hotkey");
        await Expect(PhoneOrb).ToHaveAttributeAsync("data-look", "Listening");
        await pc.ClickAsync("#say-phrase");
        await Expect(root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });
        await Expect(PhoneOrb).ToHaveAttributeAsync("data-look", "Idle");

        var exchange = Phone.Locator("[data-phone-exchange]").Last;
        await Expect(exchange.Locator("[data-phone-request]")).ToHaveTextAsync("What time is it?");
        await Expect(exchange.Locator("[data-phone-answer]")).ToContainTextAsync(SimulatedAnswer);
        await pc.CloseAsync();
    }

    [Test]
    public async Task A_recording_sent_from_the_phone_is_answered_and_spoken_on_the_phone_only()
    {
        var pc = await OpenPcAsync();
        var playedOnPc = await pc.Locator("#output-played").GetAttributeAsync("data-count");

        await Phone.Locator("[data-phone-talk]").ClickAsync();
        await Expect(Phone.Locator("[data-phone-recording]")).ToBeVisibleAsync();
        await Expect(PhoneOrb).ToHaveAttributeAsync("data-look", "Idle");
        await Expect(pc.Locator("#jarvis-root")).ToHaveAttributeAsync("data-phase", "Idle");
        await Page.WaitForTimeoutAsync(500);
        await Phone.Locator("[data-phone-recording-send]").ClickAsync();

        await Expect(Phone.Locator("[data-phone-recording]")).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        var exchange = Phone.Locator("[data-phone-exchange]").Last;
        await Expect(exchange.Locator("[data-phone-request]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("What time is it\\?|Quelle heure est-il \\?"), new() { Timeout = 20_000 });
        await Expect(exchange.Locator("[data-phone-answer]")).ToContainTextAsync(SimulatedAnswer);
        await Expect(Phone).Not.ToHaveAttributeAsync("data-phone-voice-count", "0", new() { Timeout = 20_000 });
        await Expect(pc.Locator("#jarvis-root")).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 20_000 });
        await Expect(pc.Locator("#output-played")).ToHaveAttributeAsync("data-count", playedOnPc ?? "0");
        await pc.CloseAsync();
    }

    [Test]
    public async Task A_recording_cancelled_sends_nothing()
    {
        var before = await Phone.Locator("[data-phone-exchange]").CountAsync();
        await Phone.Locator("[data-phone-talk]").ClickAsync();
        await Expect(Phone.Locator("[data-phone-recording]")).ToBeVisibleAsync();

        await Phone.Locator("[data-phone-recording-cancel]").ClickAsync();

        await Expect(Phone.Locator("[data-phone-recording]")).ToHaveCountAsync(0);
        await Expect(Phone.Locator("[data-phone-hint]")).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(1_000);
        await Expect(Phone.Locator("[data-phone-exchange]")).ToHaveCountAsync(before);
        await Expect(PhoneOrb).ToHaveAttributeAsync("data-look", "Idle");
    }

    [Test]
    public async Task The_phone_icon_starts_a_call_that_listens_to_the_phone_and_hanging_up_ends_it()
    {
        await Phone.Locator("[data-phone-call-start]").ClickAsync();

        await Expect(Phone).ToHaveAttributeAsync("data-call", "here", new() { Timeout = 10_000 });
        await Expect(Phone.Locator("[data-phone-output='Earpiece']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Phone.Locator("[data-phone-output='Speaker']")).ToBeEnabledAsync();
        await Expect(Phone.Locator("[data-phone-output='Bluetooth']")).ToBeEnabledAsync();
        await Phone.Locator("[data-phone-output='Speaker']").ClickAsync();
        await Expect(Phone.Locator("[data-phone-output='Speaker']")).ToHaveAttributeAsync("aria-pressed", "true");

        // The phone's microphone is heard: the first sentence of the call is answered without touching the screen.
        var exchange = Phone.Locator("[data-phone-exchange]").Last;
        await Expect(exchange.Locator("[data-phone-answer]")).ToContainTextAsync(SimulatedAnswer, new() { Timeout = 30_000 });

        await Phone.Locator("[data-phone-call-end]").ClickAsync();
        await Expect(Phone).ToHaveAttributeAsync("data-call", "none", new() { Timeout = 10_000 });
        await Expect(Phone.Locator("[data-phone-call-start]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task The_car_takes_the_sound_then_hangs_up_and_the_PC_hangs_up_too()
    {
        await Phone.Locator("[data-phone-call-start]").ClickAsync();
        await Expect(Phone).ToHaveAttributeAsync("data-call", "here", new() { Timeout = 10_000 });

        // A call declared to Android (ADR 0029, section 4): the car takes the sound, then its hang-up button ends it.
        await Page.Locator("#simulate-car-bluetooth").ClickAsync();
        await Expect(Phone.Locator("[data-phone-output='Bluetooth']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Page.Locator("#simulate-car-hang-up").ClickAsync();

        await Expect(Phone).ToHaveAttributeAsync("data-call", "none", new() { Timeout = 10_000 });
        await Expect(Phone.Locator("[data-phone-call-start]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task The_audio_source_settings_keep_the_choice()
    {
        await Phone.Locator("[data-phone-settings-open]").ClickAsync();
        var settings = Page.Locator("[data-phone-settings]");
        await Expect(settings.Locator("[data-phone-call-mode='Communication']")).ToBeCheckedAsync();
        await Expect(settings.Locator("[data-phone-call-output='Earpiece']")).ToBeCheckedAsync();

        await settings.Locator("[data-phone-call-mode='Media']").CheckAsync();
        await Expect(settings.Locator("[data-phone-settings-saved]")).ToBeVisibleAsync();
        await settings.Locator("[data-phone-call-output='Speaker']").CheckAsync();
        await settings.Locator("[data-phone-settings-back]").ClickAsync();
        await Expect(Phone.Locator("[data-phone-talk]")).ToBeVisibleAsync();

        await Phone.Locator("[data-phone-settings-open]").ClickAsync();
        await Expect(settings.Locator("[data-phone-call-mode='Media']")).ToBeCheckedAsync();
        await Expect(settings.Locator("[data-phone-call-output='Speaker']")).ToBeCheckedAsync();
    }

    [Test]
    public async Task The_journal_shows_what_the_phone_noted_about_the_link()
    {
        await Phone.Locator("[data-phone-settings-open]").ClickAsync();
        await Page.Locator("[data-phone-settings] [data-phone-journal-open]").ClickAsync();

        var journal = Page.Locator("[data-phone-journal]");
        await Expect(journal.Locator("[data-phone-journal-link]")).ToHaveTextAsync("Connected");
        await Expect(journal.Locator("[data-phone-journal-pc]")).ToContainTextAsync(new Uri(WebHost.BaseAddress.ToString()).Authority);
        await Expect(journal.Locator("[data-phone-journal-line]").Filter(new() { HasText = "The PC is reached" }).First).ToBeVisibleAsync();

        // No share sheet in a browser: the button is greyed with its reason (ADR 0028, section 5).
        await Expect(journal.Locator("[data-phone-journal-share]")).ToBeDisabledAsync();
        await Expect(journal.Locator("[data-phone-journal-share-unavailable]")).ToBeVisibleAsync();

        // The screen underneath stayed alive: going back shows the settings again.
        await journal.Locator("[data-phone-journal-back]").ClickAsync();
        await Expect(journal).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-phone-settings]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task A_request_waits_while_the_PC_is_used_then_is_approved_from_the_notification()
    {
        var pc = await OpenPcAsync();
        var away = pc.Locator("#simulate-pc-away");
        try
        {
            var note = "pain " + Guid.NewGuid().ToString("N")[..6];
            await AskOnThePhoneAsync("Écris une note " + note);

            // The PC is in use (ADR 0030, section 3): the open app shows the request, no notification comes.
            var card = Phone.Locator("[data-phone-open-request]");
            await Expect(card).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(card).ToHaveAttributeAsync("data-critical", "false");
            await Expect(card.Locator("[data-phone-request-text]")).ToContainTextAsync(note);
            var notifications = Page.Locator("#simulated-notifications");
            await Expect(notifications.Locator("[data-kind='Interaction']")).ToHaveCountAsync(0);

            // The user leaves the PC: the request goes to the phone, approved from the notification. Announcements of
            // earlier tests younger than 30 minutes come too.
            await away.ClickAsync();
            var notification = notifications.Locator("[data-kind='Interaction']");
            await Expect(notification).ToHaveCountAsync(1, new() { Timeout = 10_000 });
            await notification.Locator("[data-notification-approve]").ClickAsync();

            await Expect(pc.Locator("#notes")).ToContainTextAsync(note, new() { Timeout = 10_000 });
            await Expect(card).ToHaveCountAsync(0, new() { Timeout = 10_000 });
            await Expect(notifications.Locator("[data-kind='Interaction']")).ToHaveCountAsync(0);
        }
        finally
        {
            await LeaveCleanAsync(pc, away);
        }
    }

    [Test]
    public async Task A_critical_request_is_approved_in_the_open_app_and_not_from_the_notification()
    {
        var pc = await OpenPcAsync();
        var away = pc.Locator("#simulate-pc-away");
        try
        {
            await away.ClickAsync();
            await Expect(away).ToHaveAttributeAsync("data-away", "true");
            var erasedBefore = await pc.Locator("#notes").GetAttributeAsync("data-erased") ?? "0";
            await AskOnThePhoneAsync("Efface les notes");

            // Security home automation and the like (ADR 0030, section 4): refusing only, from the notification.
            var notification = Page.Locator("#simulated-notifications [data-kind='Interaction']");
            await Expect(notification).ToHaveAttributeAsync("data-critical", "true", new() { Timeout = 10_000 });
            await Expect(notification.Locator("[data-notification-approve]")).ToHaveCountAsync(0);
            await Expect(notification.Locator("[data-notification-refuse]")).ToHaveCountAsync(1);

            var card = Phone.Locator("[data-phone-open-request]");
            await Expect(card).ToHaveAttributeAsync("data-critical", "true");
            await card.Locator("[data-phone-request-approve]").ClickAsync();

            await Expect(pc.Locator("#notes")).Not.ToHaveAttributeAsync("data-erased", erasedBefore, new() { Timeout = 10_000 });
            await Expect(card).ToHaveCountAsync(0, new() { Timeout = 10_000 });
            await Expect(Page.Locator("#simulated-notifications [data-kind='Interaction']")).ToHaveCountAsync(0);
        }
        finally
        {
            await LeaveCleanAsync(pc, away);
        }
    }

    [Test]
    public async Task Jarvis_rings_the_phone_and_a_decline_stops_it_without_closing_the_request()
    {
        var pc = await OpenPcAsync();
        var away = pc.Locator("#simulate-pc-away");
        try
        {
            var note = "riz " + Guid.NewGuid().ToString("N")[..6];
            await away.ClickAsync();
            await Expect(away).ToHaveAttributeAsync("data-away", "true");
            await AskOnThePhoneAsync("Écris une note " + note);
            await Expect(Page.Locator("#simulated-notifications [data-kind='Interaction']")).ToHaveCountAsync(1, new() { Timeout = 10_000 });

            // ADR 0032, section 1: still open ten minutes after its notification, the request rings the phone.
            var incoming = await RingAsync(pc);
            await Expect(incoming).ToHaveAttributeAsync("data-critical", "false");
            await Expect(incoming.Locator("[data-phone-incoming-text]")).ToContainTextAsync(note);
            await Expect(Page.Locator("#simulated-ringing")).Not.ToHaveAttributeAsync("data-ringing", string.Empty);

            // "Decline" on Android's ringing screen: the phone stops, the request stays (section 2).
            await Page.Locator("#simulated-ringing-decline").ClickAsync();
            await Expect(incoming).ToHaveCountAsync(0, new() { Timeout = 10_000 });
            await Expect(Page.Locator("#simulated-ringing")).ToHaveAttributeAsync("data-ringing", string.Empty);
            await Expect(Phone.Locator("[data-phone-open-request]")).ToBeVisibleAsync();
            await Expect(Phone).ToHaveAttributeAsync("data-call", "none");
        }
        finally
        {
            await LeaveCleanAsync(pc, away);
        }
    }

    [Test]
    public async Task Accepting_the_call_of_Jarvis_starts_the_call_on_this_phone()
    {
        var pc = await OpenPcAsync();
        var away = pc.Locator("#simulate-pc-away");
        try
        {
            await away.ClickAsync();
            await Expect(away).ToHaveAttributeAsync("data-away", "true");
            await AskOnThePhoneAsync("Écris une note thé " + Guid.NewGuid().ToString("N")[..6]);
            await Expect(Page.Locator("#simulated-notifications [data-kind='Interaction']")).ToHaveCountAsync(1, new() { Timeout = 10_000 });

            var incoming = await RingAsync(pc);
            await incoming.Locator("[data-phone-incoming-accept]").ClickAsync();

            // ADR 0032, section 2: the call mode of ADR 0029 opens on this phone.
            await Expect(incoming).ToHaveCountAsync(0, new() { Timeout = 10_000 });
            await Expect(Phone).ToHaveAttributeAsync("data-call", "here", new() { Timeout = 10_000 });
            await Expect(Page.Locator("#simulated-ringing")).Not.ToHaveAttributeAsync("data-accepted", string.Empty);

            await Phone.Locator("[data-phone-call-end]").ClickAsync();
            await Expect(Phone).ToHaveAttributeAsync("data-call", "none", new() { Timeout = 10_000 });
        }
        finally
        {
            await LeaveCleanAsync(pc, away);
        }
    }

    // The ten minutes after the notification pass at once; the call desk may hear of the notification a moment after
    // the phone shows it, so the button is pressed again until the phone rings.
    private async Task<ILocator> RingAsync(IPage pc)
    {
        var incoming = Phone.Locator("[data-phone-incoming]");
        for (var tries = 0; tries < 20 && await incoming.CountAsync() == 0; tries++)
        {
            await pc.Locator("#simulate-ring-now").ClickAsync();
            await Task.Delay(250);
        }

        await Expect(incoming).ToBeVisibleAsync(new() { Timeout = 10_000 });
        return incoming;
    }

    // A failed test must not leave a request open: the next tests would find Jarvis waiting.
    private async Task LeaveCleanAsync(IPage pc, ILocator away)
    {
        var refuse = Phone.Locator("[data-phone-request-refuse]");
        if (await refuse.CountAsync() > 0)
        {
            await refuse.ClickAsync();
        }

        if (await away.GetAttributeAsync("data-away") == "true")
        {
            await away.ClickAsync();
        }

        await Expect(pc.Locator("#jarvis-root")).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 15_000 });
        await pc.CloseAsync();
    }

    private async Task AskOnThePhoneAsync(string text)
    {
        await Phone.Locator("[data-phone-text]").FillAsync(text);
        await Phone.Locator("[data-phone-send]").ClickAsync();
    }

    [Test]
    public async Task Away_from_home_the_phone_tries_the_next_address_of_the_PC()
    {
        // US4.11: the first address (the local network) does not answer; the second one (the VPN) does.
        await Page.GotoAsync(WebHost.BaseAddress + "mobile?away=true");
        await Expect(Phone).ToHaveAttributeAsync("data-link-status", "Connected", new() { Timeout = 20_000 });

        await Phone.Locator("[data-phone-settings-open]").ClickAsync();
        var addresses = Page.Locator("[data-phone-addresses]");
        await Expect(addresses.Locator("[data-phone-address]")).ToHaveCountAsync(2);
        await Expect(addresses.Locator("[data-phone-address='http://127.0.0.1:1/']")).ToHaveAttributeAsync("data-in-use", "false");
        await Expect(addresses.Locator("[data-in-use='true']")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task An_address_of_the_VPN_is_added_by_hand_and_removed()
    {
        await Phone.Locator("[data-phone-settings-open]").ClickAsync();
        var addresses = Page.Locator("[data-phone-addresses]");
        await Expect(addresses.Locator("[data-phone-address]")).ToHaveCountAsync(1);
        await Expect(addresses.Locator("[data-phone-address-remove]")).ToHaveCountAsync(0);

        await addresses.Locator("[data-phone-address-new]").FillAsync("pas une adresse://");
        await addresses.Locator("[data-phone-address-add]").ClickAsync();
        await Expect(addresses.Locator("[data-phone-address-problem]")).ToBeVisibleAsync();

        await addresses.Locator("[data-phone-address-new]").FillAsync("pc.tailnet.ts.net");
        await addresses.Locator("[data-phone-address-add]").ClickAsync();
        var added = addresses.Locator("[data-phone-address='https://pc.tailnet.ts.net:47822/']");
        await Expect(added).ToHaveCountAsync(1);
        await Expect(addresses.Locator("[data-phone-address-problem]")).ToHaveCountAsync(0);

        // The link stays on the address that answers.
        await Expect(Phone).ToHaveAttributeAsync("data-link-status", "Connected");
        await added.Locator("[data-phone-address-remove]").ClickAsync();
        await Expect(addresses.Locator("[data-phone-address]")).ToHaveCountAsync(1);
    }

    private async Task<IPage> OpenPcAsync()
    {
        var pc = await Context.NewPageAsync();
        await pc.GotoAsync(WebHost.BaseAddress.ToString());
        var root = pc.Locator("#jarvis-root");
        await Expect(root).ToHaveAttributeAsync("data-interactive", "true");
        await Expect(root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 15_000 });
        return pc;
    }
}
