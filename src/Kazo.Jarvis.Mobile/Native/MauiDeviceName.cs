using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.Maui.Devices;

namespace Kazo.Jarvis.Mobile.Native;

/// <summary>The name of the phone as set in Android, shown in the list of phones of the PC (US4.3).</summary>
public sealed class MauiDeviceName : IDeviceName
{
    /// <inheritdoc />
    public string Name => string.IsNullOrWhiteSpace(DeviceInfo.Current.Name) ? DeviceInfo.Current.Model : DeviceInfo.Current.Name;
}
