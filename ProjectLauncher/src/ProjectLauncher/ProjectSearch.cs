using System.IO;
using System.Text.RegularExpressions;

namespace ProjectLauncher;

/// <summary>A folder offered as a result. Title is "Parent / Child" for a nested one.</summary>
sealed record Project(string Title, string Path, int Score);

/// <summary>
/// Project-folder search. A git repo is a project: it is offered as a result and never searched
/// inside. A top-level folder that is not a repo (e.g. worktrees) is a container, and its children
/// are offered as projects too. Repos in <see cref="DescendInto"/> are the exception: they are
/// offered themselves and their children are offered as well.
///
/// wt and site use the Python version, _shared/dirsearch.py; keep the rules and scores the same.
/// </summary>
static class ProjectSearch
{
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    static readonly string[] SearchRoots = [Path.Combine(Home, "GitHub")];

    /// <summary>Repos whose immediate subfolders are also projects.</summary>
    static readonly HashSet<string> DescendInto = new(StringComparer.OrdinalIgnoreCase) { "undergrad-course-work" };

    const int MaxResults = 50;

    /// <summary>Makes a top-level project outrank an equally good match nested inside a container.</summary>
    const int NestedPenalty = 50;

    const int DirectPathScore = 10000;

    // The default options skip hidden and system folders; only dot-folders are skipped here.
    static readonly EnumerationOptions AllFolders = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

    /// <summary>
    /// Projects matching <paramref name="search"/>, best first. An existing directory typed as the
    /// search comes first. An empty search lists the top-level folders alphabetically.
    /// </summary>
    public static List<Project> Search(string search)
    {
        search = search.Trim();
        if (search.Length == 0)
        {
            return SearchRoots
                .SelectMany(Subfolders)
                .Select(path => new Project(Path.GetFileName(path), path, 0))
                .OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return Matches(search).Take(MaxResults).ToList();
    }

    /// <summary>
    /// Like <see cref="Search"/>, but git repos only. An empty search lists every repo, nested ones
    /// included, alphabetically.
    /// </summary>
    public static List<Project> SearchRepos(string search)
    {
        search = search.Trim();
        if (search.Length > 0)
            return Matches(search).Where(p => IsRepo(p.Path)).Take(MaxResults).ToList();
        return SearchRoots
            .SelectMany(root => Candidates(root, search))
            .Where(p => IsRepo(p.Path))
            .Select(p => p with { Score = 0 })
            .OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Every project matching a non-empty search, best first.</summary>
    static IEnumerable<Project> Matches(string search)
    {
        var matches = SearchRoots
            .SelectMany(root => Candidates(root, search))
            .OrderByDescending(p => p.Score)
            .ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase);

        var direct = AsDirectory(search);
        IEnumerable<Project> found = direct is null
            ? matches
            : matches.Prepend(new Project(Path.GetFileName(direct) is { Length: > 0 } name ? name : direct, direct, DirectPathScore));

        return found.DistinctBy(p => p.Path, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Projects under root whose name matches, unordered. An empty search matches every name.</summary>
    static IEnumerable<Project> Candidates(string root, string search)
    {
        foreach (var path in Subfolders(root))
        {
            var name = Path.GetFileName(path);
            if (MatchScore(search, name) is > 0 and var score)
                yield return new Project(name, path, score);

            if (!DescendInto.Contains(name) && IsRepo(path))
                continue;
            foreach (var childPath in Subfolders(path))
            {
                var child = Path.GetFileName(childPath);
                if (MatchScore(search, child) is > 0 and var childScore)
                    yield return new Project($"{name} / {child}", childPath, childScore - NestedPenalty);
            }
        }
    }

    /// <summary>Full paths of the non-hidden folders in <paramref name="path"/>; none if it can't be read.</summary>
    static List<string> Subfolders(string path)
    {
        try
        {
            return Directory.EnumerateDirectories(path, "*", AllFolders)
                .Where(p => !Path.GetFileName(p).StartsWith('.'))
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>.git is a folder in a normal clone and a file in a worktree or submodule.</summary>
    static bool IsRepo(string path) => Path.Exists(Path.Combine(path, ".git"));

    /// <summary>
    /// A score above 0 if <paramref name="name"/> matches (case-insensitive), else 0. Substring
    /// matches rank above subsequence ("fuzzy") ones; earlier and tighter matches rank higher.
    /// </summary>
    static int MatchScore(string search, string name)
    {
        var q = search.ToLowerInvariant();
        var n = name.ToLowerInvariant();
        if (n == q)
            return 1000;
        var index = n.IndexOf(q, StringComparison.Ordinal);
        if (index == 0)
            return 900 - n.Length;
        if (index > 0)
            return 700 - index - n.Length;

        var first = -1;
        var next = 0;
        foreach (var ch in q)
        {
            var at = n.IndexOf(ch, next);
            if (at < 0)
                return 0;
            if (first < 0)
                first = at;
            next = at + 1;
        }
        return Math.Max(1, 400 - (next - first) - first);
    }

    /// <summary>The normalized path if <paramref name="text"/> is an existing absolute or ~ directory, else null.</summary>
    static string? AsDirectory(string text)
    {
        text = text.Trim('"', '\'');
        if (text == "~" || text.StartsWith("~/") || text.StartsWith(@"~\"))
            text = Home + text[1..];
        text = Environment.ExpandEnvironmentVariables(text);
        text = Regex.Replace(text, @"\$(?:\{(\w+)\}|(\w+))",
            m => Environment.GetEnvironmentVariable(m.Groups[1].Value + m.Groups[2].Value) ?? m.Value);

        // Anything relative, such as a bare "foo", would resolve against Flow's own folder.
        if (!Path.IsPathFullyQualified(text) || !Directory.Exists(text))
            return null;
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(text));
    }
}
