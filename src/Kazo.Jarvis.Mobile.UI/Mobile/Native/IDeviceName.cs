namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>The name of the phone, as the user named it in Android; the PC shows it in its list of phones (US4.3).</summary>
public interface IDeviceName
{
    /// <summary>The name.</summary>
    string Name { get; }
}
