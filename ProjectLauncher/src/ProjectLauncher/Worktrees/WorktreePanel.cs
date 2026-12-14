using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ProjectLauncher.Repos;
using static ProjectLauncher.Ui;

namespace ProjectLauncher.Worktrees;

/// <summary>
/// The F1 preview of `wt`: the repo's worktrees and their state and, once a feature name is typed, what
/// the `wt` function in worktrees.bashrc will do with it.
/// </summary>
sealed class WorktreePanel : PreviewPane
{
    readonly Project _repo;
    readonly RepoCache _cache;
    readonly NewWorktree? _plan;
    readonly string? _repoBranch;
    readonly List<(string Path, string? Branch, bool Exists)> _trees;
    /// <summary>Null until git has been asked.</summary>
    (string Base, bool BranchExists)? _start;

    public WorktreePanel(Project repo, RepoCache cache, NewWorktree? plan)
    {
        _repo = repo;
        _cache = cache;
        _plan = plan;
        _repoBranch = RepoFiles.HeadBranch(repo.Path);
        _trees = RepoFiles.LinkedWorktrees(repo.Path);
        Content = Scroller;
        Render();
    }

    protected override async Task LoadAsync(CancellationToken token)
    {
        if (_plan is not null)
        {
            _start = await Task.Run(async () => (
                await Git.DefaultBranchAsync(_repo.Path, token) ?? "the current commit",
                await Git.BranchExistsAsync(_repo.Path, _plan.Slug, token)), token);
            Render();
        }
        var trees = _trees.Where(tree => tree.Exists).ToList();
        if (trees.Count == 0)
            return;
        await Task.Run(() => Task.WhenAll(trees.Select(tree => _cache.LoadDetailsAsync(tree.Path, token))), token);
        Render();
    }

    void Render()
    {
        Body.Children.Clear();
        if (_plan is null)
        {
            Body.Children.Add(Title(_repo.Title));
            Body.Children.Add(Line($"on {_repoBranch ?? "?"}", opacity: 0.7));
            Body.Children.Add(Line(_repo.Path, opacity: 0.6));
        }
        else
        {
            AddPlan(_plan);
        }
        Body.Children.Add(Divider());
        AddTrees();
    }

    void AddPlan(NewWorktree plan)
    {
        Body.Children.Add(Title($"New worktree: {Path.GetFileName(plan.Target)}"));
        AddFact("Folder", new Run(plan.Target));
        AddFact("Branch", BranchPlan(plan.Slug));

        var includes = RepoFiles.WorktreeIncludes(_repo.Path);
        AddFact("Copies", new Run(includes.Count > 0
            ? string.Join(", ", includes)
            : "nothing; list ignored files such as .env in .worktreeinclude to copy them"));
        // Judged by the main checkout; the function looks in the new worktree, which starts from another commit.
        AddFact("Installs", new Run(File.Exists(Path.Combine(_repo.Path, "package.json")) ? "dependencies, with pnpm" : "nothing, no package.json"));
        AddFact("Then", new Run("opens VS Code (Right Arrow to skip it or the install)"));
    }

    Run BranchPlan(string slug)
    {
        // Git refuses a branch that any worktree has, even one whose folder is gone.
        var holder = _repoBranch == slug ? _repo.Path : _trees.Find(tree => tree.Branch == slug).Path;
        if (holder is not null)
            return new Run($"{slug} is already checked out in {holder}, so this will fail") { Foreground = Red };
        if (_start is not { } start)
            return new Run(slug);
        return start.BranchExists
            ? new Run($"{slug} already exists, so it continues from there instead of starting fresh") { Foreground = Yellow }
            : new Run($"{slug}, new from {start.Base} (fetched first)");
    }

    void AddFact(string label, Run value) =>
        Body.Children.Add(Line(new Run($"{label}: ") { FontWeight = FontWeights.Bold }, value));

    void AddTrees()
    {
        Body.Children.Add(Line(new Run(_trees.Count == 0 ? "No other worktrees" : Phrase.Count(_trees.Count, "existing worktree"))
        {
            FontWeight = FontWeights.Bold,
        }));
        foreach (var tree in _trees)
        {
            var name = Line(new Run(Path.GetFileName(tree.Path)));
            name.Margin = new Thickness(0, 8, 0, 0);
            Body.Children.Add(name);
            Body.Children.Add(TreeState(tree));
        }
    }

    TextBlock TreeState((string Path, string? Branch, bool Exists) tree)
    {
        if (!tree.Exists)
            return Line(new Run($"{tree.Branch ?? "?"} • folder missing; `git worktree prune` clears it") { Foreground = Red });

        var entry = _cache.Get(tree.Path);
        if (entry is null)
            return Line($"{tree.Branch ?? "?"} • checking…", opacity: 0.7);
        if (entry.Status is not { } status)
            return Line($"{tree.Branch ?? "?"} • git status failed", opacity: 0.7);

        var state = new Run(status.Summary);
        if (status.NeedsAttention)
            state.Foreground = Yellow;
        var line = Line(state);
        if (_cache.GetDetails(tree.Path)?.LastCommit is { } commit)
            line.Inlines.Add(new Run($" • last commit {commit.Age}") { Foreground = Brushes.Gray });
        return line;
    }
}
