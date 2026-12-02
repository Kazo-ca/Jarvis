using Kazo.Jarvis.Features.Mobile.Pairing;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// The phone already paired with the simulated PC (ADR 0028, section 4): added to the real registry at start with a
/// fixed token, so that the /mobile page opens on the home screen. The pairing itself is tested from /mobile?paired=false.
/// </summary>
public sealed class SimulatedPhone : IHostedService
{
    /// <summary>The token of the simulated phone.</summary>
    public const string Token = "simulated-phone-token";

    /// <summary>The name of the simulated phone.</summary>
    public const string Name = "Simulated phone";

    private readonly PhoneRegistry registry;

    /// <summary>Creates the seed.</summary>
    /// <param name="registry">The paired phones of the simulated PC.</param>
    public SimulatedPhone(PhoneRegistry registry) => this.registry = registry;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (registry.Phones.All(phone => phone.Name != Name))
        {
            await registry.AddAsync(Name, Token, cancellationToken);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The name a phone of the web version gives the PC when it pairs.</summary>
public sealed class SimulatedDeviceName : IDeviceName
{
    /// <inheritdoc />
    public string Name => "Web phone";
}
