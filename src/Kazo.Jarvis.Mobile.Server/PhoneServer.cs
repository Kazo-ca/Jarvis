using System.Net;
using System.Security.Cryptography.X509Certificates;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Features.Mobile.Pairing;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Secrets;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The PC server the phones reach (ADR 0028, section 3), for the Windows host: a second Kestrel inside the process,
/// apart from the local server of the hooks (ADR 0021), which stays on <c>127.0.0.1</c>. It listens only while
/// <see cref="PhoneServerOptions.Open"/> is set (US4.1), in HTTPS with the certificate of <see cref="PhoneServerCertificate"/>,
/// and refuses before anything else a caller that is neither on the local network nor on a VPN
/// (<see cref="PhoneNetwork"/>). It serves the hub of the link and the pairing request, nothing else. A port already
/// taken is told by <see cref="Status"/>, it never stops Jarvis.
/// </summary>
public sealed partial class PhoneServer : IPhoneServer, IHostedService, IAsyncDisposable
{
    private readonly IServiceProvider services;
    private readonly ISettingsStore settings;
    private readonly ISecretVault vault;
    private readonly ILogger<PhoneServer>? logger;
    private readonly int? fixedPort;
    private readonly SemaphoreSlim turn = new(1, 1);
    private IDisposable? watch;
    private WebApplication? app;
    private volatile PhoneServerStatus status;
    private bool stopped;
    private int disposed;

    /// <summary>Creates the server; it listens once started, if the settings open it.</summary>
    /// <param name="services">The container of the host, which gives the link, the paired phones and the pairing.</param>
    /// <param name="settings">The settings, for <see cref="PhoneServerOptions.Section"/>.</param>
    /// <param name="vault">The vault, which keeps the certificate.</param>
    /// <param name="logger">The log. A token is never written to it.</param>
    public PhoneServer(IServiceProvider services, ISettingsStore settings, ISecretVault vault, ILogger<PhoneServer>? logger = null)
        : this(services, settings, vault, logger, null)
    {
    }

    internal PhoneServer(IServiceProvider services, ISettingsStore settings, ISecretVault vault, ILogger<PhoneServer>? logger, int? fixedPort)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(vault);
        this.services = services;
        this.settings = settings;
        this.vault = vault;
        this.logger = logger;
        this.fixedPort = fixedPort;
        status = PhoneServerStatus.Closed(fixedPort ?? settings.Read(PhoneServerOptions.Section).Port);
    }

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public PhoneServerStatus Status => status;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // A changed setting takes effect at once: closing the server cuts the phones (US4.1).
        watch ??= settings.Watch(PhoneServerOptions.Section, changed => { _ = ApplyAsync(); });
        await ApplyAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        watch?.Dispose();
        watch = null;
        await turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            stopped = true;
            await CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            turn.Release();
        }

        Changed?.Invoke();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Disposed once per registration that hands it out: only the first call does the work.
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        turn.Dispose();
    }

    private async Task ApplyAsync()
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            var options = settings.Read(PhoneServerOptions.Section);
            var port = fixedPort ?? options.Port;
            if (stopped)
            {
                return;
            }

            if (!options.Open)
            {
                await CloseAsync().ConfigureAwait(false);
                status = PhoneServerStatus.Closed(port);
                return;
            }

            if (app is not null && status.Listening && (fixedPort is not null || status.Port == port))
            {
                return;
            }

            await CloseAsync().ConfigureAwait(false);
            await ListenAsync(port).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is SecretVaultException or System.Security.Cryptography.CryptographicException)
        {
            // Without its certificate the server does not open: never in plain HTTP on the network.
            status = PhoneServerStatus.Closed(fixedPort ?? settings.Read(PhoneServerOptions.Section).Port) with { Problem = exception.Message };
            if (logger is not null)
            {
                LogNoCertificate(logger, exception);
            }
        }
        finally
        {
            turn.Release();
        }

        Changed?.Invoke();
    }

    private async Task ListenAsync(int port)
    {
        var certificate = await PhoneServerCertificate.LoadOrCreateAsync(vault).ConfigureAwait(false);
        var fingerprint = PhoneServerCertificate.FingerprintOf(certificate);

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
        {
            // Every address of the PC: the filter below keeps only the local network and the VPN.
            kestrel.ListenAnyIP(port, listen => listen.UseHttps(certificate));
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 64 * 1024;
        });

        // The link and the pairing belong to the host: the phones see the same Jarvis as the orb on the PC.
        builder.Services.AddSingleton(services.GetRequiredService<PhoneLinkDesk>());
        builder.Services.AddSingleton(services.GetRequiredService<IPairedPhones>());
        builder.Services.AddSingleton(services.GetRequiredService<PhonePairing>());
        builder.Services.AddSingleton(services.GetRequiredService<PhoneNoticeDesk>());
        var voice = services.GetRequiredService<PhoneVoiceDesk>();
        builder.Services.AddSingleton(voice);
        if (services.GetService<ILoggerFactory>() is { } logs)
        {
            builder.Services.AddSingleton(logs);
            builder.Services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        }

        builder.Services.AddRoutingCore();
        builder.Services.AddJarvisPhoneLinkServer();
        var built = builder.Build();
        built.Use(RefuseOutsidersAsync);
        built.UseRouting();
        built.MapJarvisPhoneLink();
        built.MapJarvisPhonePairing();
        try
        {
            await built.StartAsync().ConfigureAwait(false);
            app = built;

            // The voice of the phones goes through the hub of this server (ADR 0029, section 8).
            voice.Attach(built.Services.GetRequiredService<PhoneVoiceChannel>());
            var bound = built.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses
                .Select(address => new Uri(address.Replace("[::]", "localhost", StringComparison.Ordinal)).Port)
                .FirstOrDefault() ?? port;
            status = new PhoneServerStatus(true, bound, PhoneNetwork.AddressesOf(bound, Uri.UriSchemeHttps), fingerprint);
            if (logger is not null)
            {
                LogListening(logger, bound);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.Net.Sockets.SocketException)
        {
            await built.DisposeAsync().ConfigureAwait(false);
            status = PhoneServerStatus.Closed(port) with { Problem = exception.Message };
            if (logger is not null)
            {
                LogNotListening(logger, port, exception);
            }
        }
    }

    private async Task CloseAsync()
    {
        if (app is { } running)
        {
            app = null;
            status = status with { Listening = false, Addresses = [] };
            services.GetRequiredService<PhoneVoiceDesk>().Attach(null);
            await running.StopAsync().ConfigureAwait(false);
            await running.DisposeAsync().ConfigureAwait(false);
        }
    }

    // Before anything else, so that a caller from the Internet learns nothing, not even that Jarvis listens there.
    private static Task RefuseOutsidersAsync(HttpContext context, RequestDelegate next)
    {
        if (!PhoneNetwork.IsAllowed(context.Connection.RemoteIpAddress))
        {
            context.Abort();
            return Task.CompletedTask;
        }

        return next(context);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The phone server listens on port {Port}.")]
    private static partial void LogListening(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone server could not listen on port {Port}.")]
    private static partial void LogNotListening(ILogger logger, int port, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone server has no certificate and stays closed.")]
    private static partial void LogNoCertificate(ILogger logger, Exception exception);
}
