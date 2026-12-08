namespace Kazo.Jarvis.Kernel.Projects;

/// <summary>
/// Finds the pull request of a branch on GitHub (ADR 0033). The Windows host asks GitHub CLI (<c>gh</c>) with the
/// sign-in the user made themselves; Jarvis keeps no token. Without <c>gh</c>, or when it does not answer, there is
/// simply no pull request: the view shows nothing and no error.
/// </summary>
public interface IPullRequests
{
    /// <summary>The newest pull request of a branch, whatever its state.</summary>
    /// <param name="repository">The GitHub repository, as <c>owner/name</c>.</param>
    /// <param name="branch">The branch, without prefix.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The pull request, or <see langword="null"/> when the branch has none or nobody could tell.</returns>
    ValueTask<PullRequest?> FindAsync(string repository, string branch, CancellationToken cancellationToken = default);
}

/// <summary>A pull request, as the projects view shows it.</summary>
/// <param name="Number">Its number in the repository.</param>
/// <param name="Title">Its title.</param>
/// <param name="State">Open, merged or closed.</param>
/// <param name="Url">Its address on GitHub.</param>
public sealed record PullRequest(int Number, string Title, PullRequestState State, string Url);

/// <summary>The state of a pull request.</summary>
public enum PullRequestState
{
    /// <summary>Open, merged or not.</summary>
    Open,

    /// <summary>Merged.</summary>
    Merged,

    /// <summary>Closed without being merged.</summary>
    Closed,
}
