using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace ProjectLauncher.Repos;

/// <summary>Read-only git queries. Each starts a git process with no window, so never call these on the UI thread.</summary>
static class Git
{
    static readonly TimeSpan MaxRunTime = TimeSpan.FromSeconds(3);

    /// <summary>Branch, sync state and changed files; null if git fails, times out or is missing.</summary>
    public static async Task<RepoStatus?> StatusAsync(string path, CancellationToken token)
    {
        // -z keeps paths with spaces or non-ASCII characters unquoted.
        var output = await RunAsync(path, token, "status", "--porcelain=v2", "--branch", "-z");
        return output is null ? null : RepoStatus.Parse(output);
    }

    /// <summary>
    /// Lines added and deleted per tracked file against HEAD; both are null for a binary file.
    /// Empty if git fails, as it does in a repo with no commits.
    /// </summary>
    public static async Task<Dictionary<string, LineCount>> LineCountsAsync(string path, CancellationToken token)
    {
        var counts = new Dictionary<string, LineCount>();
        var output = await RunAsync(path, token, "diff", "HEAD", "--numstat", "--no-renames", "-z");
        foreach (var line in (output ?? "").Split('\0'))
        {
            var parts = line.Split('\t', 3);
            if (parts.Length != 3)
                continue;
            counts[parts[2]] = int.TryParse(parts[0], out var added) && int.TryParse(parts[1], out var deleted)
                ? new LineCount(added, deleted)
                : new LineCount(null, null);
        }
        return counts;
    }

    /// <summary>HEAD's commit, or null if there is none.</summary>
    public static async Task<Commit?> LastCommitAsync(string path, CancellationToken token)
    {
        var output = await RunAsync(path, token, "log", "-1", "--format=%h%x1f%s%x1f%cr");
        var parts = (output ?? "").TrimEnd('\n').Split('\u001f');
        return parts.Length == 3 ? new Commit(parts[0], parts[1], parts[2]) : null;
    }

    /// <summary>Git's stdout, or null if it fails, times out or is missing. Cancelling kills git and throws.</summary>
    static async Task<string?> RunAsync(string path, CancellationToken token, params string[] args)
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
            string output;
            // Killing git closes its end of the pipe, which is what ends the read below.
            using (stop.Token.Register(() => Kill(process)))
            {
                output = await process.StandardOutput.ReadToEndAsync();
                await process.WaitForExitAsync();
            }
            token.ThrowIfCancellationRequested();
            return process.ExitCode == 0 ? output : null;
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
