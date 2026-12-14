using System.IO;

namespace ProjectLauncher.Repos;

/// <summary>Shows untracked files as diffs in which every line is added, since git has nothing to compare them with.</summary>
static class NewFiles
{
    /// <summary>An untracked folder that should have been ignored can hold thousands of files.</summary>
    const int MaxFiles = 200;

    const int MaxBytesPerFile = 128 * 1024;

    const int MaxTotalBytes = 1024 * 1024;

    /// <summary>Where git looks for a NUL to decide that a file is binary.</summary>
    const int BinaryCheckBytes = 8000;

    public static RepoDiff Read(string repo, IReadOnlyList<string> paths, CancellationToken token)
    {
        var diffs = new List<FileDiff>();
        var total = 0;
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (diffs.Count >= MaxFiles || total >= MaxTotalBytes)
                return new RepoDiff(diffs, CutOff: true);
            // A git repo inside this one is listed as "dir/", without its files.
            if (path.EndsWith('/'))
                continue;
            diffs.Add(new FileDiff(path, ReadLines(Path.Combine(repo, path), out var size)));
            total += size;
        }
        return new RepoDiff(diffs, CutOff: false);
    }

    static List<DiffLine> ReadLines(string file, out int size)
    {
        size = 0;
        var lines = new List<DiffLine> { DiffLine.Create(DiffLineKind.Note, "New file, untracked") };
        string text;
        bool cutOff;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[Math.Min(stream.Length, MaxBytesPerFile)];
            size = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            cutOff = stream.Length > size;
            if (buffer.AsSpan(0, Math.Min(size, BinaryCheckBytes)).Contains((byte)0))
            {
                lines.Add(DiffLine.Create(DiffLineKind.Note, "Binary file"));
                return lines;
            }
            using var reader = new StreamReader(new MemoryStream(buffer, 0, size));
            text = reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lines.Add(DiffLine.Create(DiffLineKind.Note, $"Couldn't read it: {e.Message}"));
            return lines;
        }

        if (text.Length == 0)
        {
            lines.Add(DiffLine.Create(DiffLineKind.Note, "Empty file"));
            return lines;
        }
        var content = text.Split('\n');
        // A final newline ends the last line; it doesn't start another.
        var count = content[^1].Length == 0 ? content.Length - 1 : content.Length;
        var shown = Math.Min(count, RepoDiff.MaxLinesPerFile);
        lines.AddRange(content.Take(shown).Select(line => DiffLine.Create(DiffLineKind.Added, "+" + line)));
        if (cutOff)
            lines.Add(DiffLine.Create(DiffLineKind.Note, "… the rest of the file is not shown"));
        else if (count > shown)
            lines.Add(DiffLine.Create(DiffLineKind.Note, $"… {Phrase.Count(count - shown, "more line")}"));
        return lines;
    }
}
