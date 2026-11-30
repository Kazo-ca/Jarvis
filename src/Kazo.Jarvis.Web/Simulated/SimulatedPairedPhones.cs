using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// One paired phone with a fixed token (ADR 0028, section 4): the /mobile pages of this host use it to reach the hub
/// of this same host. Any other token is refused, as on the PC.
/// </summary>
public sealed class SimulatedPairedPhones : IPairedPhones
{
    /// <summary>The token of the simulated phone.</summary>
    public const string Token = "simulated-phone-token";

    /// <summary>The name of the simulated phone.</summary>
    public const string Name = "Simulated phone";

    /// <inheritdoc />
    public ValueTask<string?> FindAsync(string? token, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(string.Equals(token, Token, StringComparison.Ordinal) ? Name : null);
}
