using System.IO;
using System.Text.RegularExpressions;
using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;

namespace ProjectLauncher;

/// <summary>A worktree that `wt` would create: the main checkout's path and the feature's slug.</summary>
sealed record NewWorktree(string Repo, string Slug);

/// <summary>
/// `wt &lt;repo&gt; &lt;feature name&gt;`: creates a git worktree by running the `wt` function from
/// ~/bash_helpers/worktrees.bashrc in a new Git Bash tab, so the branch, copied files, install and
/// VS Code all come from there. Reads files only and never runs git itself.
/// </summary>
sealed class WorktreeList(IPublicAPI api)
{
    const string Icon = @"Images\worktree.png";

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
        if (words.Length == 0)
        {
            return [Hint("Create a worktree: wt <repo> <feature name>",
                $"e.g. wt flow add icons -> {Path.Combine(Root, "Flow-Launcher-Plugins-add-icons")}")];
        }

        // The function resolves a linked worktree back to its main checkout anyway, so only main
        // checkouts are offered; that also keeps the folder shown here right.
        var repos = ProjectSearch.SearchRepos(words[0]).Where(p => RepoFiles.IsMainCheckout(p.Path)).ToList();
        if (repos.Count == 0)
            return [Hint($"No repo matches '{words[0]}'", "The first word picks the repo; the rest is the feature name")];

        var slug = Slugify(string.Join(' ', words.Skip(1)));
        return repos.Select(repo => ToResult(repo, slug, query.ActionKeyword)).ToList();
    }

    /// <summary>The same normalisation the function applies: lowercase, other characters collapsed to dashes.</summary>
    static string Slugify(string name) => Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    Result ToResult(Project repo, string slug, string keyword)
    {
        var name = Path.GetFileName(repo.Path);
        if (slug.Length == 0)
        {
            return new Result
            {
                Title = repo.Title,
                SubTitle = $"Now type the feature name: {keyword} {name} <feature>",
                IcoPath = Icon,
                Score = repo.Score,
                ContextData = repo.Path,
                Preview = new Result.PreviewInfo { Description = Describe(repo.Path) },
                Action = _ =>
                {
                    api.ChangeQuery($"{keyword} {name} ", requery: true);
                    return false;
                },
            };
        }

        var target = Path.Combine(Root, $"{name}-{slug}");
        if (Path.Exists(target))
        {
            return new Result
            {
                Title = $"Already exists: {name}-{slug}",
                SubTitle = $"Open it in Git Bash + Zed: {target}",
                IcoPath = Icon,
                Score = repo.Score,
                ContextData = target,
                Preview = new Result.PreviewInfo { Description = $"{target}\nBranch: {RepoFiles.HeadBranch(target) ?? "?"}" },
                Action = _ => Launcher.TryOpen(api, Launcher.OpenGitBashAndZed, target),
            };
        }

        return new Result
        {
            Title = $"New worktree: {name}-{slug}",
            SubTitle = $"branch {slug} • {target} • → for options",
            IcoPath = Icon,
            Score = repo.Score,
            ContextData = new NewWorktree(repo.Path, slug),
            Preview = new Result.PreviewInfo
            {
                Description = $"Runs: wt {slug}\nCreates: {target}\nBranch: {slug}\n{Describe(repo.Path)}",
            },
            Action = _ => Launcher.TryOpen(api, path => Create(path, slug), repo.Path),
        };
    }

    static void Create(string repo, string slug, params string[] flags) =>
        Launcher.RunInGitBash(repo, Script, [slug, .. flags]);

    /// <summary>The repo's main checkout and its existing worktrees.</summary>
    static string Describe(string repo)
    {
        var lines = new List<string> { $"Repo: {repo} (on {RepoFiles.HeadBranch(repo) ?? "?"})", "" };
        var trees = RepoFiles.LinkedWorktrees(repo);
        lines.Add(trees.Count == 0 ? "No existing worktrees" : $"{Phrase.Count(trees.Count, "existing worktree")}:");
        lines.AddRange(trees.Select(tree =>
            $"{Path.GetFileName(tree.Path)} • {tree.Branch ?? "?"}{(tree.Exists ? "" : " • folder missing")}"));
        return string.Join("\n", lines);
    }

    static Result Hint(string title, string subtitle) => new()
    {
        Title = title,
        SubTitle = subtitle,
        IcoPath = Icon,
        Action = _ => false,
    };

    public List<Result> Menu(NewWorktree tree) =>
        MenuItems.InOrder(Variants
            .Select(v => MenuItems.Open(api, v.Title, string.Join(' ', new[] { "wt", tree.Slug }.Concat(v.Flags)), Icon,
                path => Create(path, tree.Slug, v.Flags), tree.Repo))
            .ToList());
}
