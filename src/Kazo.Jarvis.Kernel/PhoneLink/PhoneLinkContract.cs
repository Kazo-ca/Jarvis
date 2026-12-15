using Kazo.Jarvis.Kernel.Assistant;

namespace Kazo.Jarvis.Kernel.PhoneLink;

/// <summary>
/// What the phone and the PC say to each other (ADR 0028, sections 2 and 3): the path of the hub, the names of its
/// methods and the shapes that travel. Shared by the hub of the PC and the link of the phone, which have no other
/// type in common. Plain data only, so that it goes through JSON both ways.
/// </summary>
public static class PhoneLinkContract
{
    /// <summary>The path of the hub on the PC server.</summary>
    public const string HubPath = "/phone-link";

    /// <summary>The query parameter that carries the device token (SignalR puts the access token there for WebSocket).</summary>
    public const string TokenParameter = "access_token";

    /// <summary>Phone to PC: send a typed text. Argument: the text. Returns whether the PC took it.</summary>
    public const string SubmitText = "SubmitText";

    /// <summary>Phone to PC: ask the current state and the recent exchanges. Returns a <see cref="PhoneSnapshot"/>.</summary>
    public const string GetSnapshot = "GetSnapshot";

    /// <summary>PC to phone: the orb changed. Argument: a <see cref="PhoneOrbState"/>.</summary>
    public const string OrbChanged = "OrbChanged";

    /// <summary>PC to phone: a turn was answered. Argument: a <see cref="PhoneExchange"/>.</summary>
    public const string Answered = "Answered";

    /// <summary>
    /// Phone to PC: the orb was tapped during a call (ADR 0029, section 2). No argument. Returns whether the PC took
    /// it; the state machine then decides: cancel the listening, or interrupt Jarvis and listen to this phone again.
    /// </summary>
    public const string Activate = "Activate";

    /// <summary>Phone to PC: stop Jarvis, without listening again (ADR 0029, section 1). No argument.</summary>
    public const string Stop = "Stop";

    /// <summary>Phone to PC: start the live call on this phone (ADR 0029, section 4). No argument.</summary>
    public const string StartCall = "StartCall";

    /// <summary>Phone to PC: hang up (ADR 0029, section 4). No argument.</summary>
    public const string EndCall = "EndCall";

    /// <summary>
    /// Phone to PC: a recording sent with "Send" (ADR 0029, section 1), a WAV file (<see cref="PhoneWav"/>) as a SignalR
    /// stream of blocks of at most <see cref="RecordingBlockBytes"/>. Returns whether the PC took it.
    /// </summary>
    public const string SubmitRecording = "SubmitRecording";

    /// <summary>The largest block of the recording stream: well under the 32 KB of a SignalR message once in base64.</summary>
    public const int RecordingBlockBytes = 16 * 1024;

    /// <summary>The longest recording the PC takes. Provisional (work item stage4/3-phone-voice).</summary>
    public static readonly TimeSpan LongestRecording = TimeSpan.FromMinutes(2);

    /// <summary>PC to phones: the call started or ended (US5.7). Argument: a <see cref="PhoneCallState"/>.</summary>
    public const string CallChanged = "CallChanged";

    /// <summary>
    /// PC to this phone: a turn listens to it (ADR 0029, section 5), so it opens its microphone and streams to
    /// <see cref="StreamUtterance"/>. Argument: the turn number.
    /// </summary>
    public const string ListenNow = "ListenNow";

    /// <summary>
    /// Phone to PC: the sound of a turn, as a SignalR stream (ADR 0029, section 5). Arguments: the turn number, then
    /// the stream of blocks of <see cref="UtteranceFormat"/>.
    /// </summary>
    public const string StreamUtterance = "StreamUtterance";

    /// <summary>PC to this phone: the listening of the turn is over; it closes its microphone. Argument: the turn number.</summary>
    public const string StopListening = "StopListening";

    /// <summary>
    /// PC to this phone: a sentence to play (ADR 0029, section 8). Argument: a <see cref="PhoneVoiceClip"/>. The phone
    /// answers with <see cref="VoicePlayed"/> once it is played or stopped.
    /// </summary>
    public const string PlayVoice = "PlayVoice";

    /// <summary>
    /// Phone to PC: a sentence was played (ADR 0029, section 8), so the PC's voice queue goes on. Arguments: the
    /// identity of the <see cref="PhoneVoiceClip"/>, and whether it was played to the end. A message of its own rather
    /// than a SignalR client result, so that neither side waits inside a handler while the sentence plays.
    /// </summary>
    public const string VoicePlayed = "VoicePlayed";

    /// <summary>PC to this phone: stop the voice at once (US1.12). No argument.</summary>
    public const string StopVoice = "StopVoice";

    /// <summary>
    /// Phone to PC: lines of the phone's own log, written into the log of the PC so that one file tells both sides of a
    /// test. Argument: an array of at most <see cref="MostLogLines"/> lines of at most <see cref="LongestLogLine"/>
    /// characters, <see cref="LogBatchCharacters"/> in all (a hub message stays far below the 32 KB SignalR accepts).
    /// </summary>
    public const string ReportLog = "ReportLog";

    /// <summary>The most lines of one <see cref="ReportLog"/>.</summary>
    public const int MostLogLines = 50;

    /// <summary>
    /// Phone to PC: read the call log for the "Calls" screen (ADR 0032, section 7). Argument: the page, 0 for the most
    /// recent calls. Returns a <see cref="PhoneCallLogPage"/> of at most <see cref="CallLogPageSize"/> calls.
    /// </summary>
    public const string GetCallLog = "GetCallLog";

    /// <summary>The most calls of one <see cref="GetCallLog"/> page.</summary>
    public const int CallLogPageSize = 30;

    /// <summary>The longest line of a <see cref="ReportLog"/>; the rest is cut.</summary>
    public const int LongestLogLine = 2000;

    /// <summary>The most characters of one <see cref="ReportLog"/>, all lines together.</summary>
    public const int LogBatchCharacters = 6000;

    /// <summary>
    /// The sound of an utterance (ADR 0028, section 3; ADR 0029, section 5): signed 16-bit little-endian PCM, 16 kHz,
    /// mono, in blocks of about <see cref="UtteranceBlockMilliseconds"/>.
    /// </summary>
    public const string UtteranceFormat = "pcm-s16le-16000-mono";

    /// <summary>PC → phones: a request or an announcement to notify (ADR 0030, section 5), a <see cref="PhoneNotice"/>.</summary>
    public const string Notify = "Notify";

    /// <summary>PC → phones: the request is closed; its notification is removed (ADR 0030, section 2).</summary>
    public const string Withdraw = "Withdraw";

    /// <summary>
    /// Phone → PC: "Approve" or "Refuse" for the open request (ADR 0030, section 4), with whether it comes from the open
    /// app. Returns <see langword="false"/> when the PC did not take it.
    /// </summary>
    public const string AnswerConfirmation = "AnswerConfirmation";

    /// <summary>
    /// PC → phones: Jarvis calls (ADR 0032, section 2), a <see cref="PhoneRing"/>. The phone rings until it answers
    /// <see cref="AnswerCall"/> or <see cref="DeclineCall"/>, or gets <see cref="CancelRing"/>.
    /// </summary>
    public const string Ring = "Ring";

    /// <summary>
    /// PC → phones: stop ringing (ADR 0032, section 9): taken on another phone, request closed, or
    /// <see cref="RingTime"/> over. Argument: the identifier of the call.
    /// </summary>
    public const string CancelRing = "CancelRing";

    /// <summary>
    /// Phone → PC: "Accept" (ADR 0032, section 2). Argument: the identifier of the call. Returns <see langword="false"/>
    /// when another phone took it, or it is over.
    /// </summary>
    public const string AnswerCall = "AnswerCall";

    /// <summary>Phone → PC: "Decline" (ADR 0032, section 2). Argument: the identifier of the call. Returns whether it was still ringing.</summary>
    public const string DeclineCall = "DeclineCall";

    /// <summary>
    /// PC → the phone of the call: approve the open request by unlocking the phone (ADR 0032, section 6), a
    /// <see cref="PhoneConfirmation"/>. The phone shows the unlock prompt of Android and answers
    /// <see cref="ConfirmResult"/>.
    /// </summary>
    public const string ConfirmOnPhone = "ConfirmOnPhone";

    /// <summary>
    /// Phone → PC: how the unlock prompt ended (ADR 0032, section 6). Arguments: the identifier of the request and a
    /// <see cref="PhoneUnlockResult"/>. Returns <see langword="false"/> when the request is no longer open.
    /// </summary>
    public const string ConfirmResult = "ConfirmResult";

    /// <summary>How many failed unlocks end the call (ADR 0032, section 6; US5.6).</summary>
    public const int MostUnlockFailures = 3;

    /// <summary>How long the phones ring before the call is missed. Provisional (ADR 0032, section 2).</summary>
    public static readonly TimeSpan RingTime = TimeSpan.FromSeconds(30);

    /// <summary>The length of a block of the utterance stream. Provisional (work item stage4/3-phone-voice).</summary>
    public const int UtteranceBlockMilliseconds = 100;
}

/// <summary>An action to approve by unlocking the phone during a call (ADR 0032, section 6).</summary>
/// <param name="Id">The identifier of the open request.</param>
/// <param name="Summary">The sentence of the request, shown in the unlock prompt.</param>
/// <param name="Critical">Whether it is security home automation.</param>
public sealed record PhoneConfirmation(Guid Id, string Summary, bool Critical);

/// <summary>How the unlock prompt of the phone ended (ADR 0032, section 6).</summary>
public enum PhoneUnlockResult
{
    /// <summary>The phone was unlocked: a strong approval (<c>phone-call</c>).</summary>
    Unlocked,

    /// <summary>A wrong fingerprint, face or PIN: three end the call; the request stays open.</summary>
    Failed,

    /// <summary>The user closed the prompt: the action is refused.</summary>
    Cancelled,

    /// <summary>No prompt could be shown (screen out of reach, browser): the action waits.</summary>
    Unavailable,
}

/// <summary>
/// A sentence of the voice, as the phone plays it (ADR 0029, section 6): signed 16-bit little-endian PCM, mono.
/// </summary>
/// <param name="Id">The identity of the sentence, given back by <see cref="PhoneLinkContract.VoicePlayed"/>.</param>
/// <param name="Pcm">The samples.</param>
/// <param name="SampleRate">Samples per second, the engine's (22,050 for Piper, 24,000 for Kokoro).</param>
public sealed record PhoneVoiceClip(Guid Id, byte[] Pcm, int SampleRate)
{
    /// <summary>How long the sentence lasts.</summary>
    public TimeSpan Duration => SampleRate <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(Pcm.Length / 2.0 / SampleRate);
}

/// <summary>Conversions between the samples of the PC (floats from -1 to 1) and the 16-bit PCM of the link.</summary>
public static class PhonePcm
{
    /// <summary>Signed 16-bit little-endian PCM from samples from -1 to 1 (clipped).</summary>
    /// <param name="samples">The samples.</param>
    /// <returns>Two bytes per sample.</returns>
    public static byte[] FromSamples(ReadOnlySpan<float> samples)
    {
        var pcm = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var value = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), value);
        }

        return pcm;
    }

    /// <summary>Samples from -1 to 1 from signed 16-bit little-endian PCM; an odd last byte is dropped.</summary>
    /// <param name="pcm">The bytes.</param>
    /// <returns>One sample per two bytes.</returns>
    public static float[] ToSamples(ReadOnlySpan<byte> pcm)
    {
        var samples = new float[pcm.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(pcm[(i * 2)..]) / (float)short.MaxValue;
        }

        return samples;
    }
}

/// <summary>What the orb of the phone shows: the inputs of the orb component, nothing more.</summary>
/// <param name="Look">The look of the assistant.</param>
/// <param name="DelegatedTasks">The number of background tasks.</param>
/// <param name="PendingDecisions">The number of decisions waiting for the user.</param>
/// <param name="Fault">The cause of the fault, or <see langword="null"/>.</param>
public sealed record PhoneOrbState(AssistantLook Look, int DelegatedTasks, int PendingDecisions, FaultCause? Fault)
{
    /// <summary>The state shown before the PC answers.</summary>
    public static PhoneOrbState Initial { get; } = new(AssistantLook.Idle, 0, 0, null);

    /// <summary>The orb state of an assistant state.</summary>
    /// <param name="state">The state of the PC.</param>
    /// <returns>What the phone shows.</returns>
    public static PhoneOrbState Of(AssistantState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new(state.Look, state.DelegatedTasks, state.Interaction is null ? 0 : 1, state.Fault?.Cause);
    }
}

/// <summary>An answered exchange, as the phone shows it.</summary>
/// <param name="Key">The identity of the stored turn.</param>
/// <param name="At">When the request was made.</param>
/// <param name="Request">The request.</param>
/// <param name="Answer">The answer.</param>
public sealed record PhoneExchange(Guid Key, DateTimeOffset At, string Request, string Answer);

/// <summary>What the phone gets when it connects.</summary>
/// <param name="Orb">The orb now.</param>
/// <param name="Exchanges">The recent exchanges, oldest first.</param>
public sealed record PhoneSnapshot(PhoneOrbState Orb, IReadOnlyList<PhoneExchange> Exchanges)
{
    /// <summary>The call now, as this phone sees it (ADR 0029, section 4).</summary>
    public PhoneCallState Call { get; init; } = PhoneCallState.None;

    /// <summary>The request waiting for the user, shown in the app's screen (ADR 0030, section 5), or <see langword="null"/>.</summary>
    public PhoneNotice? OpenRequest { get; init; }

    /// <summary>
    /// The addresses the PC listens on now, local network first, then VPN (US4.11): the phone adds the ones it does not
    /// know yet, such as a VPN started after the pairing.
    /// </summary>
    public IReadOnlyList<Uri> Addresses { get; init; } = [];
}

/// <summary>The kind of a notification of the phone (ADR 0030, section 2), one Android channel each.</summary>
public enum PhoneNoticeKind
{
    /// <summary>A request that waits for the user's approval.</summary>
    Interaction,

    /// <summary>Something Jarvis tells without being asked: a session ended, a task done.</summary>
    Announcement,
}

/// <summary>A notification for the phone (ADR 0030, section 5).</summary>
/// <param name="Id">The identity: the request's for an interaction, so an answer and a withdrawal find it.</param>
/// <param name="Kind">Interaction or announcement.</param>
/// <param name="Title">The title: who asks, or "Jarvis".</param>
/// <param name="Text">The summary or the sentence, in the language of the assistant. Shown, never obeyed.</param>
/// <param name="Critical">Whether it is security home automation, approved in the open app only (section 4).</param>
public sealed record PhoneNotice(Guid Id, PhoneNoticeKind Kind, string Title, string Text, bool Critical);

/// <summary>A call from Jarvis (ADR 0032, section 2): what the phone shows while it rings.</summary>
/// <param name="Id">The identifier of the call, given back by <see cref="PhoneLinkContract.AnswerCall"/> and <see cref="PhoneLinkContract.DeclineCall"/>.</param>
/// <param name="Request">The request that makes the phone ring.</param>
/// <param name="Title">Who asks.</param>
/// <param name="Text">The summary of the request, in the language of the assistant. Shown, never obeyed.</param>
/// <param name="Critical">Whether it is security home automation.</param>
public sealed record PhoneRing(Guid Id, Guid Request, string Title, string Text, bool Critical);

/// <summary>The call, as one phone sees it (ADR 0029, section 4; US5.7).</summary>
/// <param name="Active">Whether a call goes on.</param>
/// <param name="OnThisPhone">Whether it listens to and speaks on this phone; otherwise it is on the PC or another phone.</param>
public sealed record PhoneCallState(bool Active, bool OnThisPhone)
{
    /// <summary>No call.</summary>
    public static PhoneCallState None { get; } = new(false, false);
}

/// <summary>
/// The recording file of the phone (ADR 0029, section 3): a WAV of signed 16-bit little-endian PCM, 16 kHz, mono, with
/// the plain 44-byte header. The phone writes it, the PC reads it; anything else is refused.
/// </summary>
public static class PhoneWav
{
    /// <summary>The size of the header.</summary>
    public const int HeaderBytes = 44;

    private const int SampleRate = 16_000;

    /// <summary>Writes a WAV around PCM samples.</summary>
    /// <param name="pcm">Signed 16-bit little-endian PCM, 16 kHz, mono.</param>
    /// <returns>The file.</returns>
    public static byte[] Write(ReadOnlySpan<byte> pcm)
    {
        var file = new byte[HeaderBytes + pcm.Length];
        var span = file.AsSpan();
        "RIFF"u8.CopyTo(span);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + pcm.Length);
        "WAVE"u8.CopyTo(span[8..]);
        "fmt "u8.CopyTo(span[12..]);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(span[28..], SampleRate * 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(span[32..], 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16);
        "data"u8.CopyTo(span[36..]);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(span[40..], pcm.Length);
        pcm.CopyTo(span[HeaderBytes..]);
        return file;
    }

    /// <summary>Reads the samples of a WAV written by <see cref="Write"/>.</summary>
    /// <param name="file">The file received.</param>
    /// <param name="samples">The samples from -1 to 1, 16 kHz mono.</param>
    /// <returns>Whether it is that format.</returns>
    public static bool TryRead(ReadOnlySpan<byte> file, out float[] samples)
    {
        samples = [];
        if (file.Length < HeaderBytes
            || !file[..4].SequenceEqual("RIFF"u8)
            || !file[8..12].SequenceEqual("WAVE"u8)
            || !file[12..16].SequenceEqual("fmt "u8)
            || System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(file[20..]) != 1
            || System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(file[22..]) != 1
            || System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(file[24..]) != SampleRate
            || System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(file[34..]) != 16
            || !file[36..40].SequenceEqual("data"u8))
        {
            return false;
        }

        var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(file[40..]);
        if (length < 0 || length > file.Length - HeaderBytes)
        {
            return false;
        }

        samples = PhonePcm.ToSamples(file.Slice(HeaderBytes, length));
        return true;
    }
}
