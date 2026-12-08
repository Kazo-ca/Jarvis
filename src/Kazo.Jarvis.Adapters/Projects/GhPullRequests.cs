using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Kazo.Jarvis.Kernel.Projects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kazo.Jarvis.Adapters.Projects;

/// <summary>
/// Asks GitHub CLI for the pull request of a branch (ADR 0033): <c>gh pr list --repo owner/name --head branch</c>.
/// <c>gh</c> uses the sign-in the user made with <c>gh auth login</c>; Jarvis neither keeps nor reads a token. An
/// answer, and a failure as well, is kept for a few minutes per repository and branch, so that drawing the view
/// does not start <c>gh</c> again and again.
/// </summary>
public sealed partial class GhPullRequests : IPullRequests
{
    /// <summary>How long an answer is kept (ADR 0033, provisional choice 1).</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromMinutes(5);

    /// <summary>How long <c>gh</c> may take (ADR 0033, provisional choice 2).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<(string Repository, string Branch), (DateTimeOffset At, Task<PullRequest?> Answer)> answers = new();
    private readonly Func<IReadOnlyList<string>, CancellationToken, Task<string?>> run;
    private readonly TimeProvider time;
    private readonly ILogger logger;
    private int missingLogged;

    /// <summary>Creates the reader.</summary>
    /// <param name="time">The clock of the cache.</param>
    /// <param name="logger">Notes a missing or failing <c>gh</c>; none when omitted.</param>
    public GhPullRequests(TimeProvider? time = null, ILogger<GhPullRequests>? logger = null)
        : this(null, time, logger)
    {
    }

    /// <summary>Creates the reader with another way to run <c>gh</c> (tests).</summary>
    /// <param name="run">Runs <c>gh</c> with these arguments and gives its output, or <see langword="null"/> when it failed.</param>
    /// <param name="time">The clock of the cache.</param>
    /// <param name="logger">Notes a missing or failing <c>gh</c>.</param>
    internal GhPullRequests(Func<IReadOnlyList<string>, CancellationToken, Task<string?>>? run, TimeProvider? time, ILogger? logger)
    {
        this.time = time ?? TimeProvider.System;
        this.logger = logger ?? NullLogger.Instance;
        this.run = run ?? RunGhAsync;
    }

    /// <inheritdoc />
    public async ValueTask<PullRequest?> FindAsync(string repository, string branch, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(repository) || string.IsNullOrWhiteSpace(branch))
        {
            return null;
        }

        var key = (repository.Trim(), branch.Trim());
        var now = time.GetUtcNow();
        var entry = answers.AddOrUpdate(
            key,
            _ => (now, AskAsync(key.Item1, key.Item2)),
            (_, kept) => now - kept.At < Kept ? kept : (now, AskAsync(key.Item1, key.Item2)));
        return await entry.Answer.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<PullRequest?> AskAsync(string repository, string branch)
    {
        using var bounded = new CancellationTokenSource(Timeout);
        try
        {
            var output = await run(["pr", "list", "--repo", repository, "--head", branch, "--state", "all", "--json", "number,title,state,url", "--limit", "1"], bounded.Token).ConfigureAwait(false);
            return output is null ? null : Parse(output);
        }
        catch (OperationCanceledException)
        {
            LogTimedOut(repository);
            return null;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            // The program could not be read: no pull request, as without gh.
            LogFailed(repository, -1, exception.Message);
            return null;
        }
    }

    /// <summary>Reads the JSON of <c>gh pr list</c>: an array whose first item is the newest pull request.</summary>
    /// <param name="output">The output of <c>gh</c>.</param>
    /// <returns>The pull request, or <see langword="null"/> for an empty list or an output that cannot be read.</returns>
    internal static PullRequest? Parse(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() == 0)
            {
                return null;
            }

            var first = document.RootElement[0];
            var state = first.TryGetProperty("state", out var raw) ? raw.GetString() : null;
            return new PullRequest(
                first.GetProperty("number").GetInt32(),
                first.TryGetProperty("title", out var title) ? title.GetString() ?? string.Empty : string.Empty,
                state?.ToUpperInvariant() switch
                {
                    "MERGED" => PullRequestState.Merged,
                    "CLOSED" => PullRequestState.Closed,
                    _ => PullRequestState.Open,
                },
                first.TryGetProperty("url", out var url) ? url.GetString() ?? string.Empty : string.Empty);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private async Task<string?> RunGhAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("gh")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            try
            {
                var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
                var error = process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                if (process.ExitCode != 0)
                {
                    // Not signed in, no access to the repository, no network: nothing is shown.
                    LogFailed(arguments.Count > 3 ? arguments[3] : string.Empty, process.ExitCode, (await error.ConfigureAwait(false)).Trim());
                    return null;
                }

                return await output.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw;
            }
        }
        catch (Win32Exception)
        {
            // gh is not installed: said once, then left alone.
            if (Interlocked.Exchange(ref missingLogged, 1) == 0)
            {
                LogMissing();
            }

            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "GitHub CLI (gh) not found: the projects view shows no pull request.")]
    private partial void LogMissing();

    [LoggerMessage(Level = LogLevel.Information, Message = "gh pr list for {Repository} ended with {ExitCode}: {Error}")]
    private partial void LogFailed(string repository, int exitCode, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "gh did not answer in time for {Repository}.")]
    private partial void LogTimedOut(string repository);
}
