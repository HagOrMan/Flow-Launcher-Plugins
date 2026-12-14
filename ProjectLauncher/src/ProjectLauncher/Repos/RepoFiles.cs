using System.IO;
using System.Text.RegularExpressions;

namespace ProjectLauncher.Repos;

/// <summary>Facts read straight from a repo's .git files, without starting git.</summary>
static class RepoFiles
{
    /// <summary>
    /// The checkout's own git dir and the repo's common one. They differ only in a linked worktree,
    /// whose own dir holds per-worktree files (HEAD, FETCH_HEAD) while config, refs and stashes
    /// live in the common one. Null if there is no readable .git.
    /// </summary>
    static (string Own, string Common)? GitDirs(string path)
    {
        var dotGit = Path.Combine(path, ".git");
        if (Directory.Exists(dotGit))
            return (dotGit, dotGit);
        if (FirstLine(dotGit) is not { } first || !first.StartsWith("gitdir:"))
            return null;
        // Path.Combine returns the second path alone when it is absolute.
        var own = Path.GetFullPath(Path.Combine(path, first["gitdir:".Length..].Trim()));
        // A submodule's git dir has no commondir file: it is its own common dir.
        var common = FirstLine(Path.Combine(own, "commondir")) is { } relative
            ? Path.GetFullPath(Path.Combine(own, relative))
            : own;
        return (own, common);
    }

    /// <summary>False for a linked worktree or submodule, where .git is a file.</summary>
    public static bool IsMainCheckout(string path) => Directory.Exists(Path.Combine(path, ".git"));

    /// <summary>The checked-out branch, "detached @ hash", or null if it can't be read.</summary>
    public static string? HeadBranch(string path) => GitDirs(path) is { } dirs ? ReadHead(dirs.Own) : null;

    static string? ReadHead(string gitDir)
    {
        const string branchPrefix = "ref: refs/heads/";
        if (FirstLine(Path.Combine(gitDir, "HEAD")) is not { Length: > 0 } head)
            return null;
        if (head.StartsWith(branchPrefix))
            return head[branchPrefix.Length..];
        return $"detached @ {head[..Math.Min(7, head.Length)]}";
    }

    /// <summary>
    /// The repo's linked worktrees, by name. Exists is false for one whose folder was deleted without
    /// `git worktree remove`.
    /// </summary>
    public static List<(string Path, string? Branch, bool Exists)> LinkedWorktrees(string path)
    {
        var trees = new List<(string Path, string? Branch, bool Exists)>();
        if (GitDirs(path) is not { } dirs)
            return trees;
        foreach (var admin in Folders(Path.Combine(dirs.Common, "worktrees")))
        {
            // Holds "<worktree>/.git", relative to this folder if worktree.useRelativePaths is set.
            if (FirstLine(Path.Combine(admin, "gitdir")) is not { Length: > 0 } dotGit
                || Path.GetDirectoryName(Path.GetFullPath(Path.Combine(admin, dotGit))) is not { } tree)
                continue;
            trees.Add((tree, ReadHead(admin), Directory.Exists(tree)));
        }
        return trees;
    }

    static string[] Folders(string path)
    {
        try
        {
            return Directory.Exists(path)
                ? Directory.GetDirectories(path).Order(StringComparer.OrdinalIgnoreCase).ToArray()
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The browser URL of the origin remote, or null if there isn't one.</summary>
    public static string? RemoteWebUrl(string path)
    {
        if (GitDirs(path) is not { } dirs)
            return null;
        var url = OriginUrl(Path.Combine(dirs.Common, "config"));
        if (url is null)
            return null;

        // git@github.com:user/repo.git and ssh://git@github.com[:22]/user/repo.git
        var ssh = Regex.Match(url, @"^(?:ssh://)?[^@/\s]+@([^:/\s]+)(?::\d+)?[:/](.+)$");
        if (ssh.Success)
            url = $"https://{ssh.Groups[1].Value}/{ssh.Groups[2].Value}";
        else if (!url.StartsWith("http://") && !url.StartsWith("https://"))
            return null;
        // https://user:token@host/... -> drop credentials before showing or opening.
        url = Regex.Replace(url, "^(https?://)[^@/]+@", "$1").TrimEnd('/');
        return url.EndsWith(".git") ? url[..^4] : url;
    }

    static string? OriginUrl(string configFile)
    {
        var inOrigin = false;
        foreach (var raw in Lines(configFile))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
                inOrigin = line.StartsWith("[remote \"origin\"]");
            else if (inOrigin && Regex.Match(line, @"^url\s*=\s*(.+)$", RegexOptions.IgnoreCase) is { Success: true } m)
                return m.Groups[1].Value.Trim().Trim('"');
        }
        return null;
    }

    public static int StashCount(string path) =>
        GitDirs(path) is { } dirs
            ? Lines(Path.Combine(dirs.Common, "logs", "refs", "stash")).Count(line => line.Length > 0)
            : 0;

    /// <summary>When this checkout last fetched (UTC), or null if it never has.</summary>
    public static DateTime? LastFetch(string path)
    {
        if (GitDirs(path) is not { } dirs)
            return null;
        return new[] { dirs.Own, dirs.Common }
            .Select(dir => new FileInfo(Path.Combine(dir, "FETCH_HEAD")))
            .Where(file => file.Exists)
            .Select(file => (DateTime?)file.LastWriteTimeUtc)
            .Max();
    }

    /// <summary>The patterns in .worktreeinclude: ignored files that `wt` copies into a new worktree.</summary>
    public static List<string> WorktreeIncludes(string path) =>
        Lines(Path.Combine(path, ".worktreeinclude")).Where(line => line.Length > 0 && !line.StartsWith('#')).ToList();

    static string? FirstLine(string file) => Lines(file).FirstOrDefault()?.Trim();

    static string[] Lines(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllLines(file) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
