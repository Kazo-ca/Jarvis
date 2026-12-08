using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Localization;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Microsoft.Extensions.Hosting;

namespace Kazo.Jarvis.Features.Conversation.Dialogue;

/// <summary>
/// The "Call" mode seen from outside the slice (ADR 0029, section 4): a paired phone asks to call or to hang up
/// through kernel messages, and every change of the call goes out as <see cref="CallStateChanged"/> (US5.7), whoever
/// started or ended it (the phone, the button of the conversation window, « On doit discuter… », « Au revoir »).
/// <para>
/// ADR 0032, sections 2 and 8: when the user calls from a phone, Jarvis picks up with a short fixed sentence, without
/// the model (« Oui, Monsieur ? »); when the phone takes a call of Jarvis (<see cref="CallAnswered"/>), Jarvis says
/// the request instead: who asks and what. Either is said on the phone as an announcement turn, then
/// <see cref="CallListener"/> listens to the phone.
/// </para>
/// </summary>
public sealed class CallDesk : IEventHandler<CallStartRequested>, IEventHandler<CallEndRequested>, IEventHandler<CallAnswered>, IHostedService
{
    /// <summary>How long after a call of Jarvis was taken the phone's call still counts as that call.</summary>
    public static readonly TimeSpan AnsweredWindow = TimeSpan.FromMinutes(1);

    private readonly CallMode call;
    private readonly IMessageBus bus;
    private readonly IAssistantStateReader? state;
    private readonly IAssistantLanguageReader? language;
    private readonly IOpenConfirmations? confirmations;
    private readonly TimeProvider time;
    private readonly Lock gate = new();
    private (string Phone, Guid Request, DateTimeOffset At)? answered;

    /// <summary>Creates the desk.</summary>
    /// <param name="call">The call.</param>
    /// <param name="bus">Where the activation and the changes go.</param>
    /// <param name="state">The state of the assistant: the first sentence is said only at rest. Without it Jarvis listens at once.</param>
    /// <param name="language">The language of the first sentence.</param>
    /// <param name="confirmations">The open request, said when Jarvis called.</param>
    /// <param name="time">The clock of <see cref="AnsweredWindow"/>.</param>
    public CallDesk(
        CallMode call,
        IMessageBus bus,
        IAssistantStateReader? state = null,
        IAssistantLanguageReader? language = null,
        IOpenConfirmations? confirmations = null,
        TimeProvider? time = null)
    {
        this.call = call;
        this.bus = bus;
        this.state = state;
        this.language = language;
        this.confirmations = confirmations;
        this.time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// The first sentence of a call from a phone: the request when Jarvis called, otherwise the fixed greeting.
    /// </summary>
    /// <param name="request">The open request when Jarvis called and it is still open, otherwise <see langword="null"/>.</param>
    /// <param name="french">Whether the assistant speaks French.</param>
    /// <returns>The sentence.</returns>
    public static string FirstSentence(OpenConfirmation? request, bool french)
    {
        if (request is null)
        {
            return french ? "Oui, Monsieur ?" : "Yes, sir?";
        }

        var summary = request.Summary.Trim();
        if (!summary.EndsWith('.') && !summary.EndsWith('?') && !summary.EndsWith('!'))
        {
            summary += ".";
        }

        var who = request.Request.Requester.Kind == RequesterKind.Session
            ? french ? $"la session « {request.Request.Requester.Name} »" : $"the session \"{request.Request.Requester.Name}\""
            : "Jarvis";

        // ADR 0032, section 6: during a call, "Sensitive" and "Critical" are approved on the phone, never by voice.
        return french
            ? $"Monsieur, {who} attend votre accord : {summary} Répondez sur le téléphone, avec Approuver ou Refuser."
            : $"Sir, {who} needs your approval: {summary} Please answer on the phone, with Approve or Refuse.";
    }

    /// <inheritdoc />
    public ValueTask HandleAsync(CallAnswered message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        lock (gate)
        {
            answered = (message.Phone, message.Request, time.GetUtcNow());
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask HandleAsync(CallStartRequested message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // A call already going on is kept as it is: the phone sees it and can hang up.
        if (!call.Start(message.Device))
        {
            return;
        }

        var request = AnsweredRequest(message.Device);
        if (state is not null && state.Current.Phase == AssistantPhase.Idle)
        {
            // ADR 0032, section 8: the first sentence is said on the phone, then the call listens (CallListener).
            var french = language?.Current.Code == "fr";
            var sentence = FirstSentence(request, french);
            await bus.PublishAsync<AssistantInput>(new AnnouncementSubmitted(sentence) { Device = message.Device }, cancellationToken).ConfigureAwait(false);
            return;
        }

        // A call is spoken: Jarvis listens to the phone right away (ADR 0029, section 4).
        await bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Call) { Device = message.Device }, cancellationToken).ConfigureAwait(false);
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

    /// <summary>The request of a call of Jarvis this phone took just before, if it is still the open one.</summary>
    private OpenConfirmation? AnsweredRequest(string phone)
    {
        (string Phone, Guid Request, DateTimeOffset At)? taken;
        lock (gate)
        {
            (taken, answered) = (answered, null);
        }

        if (taken is not { } last || last.Phone != phone || time.GetUtcNow() - last.At > AnsweredWindow)
        {
            return null;
        }

        return confirmations?.Current is { } open && open.Id == last.Request ? open : null;
    }

    private void Publish() => _ = bus.PublishAsync(new CallStateChanged(call.Active, call.Device), CancellationToken.None).AsTask();
}
