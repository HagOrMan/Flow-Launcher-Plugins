using System.Windows.Controls;
using Flow.Launcher.Plugin;

namespace ProjectLauncher.Repos;

/// <summary>
/// `repo`: every git repo with its branch and uncommitted changes. The list appears at once with the
/// last known status, then goes to Flow again through <paramref name="push"/> if fresh status differs.
/// </summary>
sealed class RepoList(IPublicAPI api, Action<ResultUpdatedEventArgs> push)
{
    /// <summary>How often a long refresh (many repos, first use) sends what it has so far.</summary>
    static readonly TimeSpan PushInterval = TimeSpan.FromMilliseconds(300);

    /// <summary>Flow sorts by score and raises that of results picked often; this stays well above such a raise.</summary>
    const int AttentionScore = 5000;

    readonly RepoCache _cache = new();

    public List<Result> Search(Query query, CancellationToken token)
    {
        var repos = ProjectSearch.SearchRepos(query.Search);
        // Ordered by the last known status, and not again when fresh ones arrive: rows must not move
        // while the user is picking one.
        if (string.IsNullOrWhiteSpace(query.Search))
            repos = AttentionFirst(repos);
        // Ctrl+R asks for current data.
        var maxAge = query.IsReQuery ? TimeSpan.Zero : RepoCache.MaxAge;
        var stale = repos.Where(r => _cache.IsStale(r.Path, maxAge)).ToList();
        var subtitles = repos.Select(Subtitle).ToList();
        if (stale.Count > 0)
            _ = PushUpdatesAsync(query, repos, subtitles, stale.Select(r => _cache.RefreshAsync(r.Path)).ToList(), token);
        return ToResults(repos, subtitles);
    }

    /// <summary>Moves repos with uncommitted or unpushed work to the front, otherwise keeping the order.</summary>
    List<Project> AttentionFirst(List<Project> repos) =>
        repos
            .Select(r => _cache.Get(r.Path)?.Status?.NeedsAttention == true ? r with { Score = AttentionScore } : r)
            .OrderByDescending(r => r.Score)
            .ToList();

    async Task PushUpdatesAsync(Query query, List<Project> repos, List<string> shown, List<Task> refreshes, CancellationToken token)
    {
        try
        {
            var all = Task.WhenAll(refreshes);
            while (true)
            {
                await Task.WhenAny(all, Task.Delay(PushInterval, token));
                // Flow cancels a query's token when the next keystroke replaces it.
                if (token.IsCancellationRequested)
                    return;
                var done = all.IsCompleted;
                var subtitles = repos.Select(Subtitle).ToList();
                // Only when something changed: replacing the list may move the user's selection.
                if (!subtitles.SequenceEqual(shown))
                {
                    shown = subtitles;
                    push(new ResultUpdatedEventArgs { Query = query, Results = ToResults(repos, subtitles), Token = token });
                }
                if (done)
                {
                    await all;
                    return;
                }
            }
        }
        catch (Exception e)
        {
            api.LogException(nameof(RepoList), "Refreshing git status failed", e);
        }
    }

    string Subtitle(Project repo)
    {
        if (_cache.Get(repo.Path) is not { } entry)
            return repo.Path;
        return $"{entry.Status?.Summary ?? "git status failed"} • {repo.Path}";
    }

    List<Result> ToResults(List<Project> repos, List<string> subtitles) =>
        repos.Zip(subtitles, (repo, subtitle) => new Result
        {
            Title = repo.Title,
            SubTitle = subtitle,
            IcoPath = @"Images\repo.png",
            Score = repo.Score,
            ContextData = repo.Path,
            // Flow otherwise identifies a result by its subtitle too, which changes with the status.
            RecordKey = repo.Path,
            PreviewPanel = new Lazy<UserControl>(() => new RepoPanel(repo, _cache)),
            Action = _ => Launcher.TryOpen(api, Launcher.OpenGitBashAndZed, repo.Path),
        }).ToList();
}
