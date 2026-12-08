using Kazo.Jarvis.Adapters.Settings;
using Kazo.Jarvis.Features.Mobile.Calls;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Features.Mobile;

/// <summary>
/// The call desk of the PC (ADR 0032, sections 1, 3, 4 and 5): a request notified to the phones and still open after
/// the delay rings every reached phone; the first to accept takes it; a decline, a request closed elsewhere and the end
/// of the ringing stop every phone; one call per request unless retries are set; nothing during the quiet time, during
/// a call, or when calls are off.
/// </summary>
[TestFixture]
public sealed class PhoneRingDeskTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromMinutes(PhoneCallOptions.DefaultDelayMinutes);

    private TemporaryFolder folder = null!;
    private JsonFileSettingsStore settings = null!;
    private FakeTimeProvider time = null!;
    private ServiceProvider provider = null!;
    private IMessageBus bus = null!;
    private FakeConfirmations confirmations = null!;
    private FakeQuiet quiet = null!;
    private PhoneRingDesk desk = null!;
    private List<PhoneRing> rung = null!;
    private List<(Guid Ring, string? Except)> cancelled = null!;
    private List<IEvent> told = null!;
    private List<IDisposable> subscriptions = null!;
    private IReadOnlyList<string> reached = null!;

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();
        time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        settings = new JsonFileSettingsStore(folder.Paths, [], time);
        provider = new ServiceCollection().AddJarvisKernel().BuildServiceProvider();
        bus = provider.GetRequiredService<IMessageBus>();
        confirmations = new FakeConfirmations();
        quiet = new FakeQuiet();
        desk = new PhoneRingDesk(time, bus, confirmations, quiet, settings);
        rung = [];
        cancelled = [];
        told = [];
        reached = ["pixel", "galaxy"];
        desk.Ringing += ring =>
        {
            lock (rung)
            {
                rung.Add(ring);
            }

            return Task.FromResult(reached);
        };
        desk.RingCancelled += (ring, except) =>
        {
            lock (cancelled)
            {
                cancelled.Add((ring, except));
            }

            return Task.CompletedTask;
        };
        subscriptions =
        [
            Record<CallRingStarted>(),
            Record<CallAnswered>(),
            Record<CallDeclined>(),
            Record<CallMissed>(),
        ];
    }

    [TearDown]
    public async Task TearDown()
    {
        subscriptions.ForEach(subscription => subscription.Dispose());
        desk.Dispose();
        await provider.DisposeAsync();
        folder.Dispose();
    }

    [Test]
    public async Task A_request_still_open_after_the_delay_rings_every_reached_phone()
    {
        var open = await OpenAndNotifyAsync(ActionClass.Critical);

        time.Advance(Delay - TimeSpan.FromSeconds(1));
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty, "Ten minutes after the notification, not before.");

        time.Advance(TimeSpan.FromSeconds(1));
        await desk.CheckAsync();
        Assert.That(rung, Has.Count.EqualTo(1));
        var ring = rung[0];
        Assert.Multiple(() =>
        {
            Assert.That(ring.Request, Is.EqualTo(open.Id));
            Assert.That(ring.Text, Is.EqualTo(open.Summary));
            Assert.That(ring.Title, Is.EqualTo("claude-code"));
            Assert.That(ring.Critical, Is.True);
            Assert.That(desk.Current, Is.EqualTo(ring));
            var started = told.OfType<CallRingStarted>().Single();
            Assert.That(started.Phones, Is.EqualTo(new[] { "pixel", "galaxy" }));
            Assert.That(started.Attempt, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task An_announcement_or_a_notice_of_another_request_never_rings()
    {
        var open = await OpenAndNotifyAsync(notify: false);
        await desk.HandleAsync(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Announcement), CancellationToken.None);
        await desk.HandleAsync(new PhoneNoticeSent(Guid.NewGuid(), PhoneNoticeKind.Interaction), CancellationToken.None);

        time.Advance(Delay);
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty, "Only the open request, once notified, makes the phone ring (ADR 0032, section 1).");
    }

    [Test]
    public async Task The_first_phone_to_accept_takes_the_call_and_the_others_stop()
    {
        var open = await RingingAsync();
        var ring = rung[0];

        Assert.That(await desk.AnswerAsync(ring.Id, "galaxy"), Is.True);
        Assert.That(await desk.AnswerAsync(ring.Id, "pixel"), Is.False, "Another phone took it.");
        Assert.Multiple(() =>
        {
            Assert.That(cancelled, Is.EqualTo(new[] { (ring.Id, (string?)"galaxy") }), "Every phone but the one that took it stops.");
            Assert.That(told.OfType<CallAnswered>().Single(), Is.EqualTo(new CallAnswered(ring.Id, open.Id, "galaxy")));
            Assert.That(desk.Current, Is.Null);
            Assert.That(desk.Due, Is.Null, "An answered call gets no retry.");
        });
    }

    [Test]
    public async Task A_decline_stops_every_phone_and_is_never_retried()
    {
        await settings.WriteAsync(PhoneCallOptions.Section, new PhoneCallOptions { Retries = 3 });
        var open = await RingingAsync();
        var ring = rung[0];

        Assert.That(await desk.DeclineAsync(ring.Id, "pixel"), Is.True);
        Assert.That(await desk.DeclineAsync(ring.Id, "pixel"), Is.False, "It no longer rings.");
        Assert.Multiple(() =>
        {
            Assert.That(told.OfType<CallDeclined>().Single(), Is.EqualTo(new CallDeclined(ring.Id, open.Id, "pixel")));
            Assert.That(cancelled.Select(entry => entry.Ring), Is.EqualTo(new[] { ring.Id }));
            Assert.That(desk.Due, Is.Null, "No retry after a decline, whatever the settings (ADR 0032, section 2).");
            Assert.That(confirmations.Current?.Id, Is.EqualTo(open.Id), "The request stays open.");
        });

        time.Advance(TimeSpan.FromHours(1));
        await desk.CheckAsync();
        Assert.That(rung, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Nobody_answers_in_thirty_seconds_the_call_is_missed_and_not_retried_by_default()
    {
        var open = await RingingAsync();
        var ring = rung[0];

        time.Advance(PhoneLinkContract.RingTime - TimeSpan.FromSeconds(1));
        await desk.CheckAsync();
        Assert.That(desk.Current, Is.Not.Null, "It still rings.");

        time.Advance(TimeSpan.FromSeconds(1));
        await desk.CheckAsync();
        Assert.Multiple(() =>
        {
            Assert.That(desk.Current, Is.Null);
            Assert.That(cancelled, Is.EqualTo(new[] { (ring.Id, (string?)null) }));
            Assert.That(told.OfType<CallMissed>().Single(), Is.EqualTo(new CallMissed(ring.Id, open.Id, CallMissReason.NoAnswer, 1)));
            Assert.That(desk.Due, Is.Null, "One call per request (Benoit's answer, ADR 0032, section 5).");
        });

        Assert.That(await desk.AnswerAsync(ring.Id, "pixel"), Is.False, "Too late.");
    }

    [Test]
    public async Task Retries_set_in_the_settings_call_again_after_their_delay_then_stop()
    {
        await settings.WriteAsync(PhoneCallOptions.Section, new PhoneCallOptions { Retries = 1, RetryDelayMinutes = 5 });
        await RingingAsync();

        time.Advance(PhoneLinkContract.RingTime);
        await desk.CheckAsync();
        Assert.That(desk.Due, Is.EqualTo(time.GetUtcNow() + TimeSpan.FromMinutes(5)));

        time.Advance(TimeSpan.FromMinutes(5));
        await desk.CheckAsync();
        Assert.That(rung, Has.Count.EqualTo(2));
        Assert.That(told.OfType<CallRingStarted>().Select(started => started.Attempt), Is.EqualTo(new[] { 1, 2 }));

        time.Advance(PhoneLinkContract.RingTime);
        await desk.CheckAsync();
        Assert.That(desk.Due, Is.Null, "One retry, then the request stays a notification.");
    }

    [Test]
    public async Task No_phone_reached_is_an_unreachable_call()
    {
        reached = [];
        var open = await OpenAndNotifyAsync();
        time.Advance(Delay);
        await desk.CheckAsync();

        Assert.Multiple(() =>
        {
            Assert.That(desk.Current, Is.Null);
            var missed = told.OfType<CallMissed>().Single();
            Assert.That(missed.Request, Is.EqualTo(open.Id));
            Assert.That(missed.Reason, Is.EqualTo(CallMissReason.Unreachable));
            Assert.That(desk.Due, Is.Null, "Same fallback as a missed call: no retry by default.");
        });
    }

    [Test]
    public async Task A_request_closed_elsewhere_stops_the_ringing_at_once()
    {
        var open = await RingingAsync();
        var ring = rung[0];

        confirmations.Close();
        await WaitUntilAsync(() => cancelled.Count == 1);
        Assert.Multiple(() =>
        {
            Assert.That(desk.Current, Is.Null);
            Assert.That(told.OfType<CallMissed>().Single(), Is.EqualTo(new CallMissed(ring.Id, open.Id, CallMissReason.RequestClosed, 1)));
        });
    }

    [Test]
    public async Task A_request_closed_before_the_delay_never_rings()
    {
        await OpenAndNotifyAsync();
        confirmations.Close();
        time.Advance(Delay);
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty);
    }

    [Test]
    public async Task Nothing_rings_during_the_quiet_time_and_the_call_is_not_made_later()
    {
        await OpenAndNotifyAsync();
        quiet.IsQuiet = true;
        time.Advance(Delay);
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty, "The request stays a notification (US5.4).");

        quiet.IsQuiet = false;
        time.Advance(TimeSpan.FromHours(8));
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty, "Provisional: no call when the quiet time ends.");
    }

    [Test]
    public async Task Nothing_rings_while_a_call_with_Jarvis_goes_on()
    {
        await OpenAndNotifyAsync();
        await desk.HandleAsync(new CallStateChanged(true, "pixel"), CancellationToken.None);
        time.Advance(Delay);
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty, "The call in progress states the request instead (ADR 0032, section 3).");
    }

    [Test]
    public async Task Calls_turned_off_leave_the_request_a_notification()
    {
        await settings.WriteAsync(PhoneCallOptions.Section, new PhoneCallOptions { Enabled = false });
        await OpenAndNotifyAsync();
        time.Advance(TimeSpan.FromHours(4));
        await desk.CheckAsync();
        Assert.That(rung, Is.Empty);
    }

    [Test]
    public async Task The_delay_comes_from_the_settings()
    {
        await settings.WriteAsync(PhoneCallOptions.Section, new PhoneCallOptions { DelayMinutes = 1 });
        await OpenAndNotifyAsync();
        time.Advance(TimeSpan.FromMinutes(1));
        await desk.CheckAsync();
        Assert.That(rung, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_same_request_notified_again_keeps_its_delay()
    {
        var open = await OpenAndNotifyAsync();
        time.Advance(TimeSpan.FromMinutes(9));
        await desk.HandleAsync(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Interaction), CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(1));
        await desk.CheckAsync();
        Assert.That(rung, Has.Count.EqualTo(1));
    }

    [Test]
    public void The_settings_refuse_values_out_of_range()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PhoneCallOptions.Section.Validate(new PhoneCallOptions()), Is.Empty);
            Assert.That(PhoneCallOptions.Section.Validate(new PhoneCallOptions { DelayMinutes = 0 }), Is.Not.Empty);
            Assert.That(PhoneCallOptions.Section.Validate(new PhoneCallOptions { Retries = 6 }), Is.Not.Empty);
            Assert.That(PhoneCallOptions.Section.Validate(new PhoneCallOptions { RetryDelayMinutes = 31 }), Is.Not.Empty);
            Assert.That(new PhoneCallOptions().Retries, Is.Zero, "One call per request by default.");
        });
    }

    [Test]
    public async Task The_notification_desk_tells_the_call_desk_when_a_request_is_sent()
    {
        PhoneNoticeSent? sent = null;
        using var subscription = bus.Subscribe<PhoneNoticeSent>((message, _) =>
        {
            sent = message;
            return ValueTask.CompletedTask;
        });
        using var notices = new PhoneNoticeDesk(time, confirmations, new IdlePc(), settings, bus: bus);
        notices.Notified += _ => Task.CompletedTask;

        var open = confirmations.Open(ActionClass.Sensitive);
        await notices.CheckAsync();
        Assert.That(sent, Is.EqualTo(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Interaction)));
    }

    private async Task<OpenConfirmation> OpenAndNotifyAsync(ActionClass actionClass = ActionClass.Sensitive, bool notify = true)
    {
        var open = confirmations.Open(actionClass);
        if (notify)
        {
            await desk.HandleAsync(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Interaction), CancellationToken.None);
        }

        return open;
    }

    private async Task<OpenConfirmation> RingingAsync()
    {
        var open = await OpenAndNotifyAsync();
        time.Advance(Delay);
        await desk.CheckAsync();
        Assert.That(rung, Has.Count.EqualTo(1));
        return open;
    }

    private IDisposable Record<TEvent>()
        where TEvent : IEvent =>
        bus.Subscribe<TEvent>((message, _) =>
        {
            lock (told)
            {
                told.Add(message);
            }

            return ValueTask.CompletedTask;
        });

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail("The condition was not met in time.");
            }

            await Task.Delay(10);
        }
    }

    private sealed class FakeQuiet : IQuietTime
    {
        public event Action? Changed;

        public bool IsQuiet { get; set; }

        public bool HasHours => false;

        public DateTimeOffset? PeriodEnd => null;

        public void Raise() => Changed?.Invoke();
    }

    private sealed class IdlePc : IUserActivity
    {
        public TimeSpan SinceLastInput() => TimeSpan.MaxValue;
    }

    private sealed class FakeConfirmations : IOpenConfirmations
    {
        public event Action? Changed;

        public OpenConfirmation? Current { get; private set; }

        public OpenConfirmation Open(ActionClass actionClass)
        {
            var request = new ConfirmationRequest(
                new ActionRequester(RequesterKind.Session, "claude-code"), "write_note", "Jarvis veut écrire la note.", "{}", actionClass, ActionContext.None);
            Current = new OpenConfirmation(Guid.NewGuid(), request, "Jarvis veut écrire la note.", false);
            Changed?.Invoke();
            return Current;
        }

        public void Close()
        {
            Current = null;
            Changed?.Invoke();
        }

        public void Click(Guid id, bool approved) => throw new NotSupportedException();

        public bool AnswerFromPhone(Guid id, bool approved, string phone, bool inApp) => throw new NotSupportedException();
    }
}
