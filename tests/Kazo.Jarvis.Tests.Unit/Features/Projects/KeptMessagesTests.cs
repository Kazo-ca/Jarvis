using Kazo.Jarvis.Features.Projects.View;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Conversation;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Kazo.Jarvis.Tests.Unit.Features.Projects;

/// <summary>
/// The messages written in a thread while Jarvis is busy (Benoit, 2026-11-30): kept in order, sent one by one
/// when Jarvis is back at rest, taken back on request, and never more than <see cref="KeptMessages.Most"/>.
/// </summary>
[TestFixture]
public sealed class KeptMessagesTests
{
    private static readonly ThreadAddress Subject = new("kazo-bar", "branch:menu");
    private static readonly ThreadAddress Task3 = new("kazo-bar", "branch:menu", "task-3", "T3", "Corriger le menu");

    private ServiceProvider provider = null!;
    private IMessageBus bus = null!;
    private IAssistantStateReader state = null!;
    private KeptMessages kept = null!;
    private List<TurnStarted> turns = null!;
    private IDisposable subscription = null!;

    [SetUp]
    public void SetUp()
    {
        var services = new ServiceCollection().AddJarvisKernel();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<KeptMessages>();
        services.AddSingleton<IEventHandler<AssistantStateChanged>>(found => found.GetRequiredService<KeptMessages>());
        services.AddSingleton<IEventHandler<TurnStarted>>(found => found.GetRequiredService<KeptMessages>());
        provider = services.BuildServiceProvider();
        bus = provider.GetRequiredService<IMessageBus>();
        state = provider.GetRequiredService<IAssistantStateReader>();
        kept = provider.GetRequiredService<KeptMessages>();
        turns = [];
        subscription = bus.Subscribe<TurnStarted>((turn, _) =>
        {
            turns.Add(turn);
            return ValueTask.CompletedTask;
        });
    }

    [TearDown]
    public void TearDown()
    {
        subscription.Dispose();
        provider.Dispose();
    }

    [Test]
    public async Task At_rest_a_message_is_sent_at_once_in_its_thread()
    {
        var outcome = await kept.SendAsync(Task3, "oui, on fait comme ça");

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(KeptOutcome.Sent));
            Assert.That(turns.Select(turn => (turn.Text, turn.Thread)), Is.EqualTo(new[] { ("oui, on fait comme ça", (ThreadAddress?)Task3) }));
            Assert.That(kept.Waiting, Is.Empty);
            Assert.That(state.Current.Phase, Is.EqualTo(AssistantPhase.Thinking));
        });
    }

    [Test]
    public async Task While_Jarvis_is_busy_the_messages_wait_in_order_and_one_is_sent_each_time_it_is_back_at_rest()
    {
        var changes = 0;
        kept.Changed += () => changes++;
        await kept.SendAsync(Subject, "un");
        var second = await kept.SendAsync(Subject, "deux");
        var third = await kept.SendAsync(Task3, "trois");
        var waited = kept.Waiting.Select(message => message.Text).ToList();

        await EndTurnAsync();
        var afterFirst = kept.Waiting.Select(message => message.Text).ToList();
        await EndTurnAsync();
        await EndTurnAsync();

        Assert.Multiple(() =>
        {
            Assert.That((second, third), Is.EqualTo((KeptOutcome.Kept, KeptOutcome.Kept)));
            Assert.That(waited, Is.EqualTo(new[] { "deux", "trois" }));
            Assert.That(afterFirst, Is.EqualTo(new[] { "trois" }));
            Assert.That(turns.Select(turn => (turn.Text, turn.Thread)), Is.EqualTo(new[] { ("un", (ThreadAddress?)Subject), ("deux", Subject), ("trois", Task3) }));
            Assert.That(kept.Waiting, Is.Empty);
            Assert.That(state.Current.Phase, Is.EqualTo(AssistantPhase.Idle));
            Assert.That(changes, Is.GreaterThanOrEqualTo(6), "Each message kept and each message sent is told.");
        });
    }

    [Test]
    public async Task A_message_that_waits_can_be_taken_back_and_is_then_never_sent()
    {
        await kept.SendAsync(Subject, "un");
        await kept.SendAsync(Subject, "deux");
        var id = kept.Waiting.Single().Id;

        var removed = kept.Remove(id);
        var again = kept.Remove(id);
        await EndTurnAsync();

        Assert.Multiple(() =>
        {
            Assert.That((removed, again), Is.EqualTo((true, false)));
            Assert.That(turns.Select(turn => turn.Text), Is.EqualTo(new[] { "un" }));
            Assert.That(state.Current.Phase, Is.EqualTo(AssistantPhase.Idle));
        });
    }

    [Test]
    public async Task A_text_Jarvis_did_not_take_stays_first_and_is_sent_again_at_the_next_rest()
    {
        // Jarvis listens: the message waits. Another typed text takes the rest first; the kept one goes after it.
        await bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Hotkey));
        var outcome = await kept.SendAsync(Subject, "gardé");
        await bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Hotkey));

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(KeptOutcome.Kept));
            Assert.That(turns.Select(turn => turn.Text), Is.EqualTo(new[] { null, "gardé" }), "Listening was cancelled: Jarvis is at rest and the message leaves.");
            Assert.That(kept.Waiting, Is.Empty);
        });
    }

    [Test]
    public async Task No_more_than_twenty_messages_wait()
    {
        await kept.SendAsync(Subject, "premier");
        for (var index = 0; index < KeptMessages.Most; index++)
        {
            await kept.SendAsync(Subject, "message " + index);
        }

        var outcome = await kept.SendAsync(Subject, "de trop");

        Assert.Multiple(() =>
        {
            Assert.That(outcome, Is.EqualTo(KeptOutcome.Full));
            Assert.That(kept.Waiting, Has.Count.EqualTo(KeptMessages.Most));
        });
    }

    private async Task EndTurnAsync() =>
        await bus.PublishAsync<AssistantInput>(new AnswerFinishedWithoutSpeech(state.Current.CurrentTurn));
}
