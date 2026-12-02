using Android.Telecom;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Mobile.Voice;

/// <summary>
/// The call of Jarvis as Android sees it (ADR 0029, section 4). It tells <see cref="JarvisCalls"/> when Android, the car
/// or a headset hangs up, and when the sound moves (a Bluetooth device comes or goes).
/// </summary>
public sealed partial class JarvisConnection : Connection
{
    private readonly ILogger logger;
    private int ended;

    /// <summary>Creates the connection.</summary>
    /// <param name="logger">Where its events are written, for the tests on a real phone.</param>
    public JarvisConnection(ILogger logger)
    {
        this.logger = logger;
    }

    /// <summary>Hung up outside the app: the car, a headset, Android (another call).</summary>
    public event Action? EndedOutside;

    /// <summary>The route of the sound or the routes usable changed.</summary>
    public event Action? RouteChanged;

    /// <summary>Whether the call is over.</summary>
    public bool Ended => Volatile.Read(ref ended) == 1;

    /// <summary>The app hangs up: Android is told, and the connection is destroyed.</summary>
    public void HangUp()
    {
        if (Interlocked.Exchange(ref ended, 1) == 1)
        {
            return;
        }

        LogHungUpByApp(logger);
        SetDisconnected(new DisconnectCause(Causes.Local));
        Destroy();
    }

    /// <inheritdoc />
    public override void OnDisconnect()
    {
        LogDisconnectAsked(logger);
        EndOutside(Causes.Local);
    }

    /// <inheritdoc />
    public override void OnAbort()
    {
        LogAborted(logger);
        EndOutside(Causes.Other);
    }

    /// <inheritdoc />
    public override void OnStateChanged(CallState state)
    {
        LogState(logger, state);
        base.OnStateChanged(state);
    }

    // Deprecated in Android 14 for the call endpoints, but still called; the endpoints are logged beside it.
#pragma warning disable CS0618, CA1422
    /// <inheritdoc />
    public override void OnCallAudioStateChanged(CallAudioState? state)
    {
        if (state is not null)
        {
            LogAudioState(logger, CallAudioState.AudioRouteToString(state.Route), CallAudioState.AudioRouteToString(state.SupportedRouteMask), state.IsMuted);
        }

        RouteChanged?.Invoke();
    }
#pragma warning restore CS0618, CA1422

    private void EndOutside(Causes cause)
    {
        if (Interlocked.Exchange(ref ended, 1) == 1)
        {
            return;
        }

        SetDisconnected(new DisconnectCause(cause));
        Destroy();
        EndedOutside?.Invoke();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: the app hangs up the call of Jarvis.")]
    private static partial void LogHungUpByApp(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: hung up outside the app (car, headset or Android).")]
    private static partial void LogDisconnectAsked(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telecom: the call of Jarvis was aborted by Android.")]
    private static partial void LogAborted(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: call state {State}.")]
    private static partial void LogState(ILogger logger, CallState state);

    [LoggerMessage(Level = LogLevel.Information, Message = "Telecom: sound on {Route}, usable {Routes}, muted {Muted}.")]
    private static partial void LogAudioState(ILogger logger, string? route, string? routes, bool muted);
}
