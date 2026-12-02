using System.Collections.Concurrent;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.SignalR;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The open links of the paired phones. Revoking a phone (US4.3) closes its links at once instead of waiting for its
/// next call; what the PC sends to one phone (its turn, its voice, how it sees the call, ADR 0029, section 8) goes to
/// its links only.
/// </summary>
public sealed class PhoneConnections : IDisposable
{
    private readonly ConcurrentDictionary<string, (string Phone, HubCallerContext Context, long Order)> open = new(StringComparer.Ordinal);
    private readonly IPairedPhones phones;
    private long order;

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
    /// <param name="phone">The identity of the phone (<see cref="PhoneIdentity.Id"/>).</param>
    /// <param name="context">The link.</param>
    public void Add(string phone, HubCallerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        open[context.ConnectionId] = (phone, context, Interlocked.Increment(ref order));
    }

    /// <summary>Forgets a link that closed.</summary>
    /// <param name="connectionId">The link.</param>
    /// <returns>The identity of its phone, or <see langword="null"/> when it was not known.</returns>
    public string? Remove(string connectionId) => open.TryRemove(connectionId, out var link) ? link.Phone : null;

    /// <summary>The latest link of <paramref name="phone"/>, the one that plays its voice.</summary>
    /// <param name="phone">The identity of the phone.</param>
    /// <returns>The connection id, or <see langword="null"/> when the phone is not reached.</returns>
    public string? LatestOf(string phone) =>
        open.Where(entry => string.Equals(entry.Value.Phone, phone, StringComparison.Ordinal))
            .OrderByDescending(entry => entry.Value.Order)
            .Select(entry => entry.Key)
            .FirstOrDefault();

    /// <summary>Every open link and its phone.</summary>
    /// <returns>A copy.</returns>
    public IReadOnlyList<(string Connection, string Phone)> All() => [.. open.Select(entry => (entry.Key, entry.Value.Phone))];

    /// <inheritdoc />
    public void Dispose() => phones.Revoked -= Close;

    // The link is forgotten by the hub's OnDisconnectedAsync, which the abort raises, so the voice of the phone is
    // told it is gone too.
    private void Close(string phone)
    {
        foreach (var (_, link) in open)
        {
            if (link.Phone == phone)
            {
                link.Context.Abort();
            }
        }
    }
}
