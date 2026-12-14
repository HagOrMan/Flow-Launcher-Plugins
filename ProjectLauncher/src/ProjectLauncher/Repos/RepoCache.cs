using System.Collections.Concurrent;

namespace ProjectLauncher.Repos;

/// <summary>
/// The last known status of each repo, kept for as long as Flow runs. Nothing refreshes on a timer:
/// git only runs when a query or the preview asks for a status that has gone stale.
/// </summary>
sealed class RepoCache
{
    /// <summary>How long a status is trusted before the next query re-checks it.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(10);

    const int MaxConcurrentStatus = 6;

    /// <summary>Status is null if git failed.</summary>
    public sealed record Entry(RepoStatus? Status, DateTime TakenAt);

    readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, RepoDetails> _details = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, BranchGap?> _gaps = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, Lazy<Task>> _running = new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim _gate = new(MaxConcurrentStatus);

    /// <summary>The last status taken, however old, or null if there is none yet.</summary>
    public Entry? Get(string path) => _entries.GetValueOrDefault(path);

    /// <summary>The last details loaded, however old, or null if there are none yet.</summary>
    public RepoDetails? GetDetails(string path) => _details.GetValueOrDefault(path);

    /// <summary>The last gap loaded, however old; false if none has been. A loaded gap is null if there is nothing to compare with.</summary>
    public bool TryGetGap(string path, out BranchGap? gap) => _gaps.TryGetValue(path, out gap);

    public bool IsStale(string path, TimeSpan maxAge) =>
        Get(path) is not { } entry || DateTime.UtcNow - entry.TakenAt >= maxAge;

    /// <summary>
    /// Re-runs git status. Overlapping calls for one repo share a single run, and it always runs to
    /// the end: the next query can use the result even if the one that asked has been superseded.
    /// </summary>
    public Task RefreshAsync(string path) =>
        // Lazy: GetOrAdd may call the factory more than once, but only one value is ever started.
        _running.GetOrAdd(path, p => new Lazy<Task>(() => Task.Run(() => TakeStatusAsync(p)))).Value;

    async Task TakeStatusAsync(string path)
    {
        await _gate.WaitAsync();
        try
        {
            _entries[path] = new Entry(await Git.StatusAsync(path, CancellationToken.None), DateTime.UtcNow);
        }
        finally
        {
            _gate.Release();
            _running.TryRemove(path, out _);
        }
    }

    /// <summary>Loads what only the preview needs (two more git processes). Cancelling kills them.</summary>
    public async Task LoadDetailsAsync(string path, CancellationToken token)
    {
        if (IsStale(path, MaxAge))
            await RefreshAsync(path).WaitAsync(token);
        if (Get(path)?.Status is not { } status)
            return;

        var commit = Git.LastCommitAsync(path, token);
        var lines = status.Files.Any(f => f.Kind != ChangeKind.Untracked)
            ? Git.LineCountsAsync(path, token)
            : Task.FromResult(new Dictionary<string, LineCount>());
        await Task.WhenAll(commit, lines);
        _details[path] = new RepoDetails(await lines, await commit, RepoFiles.LastFetch(path), RepoFiles.StashCount(path));
    }

    /// <summary>Loads the status, if it is stale, and the gap. Cancelling kills git.</summary>
    public async Task LoadGapAsync(string path, CancellationToken token)
    {
        if (IsStale(path, MaxAge))
            await RefreshAsync(path).WaitAsync(token);
        _gaps[path] = await Git.GapAsync(path, token);
    }
}
