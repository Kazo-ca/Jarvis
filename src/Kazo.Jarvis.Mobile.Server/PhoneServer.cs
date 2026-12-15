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
                if (app is not null && logger is not null)
                {
                    LogClosed(logger, "the setting Mobile.Server.Open is off");
                }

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
#pragma warning disable CA1031 // Called without anyone waiting (a changed setting): an error nobody logs would vanish.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            status = PhoneServerStatus.Closed(fixedPort ?? settings.Read(PhoneServerOptions.Section).Port) with { Problem = exception.Message };
            if (logger is not null)
            {
                LogFailed(logger, exception);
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
        var certificate = await PhoneServerCertificate.LoadOrCreateAsync(vault, logger).ConfigureAwait(false);
        var fingerprint = PhoneServerCertificate.FingerprintOf(certificate);

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
        {
            // Every address of the PC: the filter below keeps only the local network and the VPN.
            // Around HTTPS, two notes for the log (see ConnectionLog): who knocked, and whether TLS went through.
            kestrel.ListenAnyIP(port, listen =>
            {
                listen.Use(next => connection => NoteConnectionAsync(connection, next));
                listen.UseHttps(certificate);
                listen.Use(next => connection => NoteTlsAsync(connection, next));
            });
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = 64 * 1024;
        });

        // The link and the pairing belong to the host: the phones see the same Jarvis as the orb on the PC.
        builder.Services.AddSingleton(services.GetRequiredService<PhoneLinkDesk>());
        builder.Services.AddSingleton(services.GetRequiredService<IPairedPhones>());
        builder.Services.AddSingleton(services.GetRequiredService<PhonePairing>());
        builder.Services.AddSingleton(services.GetRequiredService<PhoneNoticeDesk>());
        if (services.GetService<Kazo.Jarvis.Features.Mobile.Calls.PhoneRingDesk>() is { } rings)
        {
            builder.Services.AddSingleton(rings);
        }

        if (services.GetService<Kazo.Jarvis.Features.Mobile.Calls.PhoneCallLog>() is { } callLog)
        {
            builder.Services.AddSingleton(callLog);
        }

        builder.Services.AddSingleton<IPhoneServer>(this);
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
        built.Use(NoteRequestAsync);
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
            var addresses = PhoneNetwork.AddressesOf(bound, Uri.UriSchemeHttps);
            status = new PhoneServerStatus(true, bound, addresses, fingerprint);
            if (logger is not null)
            {
                LogListening(logger, bound, string.Join(", ", addresses), fingerprint);
                if (addresses.Count == 0)
                {
                    LogNoAddress(logger);
                }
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
            if (logger is not null && stopped)
            {
                LogClosed(logger, "Jarvis stops");
            }

            services.GetRequiredService<PhoneVoiceDesk>().Attach(null);
            await running.StopAsync().ConfigureAwait(false);
            await running.DisposeAsync().ConfigureAwait(false);
        }
    }

    // Before anything else, so that a caller from the Internet learns nothing, not even that Jarvis listens there.
    private Task RefuseOutsidersAsync(HttpContext context, RequestDelegate next)
    {
        if (!PhoneNetwork.IsAllowed(context.Connection.RemoteIpAddress))
        {
            if (logger is not null)
            {
                LogOutsider(logger, PhoneNetwork.Shown(context.Connection.RemoteIpAddress));
            }

            context.Abort();
            return Task.CompletedTask;
        }

        return next(context);
    }

    // What each request got, never its query (the token of a WebSocket travels there).
    private async Task NoteRequestAsync(HttpContext context, RequestDelegate next)
    {
        if (context.Features.Get<Microsoft.AspNetCore.Connections.Features.IConnectionItemsFeature>() is { } connection)
        {
            connection.Items[Asked] = true;
        }

        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            if (logger is not null)
            {
                LogRequest(logger, context.Request.Method, context.Request.Path, context.Response.StatusCode, PhoneNetwork.Shown(context.Connection.RemoteIpAddress));
            }
        }
    }

    // The first note of a connection: a phone that leaves no such line never reached the PC (wrong address, another
    // network, or the Windows firewall).
    private async Task NoteConnectionAsync(Microsoft.AspNetCore.Connections.ConnectionContext connection, Microsoft.AspNetCore.Connections.ConnectionDelegate next)
    {
        if (logger is not null)
        {
            LogConnection(logger, connection.ConnectionId, PhoneNetwork.Shown(connection.RemoteEndPoint));
        }

        await next(connection).ConfigureAwait(false);

        // Kestrel ends a failed TLS handshake without a word above the debug level: said here. With TLS 1.3 the PC
        // has finished its part before the phone judges the certificate, so a phone that refuses it shows as a
        // connection that did TLS and then asked nothing.
        if (logger is null)
        {
            return;
        }

        if (!connection.Items.ContainsKey(TlsDone))
        {
            LogTlsFailed(logger, connection.ConnectionId, PhoneNetwork.Shown(connection.RemoteEndPoint));
        }
        else if (!connection.Items.ContainsKey(Asked))
        {
            LogNothingAsked(logger, connection.ConnectionId, PhoneNetwork.Shown(connection.RemoteEndPoint));
        }
    }

    private async Task NoteTlsAsync(Microsoft.AspNetCore.Connections.ConnectionContext connection, Microsoft.AspNetCore.Connections.ConnectionDelegate next)
    {
        connection.Items[TlsDone] = true;
        if (logger is not null)
        {
            var tls = connection.Features.Get<Microsoft.AspNetCore.Connections.Features.ITlsHandshakeFeature>();
            LogTlsDone(logger, connection.ConnectionId, tls?.Protocol.ToString() ?? "?");
        }

        await next(connection).ConfigureAwait(false);
    }

    private static readonly object TlsDone = new();
    private static readonly object Asked = new();

    [LoggerMessage(Level = LogLevel.Information, Message = "The phone server listens on port {Port}. Addresses for the phones: {Addresses}. Certificate SHA-256: {Fingerprint}. A phone that cannot connect and leaves no \"Connection ... from\" line below is stopped before Jarvis: check the address, the network of the phone, and the Windows firewall for this port.")]
    private static partial void LogListening(ILogger logger, int port, string addresses, string fingerprint);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone server found no local network or VPN address on this PC: a phone has nothing to reach.")]
    private static partial void LogNoAddress(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "The phone server is closed: {Reason}.")]
    private static partial void LogClosed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "The phone server could not be opened or closed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A caller from {Address} was cut: neither the local network nor a VPN.")]
    private static partial void LogOutsider(ILogger logger, string address);

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection {Connection} from {Remote}.")]
    private static partial void LogConnection(ILogger logger, string connection, string remote);

    [LoggerMessage(Level = LogLevel.Information, Message = "Connection {Connection}: TLS done ({Protocol}).")]
    private static partial void LogTlsDone(ILogger logger, string connection, string protocol);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Connection {Connection} from {Remote} ended before TLS was done: the caller does not speak HTTPS, or it refused the certificate of the PC.")]
    private static partial void LogTlsFailed(ILogger logger, string connection, string remote);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Connection {Connection} from {Remote} closed after TLS without asking anything: most likely the caller refused the certificate of the PC (a phone paired with another certificate must be paired again).")]
    private static partial void LogNothingAsked(ILogger logger, string connection, string remote);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Method} {Path} -> {Status} for {Remote}.")]
    private static partial void LogRequest(ILogger logger, string method, string path, int status, string remote);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone server could not listen on port {Port}.")]
    private static partial void LogNotListening(ILogger logger, int port, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone server has no certificate and stays closed.")]
    private static partial void LogNoCertificate(ILogger logger, Exception exception);
}
