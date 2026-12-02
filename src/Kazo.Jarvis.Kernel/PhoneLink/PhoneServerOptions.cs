using Kazo.Jarvis.Kernel.Settings;

namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// The settings of the PC server the phones reach (ADR 0028, section 3; US4.1), section <c>Mobile.Server</c> of
/// <c>config.json</c>. Closed by default. In the kernel because the native server of the host and the phones page both
/// read it.
/// </summary>
public sealed record PhoneServerOptions
{
    /// <summary>The port used when none is set: next to the one of the local server (47821).</summary>
    public const int DefaultPort = 47822;

    /// <summary>The section.</summary>
    public static SettingsSection<PhoneServerOptions> Section { get; } = new("Mobile.Server", () => new PhoneServerOptions(), Validate);

    /// <summary>Whether the server listens on the local network (US4.1). Off by default.</summary>
    public bool Open { get; init; }

    /// <summary>The port, the same on every address of the PC.</summary>
    public int Port { get; init; } = DefaultPort;

    private static IReadOnlyList<string> Validate(PhoneServerOptions value) =>
        value.Port is < 1024 or > 65535 ? ["The port goes from 1024 to 65535."] : [];
}
