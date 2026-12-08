using Kazo.Jarvis.Adapters.Settings;
using Kazo.Jarvis.Features.ClaudeCode.Announcements;
using Kazo.Jarvis.Kernel.Desktop;
using Kazo.Jarvis.Kernel.Settings;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Features.ClaudeCode;

/// <summary>
/// The one silence of Jarvis (ADR 0032, sections 4 and 9): the announcements slice offers its keeper of the silence
/// as the kernel's <see cref="IQuietTime"/>, so that the calls to the phone read the same quiet hours and the same
/// « je vais dormir » period without referencing that slice.
/// </summary>
[TestFixture]
public sealed class QuietTimeContractTests
{
    private TemporaryFolder folder = null!;
    private FakeTimeProvider time = null!;
    private ServiceProvider provider = null!;

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();

        // Noon in the time zone of the fake clock (UTC).
        time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton<ISettingsStore>(new JsonFileSettingsStore(folder.Paths, [], time));
        services.AddClaudeAnnouncementsSlice();
        provider = services.BuildServiceProvider();
    }

    [TearDown]
    public async Task TearDown()
    {
        await provider.DisposeAsync();
        folder.Dispose();
    }

    [Test]
    public void TheContractIsTheKeeperOfTheAnnouncements()
    {
        Assert.That(provider.GetRequiredService<IQuietTime>(), Is.SameAs(provider.GetRequiredService<QuietTime>()));
    }

    [Test]
    public async Task TheQuietHoursOfTheSettingsAreReadThroughTheContract()
    {
        var quiet = provider.GetRequiredService<IQuietTime>();
        Assert.That(quiet.HasHours, Is.False, "No quiet hours by default (ADR 0021, section 9).");

        var settings = provider.GetRequiredService<ISettingsStore>();
        await settings.WriteAsync(ClaudeAnnouncementsOptions.Section, new ClaudeAnnouncementsOptions { QuietHours = [new QuietRange("22:00", "07:00")] });
        Assert.Multiple(() =>
        {
            Assert.That(quiet.HasHours, Is.True);
            Assert.That(quiet.IsQuiet, Is.False, "Noon is outside the range.");
        });

        time.Advance(TimeSpan.FromHours(11));
        Assert.That(quiet.IsQuiet, Is.True, "23:00 is inside the range that crosses midnight.");
    }

    [Test]
    public void APeriodStartedByTheAnnouncementsIsSeenThroughTheContract()
    {
        var quiet = provider.GetRequiredService<IQuietTime>();
        var changes = 0;
        quiet.Changed += () => changes++;

        var end = provider.GetRequiredService<QuietTime>().Start(QuietTime.DefaultHours);
        Assert.Multiple(() =>
        {
            Assert.That(quiet.IsQuiet, Is.True);
            Assert.That(quiet.PeriodEnd, Is.EqualTo(end));
            Assert.That(changes, Is.EqualTo(1));
        });

        time.Advance(TimeSpan.FromHours(QuietTime.DefaultHours));
        Assert.Multiple(() =>
        {
            Assert.That(quiet.IsQuiet, Is.False, "The period ends by itself.");
            Assert.That(quiet.PeriodEnd, Is.Null);
        });
    }
}
