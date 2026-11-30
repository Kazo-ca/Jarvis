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
}
