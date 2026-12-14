using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;
using ProjectLauncher.Sites;
using ProjectLauncher.Worktrees;

namespace ProjectLauncher;

/// <summary>Flow Launcher entry point. Loaded once into Flow's process and shared by every keyword.</summary>
public class Main : IAsyncPlugin, IContextMenu, IResultUpdated
{
    /// <summary>What a keyword does with the chosen folder. Keywords must match plugin.json's ActionKeywords.</summary>
    sealed record Opener(string Label, string Icon, Action<string> Open);

    static readonly Dictionary<string, Opener> Openers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gb"] = new("Git Bash", @"Images\git-bash.png", Launcher.OpenGitBash),
        ["zd"] = new("Zed", @"Images\zed.png", Launcher.OpenZed),
        ["gz"] = new("Git Bash + Zed", @"Images\git-bash-zed.png", Launcher.OpenGitBashAndZed),
        ["code"] = new("VS Code", @"Images\vscode.png", Launcher.OpenVSCode),
    };

    const string RepoKeyword = "repo";
    const string WorktreeKeyword = "wt";
    const string SiteKeyword = "site";

    PluginInitContext _context = null!;
    RepoList _repos = null!;
    ProjectMenu _menu = null!;
    WorktreeList _worktrees = null!;
    SiteList _sites = null!;

    public event ResultUpdatedEventHandler? ResultsUpdated;

    public Task InitAsync(PluginInitContext context)
    {
        _context = context;
        // One cache, so a repo checked for one keyword is already known to the others.
        var cache = new RepoCache();
        void Push(ResultUpdatedEventArgs update) => ResultsUpdated?.Invoke(this, update);
        _repos = new RepoList(context.API, cache, Push);
        var sites = new SiteConfig(context.CurrentPluginMetadata.PluginDirectory);
        _menu = new ProjectMenu(context.API, sites);
        _worktrees = new WorktreeList(context.API, cache);
        _sites = new SiteList(context.API, sites, cache, Push);
        return Task.CompletedTask;
    }

    // Task.Run: the folder scan is disk I/O and must not run on Flow's UI thread.
    public Task<List<Result>> QueryAsync(Query query, CancellationToken token) => Task.Run(() => Search(query, token));

    List<Result> Search(Query query, CancellationToken token)
    {
        var keyword = query.ActionKeyword ?? "";
        if (Openers.TryGetValue(keyword, out var opener))
            return ProjectSearch.Search(query.Search).Select(p => ToResult(p, opener)).ToList();
        return keyword.ToLowerInvariant() switch
        {
            RepoKeyword => _repos.Search(query, token),
            WorktreeKeyword => _worktrees.Search(query),
            SiteKeyword => _sites.Search(query, token),
            _ => [],
        };
    }

    Result ToResult(Project project, Opener opener) => new()
    {
        Title = project.Title,
        SubTitle = $"Open in {opener.Label}: {project.Path}",
        IcoPath = Icons.Ready(opener.Icon),
        Score = project.Score,
        ContextData = project.Path,
        Action = _ => Launcher.TryOpen(_context.API, opener.Open, project.Path),
    };

    public List<Result> LoadContextMenus(Result selectedResult) => selectedResult.ContextData switch
    {
        string path => _menu.For(path),
        NewWorktree tree => _worktrees.Menu(tree),
        SiteTarget site => _sites.Menu(site),
        _ => [],
    };
}
