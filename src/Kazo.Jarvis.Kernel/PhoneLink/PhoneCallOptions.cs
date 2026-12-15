using Kazo.Jarvis.Kernel.Settings;

namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// When Jarvis rings the phones (ADR 0032, sections 1 and 5), section <c>Mobile.Calls</c> of <c>config.json</c>. Set on
/// the « Téléphones » page of the PC, next to the delay of the notifications.
/// </summary>
public sealed record PhoneCallOptions
{
    /// <summary>The default delay between the notification of a request and the call: 10 minutes (ADR 0032, section 1).</summary>
    public const int DefaultDelayMinutes = 10;

    /// <summary>The longest delay before the call.</summary>
    public const int MaxDelayMinutes = 240;

    /// <summary>The most retries after a missed call (ADR 0032, section 5; provisional).</summary>
    public const int MaxRetries = 5;

    /// <summary>The default delay between two calls of the same request.</summary>
    public const int DefaultRetryDelayMinutes = 5;

    /// <summary>The longest delay between two calls of the same request.</summary>
    public const int MaxRetryDelayMinutes = 30;

    /// <summary>
    /// The key of the « Appels » page of the settings window (ADR 0032, section 7), so that the conversation window
    /// opens it without knowing the slice of the calls.
    /// </summary>
    public const string LogPageKey = "Mobile.CallLog";

    /// <summary>The section.</summary>
    public static SettingsSection<PhoneCallOptions> Section { get; } = new("Mobile.Calls", () => new PhoneCallOptions(), Validate);

    /// <summary>Whether Jarvis rings the phones at all; off, a request stays a notification ("jamais").</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Minutes between the notification of a request and the call, from 1 to <see cref="MaxDelayMinutes"/>.</summary>
    public int DelayMinutes { get; init; } = DefaultDelayMinutes;

    /// <summary>Calls after a missed one: 0 by default (Benoit, ADR 0032, question 5), at most <see cref="MaxRetries"/>.</summary>
    public int Retries { get; init; }

    /// <summary>Minutes between two calls of the same request, from 1 to <see cref="MaxRetryDelayMinutes"/>.</summary>
    public int RetryDelayMinutes { get; init; } = DefaultRetryDelayMinutes;

    /// <summary>The delay before the call.</summary>
    public TimeSpan Delay => TimeSpan.FromMinutes(Math.Clamp(DelayMinutes, 1, MaxDelayMinutes));

    /// <summary>The delay between two calls.</summary>
    public TimeSpan RetryDelay => TimeSpan.FromMinutes(Math.Clamp(RetryDelayMinutes, 1, MaxRetryDelayMinutes));

    private static IReadOnlyList<string> Validate(PhoneCallOptions options)
    {
        var problems = new List<string>();
        if (options.DelayMinutes is < 1 or > MaxDelayMinutes)
        {
            problems.Add($"The delay before a call is between 1 and {MaxDelayMinutes} minutes.");
        }

        if (options.Retries is < 0 or > MaxRetries)
        {
            problems.Add($"The retries are between 0 and {MaxRetries}.");
        }

        if (options.RetryDelayMinutes is < 1 or > MaxRetryDelayMinutes)
        {
            problems.Add($"The delay between two calls is between 1 and {MaxRetryDelayMinutes} minutes.");
        }

        return problems;
    }
}
