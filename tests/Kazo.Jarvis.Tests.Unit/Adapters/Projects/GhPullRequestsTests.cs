using Kazo.Jarvis.Adapters.Projects;
using Kazo.Jarvis.Kernel.Projects;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Adapters.Projects;

/// <summary>The pull request of a branch, asked to GitHub CLI (ADR 0033).</summary>
[TestFixture]
public sealed class GhPullRequestsTests
{
    private const string Merged = """[{"number":62,"title":"Agents par type de tâche","state":"MERGED","url":"https://github.com/Kazo-ca/Jarvis/pull/62"}]""";

    [Test]
    public void The_output_of_gh_is_read_as_the_newest_pull_request_and_anything_else_is_none()
    {
        Assert.Multiple(() =>
        {
            Assert.That(GhPullRequests.Parse(Merged), Is.EqualTo(new PullRequest(62, "Agents par type de tâche", PullRequestState.Merged, "https://github.com/Kazo-ca/Jarvis/pull/62")));
            Assert.That(GhPullRequests.Parse("""[{"number":7,"state":"OPEN"}]""")!.State, Is.EqualTo(PullRequestState.Open));
            Assert.That(GhPullRequests.Parse("""[{"number":8,"state":"CLOSED"}]""")!.State, Is.EqualTo(PullRequestState.Closed));
            Assert.That(GhPullRequests.Parse("[]"), Is.Null, "A branch with no pull request.");
            Assert.That(GhPullRequests.Parse("not json"), Is.Null);
            Assert.That(GhPullRequests.Parse("""[{"title":"no number"}]"""), Is.Null);
        });
    }

    [Test]
    public async Task Gh_is_asked_with_the_repository_and_the_branch_and_its_answer_is_kept_a_few_minutes()
    {
        var calls = new List<IReadOnlyList<string>>();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 4, 0, 0, TimeSpan.Zero));
        var reader = new GhPullRequests((arguments, _) => { calls.Add(arguments); return Task.FromResult<string?>(Merged); }, time, null);

        var first = await reader.FindAsync("Kazo-ca/Jarvis", "stage2/adr-0025-task-agents");
        await reader.FindAsync("Kazo-ca/Jarvis", "stage2/adr-0025-task-agents");
        time.Advance(GhPullRequests.Kept + TimeSpan.FromSeconds(1));
        await reader.FindAsync("Kazo-ca/Jarvis", "stage2/adr-0025-task-agents");

        Assert.Multiple(() =>
        {
            Assert.That(first!.Number, Is.EqualTo(62));
            Assert.That(calls, Has.Count.EqualTo(2), "Once, then again after the answer is too old.");
            Assert.That(calls[0], Is.EqualTo(new[] { "pr", "list", "--repo", "Kazo-ca/Jarvis", "--head", "stage2/adr-0025-task-agents", "--state", "all", "--json", "number,title,state,url", "--limit", "1" }));
        });
    }

    [Test]
    public async Task Without_gh_or_with_a_failing_gh_there_is_no_pull_request_and_the_failure_is_kept_too()
    {
        var calls = 0;
        var reader = new GhPullRequests((_, _) => { calls++; return Task.FromResult<string?>(null); }, new FakeTimeProvider(), null);

        Assert.That(await reader.FindAsync("Kazo-ca/Jarvis", "feature"), Is.Null);
        Assert.That(await reader.FindAsync("Kazo-ca/Jarvis", "feature"), Is.Null);
        Assert.That(await reader.FindAsync("Kazo-ca/Jarvis", " "), Is.Null, "No branch, no question.");
        Assert.That(calls, Is.EqualTo(1));
    }
}
