using Kazo.Jarvis.Adapters.Storage;
using Kazo.Jarvis.Features.Mobile.Calls;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Messages.Conversation;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Storage;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Features.Mobile;

/// <summary>
/// The call log (ADR 0032, section 7; US5.8): one line per call in <c>Mobile.Calls</c>, from the messages of the ring desk
/// and from the calls the user starts on a phone; its outcome, phone, length and request; one line or all erased; lines
/// older than 90 days erased at start-up and every day; pages for the phone.
/// </summary>
[TestFixture]
public sealed class PhoneCallLogTests
{
    private TemporaryFolder folder = null!;
    private FakeTimeProvider time = null!;
    private SqliteDocumentStore store = null!;
    private FakeConfirmations confirmations = null!;
    private PhoneCallLog log = null!;

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();
        time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        store = new SqliteDocumentStore(folder.Paths, time);
        confirmations = new FakeConfirmations();
        log = new PhoneCallLog(store, time, confirmations, new FakePhones());
    }

    [TearDown]
    public void TearDown()
    {
        log.Dispose();
        folder.Dispose();
    }

    [Test]
    public async Task An_answered_call_from_Jarvis_keeps_its_request_its_phone_and_how_long_they_talked()
    {
        var open = confirmations.Open();
        var ring = Guid.NewGuid();
        var rangAt = time.GetUtcNow();
        await log.HandleAsync(new CallRingStarted(ring, open.Id, ["pixel", "galaxy"], 1), CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(8));
        await log.HandleAsync(new CallAnswered(ring, open.Id, "galaxy"), CancellationToken.None);

        var written = (await log.ReadAsync()).Single().Content;
        Assert.Multiple(() =>
        {
            Assert.That(written.Direction, Is.EqualTo(CallDirection.JarvisCalls));
            Assert.That(written.Outcome, Is.EqualTo(CallOutcome.Answered));
            Assert.That(written.At, Is.EqualTo(rangAt), "The call starts when the phones begin to ring.");
            Assert.That(written.Phone, Is.EqualTo("Galaxy de Benoit"), "The name the phone gave when it was paired.");
            Assert.That(written.Rang, Is.EqualTo(new[] { "Pixel de Benoit", "Galaxy de Benoit" }));
            Assert.That(written.Request, Is.EqualTo(open.Id));
            Assert.That(written.RequestTitle, Is.EqualTo("claude-code"));
            Assert.That(written.RequestText, Is.EqualTo(open.Summary));
            Assert.That(written.Duration, Is.Null, "Written as soon as it is answered; the length comes when it ends.");
        });

        // The phone that took the call talks with Jarvis (work item stage5/4), then hangs up.
        await log.HandleAsync(new CallStateChanged(true, "galaxy"), CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(125));
        await log.HandleAsync(new CallStateChanged(false, null), CancellationToken.None);

        var lines = await log.ReadAsync();
        Assert.That(lines, Has.Count.EqualTo(1), "The same call, written again with its length.");
        Assert.Multiple(() =>
        {
            Assert.That(lines[0].Content.Duration, Is.EqualTo(TimeSpan.FromSeconds(125)));
            Assert.That(lines[0].Content.At, Is.EqualTo(rangAt));
            Assert.That(lines[0].Content.Direction, Is.EqualTo(CallDirection.JarvisCalls), "Not taken for a call from the user.");
        });
    }

    [Test]
    public async Task A_declined_a_missed_and_an_unreachable_call_each_have_their_outcome()
    {
        var open = confirmations.Open();
        var declined = Guid.NewGuid();
        await log.HandleAsync(new CallRingStarted(declined, open.Id, ["pixel"], 1), CancellationToken.None);
        await log.HandleAsync(new CallDeclined(declined, open.Id, "pixel"), CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(5));
        var missed = Guid.NewGuid();
        await log.HandleAsync(new CallRingStarted(missed, open.Id, ["pixel"], 2), CancellationToken.None);
        time.Advance(PhoneLinkContract.RingTime);
        await log.HandleAsync(new CallMissed(missed, open.Id, CallMissReason.NoAnswer, 2), CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(5));
        await log.HandleAsync(new CallMissed(Guid.NewGuid(), open.Id, CallMissReason.Unreachable, 3), CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(5));
        var closed = Guid.NewGuid();
        await log.HandleAsync(new CallRingStarted(closed, open.Id, ["pixel"], 4), CancellationToken.None);
        await log.HandleAsync(new CallMissed(closed, open.Id, CallMissReason.RequestClosed, 4), CancellationToken.None);

        var lines = (await log.ReadAsync()).Select(line => line.Content).ToList();
        Assert.That(lines.Select(line => line.Outcome), Is.EqualTo(new[] { CallOutcome.Missed, CallOutcome.Unreachable, CallOutcome.Missed, CallOutcome.Declined }), "Most recent first.");
        Assert.Multiple(() =>
        {
            Assert.That(lines[3].Phone, Is.EqualTo("Pixel de Benoit"));
            Assert.That(lines[2].MissReason, Is.EqualTo(CallMissReason.NoAnswer));
            Assert.That(lines[2].Attempt, Is.EqualTo(2));
            Assert.That(lines[2].Phone, Is.Null, "No phone took it.");
            Assert.That(lines[1].Rang, Is.Empty, "Nothing rang.");
            Assert.That(lines[1].RequestText, Is.EqualTo(open.Summary));
            Assert.That(lines[0].MissReason, Is.EqualTo(CallMissReason.RequestClosed));
            Assert.That(lines.All(line => line.Duration is null), Is.True);
        });
    }

    [Test]
    public async Task A_call_the_user_starts_from_a_phone_is_written_when_it_ends_and_a_call_on_the_PC_is_not()
    {
        var startedAt = time.GetUtcNow();
        await log.HandleAsync(new CallStateChanged(true, "pixel"), CancellationToken.None);
        Assert.That(await log.ReadAsync(), Is.Empty, "Written when it ends, with its length.");

        time.Advance(TimeSpan.FromSeconds(42));
        await log.HandleAsync(new CallStateChanged(false, null), CancellationToken.None);

        await log.HandleAsync(new CallStateChanged(true, null), CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(10));
        await log.HandleAsync(new CallStateChanged(false, null), CancellationToken.None);

        var line = (await log.ReadAsync()).Single().Content;
        Assert.Multiple(() =>
        {
            Assert.That(line.Direction, Is.EqualTo(CallDirection.UserCalls));
            Assert.That(line.Outcome, Is.EqualTo(CallOutcome.Answered));
            Assert.That(line.At, Is.EqualTo(startedAt));
            Assert.That(line.Duration, Is.EqualTo(TimeSpan.FromSeconds(42)));
            Assert.That(line.Phone, Is.EqualTo("Pixel de Benoit"));
            Assert.That(line.Request, Is.Null);
        });
    }

    [Test]
    public async Task One_line_or_the_whole_log_can_be_erased()
    {
        await UserCallAsync(TimeSpan.FromSeconds(10));
        await UserCallAsync(TimeSpan.FromSeconds(20));
        await UserCallAsync(TimeSpan.FromSeconds(30));
        var changes = 0;
        log.Changed += () => changes++;

        var lines = await log.ReadAsync();
        Assert.That(await log.DeleteAsync(lines[1].Id), Is.True);
        Assert.That((await log.ReadAsync()).Select(line => line.Content.Duration), Is.EqualTo(new TimeSpan?[] { TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10) }));

        Assert.That(await log.ClearAsync(), Is.EqualTo(2));
        Assert.That(await log.ReadAsync(), Is.Empty);
        Assert.That(changes, Is.EqualTo(2), "The page reads the log again after each erasing.");
    }

    [Test]
    public async Task A_line_erased_while_its_call_goes_on_is_not_written_again()
    {
        var open = confirmations.Open();
        var ring = Guid.NewGuid();
        await log.HandleAsync(new CallRingStarted(ring, open.Id, ["pixel"], 1), CancellationToken.None);
        await log.HandleAsync(new CallAnswered(ring, open.Id, "pixel"), CancellationToken.None);
        await log.HandleAsync(new CallStateChanged(true, "pixel"), CancellationToken.None);

        await log.DeleteAsync((await log.ReadAsync()).Single().Id);
        await log.HandleAsync(new CallStateChanged(false, null), CancellationToken.None);

        Assert.That(await log.ReadAsync(), Is.Empty, "The user erased it: the end of the call does not bring it back.");
    }

    [Test]
    public async Task Calls_older_than_90_days_are_erased_at_start_up_and_every_day()
    {
        await UserCallAsync(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromDays(80));
        await UserCallAsync(TimeSpan.FromSeconds(20));

        time.Advance(TimeSpan.FromDays(10) + TimeSpan.FromMinutes(1));
        await log.StartAsync(CancellationToken.None);
        await WaitUntilAsync(async () => (await AllAsync()).Count == 1);
        Assert.That((await AllAsync()).Single().Content.Duration, Is.EqualTo(TimeSpan.FromSeconds(20)), "The first call is now 90 days old.");

        time.Advance(PhoneCallLog.PurgeEvery);
        Assert.That((await AllAsync()), Has.Count.EqualTo(1), "The second one is 11 days old.");
        time.Advance(TimeSpan.FromDays(79));
        await WaitUntilAsync(async () => (await AllAsync()).Count == 0);
        await log.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task The_phone_reads_the_log_one_page_at_a_time_most_recent_first()
    {
        var size = PhoneLinkContract.CallLogPageSize;
        for (var i = 1; i <= size + 5; i++)
        {
            await UserCallAsync(TimeSpan.FromSeconds(i));
        }

        var first = await log.PageAsync(0);
        var second = await log.PageAsync(1);
        var beyond = await log.PageAsync(2);
        Assert.Multiple(() =>
        {
            Assert.That(first.Calls, Has.Count.EqualTo(size));
            Assert.That(first.More, Is.True);
            Assert.That(first.Calls[0].Duration, Is.EqualTo(TimeSpan.FromSeconds(size + 5)), "The most recent first.");
            Assert.That(first.Calls[0].Phone, Is.EqualTo("Pixel de Benoit"));
            Assert.That(first.Calls[0].Direction, Is.EqualTo(CallDirection.UserCalls));
            Assert.That(second.Calls, Has.Count.EqualTo(5));
            Assert.That(second.More, Is.False);
            Assert.That(second.Calls[^1].Duration, Is.EqualTo(TimeSpan.FromSeconds(1)));
            Assert.That(beyond, Is.EqualTo(PhoneCallLogPage.Empty));
        });
    }

    [Test]
    public async Task The_slice_writes_what_the_ring_desk_tells_on_the_bus()
    {
        await using var provider = new ServiceCollection()
            .AddJarvisKernel()
            .AddSingleton<TimeProvider>(time)
            .AddSingleton<IDocumentStore>(store)
            .AddSingleton<IOpenConfirmations>(confirmations)
            .AddSingleton<IPairedPhones>(new FakePhones())
            .AddPhoneCallsSlice()
            .BuildServiceProvider();
        var bus = provider.GetRequiredService<IMessageBus>();
        var slicedLog = provider.GetRequiredService<PhoneCallLog>();
        var desk = provider.GetRequiredService<PhoneRingDesk>();
        desk.Ringing += _ => Task.FromResult<IReadOnlyList<string>>(["pixel"]);

        var open = confirmations.Open();
        await bus.PublishAsync(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Interaction));
        time.Advance(TimeSpan.FromMinutes(PhoneCallOptions.DefaultDelayMinutes));
        await desk.CheckAsync();
        await desk.DeclineAsync(desk.Current!.Id, "pixel");

        await WaitUntilAsync(async () => (await slicedLog.ReadAsync()).Count == 1);
        var line = (await slicedLog.ReadAsync()).Single().Content;
        Assert.Multiple(() =>
        {
            Assert.That(line.Outcome, Is.EqualTo(CallOutcome.Declined));
            Assert.That(line.Rang, Is.EqualTo(new[] { "Pixel de Benoit" }));
            Assert.That(line.RequestText, Is.EqualTo(open.Summary));
        });
    }

    private async Task UserCallAsync(TimeSpan length)
    {
        await log.HandleAsync(new CallStateChanged(true, "pixel"), CancellationToken.None);
        time.Advance(length);
        await log.HandleAsync(new CallStateChanged(false, null), CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(1));
    }

    // Every line in the store, whatever its age.
    private async Task<IReadOnlyList<StoredDocument<CallRecord>>> AllAsync() =>
        await store.Collection<CallRecord>(PhoneCallLog.Collection).ReadPeriodAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!await condition())
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail("The condition was not met in time.");
            }

            await Task.Delay(20);
        }
    }

    private sealed class FakePhones : IPairedPhones
    {
        public event Action<string>? Revoked
        {
            add { }
            remove { }
        }

        public ValueTask<PhoneIdentity?> FindAsync(string? token, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<PhoneIdentity?>(null);

        public string? NameOf(string id) => id switch
        {
            "pixel" => "Pixel de Benoit",
            "galaxy" => "Galaxy de Benoit",
            _ => null,
        };
    }

    private sealed class FakeConfirmations : IOpenConfirmations
    {
        public event Action? Changed;

        public OpenConfirmation? Current { get; private set; }

        public OpenConfirmation Open()
        {
            var request = new ConfirmationRequest(
                new ActionRequester(RequesterKind.Session, "claude-code"), "write_note", "Jarvis veut écrire la note.", "{}", ActionClass.Sensitive, ActionContext.None);
            Current = new OpenConfirmation(Guid.NewGuid(), request, "Jarvis veut écrire la note.", false);
            Changed?.Invoke();
            return Current;
        }

        public void Click(Guid id, bool approved) => throw new NotSupportedException();

        public bool AnswerFromPhone(Guid id, bool approved, string phone, bool inApp) => throw new NotSupportedException();
    }
}
