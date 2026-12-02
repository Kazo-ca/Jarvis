namespace Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;

/// <summary>
/// How a slice asks for the journal screen without knowing it: <c>PhoneApp</c>, which composes the screens, listens
/// and shows it above the screen in place. One per phone screen.
/// </summary>
public sealed class PhoneJournalDoor
{
    /// <summary>Raised when a slice asks for the journal screen.</summary>
    public event Action? Asked;

    /// <summary>Asks for the journal screen.</summary>
    public void Open() => Asked?.Invoke();
}
