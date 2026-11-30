using Android.App;
using Android.Runtime;

namespace Kazo.Jarvis.Mobile;

/// <summary>The Android application, which starts MAUI.</summary>
[Application]
public sealed class MainApplication : MauiApplication
{
    /// <summary>Called by Android.</summary>
    /// <param name="handle">The Java object.</param>
    /// <param name="ownership">Who owns it.</param>
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    /// <inheritdoc />
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
