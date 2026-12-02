using System.Net.Sockets;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Microsoft.Extensions.Logging;

namespace Kazo.Jarvis.Tests.Unit.Mobile;

/// <summary>
/// The journal of the phone (work item stage4/x-diagnostics): what the app logs is kept for the journal screen, for
/// sharing and for the PC, without ever holding a token.
/// </summary>
[TestFixture]
public sealed class PhoneJournalTests
{
    [Test]
    public void A_line_says_when_how_bad_who_and_what()
    {
        var journal = new PhoneJournal();

        journal.Add(LogLevel.Warning, "Kazo.Jarvis.Mobile.UI.Mobile.Link.SignalRPcLink", "The PC was not reached.");

        var entry = journal.Entries().Single();
        Assert.That(entry.Number, Is.EqualTo(1));
        Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(entry.Text, Does.Match(@"^\d\d:\d\d:\d\d\.\d{3} WRN SignalRPcLink: The PC was not reached\.$"));
    }

    [Test]
    public void A_token_never_enters_the_journal()
    {
        var journal = new PhoneJournal();

        journal.Add(LogLevel.Information, "Client", "Starting transport. Url: 'wss://192.168.1.20:47822/phone-link?id=abc&access_token=SECRET-TOKEN_1'");
        journal.Add(LogLevel.Information, "Client", "Authorization: Bearer SECRET-TOKEN_2 sent");

        var text = journal.Export();
        Assert.That(text, Does.Not.Contain("SECRET-TOKEN"));
        Assert.That(text, Does.Contain("access_token=***").And.Contain("Bearer ***"));
        Assert.That(text, Does.Contain("id=abc"), "The rest of the line stays readable.");
    }

    [Test]
    public void An_error_is_told_with_its_whole_chain_and_the_socket_code()
    {
        var journal = new PhoneJournal();
        var error = new HttpRequestException("Connection refused (192.168.1.20:47822)", new SocketException((int)SocketError.ConnectionRefused));

        journal.Add(LogLevel.Warning, "Link", "Not reached.", error);

        var text = journal.Entries().Single().Text;
        Assert.That(text, Does.Contain("System.Net.Http.HttpRequestException: Connection refused"));
        Assert.That(text, Does.Contain("<- System.Net.Sockets.SocketException").And.Contain("[ConnectionRefused]"));
    }

    [Test]
    public void Only_the_last_entries_are_kept_in_memory()
    {
        var journal = new PhoneJournal();

        for (var index = 0; index < PhoneJournal.Kept + 10; index++)
        {
            journal.Add(LogLevel.Information, "Test", "line " + index);
        }

        var entries = journal.Entries();
        Assert.That(entries, Has.Count.EqualTo(PhoneJournal.Kept));
        Assert.That(entries[0].Number, Is.EqualTo(11));
        Assert.That(journal.Last, Is.EqualTo(PhoneJournal.Kept + 10));
    }

    [Test]
    public void The_lines_for_the_PC_come_in_batches_that_fit_a_hub_message()
    {
        var journal = new PhoneJournal();
        for (var index = 0; index < 30; index++)
        {
            journal.Add(LogLevel.Information, "Test", new string('x', 500));
        }

        var (first, last) = journal.After(0, mostLines: 50, longestLine: 2000, mostCharacters: 6000);
        Assert.That(first.Sum(line => line.Length), Is.LessThanOrEqualTo(6000));
        Assert.That(first, Is.Not.Empty);
        Assert.That(last, Is.EqualTo(first.Count));

        // Going on from the last line sent reaches the end without sending a line twice.
        var sent = first.Count;
        while (true)
        {
            var (next, upTo) = journal.After(last, 50, 2000, 6000);
            if (next.Count == 0)
            {
                break;
            }

            sent += next.Count;
            last = upTo;
        }

        Assert.That(sent, Is.EqualTo(30));
        Assert.That(last, Is.EqualTo(journal.Last));
    }

    [Test]
    public void A_line_longer_than_a_batch_is_cut_and_still_sent()
    {
        var journal = new PhoneJournal();
        journal.Add(LogLevel.Error, "Test", new string('x', 9000));

        var (lines, last) = journal.After(0, 50, 2000, 6000);

        Assert.That(lines.Single(), Has.Length.EqualTo(2000));
        Assert.That(last, Is.EqualTo(1));
    }

    [Test]
    public void The_file_survives_the_app_and_is_what_is_shared()
    {
        using var folder = new TemporaryFolder();
        var logs = Path.Combine(folder.Path, "logs");
        new PhoneJournal(TimeProvider.System, logs).Add(LogLevel.Critical, "App", "An error nobody caught ends the app");

        // The app starts again: the memory is empty, the file still tells the crash.
        var again = new PhoneJournal(TimeProvider.System, logs);
        again.Add(LogLevel.Information, "App", "==== Jarvis starts");

        Assert.That(again.Entries(), Has.Count.EqualTo(1));
        var shared = again.Export();
        Assert.That(shared, Does.Contain("An error nobody caught ends the app").And.Contain("==== Jarvis starts"));

        again.Clear();
        Assert.That(again.Entries(), Is.Empty);
        Assert.That(File.Exists(Path.Combine(logs, PhoneJournal.FileName)), Is.False);
    }

    [Test]
    public void The_provider_keeps_only_the_categories_it_was_told()
    {
        var journal = new PhoneJournal();
        using var provider = new PhoneJournalLoggerProvider(journal, LogLevel.Information, "Kazo.Jarvis.Mobile.UI");

        provider.CreateLogger("Kazo.Jarvis.Mobile.UI.Mobile.Link.SignalRPcLink").LogInformation("of the phone");
        provider.CreateLogger("Kazo.Jarvis.Mobile.UI.Mobile.Link.SignalRPcLink").LogDebug("too detailed");
        provider.CreateLogger("Kazo.Jarvis.Features.Conversation").LogInformation("of the PC");

        Assert.That(journal.Entries().Select(entry => entry.Text), Has.One.Contains("of the phone"));
        Assert.That(journal.Entries(), Has.Count.EqualTo(1));
    }

    [TestCase(SocketError.ConnectionRefused, "nothing listens on this port")]
    [TestCase(SocketError.TimedOut, "firewall")]
    [TestCase(SocketError.NetworkUnreachable, "another network")]
    public void A_failed_attempt_names_its_likely_cause(SocketError code, string expected)
    {
        var error = new HttpRequestException("failed", new SocketException((int)code));

        Assert.That(PcLinkProblems.Hint(error), Does.Contain(expected));
    }

    [Test]
    public void A_timeout_points_at_the_network_and_the_firewall()
    {
        Assert.That(PcLinkProblems.Hint(new TaskCanceledException()), Does.Contain("firewall"));
    }
}
