using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Audio;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.PhoneLink;

namespace Kazo.Jarvis.Tests.Unit.Features.Mobile;

/// <summary>
/// The voice of the phones on the PC side (ADR 0029): what a phone asks becomes kernel messages, a turn of the phone
/// opens and closes its microphone, its sound reaches the transcription, and the voice goes to that phone only.
/// </summary>
[TestFixture]
public sealed class PhoneVoiceDeskTests
{
    private const string Phone = "Pixel de Benoit";
    private static readonly TurnId Turn = new(7);

    private RecordingBus bus = null!;
    private FixedState state = null!;
    private RecordingChannel channel = null!;
    private PhoneVoiceDesk desk = null!;

    [SetUp]
    public void SetUp()
    {
        bus = new RecordingBus();
        state = new FixedState();
        channel = new RecordingChannel();
        desk = new PhoneVoiceDesk(bus, state, channel);
        desk.Connected(Phone);
    }

    [Test]
    public async Task What_the_phone_asks_becomes_kernel_messages()
    {
        await desk.ActivateAsync(Phone);
        await desk.StopAsync();
        await desk.StartCallAsync(Phone);
        await desk.EndCallAsync();

        Assert.That(bus.Published, Is.EqualTo(new object[]
        {
            new ActivationRequested(ActivationSource.Phone) { Device = Phone },
            new StopRequested(),
            new CallStartRequested(Phone),
            new CallEndRequested(),
        }));
    }

    [Test]
    public async Task A_recording_at_rest_is_sent_as_a_spoken_request_of_the_phone()
    {
        var samples = new[] { 0.25f, -0.25f, 0.5f };

        Assert.That(await desk.SubmitRecordingAsync(Phone, InBlocks(PhoneWav.Write(PhonePcm.FromSamples(samples)), 7)), Is.True);

        var submitted = bus.Published.OfType<RecordingSubmitted>().Single();
        Assert.That(submitted.Device, Is.EqualTo(Phone));
        Assert.That(submitted.Samples, Is.EqualTo(samples).Within(1f / short.MaxValue));
    }

    [Test]
    public async Task A_recording_is_refused_while_Jarvis_is_busy_or_when_it_is_not_the_WAV()
    {
        var wav = PhoneWav.Write(PhonePcm.FromSamples([0.1f]));
        state.Current = AssistantState.Initial with { Phase = AssistantPhase.Speaking, CurrentTurn = Turn, LastTurn = Turn };
        Assert.That(await desk.SubmitRecordingAsync(Phone, InBlocks(wav, 64)), Is.False, "busy");

        state.Current = AssistantState.Initial;
        Assert.That(await desk.SubmitRecordingAsync(Phone, InBlocks("ID3 an mp3"u8.ToArray(), 64)), Is.False, "not the WAV");

        var tooLong = PhoneWav.Write(new byte[(MicrophoneFormat.SamplesFor(PhoneLinkContract.LongestRecording) * 2) + 2]);
        Assert.That(await desk.SubmitRecordingAsync(Phone, InBlocks(tooLong, PhoneLinkContract.RecordingBlockBytes)), Is.False, "too long");

        Assert.That(bus.Published, Is.Empty);
    }

    [Test]
    public async Task A_live_turn_of_the_phone_opens_its_microphone_and_the_end_of_the_listening_closes_it()
    {
        var listening = AssistantState.Initial with { Phase = AssistantPhase.Listening, CurrentTurn = Turn, LastTurn = Turn, TurnDevice = Phone };
        var thinking = listening with { Phase = AssistantPhase.Thinking };

        await desk.HandleAsync(new TurnStarted(Turn, TurnInput.Voice, null) { Device = Phone }, CancellationToken.None);
        await desk.HandleAsync(new AssistantStateChanged(listening, thinking), CancellationToken.None);

        Assert.That(channel.Sent, Is.EqualTo(new[] { $"listen {Phone} 7", $"stop {Phone} 7" }));
    }

    [Test]
    public async Task A_recording_turn_or_a_turn_of_the_PC_opens_no_microphone()
    {
        await desk.HandleAsync(new TurnStarted(Turn, TurnInput.Voice, null), CancellationToken.None);
        await desk.HandleAsync(new TurnStarted(new TurnId(8), TurnInput.Voice, null) { Device = Phone, Recording = [0.1f] }, CancellationToken.None);
        var listening = AssistantState.Initial with { Phase = AssistantPhase.Listening, CurrentTurn = new TurnId(8), LastTurn = new TurnId(8), TurnDevice = Phone };
        await desk.HandleAsync(new AssistantStateChanged(listening, listening with { Phase = AssistantPhase.Thinking }), CancellationToken.None);

        Assert.That(channel.Sent, Is.Empty);
    }

    [Test]
    public async Task The_sound_of_the_turn_reaches_the_phone_microphone_only_from_that_phone_and_for_that_turn()
    {
        await desk.HandleAsync(new TurnStarted(Turn, TurnInput.Voice, null) { Device = Phone }, CancellationToken.None);
        var microphone = desk.MicrophoneOf(Phone)!;
        var heard = new List<float>();
        using var subscription = microphone.Subscribe(samples => heard.AddRange(samples.ToArray()));
        desk.Connected("Autre téléphone");

        await desk.AcceptUtteranceAsync(Phone, Turn.Value, InBlocks(PhonePcm.FromSamples([0.5f, -0.5f]), 2));
        await desk.AcceptUtteranceAsync(Phone, 99, InBlocks(PhonePcm.FromSamples([0.9f]), 2));
        await desk.AcceptUtteranceAsync("Autre téléphone", Turn.Value, InBlocks(PhonePcm.FromSamples([0.9f]), 2));

        Assert.That(heard, Is.EqualTo(new[] { 0.5f, -0.5f }).Within(1f / short.MaxValue));
    }

    [Test]
    public async Task The_voice_goes_to_the_phone_and_a_phone_gone_has_neither_microphone_nor_output()
    {
        var output = desk.PlaybackOf(Phone)!;

        await output.PlayAsync(new AudioClip(new float[] { 0.5f, 0.5f }, 22_050));
        output.StopAll();

        Assert.That(channel.Played, Has.Count.EqualTo(1));
        Assert.That(channel.Played[0].SampleRate, Is.EqualTo(22_050));
        Assert.That(channel.Played[0].Pcm, Has.Length.EqualTo(4));
        Assert.That(channel.Sent, Does.Contain($"stop voice {Phone}"));

        desk.Disconnected(Phone);
        Assert.That(desk.MicrophoneOf(Phone), Is.Null);
        Assert.That(desk.PlaybackOf(Phone), Is.Null);
    }

    [Test]
    public async Task A_phone_that_cannot_play_loses_the_sentence_without_failing_the_turn()
    {
        channel.Fail = true;

        await desk.PlaybackOf(Phone)!.PlayAsync(new AudioClip(new float[] { 0.5f }, 22_050));

        Assert.That(channel.Played, Is.Empty);
    }

    private static async IAsyncEnumerable<byte[]> InBlocks(byte[] file, int size)
    {
        for (var offset = 0; offset < file.Length; offset += size)
        {
            await Task.Yield();
            yield return file[offset..Math.Min(file.Length, offset + size)];
        }
    }

    private sealed class FixedState : IAssistantStateReader
    {
        public AssistantState Current { get; set; } = AssistantState.Initial;
    }

    private sealed class RecordingChannel : IPhoneVoiceChannel
    {
        public List<string> Sent { get; } = [];

        public List<PhoneVoiceClip> Played { get; } = [];

        public bool Fail { get; set; }

        public Task ListenNowAsync(string phone, long turn)
        {
            Sent.Add($"listen {phone} {turn}");
            return Task.CompletedTask;
        }

        public Task StopListeningAsync(string phone, long turn)
        {
            Sent.Add($"stop {phone} {turn}");
            return Task.CompletedTask;
        }

        public Task<bool> PlayAsync(string phone, PhoneVoiceClip clip, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new IOException("The phone is gone.");
            }

            Played.Add(clip);
            return Task.FromResult(true);
        }

        public Task StopVoiceAsync(string phone)
        {
            Sent.Add($"stop voice {phone}");
            return Task.CompletedTask;
        }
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
