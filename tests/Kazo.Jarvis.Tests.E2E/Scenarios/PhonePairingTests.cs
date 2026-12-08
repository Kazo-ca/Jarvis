using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;

namespace Kazo.Jarvis.Tests.E2E.Scenarios;

/// <summary>
/// The pairing of the phone (work item stage4/2-pairing; US4.1 to US4.3; ADR 0028, section 3), between the « Phones »
/// page of the simulated PC and the web version of the phone (/mobile?paired=false) in a phone-sized window: the code
/// of the PC typed on the phone pairs it through the real pairing request, the phone then reaches the hub with its own
/// token, and revoking it on the PC cuts it at once. The scan button is greyed, with its reason, in the web version.
/// </summary>
[TestFixture]
public sealed class PhonePairingTests : PageTest
{
    /// <summary>The name the web version gives the PC (<c>SimulatedDeviceName</c>).</summary>
    private const string WebPhone = "Web phone";

    private IPage phone = null!;

    private ILocator Root => Page.Locator("#jarvis-root");

    private ILocator Settings => Page.Locator("[data-dialog-key='Settings.Window']");

    private ILocator Pairing => phone.Locator("[data-phone-pairing]");

    private ILocator PhoneHome => phone.Locator("[data-phone-home]");

    [SetUp]
    public async Task OpenBoth()
    {
        await Page.GotoAsync(WebHost.BaseAddress.ToString());
        await Expect(Root).ToHaveAttributeAsync("data-interactive", "true");
        await Page.ClickAsync("#open-settings");
        await Settings.Locator("[data-settings-page='Mobile.Phones']").ClickAsync();
        await Expect(Settings.Locator("[data-phones-open]")).ToBeVisibleAsync();

        var phoneContext = await Browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = 412, Height = 915 },
            IsMobile = true,
            HasTouch = true,
        });
        phone = await phoneContext.NewPageAsync();
        await phone.GotoAsync(WebHost.BaseAddress + "mobile?paired=false");
        await Expect(Pairing).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    [TearDown]
    public async Task CloseBoth()
    {
        // The host keeps its settings between the tests: the server is closed again, as by default.
        if (await Settings.Locator("[data-phones-open]").IsCheckedAsync())
        {
            await Settings.Locator("[data-phones-open]").UncheckAsync();
        }

        await phone.Context.CloseAsync();
    }

    [Test]
    public async Task A_pairing_that_fails_can_be_read_in_the_journal_of_the_phone()
    {
        await EnsureOpenAsync(true);
        await Pairing.Locator("[data-pairing-address]").FillAsync(WebHost.BaseAddress.ToString());
        await Pairing.Locator("[data-pairing-code]").FillAsync("000000");
        await Pairing.Locator("[data-pairing-submit]").ClickAsync();
        await Expect(Pairing.Locator("[data-pairing-problem]")).ToBeVisibleAsync();

        await Pairing.Locator("[data-phone-journal-open]").ClickAsync();

        var journal = phone.Locator("[data-phone-journal]");
        await Expect(journal.Locator("[data-phone-journal-line]").Filter(new() { HasText = "Pairing starts." }).First).ToBeVisibleAsync();
        await Expect(journal.Locator("[data-phone-journal-line]").Filter(new() { HasText = "WrongCode" }).First).ToBeVisibleAsync();
        await journal.Locator("[data-phone-journal-back]").ClickAsync();
        await Expect(Pairing.Locator("[data-pairing-submit]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task The_calls_from_Jarvis_are_set_on_the_same_page()
    {
        // ADR 0032, sections 1 and 5: on by default, 10 minutes, no retry (so no delay between calls to set).
        var enabled = Settings.Locator("[data-phones-calls]");
        var delay = Settings.Locator("[data-phones-calls-delay]");
        var retries = Settings.Locator("[data-phones-calls-retries]");
        var retryDelay = Settings.Locator("[data-phones-calls-retry-delay]");
        await Expect(enabled).ToBeCheckedAsync();
        await Expect(delay).ToHaveValueAsync("10");
        await Expect(retries).ToHaveValueAsync("0");
        await Expect(retryDelay).ToBeDisabledAsync();

        try
        {
            await retries.FillAsync("2");
            await retries.DispatchEventAsync("change");
            await Expect(retryDelay).ToBeEnabledAsync();

            await delay.FillAsync("0");
            await delay.DispatchEventAsync("change");
            await Expect(Settings.Locator("[data-phones-calls-problem]")).ToBeVisibleAsync();
            await delay.FillAsync("3");
            await delay.DispatchEventAsync("change");
            await Expect(Settings.Locator("[data-phones-calls-problem]")).ToHaveCountAsync(0);

            await enabled.UncheckAsync();
            await Expect(delay).ToBeDisabledAsync();
            await Expect(retries).ToBeDisabledAsync();
        }
        finally
        {
            // The host keeps its settings between the tests: back to the defaults.
            if (!await enabled.IsCheckedAsync())
            {
                await enabled.CheckAsync();
            }

            await delay.FillAsync("10");
            await delay.DispatchEventAsync("change");
            await retries.FillAsync("0");
            await retries.DispatchEventAsync("change");
            await Expect(retryDelay).ToBeDisabledAsync();
        }
    }

    [Test]
    public async Task The_PC_cannot_pair_a_phone_while_its_server_is_closed()
    {
        await EnsureOpenAsync(false);

        await Expect(Settings.Locator("[data-phones-server]")).ToHaveAttributeAsync("data-phones-listening", "false");
        await Expect(Settings.Locator("[data-phones-pair]")).ToBeDisabledAsync();
        await Expect(Settings.Locator("[data-phones-pair-closed]")).ToBeVisibleAsync();
    }

    [Test]
    public async Task The_web_version_greys_the_scan_and_says_why()
    {
        await Expect(Pairing.Locator("[data-pairing-scan]")).ToBeDisabledAsync();
        await Expect(Pairing.Locator("[data-pairing-scan-unavailable]")).ToBeVisibleAsync();
        await Expect(Pairing.Locator("[data-pairing-submit]")).ToBeDisabledAsync();
    }

    [Test]
    public async Task A_phone_paired_with_the_code_reaches_the_PC_and_is_cut_when_revoked()
    {
        var code = await StartPairingAsync();
        await Expect(Settings.Locator("[data-phones-qr] svg")).ToBeVisibleAsync();

        await Pairing.Locator("[data-pairing-address]").FillAsync(WebHost.BaseAddress.ToString());
        await Pairing.Locator("[data-pairing-code]").FillAsync(code);
        await Pairing.Locator("[data-pairing-submit]").ClickAsync();

        // The phone is on its home screen, linked with its own token; the PC lists it and the code is gone.
        await Expect(PhoneHome).ToHaveAttributeAsync("data-link-status", "Connected", new() { Timeout = 15_000 });
        var listed = Settings.Locator($"[data-phone='{WebPhone}']").Last;
        await Expect(listed).ToBeVisibleAsync();
        await Expect(Settings.Locator("[data-phones-code]")).ToHaveCountAsync(0);

        // Revoked on the PC (US4.3): the link closes at once and the token opens nothing any more.
        var before = await Settings.Locator($"[data-phone='{WebPhone}']").CountAsync();
        await listed.Locator("[data-phone-revoke]").ClickAsync();
        await Expect(Settings.Locator($"[data-phone='{WebPhone}']")).ToHaveCountAsync(before - 1);
        await Expect(PhoneHome).Not.ToHaveAttributeAsync("data-link-status", "Connected", new() { Timeout = 15_000 });
        await Expect(PhoneHome).ToHaveAttributeAsync("data-link-status", "Unreachable", new() { Timeout = 15_000 });

        // The phone can then be paired again.
        await PhoneHome.Locator("[data-phone-forget]").ClickAsync();
        await Expect(Pairing).ToBeVisibleAsync();
    }

    [Test]
    public async Task A_wrong_code_is_refused_and_the_phone_stays_on_the_pairing_screen()
    {
        var code = await StartPairingAsync();
        var wrong = code == "000000" ? "111111" : "000000";

        await Pairing.Locator("[data-pairing-address]").FillAsync(WebHost.BaseAddress.ToString());
        await Pairing.Locator("[data-pairing-code]").FillAsync(wrong);
        await Pairing.Locator("[data-pairing-submit]").ClickAsync();

        await Expect(Pairing.Locator("[data-pairing-problem]")).ToHaveAttributeAsync("data-pairing-problem", "WrongCode", new() { Timeout = 15_000 });
        await Expect(PhoneHome).ToHaveCountAsync(0);
        await Settings.Locator("[data-phones-cancel]").ClickAsync();
    }

    private async Task<string> StartPairingAsync()
    {
        await EnsureOpenAsync(true);
        await Expect(Settings.Locator("[data-phones-server]")).ToHaveAttributeAsync("data-phones-listening", "true");
        if (await Settings.Locator("[data-phones-cancel]").CountAsync() == 1)
        {
            await Settings.Locator("[data-phones-cancel]").ClickAsync();
        }

        await Settings.Locator("[data-phones-pair]").ClickAsync();
        var code = Settings.Locator("[data-phones-code]");
        await Expect(code).ToBeVisibleAsync();
        return await code.GetAttributeAsync("data-phones-code") ?? string.Empty;
    }

    private async Task EnsureOpenAsync(bool open)
    {
        var box = Settings.Locator("[data-phones-open]");
        if (await box.IsCheckedAsync() != open)
        {
            await box.SetCheckedAsync(open);
        }

        await Expect(Settings.Locator("[data-phones-server]")).ToHaveAttributeAsync("data-phones-listening", open ? "true" : "false");
    }
}
