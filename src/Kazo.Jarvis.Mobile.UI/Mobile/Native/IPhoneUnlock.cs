using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Mobile.UI.Mobile.Native;

/// <summary>
/// Approving an action during a call by unlocking the phone (ADR 0032, sections 6 and 10). On Android the unlock prompt
/// of the system (<c>BiometricPrompt</c>, fingerprint, face or the PIN of the phone); in a browser none (the action
/// waits for the PC or the app); simulated in the Web host.
/// </summary>
public interface IPhoneUnlock
{
    /// <summary>Whether the phone can show its unlock prompt.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Available, or why not (<see cref="NativeReasons"/>).</returns>
    Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Shows the unlock prompt for <paramref name="confirmation"/> and waits for one attempt: unlocked, one failed
    /// attempt (the prompt then closes), cancelled by the user, or unavailable. Never throws for a refusal.
    /// </summary>
    /// <param name="confirmation">The action to approve.</param>
    /// <param name="cancellationToken">Closes the prompt (the call ended, the link stops).</param>
    /// <returns>How it ended.</returns>
    Task<PhoneUnlockResult> UnlockAsync(PhoneConfirmation confirmation, CancellationToken cancellationToken = default);
}
