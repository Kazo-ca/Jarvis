namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Whether a native function of the phone can be used here, and why not (ADR 0028, section 5): the screen greys out
/// what is unavailable and says why, instead of hiding it or failing on tap.
/// </summary>
/// <param name="IsAvailable">Whether it can be used.</param>
/// <param name="Reason">Why not, as a text key the screen translates; <see langword="null"/> when available.</param>
public sealed record NativeAvailability(bool IsAvailable, string? Reason = null)
{
    /// <summary>Usable.</summary>
    public static NativeAvailability Available { get; } = new(true);

    /// <summary>Not usable.</summary>
    /// <param name="reason">Why, as a text key.</param>
    /// <returns>The availability.</returns>
    public static NativeAvailability Unavailable(string reason) => new(false, reason);
}
