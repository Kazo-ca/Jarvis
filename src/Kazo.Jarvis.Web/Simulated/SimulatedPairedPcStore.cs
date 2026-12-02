using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Microsoft.AspNetCore.Hosting.Server;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// Where a phone page of this host keeps its PC (ADR 0028, section 5, simulated): in memory, one per browser circuit.
/// It starts paired with this host as the simulated phone; <see cref="Unpair"/> starts it on the pairing screen.
/// </summary>
public sealed class SimulatedPairedPcStore : IPairedPcStore
{
    /// <summary>The name of the simulated PC.</summary>
    public const string PcName = "Simulated PC";

    private PairedPc? pc;

    /// <summary>Creates the store, paired with this host.</summary>
    /// <param name="server">The server of this host, for its address.</param>
    public SimulatedPairedPcStore(IServer server) =>
        pc = new PairedPc(SimulatedPhoneServer.OwnAddress(server), SimulatedPhone.Token, null, PcName);

    /// <inheritdoc />
    public event Action? Changed;

    /// <summary>An address where nothing answers, for the tests of the other addresses (US4.11).</summary>
    public static Uri Unreachable { get; } = new("http://127.0.0.1:1");

    /// <summary>
    /// Puts an address where nothing answers before the address of this host, as a phone paired at home and now away
    /// (US4.11), without raising <see cref="Changed"/>.
    /// </summary>
    public void PutUnreachableFirst()
    {
        if (pc is { } paired)
        {
            pc = paired with { Address = Unreachable, Others = [paired.Address] };
        }
    }

    /// <summary>Forgets the PC before the screen starts, without raising <see cref="Changed"/>.</summary>
    public void Unpair() => pc = null;

    /// <inheritdoc />
    public ValueTask<PairedPc?> ReadAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(pc);

    /// <inheritdoc />
    public ValueTask SaveAsync(PairedPc pc, CancellationToken cancellationToken = default)
    {
        this.pc = pc ?? throw new ArgumentNullException(nameof(pc));
        Changed?.Invoke();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask ForgetAsync(CancellationToken cancellationToken = default)
    {
        pc = null;
        Changed?.Invoke();
        return ValueTask.CompletedTask;
    }
}
