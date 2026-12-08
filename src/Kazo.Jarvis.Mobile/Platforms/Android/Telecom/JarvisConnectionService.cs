using Android.App;
using Android.Telecom;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The self-managed call service of Jarvis (ADR 0029, section 4): Android asks it for the connection of a call placed
/// by <see cref="JarvisCalls"/>, or for a call of Jarvis to the phone (ADR 0032). The call is then known to Android like a phone call: the car (Android Auto), a
/// Bluetooth headset and the other communication devices see it, route its sound and can hang it up.
/// </summary>
[Service(
    Name = "ca.kazo.jarvis.JarvisConnectionService",
    Permission = "android.permission.BIND_TELECOM_CONNECTION_SERVICE",
    Exported = true)]
[IntentFilter(["android.telecom.ConnectionService"])]
public sealed class JarvisConnectionService : ConnectionService
{
    /// <inheritdoc />
    public override Connection? OnCreateOutgoingConnection(PhoneAccountHandle? connectionManagerPhoneAccount, ConnectionRequest? request)
    {
        var connection = new JarvisConnection(JarvisCalls.Logger);
        connection.ConnectionProperties = ConnectionProperties.SelfManaged;
        connection.ConnectionCapabilities = ConnectionCapability.Mute;
        connection.AudioModeIsVoip = true;
        if (request?.Address is { } address)
        {
            connection.SetAddress(address, Android.Telecom.Presentation.Allowed);
        }

        connection.SetCallerDisplayName("Jarvis", Android.Telecom.Presentation.Allowed);

        // Jarvis picks up at once (ADR 0029, section 4): the call goes straight from dialing to active.
        connection.SetDialing();
        connection.SetActive();
        JarvisCalls.Created(connection);
        return connection;
    }

    /// <inheritdoc />
    public override Connection? OnCreateIncomingConnection(PhoneAccountHandle? connectionManagerPhoneAccount, ConnectionRequest? request)
    {
        // A call of Jarvis to the phone (ADR 0032, section 2): it rings until the PC gives it to this phone or stops it.
        var ring = Guid.TryParse(request?.Extras?.GetString(JarvisCalls.RingExtra), out var id) ? id : (Guid?)null;
        var connection = new JarvisConnection(JarvisCalls.Logger, ring ?? JarvisCalls.Ringing?.Id);
        connection.ConnectionProperties = ConnectionProperties.SelfManaged;
        connection.ConnectionCapabilities = ConnectionCapability.Mute;
        connection.AudioModeIsVoip = true;
        if (request?.Address is { } address)
        {
            connection.SetAddress(address, Android.Telecom.Presentation.Allowed);
        }

        connection.SetCallerDisplayName("Jarvis", Android.Telecom.Presentation.Allowed);
        connection.SetRinging();
        JarvisCalls.IncomingCreated(connection);
        return connection;
    }

    /// <inheritdoc />
    public override void OnCreateIncomingConnectionFailed(PhoneAccountHandle? connectionManagerPhoneAccount, ConnectionRequest? request)
    {
        JarvisCalls.IncomingRefused(this);
    }

    /// <inheritdoc />
    public override void OnCreateOutgoingConnectionFailed(PhoneAccountHandle? connectionManagerPhoneAccount, ConnectionRequest? request)
    {
        // Android refused the call, most often because another call (a real phone call) is going on.
        JarvisCalls.Failed("Android refused the outgoing call (another call may be going on).");
    }
}
