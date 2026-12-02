using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Tests.Unit.Features.Mobile;

/// <summary>
/// The PC side of the phone link (work item stage4/1-mobile-skeleton, ADR 0028, section 3): the orb and the answers
/// the phone gets, and the texts it sends.
/// </summary>
[TestFixture]
public sealed class PhoneLinkDeskTests
{
    private RecordingBus bus = null!;
    private FixedState state = null!;
    private PhoneLinkDesk desk = null!;

    [SetUp]
    public void SetUp()
    {
        bus = new RecordingBus();
        state = new FixedState();
        desk = new PhoneLinkDesk(bus, state);
    }

    [Test]
    public void Before_any_change_the_snapshot_shows_the_current_state()
    {
        state.Current = AssistantState.Initial with { Phase = AssistantPhase.Thinking, DelegatedTasks = 2 };

        var snapshot = desk.Snapshot();

        Assert.That(snapshot.Orb, Is.EqualTo(new PhoneOrbState(AssistantLook.Thinking, 2, 0, null)));
        Assert.That(snapshot.Exchanges, Is.Empty);
    }

    [Test]
    public async Task A_state_change_reaches_the_phone_once()
    {
        var sent = new List<PhoneOrbState>();
        desk.OrbChanged += orb =>
        {
            sent.Add(orb);
            return Task.CompletedTask;
        };
        var listening = AssistantState.Initial with { Phase = AssistantPhase.Listening };
        var failed = AssistantState.Initial with { Fault = new AssistantFault(FaultCause.MicrophoneMissing) };

        await desk.HandleAsync(new AssistantStateChanged(AssistantState.Initial, listening), CancellationToken.None);
        await desk.HandleAsync(new AssistantStateChanged(listening, listening with { LastTurn = new TurnId(4) }), CancellationToken.None);
        await desk.HandleAsync(new AssistantStateChanged(listening, failed), CancellationToken.None);

        Assert.That(sent.Select(orb => orb.Look), Is.EqualTo(new[] { AssistantLook.Listening, AssistantLook.Error }),
            "a change the orb does not show is not sent");
        Assert.That(sent[^1].Fault, Is.EqualTo(FaultCause.MicrophoneMissing));
        Assert.That(desk.Snapshot().Orb, Is.EqualTo(sent[^1]));
    }

    [Test]
    public async Task A_pending_interaction_shows_as_one_decision()
    {
        var waiting = AssistantState.Initial with { Interaction = new PendingInteraction(Guid.NewGuid(), InteractionKind.Question) };

        await desk.HandleAsync(new AssistantStateChanged(AssistantState.Initial, waiting), CancellationToken.None);

        Assert.That(desk.Snapshot().Orb.PendingDecisions, Is.EqualTo(1));
    }

    [Test]
    public async Task Answered_turns_reach_the_phone_and_only_the_last_ones_are_kept()
    {
        var sent = new List<PhoneExchange>();
        desk.Answered += exchange =>
        {
            sent.Add(exchange);
            return Task.CompletedTask;
        };

        for (var turn = 1; turn <= PhoneLinkDesk.KeptExchanges + 3; turn++)
        {
            await desk.HandleAsync(new TurnAnswered(new TurnId(turn), Guid.NewGuid(), DateTimeOffset.UnixEpoch, $"Question {turn}", $"Answer {turn}"), CancellationToken.None);
        }

        Assert.That(sent, Has.Count.EqualTo(PhoneLinkDesk.KeptExchanges + 3));
        var kept = desk.Snapshot().Exchanges;
        Assert.That(kept, Has.Count.EqualTo(PhoneLinkDesk.KeptExchanges));
        Assert.That(kept[0].Request, Is.EqualTo("Question 4"), "oldest first");
        Assert.That(kept[^1].Answer, Is.EqualTo($"Answer {PhoneLinkDesk.KeptExchanges + 3}"));
    }

    [Test]
    public async Task A_text_from_the_phone_becomes_a_typed_request()
    {
        Assert.That(await desk.SubmitTextAsync("  Bonsoir, Jarvis.  "), Is.True);
        Assert.That(await desk.SubmitTextAsync("   "), Is.False);
        Assert.That(await desk.SubmitTextAsync(null), Is.False);

        Assert.That(bus.Published, Is.EqualTo(new object[] { new TextSubmitted("Bonsoir, Jarvis.") }));
    }

    private sealed class FixedState : IAssistantStateReader
    {
        public AssistantState Current { get; set; } = AssistantState.Initial;
    }

    private sealed class RecordingBus : IMessageBus
    {
        public List<object> Published { get; } = [];

        public ValueTask PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken = default)
            where TEvent : IEvent
        {
            Published.Add(message!);
            return ValueTask.CompletedTask;
        }

        public ValueTask<TResult> SendAsync<TResult>(IRequest<TResult> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
            where TEvent : IEvent => throw new NotSupportedException();
    }
}
