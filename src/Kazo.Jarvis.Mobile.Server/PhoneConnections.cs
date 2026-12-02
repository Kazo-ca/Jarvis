using System.Collections.Concurrent;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The SignalR connections of each paired phone (ADR 0029, section 8): what the PC sends to one phone (its turn, its
/// voice, how it sees the call) goes to its connections only.
/// </summary>
public sealed class PhoneConnections
{
    private readonly ConcurrentDictionary<string, string> phoneOf = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> openedAt = new(StringComparer.Ordinal);
    private long order;

    /// <summary>A paired phone connected.</summary>
    /// <param name="connection">The SignalR connection.</param>
    /// <param name="phone">The name of the phone.</param>
    public void Add(string connection, string phone)
    {
        phoneOf[connection] = phone;
        openedAt[connection] = Interlocked.Increment(ref order);
    }

    /// <summary>A connection is gone.</summary>
    /// <param name="connection">The SignalR connection.</param>
    /// <returns>The name of its phone, or <see langword="null"/> when it was not a paired one.</returns>
    public string? Remove(string connection)
    {
        openedAt.TryRemove(connection, out _);
        return phoneOf.TryRemove(connection, out var phone) ? phone : null;
    }

    /// <summary>The latest connection of <paramref name="phone"/>, the one that plays its voice.</summary>
    /// <param name="phone">The name of the phone.</param>
    /// <returns>The connection, or <see langword="null"/> when the phone is not reached.</returns>
    public string? LatestOf(string phone) =>
        phoneOf.Where(entry => string.Equals(entry.Value, phone, StringComparison.Ordinal))
            .OrderByDescending(entry => openedAt.TryGetValue(entry.Key, out var at) ? at : 0)
            .Select(entry => entry.Key)
            .FirstOrDefault();

    /// <summary>Every connection and its phone.</summary>
    /// <returns>A copy.</returns>
    public IReadOnlyList<(string Connection, string Phone)> All() => [.. phoneOf.Select(entry => (entry.Key, entry.Value))];
}
