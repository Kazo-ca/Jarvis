using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;

namespace Kazo.Jarvis.Tests.E2E.Scenarios;

/// <summary>
/// The call log (work item stage5/6-call-log; ADR 0032, section 7; US5.8): a call started on the web version of the
/// phone (/mobile) and hung up shows on the « Appels » page of the simulated PC, opened from the conversation window,
/// and on the « Appels » screen of the phone, read through the real hub with <c>GetCallLog</c>. The PC erases one line
/// or the whole log.
/// </summary>
[TestFixture]
public sealed class CallLogTests : PageTest
{
    private IPage phone = null!;

    private ILocator Root => Page.Locator("#jarvis-root");

    private ILocator Conversation => Page.Locator("[data-dialog-key='Conversation.Window']");

    private ILocator Settings => Page.Locator("[data-dialog-key='Settings.Window']");

    private ILocator Lines => Settings.Locator("[data-call-log-entry]");

    private ILocator PhoneHome => phone.Locator("[data-phone-home]");

    [SetUp]
    public async Task OpenBoth()
    {
        await Page.GotoAsync(WebHost.BaseAddress.ToString());
        await Expect(Root).ToHaveAttributeAsync("data-interactive", "true");
        await Expect(Root).ToHaveAttributeAsync("data-phase", "Idle", new() { Timeout = 15_000 });
        await CloseDialogsAsync();

        var phoneContext = await Browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 412, Height = 915 },
            IsMobile = true,
            HasTouch = true,
        });
        phone = await phoneContext.NewPageAsync();
        await phone.GotoAsync(WebHost.BaseAddress + "mobile");
        await Expect(PhoneHome).ToHaveAttributeAsync("data-link-status", "Connected", new() { Timeout = 15_000 });
    }

    [TearDown]
    public async Task CloseBoth()
    {
        await phone.Context.CloseAsync();
        await CloseDialogsAsync();
    }

    [Test]
    public async Task A_call_from_the_phone_shows_on_the_PC_and_in_the_app_and_the_PC_erases_it()
    {
        await OpenCallLogFromTheConversationAsync();
        await ClearAsync();

        // The user calls Jarvis from the phone, then hangs up.
        await PhoneHome.Locator("[data-phone-call-start]").ClickAsync();
        await Expect(PhoneHome).ToHaveAttributeAsync("data-call", "here", new() { Timeout = 10_000 });
        await phone.WaitForTimeoutAsync(1_200);
        await PhoneHome.Locator("[data-phone-call-end]").ClickAsync();
        await Expect(PhoneHome).ToHaveAttributeAsync("data-call", "none", new() { Timeout = 10_000 });

        // On the PC, the open page shows it without « Actualiser ».
        await Expect(Lines).ToHaveCountAsync(1, new() { Timeout = 10_000 });
        var line = Lines.First;
        await Expect(line).ToHaveAttributeAsync("data-call-direction", "UserCalls");
        await Expect(line).ToHaveAttributeAsync("data-call-outcome", "Answered");
        await Expect(line.Locator("[data-call-log-outcome]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^(répondu|answered)$"));
        await Expect(line.Locator("[data-call-log-duration]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^0:0[1-9]$"));
        await Expect(line.Locator("[data-call-log-phone]")).ToBeVisibleAsync();

        // In the app, the « Appels » screen reads the same log from the PC.
        await PhoneHome.Locator("[data-phone-calls-open]").ClickAsync();
        var screen = phone.Locator("[data-phone-calls]");
        await Expect(screen).ToHaveAttributeAsync("data-loaded", "true", new() { Timeout = 10_000 });
        await Expect(screen.Locator("[data-phone-call]")).ToHaveCountAsync(1);
        await Expect(screen.Locator("[data-phone-call]").First).ToHaveAttributeAsync("data-call-direction", "UserCalls");
        await Expect(screen.Locator("[data-phone-call-duration]")).ToBeVisibleAsync();
        await Expect(screen.Locator("[data-phone-calls-more]")).ToHaveCountAsync(0);

        // The PC erases the line; the app reads the empty log again.
        await line.Locator("[data-call-log-delete]").ClickAsync();
        await Expect(Settings.Locator("[data-call-log-none]")).ToBeVisibleAsync();
        await screen.Locator("[data-phone-calls-refresh]").ClickAsync();
        await Expect(screen.Locator("[data-phone-calls-none]")).ToBeVisibleAsync();

        await screen.Locator("[data-phone-calls-back]").ClickAsync();
        await Expect(PhoneHome.Locator("[data-phone-call-start]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task The_whole_log_is_erased_after_a_confirmation()
    {
        await OpenCallLogFromTheConversationAsync();
        for (var i = 0; i < 2; i++)
        {
            await PhoneHome.Locator("[data-phone-call-start]").ClickAsync();
            await Expect(PhoneHome).ToHaveAttributeAsync("data-call", "here", new() { Timeout = 10_000 });
            await PhoneHome.Locator("[data-phone-call-end]").ClickAsync();
            await Expect(PhoneHome).ToHaveAttributeAsync("data-call", "none", new() { Timeout = 10_000 });
        }

        await Expect(Lines).Not.ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Settings.Locator("[data-call-log-clear]").ClickAsync();
        await Settings.Locator("[data-call-log-clear-cancel]").ClickAsync();
        await Expect(Lines).Not.ToHaveCountAsync(0);

        await Settings.Locator("[data-call-log-clear]").ClickAsync();
        await Settings.Locator("[data-call-log-clear-confirm]").ClickAsync();
        await Expect(Settings.Locator("[data-call-log-none]")).ToBeVisibleAsync();
        await Expect(Lines).ToHaveCountAsync(0);
    }

    private async Task OpenCallLogFromTheConversationAsync()
    {
        await Page.ClickAsync("#open-conversation");
        await Expect(Conversation.Locator("[data-conversation-window]")).ToBeVisibleAsync();
        await Conversation.Locator("[data-conversation-calls]").ClickAsync();
        await Expect(Settings.Locator("[data-settings-page='Mobile.CallLog']")).ToHaveAttributeAsync("aria-current", "page", new() { Timeout = 10_000 });
        await Expect(Settings.Locator("[data-call-log-refresh]")).ToBeVisibleAsync();
    }

    // The dialogs live in the host, not in the page: a window left open would cover the buttons of the next test.
    private async Task CloseDialogsAsync()
    {
        if (await Settings.CountAsync() == 1)
        {
            // The settings window remembers its page; the next test starts on the first one.
            await Settings.Locator("[data-settings-page='Settings.Language']").ClickAsync();
        }

        var dialogs = Page.Locator(".dialog-layer");
        for (var open = await dialogs.CountAsync(); open > 0; open--)
        {
            await dialogs.Last.Locator(".dialog-close, [data-window-close]").ClickAsync();
            await Expect(dialogs).ToHaveCountAsync(open - 1);
        }
    }

    private async Task ClearAsync()
    {
        if (await Settings.Locator("[data-call-log-clear]").CountAsync() == 0)
        {
            return;
        }

        await Settings.Locator("[data-call-log-clear]").ClickAsync();
        await Settings.Locator("[data-call-log-clear-confirm]").ClickAsync();
        await Expect(Settings.Locator("[data-call-log-none]")).ToBeVisibleAsync();
    }
}
