using Flow.Launcher.Plugin;

namespace ProjectLauncher;

/// <summary>Flow Launcher entry point. Loaded once into Flow's process and shared by every keyword.</summary>
public class Main : IAsyncPlugin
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

    PluginInitContext _context = null!;

    public Task InitAsync(PluginInitContext context)
    {
        _context = context;
        return Task.CompletedTask;
    }

    public Task<List<Result>> QueryAsync(Query query, CancellationToken token)
    {
        if (!Openers.TryGetValue(query.ActionKeyword ?? "", out var opener))
            return Task.FromResult(new List<Result>());

        // Task.Run: the folder scan is disk I/O and must not run on Flow's UI thread.
        return Task.Run(() => ProjectSearch.Search(query.Search).Select(p => ToResult(p, opener)).ToList());
    }

    Result ToResult(Project project, Opener opener) => new()
    {
        Title = project.Title,
        SubTitle = $"Open in {opener.Label}: {project.Path}",
        IcoPath = opener.Icon,
        Score = project.Score,
        ContextData = project.Path,
        Action = _ =>
        {
            try
            {
                opener.Open(project.Path);
            }
            catch (Exception e)
            {
                _context.API.ShowMsgError($"Couldn't open {project.Title} in {opener.Label}", e.Message);
            }
            return true;
        },
    };
}
