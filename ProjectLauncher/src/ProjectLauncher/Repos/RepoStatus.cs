using System.Text.RegularExpressions;

namespace ProjectLauncher.Repos;

/// <summary>In the order the preview lists them.</summary>
enum ChangeKind
{
    Conflicted,
    Tracked,
    Untracked,
}

/// <summary>Code is porcelain's two-letter staged/worktree code, with "." for unchanged ("??" if untracked).</summary>
sealed record FileChange(ChangeKind Kind, string Code, string Path)
{
    public bool Staged => Kind == ChangeKind.Tracked && Code[0] != '.';
    public bool Modified => Kind == ChangeKind.Tracked && Code[1] != '.';
}

sealed record SyncState(int Ahead, int Behind);

/// <summary>HEAD's commits that Main, the remote's default branch, doesn't have (Ahead), and the reverse (Behind).</summary>
sealed record BranchGap(string Main, int Ahead, int Behind);

sealed record LineCount(int? Added, int? Deleted);

sealed record Commit(string Hash, string Subject, string Age);

/// <summary>What the preview shows beyond the status. Fetched is UTC, and null if the repo has never fetched.</summary>
sealed record RepoDetails(Dictionary<string, LineCount> Lines, Commit? LastCommit, DateTime? Fetched, int Stashes);

/// <summary>Upstream is null without one; Sync is null when there is no upstream or it is gone.</summary>
sealed record RepoStatus(string Branch, string? Upstream, SyncState? Sync, IReadOnlyList<FileChange> Files)
{
    /// <summary>Has uncommitted changes, or commits its upstream doesn't have.</summary>
    public bool NeedsAttention => Files.Count > 0 || Sync is { Ahead: > 0 };

    /// <summary>"main ↑1 ↓2 • 3 uncommitted changes".</summary>
    public string Summary
    {
        get
        {
            var branch = Branch;
            if (Sync is { Ahead: > 0 })
                branch += $" ↑{Sync.Ahead}";
            if (Sync is { Behind: > 0 })
                branch += $" ↓{Sync.Behind}";
            var changes = Files.Count == 0 ? "clean" : Phrase.Count(Files.Count, "uncommitted change");
            return $"{branch} • {changes}";
        }
    }

    /// <summary>Parses `git status --porcelain=v2 --branch -z`.</summary>
    public static RepoStatus Parse(string output)
    {
        string? head = null, oid = null, upstream = null;
        SyncState? sync = null;
        var files = new List<FileChange>();

        var entries = output.Split('\0');
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (entry.Length == 0)
                continue;
            switch (entry[0])
            {
                case '#':
                    var header = entry.Split(' ', 3);
                    if (header.Length < 3)
                        break;
                    if (header[1] == "branch.head")
                        head = header[2];
                    else if (header[1] == "branch.oid")
                        oid = header[2];
                    else if (header[1] == "branch.upstream")
                        upstream = header[2];
                    else if (header[1] == "branch.ab" && Regex.Match(header[2], @"^\+(\d+) -(\d+)") is { Success: true } m)
                        sync = new SyncState(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
                    break;
                case '1':
                    AddFile(entry, 9, ChangeKind.Tracked);
                    break;
                case '2':
                    AddFile(entry, 10, ChangeKind.Tracked);
                    // With -z a rename's original path is the next entry, not a field of this one.
                    i++;
                    break;
                case 'u':
                    AddFile(entry, 11, ChangeKind.Conflicted);
                    break;
                case '?':
                    files.Add(new FileChange(ChangeKind.Untracked, "??", entry[2..]));
                    break;
            }
        }

        var shortOid = oid is { Length: > 7 } ? oid[..7] : "?";
        var branch = head == "(detached)" ? $"detached @ {shortOid}" : head ?? "?";
        return new RepoStatus(branch, upstream, sync, files);

        // The path is the last of fieldCount space-separated fields and may itself contain spaces.
        void AddFile(string line, int fieldCount, ChangeKind kind)
        {
            var fields = line.Split(' ', fieldCount);
            if (fields.Length == fieldCount && fields[1].Length == 2)
                files.Add(new FileChange(kind, fields[1], fields[^1]));
        }
    }
}

static class Phrase
{
    public static string Count(int n, string noun, string? plural = null) => n == 1 ? $"1 {noun}" : $"{n} {plural ?? noun + "s"}";

    public static string Ago(TimeSpan age) =>
        age.TotalDays >= 1 ? Count((int)age.TotalDays, "day") + " ago"
        : age.TotalHours >= 1 ? Count((int)age.TotalHours, "hour") + " ago"
        : age.TotalMinutes >= 1 ? Count((int)age.TotalMinutes, "minute") + " ago"
        : "just now";
}
