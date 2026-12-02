using Kazo.Jarvis.Adapters.Settings;
using Kazo.Jarvis.Features.Voice.Speech;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Audio;
using Kazo.Jarvis.Kernel.Localization;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Speech;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Speech;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Kazo.Jarvis.Tests.Unit.Features.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Kazo.Jarvis.Tests.Unit.Features.Voice;

/// <summary>
/// Only the device that listened speaks (ADR 0029, section 5; US4.10): the voice of a phone turn plays on that
/// phone and not on the PC; a phone gone during the answer loses the voice, the PC stays silent.
/// </summary>
[TestFixture]
public sealed class SpeechPlayerDeviceTests
{
    private TemporaryFolder folder = null!;
    private ServiceProvider provider = null!;
    private FakeSpeechEngine piper = null!;
    private FakePlayback pc = null!;
    private FakePlayback phone = null!;
    private FakeDevices devices = null!;
    private VoiceSelection selection = null!;
    private SpeechPlayer player = null!;
    private IDisposable[] subscriptions = [];

    private IMessageBus Bus => provider.GetRequiredService<IMessageBus>();

    private IAssistantStateReader State => provider.GetRequiredService<IAssistantStateReader>();

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();
        piper = new FakeSpeechEngine("piper");
        piper.Add("fr_FR-tom-medium", "fr");
        pc = new FakePlayback();
        phone = new FakePlayback();
        devices = new FakeDevices();
        devices.Playbacks["Pixel"] = phone;

        provider = new ServiceCollection().AddJarvisKernel().BuildServiceProvider();
        selection = new VoiceSelection([piper], new JsonFileSettingsStore(folder.Paths, [], TimeProvider.System));
        player = new SpeechPlayer(
            selection,
            [piper],
            pc,
            provider.GetRequiredService<ISoundLevelSink>(),
            new ManualLanguage { Current = AssistantLanguage.French },
            Bus,
            TimeProvider.System,
            devices: devices);
        subscriptions =
        [
            Bus.Subscribe<TurnStarted>((message, token) => player.HandleAsync(message, token)),
            Bus.Subscribe<TurnCancelled>((message, token) => player.HandleAsync(message, token)),
        ];
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }

        player.Dispose();
        selection.Dispose();
        provider.Dispose();
        folder.Dispose();
    }

    [Test]
    public async Task The_voice_of_a_phone_turn_plays_on_that_phone_only()
    {
        var turn = await StartThinkingAsync("Pixel");

        await SayAndEndAsync(turn, "Il est midi.", "Bonne journée.");

        Assert.Multiple(() =>
        {
            Assert.That(phone.Played, Has.Count.EqualTo(2));
            Assert.That(pc.Played, Is.Empty);
            Assert.That(State.Current.Phase, Is.EqualTo(AssistantPhase.Idle));
        });
    }

    [Test]
    public async Task The_voice_of_a_pc_turn_stays_on_the_pc()
    {
        var turn = await StartThinkingAsync(null);

        await SayAndEndAsync(turn, "Il est midi.");

        Assert.Multiple(() =>
        {
            Assert.That(pc.Played, Has.Count.EqualTo(1));
            Assert.That(phone.Played, Is.Empty);
        });
    }

    [Test]
    public async Task A_phone_no_longer_reached_loses_the_voice_and_the_pc_stays_silent()
    {
        var turn = await StartThinkingAsync("Pixel");
        devices.Playbacks.Clear();

        await SayAndEndAsync(turn, "Il est midi.");

        Assert.Multiple(() =>
        {
            Assert.That(pc.Played, Is.Empty);
            Assert.That(phone.Played, Is.Empty);
            Assert.That(State.Current.Phase, Is.EqualTo(AssistantPhase.Idle));
        });
    }

    private async Task<TurnId> StartThinkingAsync(string? device)
    {
        var source = device is null ? ActivationSource.Hotkey : ActivationSource.Phone;
        await Bus.PublishAsync<AssistantInput>(new ActivationRequested(source) { Device = device });
        var turn = State.Current.CurrentTurn;
        await Bus.PublishAsync<AssistantInput>(new UtteranceEnded(turn));
        Assert.That(State.Current.Phase, Is.EqualTo(AssistantPhase.Thinking));
        return turn;
    }

    private async Task SayAndEndAsync(TurnId turn, params string[] sentences)
    {
        foreach (var sentence in sentences)
        {
            await player.HandleAsync(new SentenceToSpeak(turn, sentence), CancellationToken.None);
        }

        await player.HandleAsync(new AnswerSentencesEnded(turn), CancellationToken.None);
        await player.LastSpeech.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private sealed class FakeDevices : IDeviceAudio
    {
        public Dictionary<string, IAudioPlayback> Playbacks { get; } = [];

        public IMicrophoneSource? MicrophoneOf(string device) => null;

        public IAudioPlayback? PlaybackOf(string device) => Playbacks.GetValueOrDefault(device);
    }
}
