using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// The phone server of the test host (ADR 0028, section 4): no second listener, the hub and the pairing are mapped on
/// this host itself, in plain HTTP. It says it listens while the settings open it, at the address of this host, so that
/// the « Phones » page and the pairing behave as on the PC. The real HTTPS server is tested on its own.
/// </summary>
public sealed class SimulatedPhoneServer : IPhoneServer, IDisposable
{
    private readonly ISettingsStore settings;
    private readonly IServer server;
    private readonly IDisposable watch;

    /// <summary>Creates the simulated server.</summary>
    /// <param name="settings">The settings, for <see cref="PhoneServerOptions"/>.</param>
    /// <param name="server">The server of this host, for its address.</param>
    public SimulatedPhoneServer(ISettingsStore settings, IServer server)
    {
        this.settings = settings;
        this.server = server;
        watch = settings.Watch(PhoneServerOptions.Section, _ => Changed?.Invoke());
    }

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public PhoneServerStatus Status
    {
        get
        {
            var options = settings.Read(PhoneServerOptions.Section);
            return options.Open
                ? new PhoneServerStatus(true, OwnAddress(server).Port, [OwnAddress(server)], null)
                : PhoneServerStatus.Closed(options.Port);
        }
    }

    /// <inheritdoc />
    public void Dispose() => watch.Dispose();

    /// <summary>The address Kestrel listens on, as a client reaches it: a wildcard host becomes localhost.</summary>
    /// <param name="server">The server of this host.</param>
    /// <returns>The address.</returns>
    public static Uri OwnAddress(IServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        var first = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault() ?? "http://localhost:5180";
        var address = new UriBuilder(first.Replace("://+", "://localhost", StringComparison.Ordinal)
            .Replace("://*", "://localhost", StringComparison.Ordinal));
        if (address.Host is "0.0.0.0" or "[::]" or "::")
        {
            address.Host = "localhost";
        }

        return address.Uri;
    }
}
