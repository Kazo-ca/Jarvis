using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Messaging;

namespace Kazo.Jarvis.Kernel.Messages.Assistant;

/// <summary>
/// An event the state machine reacts to (ADR 0005, section 3). Slices publish these; nobody sets the state
/// directly (section 4). The machine receives every subclass through this base type.
/// </summary>
public abstract record AssistantInput : IEvent;

/// <summary>Who asked for an activation (US1.5, US1.6).</summary>
public enum ActivationSource
{
    /// <summary>"Hey Jarvis". Ignored while listening.</summary>
    WakeWord,

    /// <summary>The global hotkey. While listening, it cancels listening.</summary>
    Hotkey,

    /// <summary>A single click on the orb. While listening, it cancels listening.</summary>
    Click,

    /// <summary>
    /// The call goes on (ADR 0025, section 12): Jarvis listens to what follows without the wake word. It only
    /// starts listening at rest: it never cancels listening and never interrupts.
    /// </summary>
    Call,

    /// <summary>
    /// A tap on the orb of a paired phone (ADR 0029, section 1): like <see cref="Click"/>, but Jarvis listens to the
    /// phone named by <see cref="ActivationRequested.Device"/>, and neither the mute nor a missing microphone of the
    /// PC refuses it (section 3).
    /// </summary>
    Phone,
}

/// <summary>Wake word, hotkey or click: starts listening, cancels it, or interrupts Jarvis.</summary>
/// <param name="Source">Who asked.</param>
public sealed record ActivationRequested(ActivationSource Source) : AssistantInput
{
    /// <summary>
    /// The paired device that listens and speaks for the turn this activation starts (ADR 0029, section 2), or
    /// <see langword="null"/> for the PC.
    /// </summary>
    public string? Device { get; init; }

    /// <summary>
    /// The thread of a subject the user speaks in (ADR 0026, sections 4 and 7): the turn that starts carries it,
    /// like a text written there. <see langword="null"/> for the wake word, the hotkey and the orb.
    /// </summary>
    public Kazo.Jarvis.Kernel.Conversation.ThreadAddress? Thread { get; init; }
}

/// <summary>A text sent from the conversation window: a new turn without the microphone.</summary>
/// <param name="Text">The request as typed.</param>
public sealed record TextSubmitted(string Text) : AssistantInput
{
    /// <summary>The thread of a subject the text was written in (ADR 0026, section 4); <see langword="null"/> for the conversation window.</summary>
    public Kazo.Jarvis.Kernel.Conversation.ThreadAddress? Thread { get; init; }
}

/// <summary>
/// An announcement asks to be said (ADR 0024, section 1): a new turn when idle, ignored otherwise. Whoever submits
/// it waits for the rest and submits it again.
/// </summary>
/// <param name="Text">The text to say.</param>
public sealed record AnnouncementSubmitted(string Text) : AssistantInput
{
    /// <summary>
    /// The paired phone that says it (ADR 0032, section 8: the first sentence of a call from a phone), or
    /// <see langword="null"/> for the PC.
    /// </summary>
    public string? Device { get; init; }
}

/// <summary>
/// A recording made on a paired phone and sent with "Send" (ADR 0029, section 1): at rest, a new spoken turn that
/// listens to no microphone, whatever the mute of the PC (section 6); ignored otherwise, like a text.
/// </summary>
/// <param name="Samples">The recording, 16 kHz mono (<see cref="Kazo.Jarvis.Kernel.Audio.MicrophoneFormat"/>).</param>
/// <param name="Device">The paired phone that recorded it, where the answer is said.</param>
public sealed record RecordingSubmitted(float[] Samples, string Device) : AssistantInput;

/// <summary>
/// Stop Jarvis (ADR 0029, section 1): cancels the listening, or interrupts the answer (US1.12) without listening
/// again; ignored at rest.
/// </summary>
public sealed record StopRequested : AssistantInput;

/// <summary>The end of the utterance was detected; transcription and the model follow.</summary>
/// <param name="Turn">The turn listened to.</param>
public sealed record UtteranceEnded(TurnId Turn) : AssistantInput;

/// <summary>Nothing was heard before the timeout of the transcription slice; the turn is dropped.</summary>
/// <param name="Turn">The turn listened to.</param>
public sealed record NothingHeard(TurnId Turn) : AssistantInput;

/// <summary>The microphone was muted or unmuted (US1.13).</summary>
/// <param name="Muted">The new value.</param>
public sealed record MicrophoneMuteChanged(bool Muted) : AssistantInput;

/// <summary>The first sentence of the answer is ready to be said.</summary>
/// <param name="Turn">The turn answered.</param>
public sealed record FirstSentenceReady(TurnId Turn) : AssistantInput;

/// <summary>The answer is finished and nothing was said (a written request gets a written answer only).</summary>
/// <param name="Turn">The turn answered.</param>
public sealed record AnswerFinishedWithoutSpeech(TurnId Turn) : AssistantInput;

/// <summary>The last sentence has been said.</summary>
/// <param name="Turn">The turn answered.</param>
public sealed record SpeechEnded(TurnId Turn) : AssistantInput;

/// <summary>The turn could not finish; the fault condition is set with its cause.</summary>
/// <param name="Turn">The failed turn.</param>
/// <param name="Fault">The cause.</param>
public sealed record TurnFailed(TurnId Turn, AssistantFault Fault) : AssistantInput;

/// <summary>A fault found outside a turn (microphone unplugged while idle, unreadable configuration…).</summary>
/// <param name="Fault">The cause.</param>
public sealed record FaultRaised(AssistantFault Fault) : AssistantInput;

/// <summary>The cause of a fault went away; the condition is cleared if it is the current one.</summary>
/// <param name="Cause">The cause that went away.</param>
/// <param name="Origin">Where it went away; <see langword="null"/> clears the cause whatever its origin.</param>
public sealed record FaultResolved(FaultCause Cause, FaultOrigin? Origin = null) : AssistantInput;

/// <summary>The number of delegated tasks changed (stage 2).</summary>
/// <param name="Count">The new number, zero or more.</param>
public sealed record DelegatedTaskCountChanged(int Count) : AssistantInput;
