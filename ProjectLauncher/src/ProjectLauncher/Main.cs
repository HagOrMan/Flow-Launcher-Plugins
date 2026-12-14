using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;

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

    PluginInitContext _context = null!;
    RepoList _repos = null!;
    ProjectMenu _menu = null!;

    public event ResultUpdatedEventHandler? ResultsUpdated;

    public Task InitAsync(PluginInitContext context)
    {
        _context = context;
        _repos = new RepoList(context.API, update => ResultsUpdated?.Invoke(this, update));
        _menu = new ProjectMenu(context.API, new Sites(context.CurrentPluginMetadata.PluginDirectory));
        return Task.CompletedTask;
    }

    public Task<List<Result>> QueryAsync(Query query, CancellationToken token)
    {
        // Task.Run: the folder scan is disk I/O and must not run on Flow's UI thread.
        if (string.Equals(query.ActionKeyword, RepoKeyword, StringComparison.OrdinalIgnoreCase))
            return Task.Run(() => _repos.Search(query, token));
        if (Openers.TryGetValue(query.ActionKeyword ?? "", out var opener))
            return Task.Run(() => ProjectSearch.Search(query.Search).Select(p => ToResult(p, opener)).ToList());
        return Task.FromResult(new List<Result>());
    }

    Result ToResult(Project project, Opener opener) => new()
    {
        Title = project.Title,
        SubTitle = $"Open in {opener.Label}: {project.Path}",
        IcoPath = opener.Icon,
        Score = project.Score,
        ContextData = project.Path,
        Action = _ => Launcher.TryOpen(_context.API, opener.Open, project.Path),
    };

    public List<Result> LoadContextMenus(Result selectedResult) =>
        selectedResult.ContextData is string path ? _menu.For(path) : [];
}
