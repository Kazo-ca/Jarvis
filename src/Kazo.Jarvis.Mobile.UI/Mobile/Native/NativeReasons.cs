namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>The reasons a native function may be unavailable; text keys the screens translate.</summary>
public static class NativeReasons
{
    /// <summary>This phone or browser has no such function.</summary>
    public const string NotSupported = "NotSupported";

    /// <summary>The user refused the permission.</summary>
    public const string PermissionDenied = "PermissionDenied";

    /// <summary>The browser gives the microphone only to a page in HTTPS or on localhost.</summary>
    public const string InsecurePage = "InsecurePage";

    /// <summary>No device can be opened (no microphone, or it is used by another app).</summary>
    public const string NoDevice = "NoDevice";
}

/// <summary>A native function cannot be used now; the screen shows <see cref="Availability"/>.</summary>
public sealed class NativeUnavailableException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="availability">Why it cannot be used.</param>
    /// <param name="inner">The platform error, if any.</param>
    public NativeUnavailableException(NativeAvailability availability, Exception? inner = null)
        : base($"Native function unavailable: {availability?.Reason}", inner)
    {
        Availability = availability ?? NativeAvailability.Unavailable(NativeReasons.NotSupported);
    }

    /// <summary>Creates the exception for a reason.</summary>
    /// <param name="reason">A key of <see cref="NativeReasons"/>.</param>
    public NativeUnavailableException(string reason)
        : this(NativeAvailability.Unavailable(reason))
    {
    }

    /// <summary>Why it cannot be used.</summary>
    public NativeAvailability Availability { get; }
}
