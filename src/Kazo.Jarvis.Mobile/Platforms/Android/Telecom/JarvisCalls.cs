using Android.Content;
using Android.OS;
using Android.Telecom;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using AndroidUri = Android.Net.Uri;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// Declares the call of Jarvis to Android (ADR 0029, section 4): a self-managed phone account, then a call placed on
/// it, whose connection <see cref="JarvisConnectionService"/> hands back. Android creates the service itself, so this
/// static bridge carries the connection, the failure and the logger between them.
/// </summary>
public static partial class JarvisCalls
{
    /// <summary>How long Android has to hand the connection back before the call goes on without it.</summary>
    public static readonly TimeSpan PlaceTimeout = TimeSpan.FromSeconds(5);

    private const string AccountId = "jarvis";
    private static readonly Lock Gate = new();
    private static TaskCompletionSource<JarvisConnection?>? pending;

    /// <summary>The logger of the service and the connections, given by <see cref="AndroidCallAudio"/>.</summary>
    public static ILogger Logger { get; set; } = NullLogger.Instance;

    /// <summary>
    /// Places the call of Jarvis on Android, from Android 8 (self-managed calls). Never throws: a refusal is logged and
    /// gives <see langword="null"/>, and the call then goes on with the audio mode alone.
    /// </summary>
    /// <param name="context">The application.</param>
    /// <param name="pcName">The name of the PC, shown as the number called.</param>
    /// <param name="speaker">Whether the call starts on the speaker.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The connection, or <see langword="null"/>.</returns>
    public static async Task<JarvisConnection?> PlaceAsync(Context context, string pcName, bool speaker, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            LogTooOld(Logger, (int)Build.VERSION.SdkInt);
            return null;
        }

        // A call of Jarvis the user just accepted (ADR 0032, section 2) is already declared: it becomes this call.
        if (TakeAccepted() is { } accepted)
        {
            LogAdopted(Logger);
            return accepted;
        }

        try
        {
            if (context.GetSystemService(Context.TelecomService) is not TelecomManager telecom)
            {
                LogNoTelecom(Logger);
                return null;
            }

            var handle = RegisterAccount(context, telecom);
            if (!telecom.IsOutgoingCallPermitted(handle))
            {
                LogNotPermitted(Logger);
                return null;
            }

            var placed = new TaskCompletionSource<JarvisConnection?>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (Gate)
            {
                pending?.TrySetResult(null);
                pending = placed;
            }

            var extras = new Bundle();
            extras.PutParcelable(TelecomManager.ExtraPhoneAccountHandle, handle);
            extras.PutBoolean(TelecomManager.ExtraStartCallWithSpeakerphone, speaker);
            LogPlacing(Logger, (int)Build.VERSION.SdkInt, pcName);
            telecom.PlaceCall(AndroidUri.FromParts(PhoneAccount.SchemeSip, pcName, null)!, extras);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(PlaceTimeout);
            await using var registration = timeout.Token.Register(() => placed.TrySetResult(null));
            var connection = await placed.Task.ConfigureAwait(false);
            if (connection is null)
            {
                LogNotHandedBack(Logger, PlaceTimeout.TotalSeconds);
            }

            return connection;
        }
        catch (Exception exception) when (exception is Java.Lang.SecurityException or Java.Lang.IllegalArgumentException
            or Java.Lang.UnsupportedOperationException or Java.Lang.IllegalStateException)
        {
            // MANAGE_OWN_CALLS missing, or a device without self-managed calls.
            LogPlaceFailed(Logger, exception);
            return null;
        }
    }

    /// <summary>Registers the self-managed "Jarvis" account, once per call; Android keeps the last one.</summary>
    /// <param name="context">The application.</param>
    /// <param name="telecom">The telecom service.</param>
    /// <returns>The handle of the account.</returns>
    private static PhoneAccountHandle RegisterAccount(Context context, TelecomManager telecom)
    {
        var handle = new PhoneAccountHandle(new ComponentName(context, Java.Lang.Class.FromType(typeof(JarvisConnectionService))), AccountId);
        var builder = PhoneAccount.InvokeBuilder(handle, "Jarvis") ?? throw new Java.Lang.IllegalStateException("No phone account builder.");
        builder.SetCapabilities((int)PhoneAccountCapability.SelfManaged);
        builder.SetSupportedUriSchemes([PhoneAccount.SchemeSip]);
        telecom.RegisterPhoneAccount(builder.Build());
        return handle;
    }

    /// <summary>The service created the connection.</summary>
    /// <param name="connection">The connection.</param>
    internal static void Created(JarvisConnection connection)
    {
        LogCreated(Logger);
        TaskCompletionSource<JarvisConnection?>? waiting;
        lock (Gate)
        {
            (waiting, pending) = (pending, null);
        }

        if (waiting is null || !waiting.TrySetResult(connection))
        {
            // Nobody waits any more (too late): the call is hung up rather than left hanging.
            LogLate(Logger);
            connection.HangUp();
        }
    }

    /// <summary>Android refused to create the connection.</summary>
    /// <param name="reason">Why, for the log.</param>
    internal static void Failed(string reason)
    {
        LogFailed(Logger, reason);
        TaskCompletionSource<JarvisConnection?>? waiting;
        lock (Gate)
        {
            (waiting, pending) = (pending, null);
        }

        waiting?.TrySetResult(null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: the call of Jarvis the user accepted becomes the call going on.")]
    private static partial void LogAdopted(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: Android {Api} has no self-managed calls; the call uses the audio mode alone.")]
    private static partial void LogTooOld(ILogger logger, int api);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: no telecom service on this device; the call uses the audio mode alone.")]
    private static partial void LogNoTelecom(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: an outgoing call is not permitted now (another call going on?); the call uses the audio mode alone.")]
    private static partial void LogNotPermitted(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: placing the call of Jarvis on Android {Api} to {Pc}.")]
    private static partial void LogPlacing(ILogger logger, int api, string pc);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: Android did not hand the connection back within {Seconds} s; the call uses the audio mode alone.")]
    private static partial void LogNotHandedBack(ILogger logger, double seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: the call could not be placed; the call uses the audio mode alone.")]
    private static partial void LogPlaceFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: the connection of Jarvis is created and active.")]
    private static partial void LogCreated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: a connection came after the wait; it is hung up.")]
    private static partial void LogLate(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: {Reason}")]
    private static partial void LogFailed(ILogger logger, string reason);
}
