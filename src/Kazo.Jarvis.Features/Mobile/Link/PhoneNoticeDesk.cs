using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Features.Mobile.Link;

/// <summary>
/// The notification desk of the phones (ADR 0030, sections 2 and 3). It follows the open approval request and the
/// announcements, waits until the PC has seen no activity for the delay of <see cref="PhoneNoticeOptions"/>, then
/// raises <see cref="Notified"/>; a request closed on the PC raises <see cref="Withdrawn"/>. The hub of
/// <c>Kazo.Jarvis.Mobile.Server</c> carries both to every connected phone. An answer from a phone comes back through
/// <see cref="Answer"/>.
/// </summary>
public sealed partial class PhoneNoticeDesk : IEventHandler<TurnStarted>, IEventHandler<AnnouncementToSay>, IEventHandler<Kazo.Jarvis.Kernel.Messages.Permissions.ConfirmationOnPhoneRequested>, IDisposable
{
    /// <summary>How often the desk checks whether the delay is reached.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(15);

    /// <summary>An announcement older than this is not sent any more (ADR 0030, section 3; provisional).</summary>
    public static readonly TimeSpan AnnouncementLifetime = TimeSpan.FromMinutes(30);

    /// <summary>How long a text typed on a phone marks the next typed turn as the phone's, not the PC's.</summary>
    private static readonly TimeSpan PhoneTextWindow = TimeSpan.FromSeconds(10);

    private const string AnnouncementTitle = "Jarvis";

    private readonly IOpenConfirmations? confirmations;
    private readonly IUserActivity? activity;
    private readonly ISettingsStore? settings;
    private readonly TimeProvider time;
    private readonly ILogger logger;
    private readonly IMessageBus? bus;
    private readonly ITimer ticker;
    private readonly Lock gate = new();
    private readonly SemaphoreSlim sending = new(1, 1);
    private readonly List<(PhoneNotice Notice, DateTimeOffset At)> announcements = [];
    private (PhoneNotice Notice, bool Sent)? request;
    private DateTimeOffset lastPcTurn = DateTimeOffset.MinValue;
    private (string Text, DateTimeOffset At)? phoneText;
    private bool waitingLogged;

    /// <summary>Creates the desk and starts following the open request.</summary>
    /// <param name="time">The clock, for the delay and the age of the announcements.</param>
    /// <param name="confirmations">The open request; none in a host without confirmations.</param>
    /// <param name="activity">The activity at the PC; without it the PC is taken as idle.</param>
    /// <param name="settings">The delay; without it the default.</param>
    /// <param name="logger">Logs each notice sent, withdrawn, waited for or dropped, and each answer.</param>
    /// <param name="bus">Where <see cref="PhoneNoticeSent"/> goes once a notice is sent, for the calls (ADR 0032, section 1).</param>
    public PhoneNoticeDesk(
        TimeProvider time,
        IOpenConfirmations? confirmations = null,
        IUserActivity? activity = null,
        ISettingsStore? settings = null,
        ILogger<PhoneNoticeDesk>? logger = null,
        IMessageBus? bus = null)
    {
        this.bus = bus;
        ArgumentNullException.ThrowIfNull(time);
        this.time = time;
        this.confirmations = confirmations;
        this.activity = activity;
        this.settings = settings;
        this.logger = logger ?? NullLogger<PhoneNoticeDesk>.Instance;
        if (confirmations is not null)
        {
            confirmations.Changed += OnConfirmationsChanged;
        }

        ticker = time.CreateTimer(_ => _ = CheckAsync(), null, CheckEvery, CheckEvery);
        Follow(confirmations?.Current);
    }

    /// <summary>Raised when a notice must go to the phones.</summary>
    public event Func<PhoneNotice, Task>? Notified;

    /// <summary>Raised when the request of a notice is closed: the phones remove it.</summary>
    public event Func<Guid, Task>? Withdrawn;

    /// <summary>The request waiting for the user, for the app's screen (ADR 0030, section 5), whatever the activity at the PC.</summary>
    /// <remarks>Read from the confirmations themselves, which set it before the orb shows the request.</remarks>
    public PhoneNotice? OpenRequest => confirmations?.Current is { } open ? NoticeOf(open) : null;

    /// <summary>The time the PC has been without activity: keyboard, mouse, or a Jarvis turn started at the PC.</summary>
    /// <returns>The time.</returns>
    public TimeSpan IdleFor()
    {
        var input = activity?.SinceLastInput() ?? TimeSpan.MaxValue;
        DateTimeOffset turn;
        lock (gate)
        {
            turn = lastPcTurn;
        }

        var sinceTurn = turn == DateTimeOffset.MinValue ? TimeSpan.MaxValue : time.GetUtcNow() - turn;
        return input < sinceTurn ? input : sinceTurn;
    }

    /// <summary>
    /// Forgets the turns started at the PC, as if the last one were long ago. For a host that simulates the user leaving
    /// the PC (the Web test host), whose clock cannot be moved.
    /// </summary>
    public void ForgetPcTurns()
    {
        lock (gate)
        {
            lastPcTurn = DateTimeOffset.MinValue;
        }
    }

    /// <summary>
    /// A text typed on a phone is about to start a turn: that turn is the phone's, not activity at the PC (ADR 0030,
    /// section 3).
    /// </summary>
    /// <param name="text">The text as the phone sent it.</param>
    public void TypedOnPhone(string text)
    {
        lock (gate)
        {
            phoneText = (text.Trim(), time.GetUtcNow());
        }
    }

    /// <summary>"Approve" or "Refuse" from a phone (ADR 0030, section 4).</summary>
    /// <param name="id">The request shown on the phone.</param>
    /// <param name="approved">Approve or refuse.</param>
    /// <param name="phone">The name of the phone, for the log.</param>
    /// <param name="inApp">Whether it comes from the open app rather than from the notification.</param>
    /// <returns>Whether the PC took it.</returns>
    public bool Answer(Guid id, bool approved, string phone, bool inApp)
    {
        if (confirmations is null)
        {
            LogNoConfirmations(id, phone);
            return false;
        }

        var taken = confirmations.AnswerFromPhone(id, approved, phone, inApp);
        LogAnswer(id, phone, approved, inApp, taken);
        return taken;
    }

    /// <summary>Raised when the phone of a call must show its unlock prompt for the open request (ADR 0032, section 6).</summary>
    public event Func<string, PhoneConfirmation, Task>? ConfirmOnPhone;

    /// <summary>The end of the unlock prompt of the phone of a call (ADR 0032, section 6).</summary>
    /// <param name="id">The request shown on the phone.</param>
    /// <param name="result">How the prompt ended.</param>
    /// <param name="phone">The name of the phone, for the log.</param>
    /// <returns>Whether the PC took it.</returns>
    public bool AnswerUnlock(Guid id, PhoneUnlockResult result, string phone)
    {
        if (confirmations is null)
        {
            LogNoConfirmations(id, phone);
            return false;
        }

        return confirmations.AnswerFromCall(id, result, phone);
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(Kazo.Jarvis.Kernel.Messages.Permissions.ConfirmationOnPhoneRequested message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (ConfirmOnPhone is { } send)
        {
            await send(message.Phone, new PhoneConfirmation(message.Id, message.Summary, message.Critical)).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(TurnStarted message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A turn of a phone or an announcement is not someone at the PC.
        if (message.Device is not null || message.Input == TurnInput.Announcement)
        {
            return ValueTask.CompletedTask;
        }

        lock (gate)
        {
            var now = time.GetUtcNow();
            if (message.Input == TurnInput.Text
                && phoneText is { } typed
                && now - typed.At <= PhoneTextWindow
                && string.Equals(typed.Text, message.Text?.Trim(), StringComparison.Ordinal))
            {
                phoneText = null;
                return ValueTask.CompletedTask;
            }

            lastPcTurn = now;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(AnnouncementToSay message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var notice = new PhoneNotice(Guid.NewGuid(), PhoneNoticeKind.Announcement, AnnouncementTitle, message.Text, false);
        lock (gate)
        {
            announcements.Add((notice, time.GetUtcNow()));
        }

        LogAnnouncementQueued(notice.Id);
        await CheckAsync().ConfigureAwait(false);
    }

    /// <summary>Sends what is due: called by the timer, and after each change. Public for the tests.</summary>
    /// <returns>When it is sent.</returns>
    public async Task CheckAsync()
    {
        await sending.WaitAsync().ConfigureAwait(false);
        try
        {
            var idle = IdleFor();
            var delay = (settings?.Read(PhoneNoticeOptions.Section) ?? new PhoneNoticeOptions()).Inactivity;
            var due = new List<PhoneNotice>();
            lock (gate)
            {
                var now = time.GetUtcNow();
                foreach (var old in announcements.Where(entry => now - entry.At > AnnouncementLifetime).ToArray())
                {
                    announcements.Remove(old);
                    LogAnnouncementExpired(old.Notice.Id);
                }

                var pending = (request is { Sent: false } ? 1 : 0) + announcements.Count;
                if (pending == 0)
                {
                    waitingLogged = false;
                    return;
                }

                if (idle < delay)
                {
                    if (!waitingLogged)
                    {
                        waitingLogged = true;
                        LogWaiting(pending, idle, delay);
                    }

                    return;
                }

                waitingLogged = false;
                if (request is { Sent: false } open)
                {
                    request = (open.Notice, true);
                    due.Add(open.Notice);
                }

                due.AddRange(announcements.Select(entry => entry.Notice));
                announcements.Clear();
            }

            foreach (var notice in due)
            {
                await SendAsync(notice, idle).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCheckFailed(exception);
        }
        finally
        {
            sending.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (confirmations is not null)
        {
            confirmations.Changed -= OnConfirmationsChanged;
        }

        ticker.Dispose();
        sending.Dispose();
    }

    private async Task SendAsync(PhoneNotice notice, TimeSpan idle)
    {
        if (Notified is not { } notified)
        {
            LogNobodyToNotify(notice.Id, notice.Kind);
            return;
        }

        LogNotify(notice.Id, notice.Kind, notice.Critical, idle);
        await notified(notice).ConfigureAwait(false);
        if (bus is not null)
        {
            await bus.PublishAsync(new PhoneNoticeSent(notice.Id, notice.Kind)).ConfigureAwait(false);
        }
    }

    private void OnConfirmationsChanged()
    {
        var closed = Follow(confirmations?.Current);
        _ = AfterChangeAsync(closed);
    }

    private async Task AfterChangeAsync(Guid? closed)
    {
        try
        {
            if (closed is { } id && Withdrawn is { } withdrawn)
            {
                LogWithdraw(id);
                await withdrawn(id).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCheckFailed(exception);
        }

        await CheckAsync().ConfigureAwait(false);
    }

    // Follows the open request; returns the one that closed, if any. Every closed request is withdrawn, sent or not:
    // the app's screen may show it from the snapshot.
    private Guid? Follow(OpenConfirmation? open)
    {
        lock (gate)
        {
            if (request?.Notice.Id == open?.Id)
            {
                return null;
            }

            var closed = request?.Notice.Id;
            request = open is null ? null : (NoticeOf(open), false);
            if (open is not null)
            {
                LogRequestOpened(open.Id, open.Request.Class == ActionClass.Critical);
            }

            return closed;
        }
    }

    private static PhoneNotice NoticeOf(OpenConfirmation open) =>
        new(open.Id, PhoneNoticeKind.Interaction, open.Request.Requester.Name, open.Summary, open.Request.Class == ActionClass.Critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: request {Id} opened (critical: {Critical}); the phones get it once the PC is idle")]
    private partial void LogRequestOpened(Guid id, bool critical);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: announcement {Id} queued")]
    private partial void LogAnnouncementQueued(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: announcement {Id} dropped, older than the lifetime")]
    private partial void LogAnnouncementExpired(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: {Count} waiting; the PC is idle for {Idle}, the delay is {Delay}")]
    private partial void LogWaiting(int count, TimeSpan idle, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: sending {Id} ({Kind}, critical: {Critical}); the PC is idle for {Idle}")]
    private partial void LogNotify(Guid id, PhoneNoticeKind kind, bool critical, TimeSpan idle);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: {Id} ({Kind}) is due but no phone server carries it")]
    private partial void LogNobodyToNotify(Guid id, PhoneNoticeKind kind);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: request {Id} closed, withdrawn from the phones")]
    private partial void LogWithdraw(Guid id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone notices: answer from {Phone} for {Id} (approved: {Approved}, in the app: {InApp}) taken: {Taken}")]
    private partial void LogAnswer(Guid id, string phone, bool approved, bool inApp, bool taken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Phone notices: answer from {Phone} for {Id} ignored, this host has no confirmation requests")]
    private partial void LogNoConfirmations(Guid id, string phone);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Phone notices: sending failed")]
    private partial void LogCheckFailed(Exception exception);
}
