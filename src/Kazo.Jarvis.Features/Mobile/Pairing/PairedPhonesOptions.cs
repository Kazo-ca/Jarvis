using Kazo.Jarvis.Kernel.Settings;

namespace Kazo.Jarvis.Features.Mobile.Pairing;

/// <summary>
/// The paired phones (US4.3), section <c>Mobile.Phones</c> of <c>config.json</c>: their names and dates only. The
/// fingerprint of each token is in the vault (ADR 0028, section 3); the token itself is kept by the phone alone.
/// </summary>
public sealed record PairedPhonesOptions
{
    /// <summary>The section.</summary>
    public static SettingsSection<PairedPhonesOptions> Section { get; } = new("Mobile.Phones", () => new PairedPhonesOptions());

    /// <summary>The phones, in the order they were paired.</summary>
    public IReadOnlyList<PairedPhoneEntry> Phones { get; init; } = [];
}

/// <summary>One paired phone.</summary>
public sealed record PairedPhoneEntry
{
    /// <summary>Its identity; also names its secret in the vault.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>The name it gave.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>When it was paired.</summary>
    public DateTimeOffset PairedAt { get; init; }

    /// <summary>When it last reached the PC, to the hour; <see langword="null"/> before its first link.</summary>
    public DateTimeOffset? LastSeen { get; init; }
}
