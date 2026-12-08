using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messaging;

namespace Kazo.Jarvis.Kernel.Assistant;

/// <summary>
/// The transition table of ADR 0005, section 3, as a pure function: (state, input) gives (new state,
/// effects). No input or output, no timer, no clock: a timeout is an input published by a slice.
/// </summary>
public static class AssistantStateMachine
{
    /// <summary>Applies one input to a state.</summary>
    /// <param name="state">The current state.</param>
    /// <param name="input">The event received.</param>
    /// <returns>The new state and its effects, or the same state with the reason the input is ignored.</returns>
    public static AssistantTransition Apply(AssistantState state, AssistantInput input)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(input);

        return input switch
        {
            ActivationRequested activation => Activate(state, activation.Source, activation.Device, activation.Thread),
            TextSubmitted text => SubmitText(state, text),
            RecordingSubmitted recording => SubmitRecording(state, recording),
            StopRequested => Stop(state),
            AnnouncementSubmitted announcement => Announce(state, announcement),
            UtteranceEnded ended => InTurn(state, ended.Turn, AssistantPhase.Listening, () =>
                Applied(state with { Phase = AssistantPhase.Thinking })),
            NothingHeard nothing => InTurn(state, nothing.Turn, AssistantPhase.Listening, () =>
                Cancel(state, TurnCancelReason.NothingHeard)),
            FirstSentenceReady ready => InTurn(state, ready.Turn, AssistantPhase.Thinking, () =>
                Applied(state with { Phase = AssistantPhase.Speaking })),
            AnswerFinishedWithoutSpeech finished => InTurn(state, finished.Turn, AssistantPhase.Thinking, () =>
                Succeed(state)),
            SpeechEnded ended => InTurn(state, ended.Turn, AssistantPhase.Speaking, () =>
                Succeed(state)),
            TurnFailed failed => Fail(state, failed),
            MicrophoneMuteChanged mute => ChangeMute(state, mute.Muted),
            FaultRaised raised => state.Fault == raised.Fault
                ? Ignored(state, "this fault is already set")
                : Applied(state with { Fault = raised.Fault }),
            FaultResolved resolved => state.Fault?.Matches(resolved.Cause, resolved.Origin) == true
                ? Applied(state with { Fault = null })
                : Ignored(state, $"the current fault is not {resolved.Cause} from {resolved.Origin?.ToString() ?? "any origin"}"),
            DelegatedTaskCountChanged tasks => ChangeTasks(state, tasks.Count),

            // ADR 0023, section 1: a condition, like the fault; the phase and the turn do not move.
            InteractionOpened opened => state.Interaction is null
                ? Applied(state with { Interaction = new PendingInteraction(opened.Id, opened.Kind) })
                : Ignored(state, "something already waits for the user"),
            InteractionClosed closed => state.Interaction?.Id == closed.Id
                ? Applied(state with { Interaction = null })
                : Ignored(state, "this is not what waits for the user"),
            _ => Ignored(state, $"{input.GetType().Name} is not in the transition table"),
        };
    }

    private static AssistantTransition Activate(AssistantState state, ActivationSource source, string? device, Kazo.Jarvis.Kernel.Conversation.ThreadAddress? thread)
    {
        switch (state.Phase)
        {
            case AssistantPhase.Idle:
                return Refusal(state, source, device) is { } refusal
                    ? Applied(state, refusal)
                    : StartTurn(state, TurnInput.Voice, null, thread, device);

            case not AssistantPhase.Idle when source == ActivationSource.Call:
                return Ignored(state, "a call only starts listening at rest");

            case AssistantPhase.Listening when source == ActivationSource.WakeWord:
                return Ignored(state, "the wake word is ignored while listening");

            case AssistantPhase.Listening:
                return Cancel(state, TurnCancelReason.ListeningCancelled);

            default:
                // Interruption (US1.12): the current turn is cancelled, speech stops, a new turn starts.
                var cancelled = new TurnCancelled(state.CurrentTurn, TurnCancelReason.Interrupted);
                var idle = state with { Phase = AssistantPhase.Idle, CurrentTurn = TurnId.None, Announcing = false, TurnDevice = null };
                if (Refusal(idle, source, device) is { } refused)
                {
                    // ADR 0005 does not cover an interruption with the microphone unusable: Jarvis still
                    // stops (the user asked for it), but cannot listen.
                    return Applied(idle, cancelled, refused);
                }

                var started = StartTurn(idle, TurnInput.Voice, null, thread, device);
                return started with { Effects = [cancelled, .. started.Effects] };
        }
    }

    private static AssistantTransition SubmitText(AssistantState state, TextSubmitted text) =>
        state.Phase == AssistantPhase.Idle
            ? StartTurn(state, TurnInput.Text, text.Text, text.Thread)
            : Ignored(state, $"a text is only accepted when idle, not while {state.Phase}");

    // ADR 0029, section 1: a recording is a spoken turn already heard; like a text, it waits for the rest.
    private static AssistantTransition SubmitRecording(AssistantState state, RecordingSubmitted recording) =>
        state.Phase == AssistantPhase.Idle
            ? StartTurn(state, TurnInput.Voice, null, device: recording.Device, recording: recording.Samples)
            : Ignored(state, $"a recording is only accepted when idle, not while {state.Phase}");

    // ADR 0029, section 1: stop without listening again.
    private static AssistantTransition Stop(AssistantState state) => state.Phase switch
    {
        AssistantPhase.Idle => Ignored(state, "nothing to stop at rest"),
        AssistantPhase.Listening => Cancel(state, TurnCancelReason.ListeningCancelled),
        _ => Cancel(state, TurnCancelReason.Interrupted),
    };

    private static AssistantTransition Announce(AssistantState state, AnnouncementSubmitted announcement)
    {
        if (string.IsNullOrWhiteSpace(announcement.Text))
        {
            return Ignored(state, "an announcement without a text is not said");
        }

        // ADR 0024, section 1: an announcement never interrupts; its publisher submits it again at rest.
        return state.Phase == AssistantPhase.Idle
            ? StartTurn(state, TurnInput.Announcement, announcement.Text, device: announcement.Device)
            : Ignored(state, $"an announcement is only accepted when idle, not while {state.Phase}");
    }

    private static AssistantTransition Fail(AssistantState state, TurnFailed failed) =>
        InTurn(state, failed.Turn, null, () => Applied(state with
        {
            Phase = AssistantPhase.Idle,
            CurrentTurn = TurnId.None,
            Announcing = false,
            TurnDevice = null,
            Fault = failed.Fault,
        }));

    private static AssistantTransition ChangeMute(AssistantState state, bool muted)
    {
        if (state.MicrophoneMuted == muted)
        {
            return Ignored(state, muted ? "the microphone is already muted" : "the microphone is not muted");
        }

        // ADR 0029, section 3: the mute is the PC microphone's; a turn that listens to a phone goes on.
        var changed = state with { MicrophoneMuted = muted };
        return muted && state.Phase == AssistantPhase.Listening && state.TurnDevice is null
            ? Cancel(changed, TurnCancelReason.MicrophoneMuted)
            : Applied(changed);
    }

    private static AssistantTransition ChangeTasks(AssistantState state, int count)
    {
        if (count < 0)
        {
            return Ignored(state, "a number of delegated tasks cannot be negative");
        }

        return count == state.DelegatedTasks
            ? Ignored(state, "the number of delegated tasks did not change")
            : Applied(state with { DelegatedTasks = count });
    }

    // ADR 0029, section 3: the mute and a missing microphone are the PC's; a phone listens with its own.
    private static ActivationRefused? Refusal(AssistantState state, ActivationSource source, string? device) =>
        device is not null ? null
        : state.MicrophoneMuted ? new ActivationRefused(source, ActivationRefusal.MicrophoneMuted)
        : state.Fault?.Cause == FaultCause.MicrophoneMissing ? new ActivationRefused(source, ActivationRefusal.MicrophoneMissing)
        : null;

    private static AssistantTransition StartTurn(AssistantState state, TurnInput input, string? text, Kazo.Jarvis.Kernel.Conversation.ThreadAddress? thread = null, string? device = null, float[]? recording = null)
    {
        var turn = state.LastTurn.Next();
        var phase = input == TurnInput.Voice ? AssistantPhase.Listening : AssistantPhase.Thinking;
        return Applied(
            state with { Phase = phase, CurrentTurn = turn, LastTurn = turn, Announcing = input == TurnInput.Announcement, TurnDevice = device },
            new TurnStarted(turn, input, text) { Thread = thread, Device = device, Recording = recording });
    }

    private static AssistantTransition Cancel(AssistantState state, TurnCancelReason reason) =>
        Applied(
            state with { Phase = AssistantPhase.Idle, CurrentTurn = TurnId.None, Announcing = false, TurnDevice = null },
            new TurnCancelled(state.CurrentTurn, reason));

    /// <summary>
    /// A turn succeeded: back to idle, and the fault condition is cleared (ADR 0005, section 3). An announcement
    /// said proves neither the microphone nor the model: it leaves the fault as it is (ADR 0024, section 1).
    /// </summary>
    private static AssistantTransition Succeed(AssistantState state) =>
        Applied(state with { Phase = AssistantPhase.Idle, CurrentTurn = TurnId.None, Announcing = false, TurnDevice = null, Fault = state.Announcing ? state.Fault : null });

    /// <summary>
    /// Applies <paramref name="apply"/> only for the current turn, and, when <paramref name="phase"/> is
    /// given, only in that phase. A message from a cancelled or finished turn is ignored.
    /// </summary>
    private static AssistantTransition InTurn(AssistantState state, TurnId turn, AssistantPhase? phase, Func<AssistantTransition> apply)
    {
        if (!state.HasTurn || turn != state.CurrentTurn)
        {
            return Ignored(state, $"{turn} is not the current turn");
        }

        return phase is null || state.Phase == phase
            ? apply()
            : Ignored(state, $"expected while {phase}, received while {state.Phase}");
    }

    private static AssistantTransition Applied(AssistantState state, params IEvent[] effects) => new(state, effects, null);

    private static AssistantTransition Ignored(AssistantState state, string reason) => new(state, [], reason);
}
