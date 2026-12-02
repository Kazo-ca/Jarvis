using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
using Microsoft.Extensions.Hosting;

namespace Kazo.Jarvis.Features.Conversation.Dialogue;

/// <summary>
/// The "Call" mode seen from outside the slice (ADR 0029, section 4): a paired phone asks to call or to hang up
/// through kernel messages, and every change of the call goes out as <see cref="CallStateChanged"/> (US5.7), whoever
/// started or ended it (the phone, the button of the conversation window, « On doit discuter… », « Au revoir »).
/// </summary>
public sealed class CallDesk : IEventHandler<CallStartRequested>, IEventHandler<CallEndRequested>, IHostedService
{
    private readonly CallMode call;
    private readonly IMessageBus bus;

    /// <summary>Creates the desk.</summary>
    /// <param name="call">The call.</param>
    /// <param name="bus">Where the activation and the changes go.</param>
    public CallDesk(CallMode call, IMessageBus bus)
    {
        this.call = call;
        this.bus = bus;
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallStartRequested message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A call already going on is kept as it is: the phone sees it and can hang up.
        if (call.Start(message.Device))
        {
            // A call is spoken: Jarvis listens to the phone right away (ADR 0029, section 4).
            await bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Call) { Device = message.Device }, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallEndRequested message, CancellationToken cancellationToken)
    {
        // Hanging up also stops what Jarvis was doing in the call: listening or answering.
        if (call.End())
        {
            await bus.PublishAsync<AssistantInput>(new StopRequested(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        call.Changed += Publish;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        call.Changed -= Publish;
        return Task.CompletedTask;
    }

    private void Publish() => _ = bus.PublishAsync(new CallStateChanged(call.Active, call.Device), CancellationToken.None).AsTask();
}
