using Kazo.Jarvis.Features;
using Kazo.Jarvis.Kernel.Settings;
using Kazo.Jarvis.Web.Components;
using Kazo.Jarvis.Web.Simulated;
using Kazo.Jarvis.Mobile.Server;
using Kazo.Jarvis.Mobile.UI;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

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
// paired phone, through the real SignalR link.
builder.Services.AddJarvisPhoneLinkServer();
builder.Services.AddJarvisMobileUi();
builder.Services.AddScoped(provider => new PcLinkOptions(OwnAddress(provider), SimulatedPairedPhones.Token));

var app = builder.Build();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapJarvisPhoneLink();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(FeaturesServiceCollectionExtensions).Assembly);

app.Run();

// The address Kestrel listens on, as a client reaches it: a wildcard host becomes localhost.
static Uri OwnAddress(IServiceProvider provider)
{
    var addresses = provider.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
    var first = addresses?.FirstOrDefault() ?? "http://localhost:5180";
    var address = new UriBuilder(first.Replace("://+", "://localhost", StringComparison.Ordinal)
        .Replace("://*", "://localhost", StringComparison.Ordinal));
    if (address.Host is "0.0.0.0" or "[::]" or "::")
    {
        address.Host = "localhost";
    }

    return address.Uri;
}

/// <summary>Entry point, public so the end-to-end tests can start the host.</summary>
public partial class Program;
