using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace ProjectLauncher.Repos;

/// <summary>Read-only git queries. Each starts a git process with no window, so never call these on the UI thread.</summary>
static class Git
{
    static readonly TimeSpan MaxRunTime = TimeSpan.FromSeconds(3);

    /// <summary>Several thousand lines; a diff past this is cut off rather than held in Flow's memory.</summary>
    const int MaxDiffChars = 300_000;

    /// <summary>Branch, sync state and changed files; null if git fails, times out or is missing.</summary>
    public static async Task<RepoStatus?> StatusAsync(string path, CancellationToken token)
    {
        // -z keeps paths with spaces or non-ASCII characters unquoted.
        var output = await RunAsync(path, token, ["status", "--porcelain=v2", "--branch", "-z"]);
        return output is null ? null : RepoStatus.Parse(output);
    }

    /// <summary>
    /// Lines added and deleted per tracked file against HEAD; both are null for a binary file.
    /// Empty if git fails, as it does in a repo with no commits.
    /// </summary>
    public static async Task<Dictionary<string, LineCount>> LineCountsAsync(string path, CancellationToken token)
    {
        var counts = new Dictionary<string, LineCount>();
        var output = await RunAsync(path, token, ["diff", "HEAD", "--numstat", "-M", "-z"]);
        var entries = (output ?? "").Split('\0');
        for (var i = 0; i < entries.Length; i++)
        {
            var parts = entries[i].Split('\t', 3);
            if (parts.Length != 3)
                continue;
            var file = parts[2];
            // With -z a rename leaves the path empty and puts the old and new ones in the next two entries.
            if (file.Length == 0 && i + 2 < entries.Length)
            {
                file = entries[i + 2];
                i += 2;
            }
            counts[file] = int.TryParse(parts[0], out var added) && int.TryParse(parts[1], out var deleted)
                ? new LineCount(added, deleted)
                : new LineCount(null, null);
        }
        return counts;
    }

    /// <summary>
    /// Staged and unstaged changes to tracked files against HEAD; null if git fails, as it does in a
    /// repo with no commits.
    /// </summary>
    public static async Task<RepoDiff?> DiffAsync(string path, CancellationToken token)
    {
        // The options override any diff settings in the user's git config that would change the format.
        var output = await RunAsync(path, token,
            ["-c", "core.quotePath=false", "diff", "HEAD", "-M", "--no-color", "--no-ext-diff", "--no-textconv",
                "--src-prefix=a/", "--dst-prefix=b/"],
            MaxDiffChars);
        if (output is null)
            return null;
        var cutOff = output.Length >= MaxDiffChars;
        // The last line of a cut-off diff is most likely incomplete.
        return RepoDiff.Parse(cutOff ? output[..(output.LastIndexOf('\n') + 1)] : output, cutOff);
    }

    /// <summary>
    /// Every untracked file that isn't ignored, including those in untracked folders, which the status
    /// lists as one entry. Empty if git fails.
    /// </summary>
    public static async Task<IReadOnlyList<string>> UntrackedFilesAsync(string path, CancellationToken token)
    {
        var output = await RunAsync(path, token, ["ls-files", "--others", "--exclude-standard", "-z"]);
        return (output ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>HEAD's commit, or null if there is none.</summary>
    public static async Task<Commit?> LastCommitAsync(string path, CancellationToken token)
    {
        var output = await RunAsync(path, token, ["log", "-1", "--format=%h%x1f%s%x1f%cr"]);
        var parts = (output ?? "").TrimEnd('\n').Split('\u001f');
        return parts.Length == 3 ? new Commit(parts[0], parts[1], parts[2]) : null;
    }

    /// <summary>
    /// The remote's default branch as of the last fetch, e.g. "origin/main", or null if there is none.
    /// Finds the same one as the `wt` function in worktrees.bashrc.
    /// </summary>
    public static async Task<string?> DefaultBranchAsync(string path, CancellationToken token)
    {
        var head = await RunAsync(path, token, ["symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD"]);
        if (head?.Trim() is { Length: > 0 } branch)
            return branch;
        foreach (var candidate in new[] { "origin/main", "origin/master" })
        {
            if (await RunAsync(path, token, ["rev-parse", "--verify", "--quiet", candidate]) is not null)
                return candidate;
        }
        return null;
    }

    public static async Task<bool> BranchExistsAsync(string path, string branch, CancellationToken token) =>
        await RunAsync(path, token, ["show-ref", "--verify", "--quiet", $"refs/heads/{branch}"]) is not null;

    /// <summary>How HEAD compares with the remote's default branch; null if there is none or git fails.</summary>
    public static async Task<BranchGap?> GapAsync(string path, CancellationToken token)
    {
        if (await DefaultBranchAsync(path, token) is not { } main)
            return null;
        var output = await RunAsync(path, token, ["rev-list", "--left-right", "--count", $"{main}...HEAD"]);
        var counts = (output ?? "").Trim().Split('\t');
        return counts.Length == 2 && int.TryParse(counts[0], out var behind) && int.TryParse(counts[1], out var ahead)
            ? new BranchGap(main, ahead, behind)
            : null;
    }

    /// <summary>
    /// Git's stdout, or null if it fails, times out or is missing. Cancelling kills git and throws.
    /// Git is also stopped once it has written maxChars, and what it wrote so far is returned.
    /// </summary>
    static async Task<string?> RunAsync(string path, CancellationToken token, string[] args, int maxChars = int.MaxValue)
    {
        token.ThrowIfCancellationRequested();
        // --no-optional-locks: don't take index.lock, so this never races a commit running in a
        // terminal at the same moment.
        string[] allArgs = ["--no-optional-locks", "-C", path, .. args];
        var info = new ProcessStartInfo("git", allArgs)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
        };

        Process? process;
        try
        {
            process = Process.Start(info);
        }
        catch (Win32Exception)
        {
            return null;
        }
        if (process is null)
            return null;

        using (process)
        using (var stop = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            stop.CancelAfter(MaxRunTime);
            var output = new StringBuilder();
            // Killing git closes its end of the pipe, which is what ends the read below.
            using (stop.Token.Register(() => Kill(process)))
            {
                var buffer = new char[8192];
                int read;
                while (output.Length < maxChars && (read = await process.StandardOutput.ReadAsync(buffer)) > 0)
                    output.Append(buffer, 0, read);
                if (output.Length >= maxChars)
                    Kill(process);
                await process.WaitForExitAsync();
            }
            token.ThrowIfCancellationRequested();
            return process.ExitCode == 0 || output.Length >= maxChars ? output.ToString() : null;
        }
    }

    static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // It exited in the meantime.
        }
    }
}
