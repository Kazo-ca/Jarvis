using Kazo.Jarvis.Kernel.Desktop;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// Simulated <see cref="IUserActivity"/> (ADR 0030, section 3): the user is at the PC until the page says they left,
/// then idle for as long as needed.
/// </summary>
public sealed class SimulatedUserActivity : IUserActivity
{
    /// <summary>Whether the user left the PC.</summary>
    public bool Away { get; set; }

    /// <inheritdoc />
    public TimeSpan SinceLastInput() => Away ? TimeSpan.MaxValue : TimeSpan.Zero;
}
