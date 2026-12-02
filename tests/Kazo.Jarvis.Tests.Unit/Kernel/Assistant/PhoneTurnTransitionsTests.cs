using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messaging;

namespace Kazo.Jarvis.Tests.Unit.Kernel.Assistant;

/// <summary>
/// The rows ADR 0029 adds to the transition table of ADR 0005: a turn that listens to a paired phone, a recording sent
/// by a phone, and the stop without listening again.
/// </summary>
[TestFixture]
public sealed class PhoneTurnTransitionsTests
{
    private const string Phone = "Pixel de Benoit";
    private static readonly TurnId Turn1 = new(1);

    [Test]
    public void A_phone_activation_starts_a_turn_that_carries_the_phone()
    {
        var transition = Apply(AssistantState.Initial, new ActivationRequested(ActivationSource.Phone) { Device = Phone });

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Listening));
        Assert.That(transition.State.TurnDevice, Is.EqualTo(Phone));
        Assert.That(transition.Effects, Is.EqualTo(new IEvent[] { new TurnStarted(Turn1, TurnInput.Voice, null) { Device = Phone } }));
    }

    [TestCase(true, null)]
    [TestCase(false, FaultCause.MicrophoneMissing)]
    public void The_mute_and_the_missing_microphone_of_the_PC_do_not_refuse_a_phone(bool muted, FaultCause? fault)
    {
        var state = AssistantState.Initial with { MicrophoneMuted = muted, Fault = fault is { } cause ? new AssistantFault(cause) : null };

        var transition = Apply(state, new ActivationRequested(ActivationSource.Call) { Device = Phone });

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Listening));
        Assert.That(transition.Effects.OfType<ActivationRefused>(), Is.Empty);
    }

    [Test]
    public void Muting_the_PC_while_a_phone_is_listened_to_does_not_cancel_it()
    {
        var listening = Apply(AssistantState.Initial, new ActivationRequested(ActivationSource.Phone) { Device = Phone }).State;

        var transition = Apply(listening, new MicrophoneMuteChanged(true));

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Listening));
        Assert.That(transition.State.MicrophoneMuted, Is.True);
        Assert.That(transition.Effects, Is.Empty);
    }

    [Test]
    public void A_tap_during_the_listening_of_the_phone_cancels_it_and_forgets_the_phone()
    {
        var listening = Apply(AssistantState.Initial, new ActivationRequested(ActivationSource.Phone) { Device = Phone }).State;

        var transition = Apply(listening, new ActivationRequested(ActivationSource.Phone) { Device = Phone });

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Idle));
        Assert.That(transition.State.TurnDevice, Is.Null);
        Assert.That(transition.Effects, Is.EqualTo(new IEvent[] { new TurnCancelled(Turn1, TurnCancelReason.ListeningCancelled) }));
    }

    [Test]
    public void A_tap_while_Jarvis_speaks_interrupts_and_listens_to_the_phone_again()
    {
        var speaking = AssistantState.Initial with { Phase = AssistantPhase.Speaking, CurrentTurn = Turn1, LastTurn = Turn1, TurnDevice = Phone };

        var transition = Apply(speaking, new ActivationRequested(ActivationSource.Phone) { Device = Phone });

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Listening));
        Assert.That(transition.State.TurnDevice, Is.EqualTo(Phone));
        Assert.That(transition.Effects, Is.EqualTo(new IEvent[]
        {
            new TurnCancelled(Turn1, TurnCancelReason.Interrupted),
            new TurnStarted(new TurnId(2), TurnInput.Voice, null) { Device = Phone },
        }));
    }

    [Test]
    public void A_recording_at_rest_starts_a_spoken_turn_with_it_even_when_the_PC_is_muted()
    {
        var samples = new float[] { 0.1f, -0.1f };
        var muted = AssistantState.Initial with { MicrophoneMuted = true };

        var transition = Apply(muted, new RecordingSubmitted(samples, Phone));

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Listening));
        Assert.That(transition.State.TurnDevice, Is.EqualTo(Phone));
        var started = transition.Effects.OfType<TurnStarted>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(started.Input, Is.EqualTo(TurnInput.Voice));
            Assert.That(started.Device, Is.EqualTo(Phone));
            Assert.That(started.Recording, Is.SameAs(samples));
        });
    }

    [TestCase(AssistantPhase.Listening)]
    [TestCase(AssistantPhase.Thinking)]
    [TestCase(AssistantPhase.Speaking)]
    public void A_recording_while_Jarvis_is_busy_is_ignored(AssistantPhase phase)
    {
        var busy = AssistantState.Initial with { Phase = phase, CurrentTurn = Turn1, LastTurn = Turn1 };

        var transition = Apply(busy, new RecordingSubmitted([0.1f], Phone));

        Assert.That(transition.IsIgnored, Is.True);
    }

    [TestCase(AssistantPhase.Listening, TurnCancelReason.ListeningCancelled)]
    [TestCase(AssistantPhase.Thinking, TurnCancelReason.Interrupted)]
    [TestCase(AssistantPhase.Speaking, TurnCancelReason.Interrupted)]
    public void A_stop_ends_the_turn_without_listening_again(AssistantPhase phase, TurnCancelReason reason)
    {
        var busy = AssistantState.Initial with { Phase = phase, CurrentTurn = Turn1, LastTurn = Turn1, TurnDevice = Phone };

        var transition = Apply(busy, new StopRequested());

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Idle));
        Assert.That(transition.State.TurnDevice, Is.Null);
        Assert.That(transition.Effects, Is.EqualTo(new IEvent[] { new TurnCancelled(Turn1, reason) }));
    }

    [Test]
    public void A_stop_at_rest_is_ignored() =>
        Assert.That(Apply(AssistantState.Initial, new StopRequested()).IsIgnored, Is.True);

    [Test]
    public void The_end_of_the_turn_forgets_the_phone()
    {
        var speaking = AssistantState.Initial with { Phase = AssistantPhase.Speaking, CurrentTurn = Turn1, LastTurn = Turn1, TurnDevice = Phone };

        var transition = Apply(speaking, new SpeechEnded(Turn1));

        Assert.That(transition.State.Phase, Is.EqualTo(AssistantPhase.Idle));
        Assert.That(transition.State.TurnDevice, Is.Null);
    }

    private static AssistantTransition Apply(AssistantState state, AssistantInput input) => AssistantStateMachine.Apply(state, input);
}
