using Kazo.Jarvis.Kernel.Settings;

namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// When the phones are notified (ADR 0030, section 3), section <c>Mobile.Notifications</c> of <c>config.json</c>. Set on
/// the « Téléphones » page of the PC.
/// </summary>
public sealed record PhoneNoticeOptions
{
    /// <summary>The default delay without activity at the PC: 5 minutes (Benoit's answer, ADR 0030).</summary>
    public const int DefaultInactivityMinutes = 5;

    /// <summary>The longest delay the page accepts.</summary>
    public const int MaxInactivityMinutes = 240;

    /// <summary>The section.</summary>
    public static SettingsSection<PhoneNoticeOptions> Section { get; } = new(
        "Mobile.Notifications",
        () => new PhoneNoticeOptions(),
        options => options.InactivityMinutes is < 0 or > MaxInactivityMinutes
            ? [$"The delay without activity is between 0 and {MaxInactivityMinutes} minutes."]
            : []);

    /// <summary>
    /// The minutes without keyboard, mouse or a Jarvis turn started at the PC before the phones are notified; 0 notifies
    /// at once.
    /// </summary>
    public int InactivityMinutes { get; init; } = DefaultInactivityMinutes;

    /// <summary>The delay as a time span.</summary>
    public TimeSpan Inactivity => TimeSpan.FromMinutes(Math.Clamp(InactivityMinutes, 0, MaxInactivityMinutes));
}
