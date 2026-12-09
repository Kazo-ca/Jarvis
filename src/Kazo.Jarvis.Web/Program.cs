using Kazo.Jarvis.Features;
using Kazo.Jarvis.Kernel.Settings;
using Kazo.Jarvis.Web.Components;
using Kazo.Jarvis.Web.Simulated;
using Kazo.Jarvis.Mobile.Server;
using Kazo.Jarvis.Mobile.UI;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Kazo.Jarvis.Mobile.UI.Mobile.Native.Browser;
using Microsoft.AspNetCore.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// An existing profile, so every test starts on the orb; the first-run wizard opens from its button of the page
// (the in-memory store alone would simulate a first run and open it at start).
builder.Services.AddSingleton<ISettingsStore>(new InMemorySettingsStore(new SettingsLoadState(SettingsLoadOutcome.Loaded)));

// Simulated contracts first, then the slices (ADR 0002, section 6).
builder.Services.AddJarvisSimulatedServices();
builder.Services.AddJarvisFeatures();

// The phone in a browser (ADR 0028, section 4): the /mobile page reaches the hub of this same host as the simulated
// paired phone, through the real SignalR link, or pairs through the real pairing request.
builder.Services.AddJarvisPhoneLinkServer();

// The phone's microphone, speaker and call audio (ADR 0029, section 9): simulated for the tests; /mobile?native=browser
// takes the browser's for a manual try (provisional).
builder.Services.AddScoped<BrowserAudio>();
builder.Services.AddScoped<IPhoneMicrophone>(provider => UsesBrowser(provider)
    ? new BrowserMicrophone(provider.GetRequiredService<BrowserAudio>())
    : new SimulatedPhoneMicrophone(provider.GetRequiredService<SimulatedVoiceActivity>()));
builder.Services.AddScoped<IPhoneSpeaker>(provider => UsesBrowser(provider)
    ? new BrowserSpeaker(provider.GetRequiredService<BrowserAudio>())
    : new SimulatedPhoneSpeaker());
builder.Services.AddScoped<IPhoneCallAudio>(provider => UsesBrowser(provider) ? new BrowserCallAudio() : new SimulatedPhoneCallAudio());
// The phone's notifications (ADR 0030, section 6): simulated, shown as test hooks by /mobile.
builder.Services.AddScoped<IPhoneNotifications>(provider => UsesBrowser(provider) ? new BrowserNotifications() : new SimulatedPhoneNotifications());
builder.Services.AddScoped<IIncomingCall>(provider => UsesBrowser(provider) ? new BrowserIncomingCall() : new SimulatedIncomingCall());
builder.Services.AddScoped<IPhoneUnlock>(provider => UsesBrowser(provider) ? new BrowserPhoneUnlock() : new SimulatedPhoneUnlock());
builder.Services.AddJarvisMobileUi();

// The journal of the phone (its screen, and its lines sent to the PC): this host also runs the PC, so only what the
// phone slices log goes in.
builder.Services.AddSingleton<ILoggerProvider>(provider =>
    new PhoneJournalLoggerProvider(provider.GetRequiredService<PhoneJournal>(), LogLevel.Information, "Kazo.Jarvis.Mobile.UI"));
builder.Services.AddScoped<SimulatedPairedPcStore>();
builder.Services.AddScoped<IPairedPcStore>(provider => provider.GetRequiredService<SimulatedPairedPcStore>());
builder.Services.AddSingleton<IDeviceName, SimulatedDeviceName>();

var app = builder.Build();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapJarvisPhoneLink();
app.MapJarvisPhonePairing();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(FeaturesServiceCollectionExtensions).Assembly);

app.Run();

// Whether the phone page asked for the browser's native functions (/mobile?native=browser).
static bool UsesBrowser(IServiceProvider provider)
{
    try
    {
        var uri = new Uri(provider.GetRequiredService<NavigationManager>().Uri);
        return uri.Query.Contains("native=browser", StringComparison.OrdinalIgnoreCase);
    }
    catch (InvalidOperationException)
    {
        // Outside a circuit: the simulated ones.
        return false;
    }
}

/// <summary>Entry point, public so the end-to-end tests can start the host.</summary>
public partial class Program;
