using Kazo.Jarvis.Features.Conversation.Dialogue;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Localization;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Microsoft.Extensions.DependencyInjection;

namespace Kazo.Jarvis.Tests.Unit.Features.Conversation;

/// <summary>
/// The call asked by a phone (ADR 0029, section 4): starting it listens to that phone at once, hanging up stops
/// Jarvis, and every change of the call goes out (US5.7).
/// </summary>
[TestFixture]
public sealed class CallDeskTests
{
    private ServiceProvider provider = null!;
    private CallMode call = null!;
    private CallDesk desk = null!;
    private List<object> published = null!;
    private IDisposable[] subscriptions = [];

    private IMessageBus Bus => provider.GetRequiredService<IMessageBus>();

    [SetUp]
    public async Task SetUp()
    {
        provider = new ServiceCollection().AddJarvisKernel().BuildServiceProvider();
        call = new CallMode();
        desk = new CallDesk(call, Bus);
        await desk.StartAsync(CancellationToken.None);
        published = [];
        subscriptions =
        [
            Bus.Subscribe<AssistantInput>((message, _) => Record(message)),
            Bus.Subscribe<CallStateChanged>((message, _) => Record(message)),
        ];
    }

    [TearDown]
    public async Task TearDown()
    {
        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }

        await desk.StopAsync(CancellationToken.None);
        provider.Dispose();
    }

    [Test]
    public async Task A_call_from_the_phone_listens_to_that_phone_at_once()
    {
        await desk.HandleAsync(new CallStartRequested("Pixel"), CancellationToken.None);

        await Eventually(() => Published<CallStateChanged>().Count == 1);
        Assert.Multiple(() =>
        {
            Assert.That(call.Active, Is.True);
            Assert.That(call.Device, Is.EqualTo("Pixel"));
            var activation = Published<ActivationRequested>().Single();
            Assert.That(activation.Source, Is.EqualTo(ActivationSource.Call));
            Assert.That(activation.Device, Is.EqualTo("Pixel"));
            Assert.That(Published<CallStateChanged>().Single(), Is.EqualTo(new CallStateChanged(true, "Pixel")));
        });
    }

    [Test]
    public async Task A_call_already_going_on_is_kept()
    {
        call.Start();

        await desk.HandleAsync(new CallStartRequested("Pixel"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(call.Device, Is.Null);
            Assert.That(Published<ActivationRequested>(), Is.Empty);
        });
    }

    [Test]
    public async Task Hanging_up_stops_jarvis_and_says_the_call_is_over()
    {
        await desk.HandleAsync(new CallStartRequested("Pixel"), CancellationToken.None);

        await desk.HandleAsync(new CallEndRequested(), CancellationToken.None);

        await Eventually(() => Published<CallStateChanged>().Count == 2);
        Assert.Multiple(() =>
        {
            Assert.That(call.Active, Is.False);
            Assert.That(Published<StopRequested>(), Has.Count.EqualTo(1));
            Assert.That(Published<CallStateChanged>().Last(), Is.EqualTo(new CallStateChanged(false, null)));
        });
    }

    [Test]
    public async Task Hanging_up_without_a_call_does_nothing()
    {
        await desk.HandleAsync(new CallEndRequested(), CancellationToken.None);

        Assert.That(published, Is.Empty);
    }

    [Test]
    public async Task At_rest_a_call_from_the_phone_starts_with_the_fixed_greeting_said_on_that_phone()
    {
        var greeter = new CallDesk(call, Bus, provider.GetRequiredService<IAssistantStateReader>(), new French());

        await greeter.HandleAsync(new CallStartRequested("Pixel"), CancellationToken.None);

        await Eventually(() => Published<AnnouncementSubmitted>().Count == 1);
        var first = Published<AnnouncementSubmitted>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(first.Text, Is.EqualTo("Oui, Monsieur ?"));
            Assert.That(first.Device, Is.EqualTo("Pixel"));
            Assert.That(Published<ActivationRequested>(), Is.Empty, "The call listens once the greeting is said (CallListener).");
        });
    }

    [Test]
    public async Task A_call_of_jarvis_taken_on_the_phone_starts_with_the_request_and_no_greeting()
    {
        var open = new OpenConfirmation(
            Guid.NewGuid(),
            new ConfirmationRequest(new ActionRequester(RequesterKind.Session, "jarvis-docs"), "write_note", "Écrire la note", "{}", ActionClass.Sensitive, ActionContext.None),
            "Écrire la note",
            false);
        var caller = new CallDesk(call, Bus, provider.GetRequiredService<IAssistantStateReader>(), new French(), new Open(open));

        await caller.HandleAsync(new CallAnswered(Guid.NewGuid(), open.Id, "Pixel"), CancellationToken.None);
        await caller.HandleAsync(new CallStartRequested("Pixel"), CancellationToken.None);

        await Eventually(() => Published<AnnouncementSubmitted>().Count == 1);
        Assert.That(
            Published<AnnouncementSubmitted>().Single().Text,
            Is.EqualTo("Monsieur, la session « jarvis-docs » attend votre accord : Écrire la note. Répondez sur le téléphone, avec Approuver ou Refuser."));
    }

    [Test]
    public void The_request_is_said_only_while_it_is_open_otherwise_the_greeting()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CallDesk.FirstSentence(null, french: false), Is.EqualTo("Yes, sir?"));
            Assert.That(CallDesk.FirstSentence(null, french: true), Is.EqualTo("Oui, Monsieur ?"));
        });
    }

    [Test]
    public async Task A_call_of_jarvis_taken_on_another_phone_does_not_change_the_greeting()
    {
        var open = new OpenConfirmation(
            Guid.NewGuid(),
            new ConfirmationRequest(new ActionRequester(RequesterKind.Tool, "jarvis"), "write_note", "Écrire la note.", "{}", ActionClass.Sensitive, ActionContext.None),
            "Écrire la note.",
            false);
        var caller = new CallDesk(call, Bus, provider.GetRequiredService<IAssistantStateReader>(), new French(), new Open(open));

        await caller.HandleAsync(new CallAnswered(Guid.NewGuid(), open.Id, "Galaxy"), CancellationToken.None);
        await caller.HandleAsync(new CallStartRequested("Pixel"), CancellationToken.None);

        await Eventually(() => Published<AnnouncementSubmitted>().Count == 1);
        Assert.That(Published<AnnouncementSubmitted>().Single().Text, Is.EqualTo("Oui, Monsieur ?"));
    }

    private ValueTask Record(object message)
    {
        lock (published)
        {
            published.Add(message);
        }

        return ValueTask.CompletedTask;
    }

    private List<T> Published<T>()
    {
        lock (published)
        {
            return [.. published.OfType<T>()];
        }
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "timed out");
            await Task.Delay(10);
        }
    }

    private sealed class French : IAssistantLanguageReader
    {
        public AssistantLanguage Current => AssistantLanguage.French;
    }

    private sealed class Open(OpenConfirmation open) : IOpenConfirmations
    {
        public event Action? Changed { add { } remove { } }

        public OpenConfirmation? Current => open;

        public void Click(Guid id, bool approved) => throw new NotSupportedException();

        public bool AnswerFromPhone(Guid id, bool approved, string phone, bool inApp) => throw new NotSupportedException();
    }
}
