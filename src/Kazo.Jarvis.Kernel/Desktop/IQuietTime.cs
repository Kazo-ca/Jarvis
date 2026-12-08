namespace Kazo.Jarvis.Kernel.Desktop;

/// <summary>
/// Whether Jarvis must keep quiet now (ADR 0032, sections 4 and 9): one range of quiet hours for the whole of Jarvis,
/// plus the quiet period the user accepted for once (« je vais dormir », ADR 0021, section 9). The announcements of
/// the Claude Code sessions keep it and set it; the calls to the phone read it, without referencing that slice
/// (ADR 0002).
/// </summary>
public interface IQuietTime
{
    /// <summary>Raised after a quiet period started or was ended by the user; on any thread. A change of the quiet
    /// hours in the settings does not raise it: read <see cref="IsQuiet"/> when it matters.</summary>
    event Action? Changed;

    /// <summary>Whether nothing must be said, and no phone rung, now.</summary>
    bool IsQuiet { get; }

    /// <summary>Whether quiet hours are set in the settings.</summary>
    bool HasHours { get; }

    /// <summary>When the quiet period of the moment ends, or <see langword="null"/> when there is none.</summary>
    DateTimeOffset? PeriodEnd { get; }
}
