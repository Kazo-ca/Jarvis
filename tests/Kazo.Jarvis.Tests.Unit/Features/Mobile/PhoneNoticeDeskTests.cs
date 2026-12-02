using Kazo.Jarvis.Adapters.Settings;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Kernel;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Localization;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Features.Mobile;

/// <summary>
/// The notification desk of the phones (ADR 0030, sections 2 to 4): nothing while the PC is active, the open request and
/// the announcements once it is idle for the delay, a closed request withdrawn, an old announcement dropped, a turn of
/// the phone not counted as activity, an answer handed to the confirmations.
/// </summary>
[TestFixture]
public sealed class PhoneNoticeDeskTests
{
    private TemporaryFolder folder = null!;
    private JsonFileSettingsStore settings = null!;
    private FakeTimeProvider time = null!;
    private FakeConfirmations confirmations = null!;
    private FakeActivity activity = null!;
    private PhoneNoticeDesk desk = null!;
    private List<PhoneNotice> notified = null!;
    private List<Guid> withdrawn = null!;

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();
        time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        settings = new JsonFileSettingsStore(folder.Paths, [], time);
        confirmations = new FakeConfirmations();
        activity = new FakeActivity();
        desk = new PhoneNoticeDesk(time, confirmations, activity, settings);
        notified = [];
        withdrawn = [];
        desk.Notified += notice =>
        {
            lock (notified)
            {
                notified.Add(notice);
            }

            return Task.CompletedTask;
        };
        desk.Withdrawn += id =>
        {
            lock (withdrawn)
            {
                withdrawn.Add(id);
            }

            return Task.CompletedTask;
        };
    }

    [TearDown]
    public void TearDown()
    {
        desk.Dispose();
        folder.Dispose();
    }

    [Test]
    public async Task A_request_waits_while_the_PC_is_active_then_goes_to_the_phones()
    {
        var open = confirmations.Open(ActionClass.Sensitive);
        await desk.CheckAsync();
        Assert.That(notified, Is.Empty, "The PC is in use: the user answers there.");
        Assert.That(desk.OpenRequest?.Id, Is.EqualTo(open.Id), "The app's screen still shows it.");

        activity.Idle = TimeSpan.FromMinutes(5);
        await desk.CheckAsync();

        Assert.That(notified, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            var notice = notified.Single();
            Assert.That(notice.Id, Is.EqualTo(open.Id));
            Assert.That(notice.Kind, Is.EqualTo(PhoneNoticeKind.Interaction));
            Assert.That(notice.Title, Is.EqualTo("claude-code"));
            Assert.That(notice.Text, Is.EqualTo("Jarvis veut écrire la note."));
            Assert.That(notice.Critical, Is.False);
        });

        await desk.CheckAsync();
        Assert.That(notified, Has.Count.EqualTo(1), "Sent once.");
    }

    [Test]
    public async Task A_closed_request_is_withdrawn_from_the_phones()
    {
        var open = confirmations.Open(ActionClass.Critical);
        activity.Idle = TimeSpan.MaxValue;
        await desk.CheckAsync();
        Assert.That(notified.Single().Critical, Is.True);

        confirmations.Close();
        await Eventually(() => withdrawn.Contains(open.Id));
        Assert.That(desk.OpenRequest, Is.Null);
    }

    [Test]
    public async Task A_request_closed_before_the_delay_is_never_notified()
    {
        confirmations.Open(ActionClass.Sensitive);
        confirmations.Close();
        activity.Idle = TimeSpan.MaxValue;
        await desk.CheckAsync();

        Assert.That(notified, Is.Empty);
    }

    [Test]
    public async Task An_announcement_waits_for_the_delay_and_is_dropped_after_thirty_minutes()
    {
        await desk.HandleAsync(new AnnouncementToSay("La session « recettes » est terminée.", AssistantLanguage.French, true), CancellationToken.None);
        await desk.HandleAsync(new AnnouncementToSay("Ancienne.", AssistantLanguage.French, true), CancellationToken.None);
        Assert.That(notified, Is.Empty);

        time.Advance(TimeSpan.FromMinutes(31));
        await desk.HandleAsync(new AnnouncementToSay("Récente.", AssistantLanguage.French, true), CancellationToken.None);
        activity.Idle = TimeSpan.FromMinutes(10);
        await desk.CheckAsync();

        Assert.That(notified.Select(notice => notice.Text), Is.EqualTo(new[] { "Récente." }));
        Assert.That(notified.Single().Kind, Is.EqualTo(PhoneNoticeKind.Announcement));
    }

    [Test]
    public async Task A_turn_started_at_the_PC_counts_as_activity_but_not_a_turn_of_the_phone()
    {
        activity.Idle = TimeSpan.MaxValue;
        await desk.HandleAsync(new TurnStarted(new TurnId(1), TurnInput.Voice, null), CancellationToken.None);
        Assert.That(desk.IdleFor(), Is.EqualTo(TimeSpan.Zero));

        time.Advance(TimeSpan.FromMinutes(6));
        await desk.HandleAsync(new TurnStarted(new TurnId(2), TurnInput.Voice, null) { Device = "Pixel" }, CancellationToken.None);
        desk.TypedOnPhone("quelle heure est-il ?");
        await desk.HandleAsync(new TurnStarted(new TurnId(3), TurnInput.Text, "quelle heure est-il ?"), CancellationToken.None);
        await desk.HandleAsync(new TurnStarted(new TurnId(4), TurnInput.Announcement, "Fini."), CancellationToken.None);

        Assert.That(desk.IdleFor(), Is.EqualTo(TimeSpan.FromMinutes(6)));
    }

    [Test]
    public async Task The_delay_comes_from_the_settings()
    {
        await settings.WriteAsync(PhoneNoticeOptions.Section, new PhoneNoticeOptions { InactivityMinutes = 0 });
        confirmations.Open(ActionClass.Sensitive);
        await desk.CheckAsync();

        Assert.That(notified, Has.Count.EqualTo(1), "0 notifies at once.");
    }

    [Test]
    public async Task The_timer_sends_once_the_delay_is_reached()
    {
        confirmations.Open(ActionClass.Sensitive);
        activity.Idle = TimeSpan.FromMinutes(5);
        time.Advance(PhoneNoticeDesk.CheckEvery);

        await Eventually(() => notified.Count == 1);
    }

    [Test]
    public void An_answer_goes_to_the_confirmations_with_the_name_of_the_phone()
    {
        var open = confirmations.Open(ActionClass.Sensitive);

        Assert.That(desk.Answer(open.Id, true, "Pixel", inApp: false), Is.True);
        Assert.That(confirmations.Answers.Single(), Is.EqualTo((open.Id, true, "Pixel", false)));
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "The condition did not become true within 5 seconds.");
            await Task.Delay(10);
        }
    }

    private sealed class FakeActivity : IUserActivity
    {
        public TimeSpan Idle { get; set; } = TimeSpan.Zero;

        public TimeSpan SinceLastInput() => Idle;
    }

    private sealed class FakeConfirmations : IOpenConfirmations
    {
        public event Action? Changed;

        public OpenConfirmation? Current { get; private set; }

        public List<(Guid Id, bool Approved, string Phone, bool InApp)> Answers { get; } = [];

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

        public bool AnswerFromPhone(Guid id, bool approved, string phone, bool inApp)
        {
            Answers.Add((id, approved, phone, inApp));
            return Current?.Id == id;
        }
    }
}
