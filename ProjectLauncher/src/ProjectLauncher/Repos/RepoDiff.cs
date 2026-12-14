namespace ProjectLauncher.Repos;

enum DiffLineKind
{
    Hunk,
    Added,
    Removed,
    Context,
    Note,
}

/// <summary>Text keeps git's leading "+", "-" or space.</summary>
readonly record struct DiffLine(DiffLineKind Kind, string Text)
{
    /// <summary>Minified files can have a single line of a megabyte, which WPF is very slow to wrap.</summary>
    const int MaxLength = 400;

    public static DiffLine Create(DiffLineKind kind, string text)
    {
        text = text.TrimEnd('\r');
        if (text.Length > MaxLength)
            text = text[..MaxLength] + "…";
        return new DiffLine(kind, text.Replace("\t", "    "));
    }
}

/// <summary>Path is the new one for a rename, matching <see cref="FileChange.Path"/>.</summary>
sealed record FileDiff(string Path, IReadOnlyList<DiffLine> Lines);

/// <summary>CutOff means the diff was too large and some files are missing; Failed, that git couldn't compare the tracked ones.</summary>
sealed record RepoDiff(IReadOnlyList<FileDiff> Files, bool CutOff, bool Failed = false)
{
    /// <summary>Keeps one generated file or lockfile from burying the rest.</summary>
    public const int MaxLinesPerFile = 400;

    /// <summary>Parses `git diff` output with a/ and b/ prefixes.</summary>
    public static RepoDiff Parse(string output, bool cutOff)
    {
        var files = new List<FileDiff>();
        var lines = new List<DiffLine>();
        string? path = null;
        var hidden = 0;
        var inHunk = false;

        foreach (var line in output.Split('\n'))
        {
            if (After(line, "diff --git ") is { } names)
            {
                EndFile();
                // "a/X b/X". X may contain " b/", so take it by length. A rename, where the two
                // differ, is corrected by its "rename to" line.
                path = names[^((names.Length - 5) / 2)..];
            }
            else if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                inHunk = true;
                Add(DiffLineKind.Hunk, line);
            }
            else if (inHunk)
            {
                // Checked before the headers: removing the line "-- x" shows up as "--- x".
                if (line.StartsWith('+'))
                    Add(DiffLineKind.Added, line);
                else if (line.StartsWith('-'))
                    Add(DiffLineKind.Removed, line);
                else if (line.StartsWith(' '))
                    Add(DiffLineKind.Context, line);
                else if (line.StartsWith('\\'))
                    Add(DiffLineKind.Note, line[1..].Trim());
            }
            else if (After(line, "rename to ") is { } newPath)
                path = newPath;
            else if (After(line, "rename from ") is { } oldPath)
                Add(DiffLineKind.Note, $"Renamed from {oldPath}");
            else if (After(line, "new file mode ") is not null)
                Add(DiffLineKind.Note, "New file");
            else if (After(line, "deleted file mode ") is not null)
                Add(DiffLineKind.Note, "Deleted file");
            else if (After(line, "Binary files ") is not null)
                Add(DiffLineKind.Note, "Binary file");
        }
        EndFile();
        return new RepoDiff(files, cutOff);

        void Add(DiffLineKind kind, string text)
        {
            if (lines.Count >= MaxLinesPerFile)
            {
                hidden++;
                return;
            }
            lines.Add(DiffLine.Create(kind, text));
        }

        void EndFile()
        {
            if (path is not null)
            {
                if (hidden > 0)
                    lines.Add(new DiffLine(DiffLineKind.Note, $"… {Phrase.Count(hidden, "more line")}"));
                files.Add(new FileDiff(path, lines));
            }
            lines = [];
            path = null;
            hidden = 0;
            inHunk = false;
        }
    }

    static string? After(string line, string prefix) =>
        line.StartsWith(prefix, StringComparison.Ordinal) ? line[prefix.Length..] : null;
}
