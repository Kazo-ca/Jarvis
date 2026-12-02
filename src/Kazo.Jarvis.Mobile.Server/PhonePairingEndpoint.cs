using Kazo.Jarvis.Features.Mobile.Pairing;
using Kazo.Jarvis.Kernel.PhoneLink;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Kazo.Jarvis.Mobile.Server;

/// <summary>
/// The pairing request (US4.2): <c>POST</c> <see cref="PhonePairingContract.PairPath"/> with the one-time code and the
/// name of the phone. It needs no token, since it is how a phone gets one; the code is the only secret.
/// </summary>
public static class PhonePairingEndpoint
{
    /// <summary>Maps the pairing request.</summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The endpoint, for more conventions.</returns>
    public static IEndpointConventionBuilder MapJarvisPhonePairing(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost(PhonePairingContract.PairPath, PairAsync);

    private static async Task<IResult> PairAsync(PairingRequest? request, PhonePairing pairing, CancellationToken cancellationToken)
    {
        var outcome = await pairing.PairAsync(request, cancellationToken).ConfigureAwait(false);
        if (outcome.Token is { } token)
        {
            return Results.Ok(new PairingAnswer(token, Environment.MachineName));
        }

        // The phone only learns that the code was not taken, never whether a code is in force.
        return outcome.Refusal == PairingRefusal.Incomplete ? Results.BadRequest() : Results.StatusCode(StatusCodes.Status403Forbidden);
    }
}
