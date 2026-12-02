using System.Collections.Concurrent;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The open links of the paired phones, so that revoking a phone (US4.3) closes its links at once instead of waiting
/// for its next call.
/// </summary>
public sealed class PhoneConnections : IDisposable
{
    private readonly ConcurrentDictionary<string, (string Phone, HubCallerContext Context)> open = new(StringComparer.Ordinal);
    private readonly IPairedPhones phones;

    /// <summary>Creates the list and listens to the revocations.</summary>
    /// <param name="phones">The paired phones.</param>
    public PhoneConnections(IPairedPhones phones)
    {
        this.phones = phones;
        phones.Revoked += Close;
    }

    /// <summary>The number of open links.</summary>
    public int Count => open.Count;

    /// <summary>Notes a link that just opened.</summary>
    /// <param name="phone">The identity of the phone.</param>
    /// <param name="context">The link.</param>
    public void Add(string phone, HubCallerContext context) => open[context.ConnectionId] = (phone, context);

    /// <summary>Forgets a link that closed.</summary>
    /// <param name="connectionId">The link.</param>
    public void Remove(string connectionId) => open.TryRemove(connectionId, out _);

    /// <inheritdoc />
    public void Dispose() => phones.Revoked -= Close;

    private void Close(string phone)
    {
        foreach (var (id, link) in open)
        {
            if (link.Phone == phone)
            {
                link.Context.Abort();
                open.TryRemove(id, out _);
            }
        }
    }
}
