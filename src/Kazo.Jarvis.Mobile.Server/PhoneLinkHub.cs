using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The hub the phones connect to (ADR 0028, section 3). It answers nothing without the token of a paired phone
/// (US4.2): a connection without one is closed at once. Each method only hands over to <see cref="PhoneLinkDesk"/>.
/// </summary>
public sealed class PhoneLinkHub : Hub
{
    private readonly PhoneLinkDesk desk;
    private readonly IPairedPhones phones;
    private readonly PhoneVoiceDesk voice;
    private readonly PhoneConnections connections;
    private readonly PhoneVoiceChannel channel;
    private readonly PhoneNoticeDesk notices;

    /// <summary>Creates the hub for one call.</summary>
    /// <param name="desk">The PC side of the link.</param>
    /// <param name="phones">The phones allowed.</param>
    /// <param name="voice">The PC side of the phone voice (ADR 0029).</param>
    /// <param name="connections">The open links of each phone, closed when their phone is revoked.</param>
    /// <param name="channel">The voice sent to the phones, told when a sentence was played.</param>
    /// <param name="notices">The notifications of the phones, which take their answers (ADR 0030).</param>
    public PhoneLinkHub(PhoneLinkDesk desk, IPairedPhones phones, PhoneVoiceDesk voice, PhoneConnections connections, PhoneVoiceChannel channel, PhoneNoticeDesk notices)
    {
        this.notices = notices;
        this.channel = channel;
        this.desk = desk;
        this.phones = phones;
        this.voice = voice;
        this.connections = connections;
    }

    /// <inheritdoc />
    public override async Task OnConnectedAsync()
    {
        var phone = await phones.FindAsync(TokenOf(Context.GetHttpContext()), Context.ConnectionAborted).ConfigureAwait(false);
        if (phone is null)
        {
            Context.Abort();
            return;
        }

        Context.Items[nameof(IPairedPhones)] = phone;
        connections.Add(phone.Id, Context);
        voice.Connected(phone.Id);
        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (connections.Remove(Context.ConnectionId) is { } phone)
        {
            voice.Disconnected(phone);
            channel.Gone(phone);
        }

        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    /// <summary>The orb now and the recent exchanges.</summary>
    /// <returns>The snapshot.</returns>
    [HubMethodName(PhoneLinkContract.GetSnapshot)]
    public PhoneSnapshot GetSnapshot()
    {
        return desk.Snapshot(Phone) with { OpenRequest = notices.OpenRequest };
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

        return await desk.SubmitTextAsync(text, Context.ConnectionAborted).ConfigureAwait(false);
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
        EnsurePaired();
        await voice.StopAsync(Context.ConnectionAborted).ConfigureAwait(false);
    }

    /// <summary>Start the live call on this phone (ADR 0029, section 4).</summary>
    /// <returns>When it is asked.</returns>
    [HubMethodName(PhoneLinkContract.StartCall)]
    public async Task StartCall() => await voice.StartCallAsync(Phone, Context.ConnectionAborted).ConfigureAwait(false);

    /// <summary>Hang up (ADR 0029, section 4).</summary>
    /// <returns>When it is asked.</returns>
    [HubMethodName(PhoneLinkContract.EndCall)]
    public async Task EndCall()
    {
        EnsurePaired();
        await voice.EndCallAsync(Context.ConnectionAborted).ConfigureAwait(false);
    }

    /// <summary>The orb was tapped during the call (ADR 0029, section 2).</summary>
    /// <returns>Whether the PC took it.</returns>
    [HubMethodName(PhoneLinkContract.Activate)]
    public async Task<bool> Activate()
    {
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
        return notices.Answer(id, approved, phone.Name, inApp);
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
