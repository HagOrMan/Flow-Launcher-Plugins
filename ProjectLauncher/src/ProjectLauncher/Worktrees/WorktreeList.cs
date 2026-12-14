using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;

namespace ProjectLauncher.Worktrees;

/// <summary>A worktree that `wt` would create: the main checkout's path, the feature's slug and the new folder.</summary>
sealed record NewWorktree(string Repo, string Slug, string Target);

/// <summary>
/// `wt &lt;repo&gt; &lt;feature name&gt;`: creates a git worktree by running the `wt` function from
/// ~/bash_helpers/worktrees.bashrc in a new Git Bash tab, so the branch, copied files, install and
/// VS Code all come from there. Only the previews run git here, and only to read.
/// </summary>
sealed class WorktreeList(IPublicAPI api, RepoCache cache)
{
    /// <summary>For a result where Enter only helps with typing.</summary>
    const string Icon = @"Images\worktree.png";

    /// <summary>The same icon with a glow, for a result where Enter creates or opens something.</summary>
    const string ReadyIcon = @"Images\worktree-ready.png";

    /// <summary>Must match the default of WT_ROOT in worktrees.bashrc.</summary>
    static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GitHub", "worktrees");

    /// <summary>
    /// $* is unquoted on purpose: the arguments are a slug and fixed flags, which never contain
    /// spaces, and quotes would have to survive wt.exe's re-quoting. Either way the tab ends in an
    /// interactive shell, in the worktree on success.
    /// </summary>
    const string Script = "wt $* && exec bash -il || exec bash -il";

    static readonly (string Title, string[] Flags)[] Variants =
    [
        ("Create", []),
        ("Create without opening VS Code", ["--no-code"]),
        ("Create without installing dependencies", ["--no-install"]),
        ("Create without VS Code or install", ["--no-code", "--no-install"]),
    ];

    public List<Result> Search(Query query)
    {
        var words = query.Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var repoWord = words.FirstOrDefault() ?? "";

        // The function resolves a linked worktree back to its main checkout anyway, so only main
        // checkouts are offered; that also keeps the folder shown here right.
        var repos = ProjectSearch.SearchRepos(repoWord).Where(p => RepoFiles.IsMainCheckout(p.Path)).ToList();
        if (repos.Count == 0)
        {
            return [new Result
            {
                Title = $"No repo matches '{repoWord}'",
                SubTitle = "The first word picks the repo; the rest is the feature name",
                IcoPath = Icon,
                Action = _ => false,
            }];
        }

        var slug = Slugify(string.Join(' ', words.Skip(1)));
        return repos
            .Select(repo => slug.Length == 0 ? RepoResult(repo, repoWord, query.ActionKeyword) : FeatureResult(repo, slug))
            .ToList();
    }

    /// <summary>The same normalisation the function applies: lowercase, other characters collapsed to dashes.</summary>
    static string Slugify(string name) => Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>A repo to pick, before there is a feature name.</summary>
    Result RepoResult(Project repo, string typed, string keyword)
    {
        var name = Path.GetFileName(repo.Path);
        var picked = name.Equals(typed, StringComparison.OrdinalIgnoreCase);
        return new Result
        {
            Title = repo.Title,
            SubTitle = picked ? "Now type the feature name" : $"Enter fills in: {keyword} {name}",
            IcoPath = Icon,
            Score = repo.Score,
            ContextData = repo.Path,
            PreviewPanel = new Lazy<UserControl>(() => new WorktreePanel(repo, cache, plan: null)),
            Action = _ =>
            {
                api.ChangeQuery($"{keyword} {name} ", requery: true);
                return false;
            },
        };
    }

    Result FeatureResult(Project repo, string slug)
    {
        var name = $"{Path.GetFileName(repo.Path)}-{slug}";
        var target = Path.Combine(Root, name);
        if (Path.Exists(target))
        {
            return new Result
            {
                Title = $"Already exists: {name}",
                SubTitle = $"Enter opens it in Git Bash + Zed: {target}",
                IcoPath = ReadyIcon,
                Score = repo.Score,
                ContextData = target,
                PreviewPanel = new Lazy<UserControl>(() => new RepoPanel(new Project(name, target, repo.Score), cache)),
                Action = _ => Launcher.TryOpen(api, Launcher.OpenGitBashAndZed, target),
            };
        }

        var plan = new NewWorktree(repo.Path, slug, target);
        return new Result
        {
            Title = $"New worktree: {name}",
            SubTitle = $"Enter creates it: branch {slug} • {target} • → for options",
            IcoPath = ReadyIcon,
            Score = repo.Score,
            ContextData = plan,
            PreviewPanel = new Lazy<UserControl>(() => new WorktreePanel(repo, cache, plan)),
            Action = _ => Launcher.TryOpen(api, path => Create(path, slug), repo.Path),
        };
    }

    static void Create(string repo, string slug, params string[] flags) =>
        Launcher.RunInGitBash(repo, Script, [slug, .. flags]);

    public List<Result> Menu(NewWorktree tree) =>
        MenuItems.InOrder(Variants
            .Select(v => MenuItems.Open(api, v.Title, string.Join(' ', new[] { "wt", tree.Slug }.Concat(v.Flags)), ReadyIcon,
                path => Create(path, tree.Slug, v.Flags), tree.Repo))
            .ToList());
}
