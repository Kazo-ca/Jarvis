using Kazo.Jarvis.Features.Conversation.Dialogue;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messaging;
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
}
