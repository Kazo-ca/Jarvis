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
    private readonly PhoneConnections connections;

    /// <summary>Creates the hub for one call.</summary>
    /// <param name="desk">The PC side of the link.</param>
    /// <param name="phones">The phones allowed.</param>
    /// <param name="connections">The open links, closed when their phone is revoked.</param>
    public PhoneLinkHub(PhoneLinkDesk desk, IPairedPhones phones, PhoneConnections connections)
    {
        this.desk = desk;
        this.phones = phones;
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
        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>The orb now and the recent exchanges.</summary>
    /// <returns>The snapshot.</returns>
    [HubMethodName(PhoneLinkContract.GetSnapshot)]
    public PhoneSnapshot GetSnapshot()
    {
        EnsurePaired();
        return desk.Snapshot();
    }

    /// <summary>A text typed on the phone.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether the PC took it.</returns>
    [HubMethodName(PhoneLinkContract.SubmitText)]
    public async Task<bool> SubmitText(string text)
    {
        EnsurePaired();
        return await desk.SubmitTextAsync(text, Context.ConnectionAborted).ConfigureAwait(false);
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
