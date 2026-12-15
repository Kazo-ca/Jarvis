using Kazo.Jarvis.Features.Mobile.Calls;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The hub the phones connect to (ADR 0028, section 3). It answers nothing without the token of a paired phone
/// (US4.2): a connection without one is closed at once. Each method only hands over to <see cref="PhoneLinkDesk"/>.
/// </summary>
public sealed partial class PhoneLinkHub : Hub
{
    private readonly PhoneLinkDesk desk;
    private readonly IPairedPhones phones;
    private readonly PhoneVoiceDesk voice;
    private readonly PhoneConnections connections;
    private readonly PhoneVoiceChannel channel;
    private readonly ILogger logger;
    private readonly PhoneNoticeDesk notices;
    private readonly IPhoneServer? server;
    private readonly PhoneRingDesk? rings;
    private readonly PhoneCallLog? callLog;

    /// <summary>Creates the hub for one call.</summary>
    /// <param name="desk">The PC side of the link.</param>
    /// <param name="phones">The phones allowed.</param>
    /// <param name="voice">The PC side of the phone voice (ADR 0029).</param>
    /// <param name="connections">The open links of each phone, closed when their phone is revoked.</param>
    /// <param name="channel">The voice sent to the phones, told when a sentence was played.</param>
    /// <param name="notices">The notifications of the phones, which take their answers (ADR 0030).</param>
    /// <param name="logger">Logs who connects, what is asked and what the phone itself reports; never a token.</param>
    /// <param name="server">The phone server, whose addresses the phone learns (US4.11); none in a test.</param>
    /// <param name="rings">The calls from Jarvis, which take "Accept" and "Decline" (ADR 0032); none in a host without them.</param>
    /// <param name="callLog">The call log, read by the "Calls" screen of the app (ADR 0032, section 7); none in a host without it.</param>
    public PhoneLinkHub(PhoneLinkDesk desk, IPairedPhones phones, PhoneVoiceDesk voice, PhoneConnections connections, PhoneVoiceChannel channel, PhoneNoticeDesk notices, ILogger<PhoneLinkHub>? logger = null, IPhoneServer? server = null, PhoneRingDesk? rings = null, PhoneCallLog? callLog = null)
    {
        this.callLog = callLog;
        this.rings = rings;
        this.server = server;
        this.notices = notices;
        this.logger = logger ?? NullLogger<PhoneLinkHub>.Instance;
        this.channel = channel;
        this.desk = desk;
        this.phones = phones;
        this.voice = voice;
        this.connections = connections;
    }

    /// <inheritdoc />
    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        var token = TokenOf(http);
        var phone = await phones.FindAsync(token, Context.ConnectionAborted).ConfigureAwait(false);
        if (phone is null)
        {
            LogRefused(PhoneNetwork.Shown(http?.Connection.RemoteIpAddress), string.IsNullOrEmpty(token) ? "it sent no token" : "its token is unknown (revoked, or paired with another PC)");
            Context.Abort();
            return;
        }

        Context.Items[nameof(IPairedPhones)] = phone;
        connections.Add(phone.Id, Context);
        voice.Connected(phone.Id);
        LogConnected(phone.Name, phone.Id, Context.ConnectionId, PhoneNetwork.Shown(http?.Connection.RemoteIpAddress), Context.Features.Get<IHttpTransportFeature>()?.TransportType.ToString() ?? "?", connections.Count);
        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (connections.Remove(Context.ConnectionId) is { } phone)
        {
            voice.Disconnected(phone);
            channel.Gone(phone);
            LogDisconnected(exception, phone, Context.ConnectionId, exception is null ? "closed" : exception.GetType().Name, connections.Count);
        }

        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    /// <summary>The orb now and the recent exchanges.</summary>
    /// <returns>The snapshot.</returns>
    [HubMethodName(PhoneLinkContract.GetSnapshot)]
    public PhoneSnapshot GetSnapshot()
    {
        return desk.Snapshot(Phone) with
        {
            OpenRequest = notices.OpenRequest,
            Addresses = server?.Status is { Listening: true } status ? status.Addresses : [],
        };
    }

    /// <summary>A text typed on the phone.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether the PC took it.</returns>
    [HubMethodName(PhoneLinkContract.SubmitText)]
    public async Task<bool> SubmitText(string text)
    {
        EnsurePaired();

        // A turn typed on the phone is not activity at the PC (ADR 0030, section 3).
        if (!string.IsNullOrWhiteSpace(text))
        {
            notices.TypedOnPhone(text);
        }

        var taken = await desk.SubmitTextAsync(text, Context.ConnectionAborted).ConfigureAwait(false);
        LogAsked(Phone, PhoneLinkContract.SubmitText, taken ? $"taken ({text?.Length ?? 0} characters)" : "refused (Jarvis is busy, or the text is empty)");
        return taken;
    }

    /// <summary>A recording sent with "Send" (ADR 0029, section 1): a WAV file in blocks.</summary>
    /// <param name="file">The blocks of the file.</param>
    /// <returns>Whether the PC took it.</returns>
    [HubMethodName(PhoneLinkContract.SubmitRecording)]
    public Task<bool> SubmitRecording(IAsyncEnumerable<byte[]> file) =>
        voice.SubmitRecordingAsync(Phone, file, Context.ConnectionAborted);

    /// <summary>Stop Jarvis (ADR 0029, section 1).</summary>
    /// <returns>When it is asked.</returns>
    [HubMethodName(PhoneLinkContract.Stop)]
    public async Task Stop()
    {
        LogAsked(Phone, PhoneLinkContract.Stop, "published");
        await voice.StopAsync(Context.ConnectionAborted).ConfigureAwait(false);
    }

    /// <summary>Start the live call on this phone (ADR 0029, section 4).</summary>
    /// <returns>When it is asked.</returns>
    [HubMethodName(PhoneLinkContract.StartCall)]
    public async Task StartCall()
    {
        LogAsked(Phone, PhoneLinkContract.StartCall, "published");
        await voice.StartCallAsync(Phone, Context.ConnectionAborted).ConfigureAwait(false);
    }

    /// <summary>Hang up (ADR 0029, section 4).</summary>
    /// <returns>When it is asked.</returns>
    [HubMethodName(PhoneLinkContract.EndCall)]
    public async Task EndCall()
    {
        LogAsked(Phone, PhoneLinkContract.EndCall, "published");
        await voice.EndCallAsync(Context.ConnectionAborted).ConfigureAwait(false);
    }

    /// <summary>The orb was tapped during the call (ADR 0029, section 2).</summary>
    /// <returns>Whether the PC took it.</returns>
    [HubMethodName(PhoneLinkContract.Activate)]
    public async Task<bool> Activate()
    {
        LogAsked(Phone, PhoneLinkContract.Activate, "published");
        await voice.ActivateAsync(Phone, Context.ConnectionAborted).ConfigureAwait(false);
        return true;
    }

    /// <summary>The live sound of a turn that listens to this phone (ADR 0029, section 2).</summary>
    /// <param name="turn">The turn number.</param>
    /// <param name="blocks">Signed 16-bit PCM, 16 kHz, mono.</param>
    /// <returns>When the stream ends.</returns>
    [HubMethodName(PhoneLinkContract.StreamUtterance)]
    public Task StreamUtterance(long turn, IAsyncEnumerable<byte[]> blocks) =>
        voice.AcceptUtteranceAsync(Phone, turn, blocks, Context.ConnectionAborted);

    /// <summary>A sentence of the voice was played on this phone (ADR 0029, section 8).</summary>
    /// <param name="clip">The identity of the sentence.</param>
    /// <param name="played">Whether it was played to the end.</param>
    [HubMethodName(PhoneLinkContract.VoicePlayed)]
    public void VoicePlayed(Guid clip, bool played) => channel.Played(Phone, clip, played);

    /// <summary>"Approve" or "Refuse" for the open request (ADR 0030, section 4).</summary>
    /// <param name="id">The request shown on the phone.</param>
    /// <param name="approved">Approve or refuse.</param>
    /// <param name="inApp">Whether it comes from the open app rather than from the notification.</param>
    /// <returns>Whether the PC took it; <see langword="false"/> when the request is no longer open.</returns>
    [HubMethodName(PhoneLinkContract.AnswerConfirmation)]
    public bool AnswerConfirmation(Guid id, bool approved, bool inApp)
    {
        EnsurePaired();
        var phone = (PhoneIdentity)Context.Items[nameof(IPairedPhones)]!;
        var taken = notices.Answer(id, approved, phone.Name, inApp);
        LogAsked(Phone, PhoneLinkContract.AnswerConfirmation, $"{(approved ? "approve" : "refuse")} {id} {(inApp ? "in the app" : "from the notification")}: {(taken ? "taken" : "no longer open")}");
        return taken;
    }

    /// <summary>The end of the unlock prompt shown for the open request during a call (ADR 0032, section 6).</summary>
    /// <param name="id">The request shown on the phone.</param>
    /// <param name="result">How the prompt ended.</param>
    /// <returns>Whether the PC took it; <see langword="false"/> when the request is no longer open.</returns>
    [HubMethodName(PhoneLinkContract.ConfirmResult)]
    public bool ConfirmResult(Guid id, PhoneUnlockResult result)
    {
        EnsurePaired();
        var phone = (PhoneIdentity)Context.Items[nameof(IPairedPhones)]!;
        var taken = notices.AnswerUnlock(id, result, phone.Name);
        LogAsked(Phone, PhoneLinkContract.ConfirmResult, $"{id} {result}: {(taken ? "taken" : "no longer open")}");
        return taken;
    }

    /// <summary>"Accept" on a phone that rings (ADR 0032, section 2): the first phone takes the call.</summary>
    /// <param name="ring">The call shown on the phone.</param>
    /// <returns>Whether this phone took it; <see langword="false"/> when another one did, or it is over.</returns>
    [HubMethodName(PhoneLinkContract.AnswerCall)]
    public async Task<bool> AnswerCall(Guid ring)
    {
        var phone = Phone;
        var taken = rings is not null && await rings.AnswerAsync(ring, phone).ConfigureAwait(false);
        LogAsked(phone, PhoneLinkContract.AnswerCall, $"{ring}: {(taken ? "taken" : "no longer ringing")}");
        return taken;
    }

    /// <summary>"Decline" on a phone that rings (ADR 0032, section 2): every phone stops, no retry.</summary>
    /// <param name="ring">The call shown on the phone.</param>
    /// <returns>Whether it was still ringing.</returns>
    [HubMethodName(PhoneLinkContract.DeclineCall)]
    public async Task<bool> DeclineCall(Guid ring)
    {
        var phone = Phone;
        var taken = rings is not null && await rings.DeclineAsync(ring, phone).ConfigureAwait(false);
        LogAsked(phone, PhoneLinkContract.DeclineCall, $"{ring}: {(taken ? "declined" : "no longer ringing")}");
        return taken;
    }

    /// <summary>A page of the call log for the "Calls" screen of the app (ADR 0032, section 7).</summary>
    /// <param name="page">The page, 0 for the most recent calls.</param>
    /// <returns>At most <see cref="PhoneLinkContract.CallLogPageSize"/> calls, most recent first.</returns>
    [HubMethodName(PhoneLinkContract.GetCallLog)]
    public async Task<PhoneCallLogPage> GetCallLog(int page)
    {
        var phone = Phone;
        var read = callLog is null ? PhoneCallLogPage.Empty : await callLog.PageAsync(page, Context.ConnectionAborted).ConfigureAwait(false);
        LogAsked(phone, PhoneLinkContract.GetCallLog, $"page {page}: {read.Calls.Count} call(s){(read.More ? ", more follow" : string.Empty)}");
        return read;
    }

    /// <summary>
    /// Lines of the phone's own log (connection, audio, errors), written into the log of the PC so that one file tells
    /// both sides of a test. They are text from a paired phone: shown, never acted on.
    /// </summary>
    /// <param name="lines">The lines, oldest first.</param>
    [HubMethodName(PhoneLinkContract.ReportLog)]
    public void ReportLog(string[] lines)
    {
        var phone = PhoneName;
        foreach (var line in (lines ?? []).Take(PhoneLinkContract.MostLogLines))
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                LogFromPhone(phone, Clean(line));
            }
        }
    }

    /// <summary>The identity of this paired phone (<see cref="PhoneIdentity.Id"/>); throws for an unknown one.</summary>
    private string Phone
    {
        get
        {
            EnsurePaired();
            return ((PhoneIdentity)Context.Items[nameof(IPairedPhones)]!).Id;
        }
    }

    private string PhoneName
    {
        get
        {
            EnsurePaired();
            return ((PhoneIdentity)Context.Items[nameof(IPairedPhones)]!).Name;
        }
    }

    // A line of the phone cannot pass for a line of the PC: cut to size, and every line after the first is marked.
    private static string Clean(string line)
    {
        var cut = line.Length > PhoneLinkContract.LongestLogLine ? line[..PhoneLinkContract.LongestLogLine] + "…" : line;
        return cut.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", "\n    | ", StringComparison.Ordinal);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A phone link from {Remote} was refused: {Reason}.")]
    private partial void LogRefused(string remote, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone « {Name} » ({Phone}) connected: link {Connection} from {Remote} over {Transport}; {Open} link(s) open.")]
    private partial void LogConnected(string name, string phone, string connection, string remote, string transport, int open);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone {Phone} disconnected: link {Connection}, {Cause}; {Open} link(s) open.")]
    private partial void LogDisconnected(Exception? exception, string phone, string connection, string cause, int open);

    [LoggerMessage(Level = LogLevel.Information, Message = "Phone {Phone} asked {Method}: {Outcome}.")]
    private partial void LogAsked(string phone, string method, string outcome);

    [LoggerMessage(Level = LogLevel.Information, Message = "[phone {Name}] {Line}")]
    private partial void LogFromPhone(string name, string line);

    // WebSocket carries the token in the query; the other transports in the Authorization header.
    private static string? TokenOf(HttpContext? http)
    {
        if (http is null)
        {
            return null;
        }

        var query = http.Request.Query[PhoneLinkContract.TokenParameter].ToString();
        if (!string.IsNullOrEmpty(query))
        {
            return query;
        }

        const string Bearer = "Bearer ";
        var header = http.Request.Headers.Authorization.ToString();
        return header.StartsWith(Bearer, StringComparison.OrdinalIgnoreCase) ? header[Bearer.Length..] : null;
    }

    // OnConnectedAsync aborts an unknown phone, but a call may already be queued behind it.
    private void EnsurePaired()
    {
        if (!Context.Items.ContainsKey(nameof(IPairedPhones)))
        {
            throw new HubException("Unknown phone.");
        }
    }
}
