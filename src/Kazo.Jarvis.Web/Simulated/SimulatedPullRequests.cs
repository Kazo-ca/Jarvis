using Kazo.Jarvis.Kernel.Projects;

namespace Kazo.Jarvis.Web.Simulated;

/// <summary>
/// Simulated <see cref="IPullRequests"/> (ADR 0033): the branch <c>feature/tray-menu</c> of <c>kazo-ca/bar</c> has
/// an open pull request, every other branch has none. No program is started.
/// </summary>
public sealed class SimulatedPullRequests : IPullRequests
{
    /// <summary>The repository that has a pull request.</summary>
    public const string Repository = "kazo-ca/bar";

    /// <summary>The branch that has a pull request.</summary>
    public const string Branch = "feature/tray-menu";

    /// <inheritdoc />
    public ValueTask<PullRequest?> FindAsync(string repository, string branch, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(
            string.Equals(repository, Repository, StringComparison.OrdinalIgnoreCase) && branch == Branch
                ? new PullRequest(7, "Menu de la zone de notification", PullRequestState.Open, "https://github.com/Kazo-ca/bar/pull/7")
                : null);
}
