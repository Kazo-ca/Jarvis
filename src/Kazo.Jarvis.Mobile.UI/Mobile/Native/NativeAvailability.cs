namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Whether a native function works where the phone screen runs (ADR 0028, section 5). The screen greys out a function
/// that is not available and says why, instead of hiding it or failing on click.
/// </summary>
/// <param name="IsAvailable">Whether the function works here.</param>
/// <param name="Reason">
/// Why it does not: a short key (<see cref="NativeReasons"/> for the voice) that the screen may translate, and that the
/// log shows as it is.
/// </param>
public sealed record NativeAvailability(bool IsAvailable, string? Reason = null)
{
    /// <summary>The function works.</summary>
    public static NativeAvailability Available { get; } = new(true);

    /// <summary>The function does not work here.</summary>
    /// <param name="reason">Why, as a short key.</param>
    /// <returns>The availability.</returns>
    public static NativeAvailability Unavailable(string reason) => new(false, reason);
}
