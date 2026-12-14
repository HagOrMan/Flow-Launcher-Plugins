using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ProjectLauncher.Repos;

/// <summary>
/// The F1 preview of a repo: branch, change counts, line totals, last commit, changed files and their diff.
/// It shows whatever is cached at once, then loads the rest while it is on screen.
/// </summary>
sealed class RepoPanel : UserControl
{
    /// <summary>Holding an arrow key creates a panel per repo; only one the user stops on should run git.</summary>
    static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(120);

    /// <summary>The list isn't virtualized, so an enormous one would freeze Flow while it is laid out.</summary>
    const int MaxFiles = 200;

    /// <summary>Diff lines added at a time, as the user scrolls toward the end of what is there.</summary>
    const int DiffChunk = 200;

    /// <summary>How close to the end, in pixels, the next chunk is added.</summary>
    const double DiffMargin = 800;

    // Mid-tones, readable on both light and dark Flow themes.
    static readonly Brush Green = Solid(0x2E, 0xA0, 0x43);
    static readonly Brush Red = Solid(0xE5, 0x53, 0x4B);
    static readonly Brush Yellow = Solid(0xC6, 0x90, 0x26);
    static readonly Brush Blue = Solid(0x41, 0x84, 0xE4);

    static readonly Brush AddedTint = Solid(0x2E, 0xA0, 0x43, 0x30);
    static readonly Brush RemovedTint = Solid(0xE5, 0x53, 0x4B, 0x30);
    static readonly Brush HeadingTint = Solid(0x80, 0x80, 0x80, 0x30);

    static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    readonly Project _repo;
    readonly RepoCache _cache;
    readonly StackPanel _body = new() { Margin = new Thickness(16, 12, 16, 12) };
    readonly ScrollViewer _scroller;
    readonly Dictionary<string, FrameworkElement> _diffHeadings = [];
    CancellationTokenSource? _loading;
    RepoDiff? _diff;
    /// <summary>The part of the diff not on screen yet.</summary>
    IEnumerator<FrameworkElement>? _diffRows;

    public RepoPanel(Project repo, RepoCache cache)
    {
        _repo = repo;
        _cache = cache;
        Content = _scroller = new ScrollViewer
        {
            Content = _body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            // Clicking the pane must not take the keyboard away from Flow's search box.
            Focusable = false,
        };
        _scroller.ScrollChanged += (_, e) =>
        {
            // Adding rows changes the extent, which raises this again until the margin is filled.
            if (e.VerticalOffset + e.ViewportHeight + DiffMargin > e.ExtentHeight)
                AddDiffRows();
        };
        Render(loading: true);
        Loaded += async (_, _) => await LoadAsync();
        Unloaded += (_, _) => _loading?.Cancel();
    }

    async Task LoadAsync()
    {
        _loading?.Cancel();
        _loading = new CancellationTokenSource();
        var token = _loading.Token;
        try
        {
            await Task.Delay(SettleTime, token);
            await Task.Run(() => _cache.LoadDetailsAsync(_repo.Path, token), token);
            Render(loading: true);
            _diff = HasDiff(_cache.Get(_repo.Path)?.Status)
                ? await Task.Run(() => Git.DiffAsync(_repo.Path, token), token)
                : null;
            Render(loading: false);
        }
        catch (OperationCanceledException)
        {
            // The user moved on to another result.
        }
        catch (Exception e)
        {
            _body.Children.Add(Line(new Run($"Couldn't load git details: {e.Message}") { Foreground = Red }));
        }
    }

    void Render(bool loading)
    {
        _body.Children.Clear();
        _diffHeadings.Clear();
        _diffRows = null;
        var title = new TextBlock { Text = _repo.Title, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        title.SetResourceReference(StyleProperty, "PreviewItemTitleStyle");
        title.FontSize = 18;
        _body.Children.Add(title);

        var entry = _cache.Get(_repo.Path);
        if (entry?.Status is not { } status)
        {
            _body.Children.Add(Line(entry is null && loading ? "Loading git status…" : "git status failed"));
            _body.Children.Add(Line(_repo.Path, opacity: 0.6));
            return;
        }
        var details = _cache.GetDetails(_repo.Path);

        _body.Children.Add(BranchLine(status));
        _body.Children.Add(Tiles(status));
        if (status.Files.Count == 0)
            _body.Children.Add(Line(new Run("Working tree clean") { Foreground = Green }));
        if (details is not null)
            AddDetails(details, hasChanges: status.Files.Count > 0);
        else if (loading)
            _body.Children.Add(Line("Loading line counts and last commit…", opacity: 0.6));
        if (status.Files.Count == 0)
            return;

        // Conflicts first, untracked last; within each group the biggest diffs lead.
        var files = status.Files
            .Select(file => (file, lines: details?.Lines.GetValueOrDefault(file.Path)))
            .OrderBy(x => x.file.Kind)
            .ThenByDescending(x => (x.lines?.Added ?? 0) + (x.lines?.Deleted ?? 0))
            .ThenBy(x => x.file.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        AddFiles(files);
        if (HasDiff(status))
            AddDiff(files.Select(x => x.file.Path), loading);
    }

    /// <summary>Git has nothing to compare an untracked file with.</summary>
    static bool HasDiff(RepoStatus? status) => status?.Files.Any(f => f.Kind != ChangeKind.Untracked) == true;

    static TextBlock BranchLine(RepoStatus status)
    {
        var line = Line(new Run(status.Branch) { FontWeight = FontWeights.Bold });
        if (status.Upstream is not null)
            line.Inlines.Add(new Run($" → {status.Upstream}"));
        line.Inlines.Add(new Run("   "));

        if (status.Upstream is null)
            line.Inlines.Add(new Run("no upstream") { Foreground = Yellow });
        else if (status.Sync is null)
            line.Inlines.Add(new Run("upstream gone") { Foreground = Yellow });
        else if (status.Sync is { Ahead: 0, Behind: 0 })
            line.Inlines.Add(new Run("in sync") { Foreground = Green });
        if (status.Sync is { Ahead: > 0 })
            line.Inlines.Add(new Run($"↑{status.Sync.Ahead} ") { Foreground = Green, FontWeight = FontWeights.Bold });
        if (status.Sync is { Behind: > 0 })
            line.Inlines.Add(new Run($"↓{status.Sync.Behind}") { Foreground = Yellow, FontWeight = FontWeights.Bold });
        return line;
    }

    static UniformGrid Tiles(RepoStatus status)
    {
        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 8, -3, 8) };
        // A file with both staged and unstaged edits counts toward both.
        AddTile(status.Files.Count(f => f.Staged), "staged", Green);
        AddTile(status.Files.Count(f => f.Modified), "modified", Yellow);
        AddTile(status.Files.Count(f => f.Kind == ChangeKind.Untracked), "untracked", Blue);
        var conflicted = status.Files.Count(f => f.Kind == ChangeKind.Conflicted);
        if (conflicted > 0)
            AddTile(conflicted, "conflicted", Red);
        return tiles;

        void AddTile(int count, string label, Brush color)
        {
            var number = Line(new Run(count.ToString()) { FontWeight = FontWeights.Bold });
            number.FontSize = 20;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            if (count > 0)
                number.Foreground = color;
            var caption = Line(label, opacity: 0.7);
            caption.FontSize = 11;
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            var content = new StackPanel();
            content.Children.Add(number);
            content.Children.Add(caption);
            tiles.Children.Add(new Border
            {
                Margin = new Thickness(3, 0, 3, 0),
                Padding = new Thickness(4, 6, 4, 6),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = count > 0 ? color : Brushes.Gray,
                Opacity = count > 0 ? 1 : 0.5,
                Child = content,
            });
        }
    }

    void AddDetails(RepoDetails details, bool hasChanges)
    {
        var added = details.Lines.Values.Sum(n => n.Added ?? 0);
        var deleted = details.Lines.Values.Sum(n => n.Deleted ?? 0);
        // The cached counts can be from before a commit that the newer status already reflects.
        if (hasChanges && added + deleted > 0)
        {
            _body.Children.Add(Line(
                new Run($"+{added}") { Foreground = Green, FontWeight = FontWeights.Bold },
                new Run($" −{deleted}") { Foreground = Red, FontWeight = FontWeights.Bold },
                new Run($" in {Phrase.Count(details.Lines.Count, "file")}")));
            var bar = new Grid { Height = 5, Margin = new Thickness(0, 2, 0, 6) };
            AddBarPart(bar, added, Green);
            AddBarPart(bar, deleted, Red);
            _body.Children.Add(bar);
        }

        _body.Children.Add(details.LastCommit is { } commit
            ? Line(new Run(commit.Hash) { Foreground = Yellow, FontFamily = Mono }, new Run($"  {commit.Subject}"))
            : Line("No commits yet"));

        var facts = new List<string>();
        if (details.LastCommit is not null)
            facts.Add($"committed {details.LastCommit.Age}");
        facts.Add(details.Fetched is { } fetched ? $"fetched {Phrase.Ago(DateTime.UtcNow - fetched)}" : "never fetched");
        if (details.Stashes > 0)
            facts.Add(Phrase.Count(details.Stashes, "stash", "stashes"));
        _body.Children.Add(Line(string.Join(" • ", facts), opacity: 0.7));
    }

    static void AddBarPart(Grid bar, int lines, Brush color)
    {
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(lines, GridUnitType.Star) });
        var part = new Border { Background = color };
        Grid.SetColumn(part, bar.ColumnDefinitions.Count - 1);
        bar.Children.Add(part);
    }

    void AddFiles(List<(FileChange File, LineCount? Lines)> files)
    {
        AddSeparator();
        var withDiff = (_diff?.Files ?? []).Select(f => f.Path).ToHashSet();
        foreach (var (file, lines) in files.Take(MaxFiles))
        {
            var row = FileRow(file, lines);
            if (withDiff.Contains(file.Path))
            {
                // Without a background only the text itself would be clickable.
                row.Background = Brushes.Transparent;
                row.Cursor = Cursors.Hand;
                row.MouseLeftButtonDown += (_, e) =>
                {
                    // Flow drags its window on any mouse press that reaches it.
                    e.Handled = true;
                    ScrollToDiff(file.Path);
                };
            }
            _body.Children.Add(row);
        }
        if (files.Count > MaxFiles)
            _body.Children.Add(Line($"… and {files.Count - MaxFiles} more", opacity: 0.6));
    }

    void AddSeparator() =>
        _body.Children.Add(new Border { Height = 1, Background = Brushes.Gray, Opacity = 0.4, Margin = new Thickness(0, 10, 0, 6) });

    void AddDiff(IEnumerable<string> fileOrder, bool loading)
    {
        AddSeparator();
        if (_diff is null)
        {
            _body.Children.Add(Line(loading ? "Loading diff…" : "No diff available", opacity: 0.6));
            return;
        }
        // A file staged as deleted and then recreated is in the status twice.
        var order = fileOrder.Distinct().Select((path, index) => (path, index)).ToDictionary(x => x.path, x => x.index);
        _diffRows = DiffRows(_diff, order).GetEnumerator();
        AddDiffRows();
    }

    /// <summary>Adds the next chunk of the diff below what is there; false if there was nothing left.</summary>
    bool AddDiffRows()
    {
        var added = 0;
        while (added < DiffChunk && _diffRows?.MoveNext() == true)
        {
            _body.Children.Add(_diffRows.Current);
            added++;
        }
        return added > 0;
    }

    /// <summary>The whole diff, one element per line, with files in the same order as the list above it.</summary>
    IEnumerable<FrameworkElement> DiffRows(RepoDiff diff, Dictionary<string, int> order)
    {
        foreach (var file in diff.Files.OrderBy(f => order.GetValueOrDefault(f.Path, int.MaxValue)))
        {
            var heading = Line(new Run(file.Path) { FontWeight = FontWeights.Bold });
            heading.Background = HeadingTint;
            heading.Margin = new Thickness(0, 10, 0, 2);
            heading.Padding = new Thickness(6, 3, 6, 3);
            _diffHeadings[file.Path] = heading;
            yield return heading;
            foreach (var line in file.Lines)
                yield return DiffRow(line);
        }
        if (diff.CutOff)
            yield return Line("The rest of the diff is too large to show", opacity: 0.6);
    }

    static TextBlock DiffRow(DiffLine line)
    {
        var row = Line(line.Text);
        row.FontFamily = Mono;
        row.FontSize = 12;
        row.LineHeight = 16;
        row.Margin = default;
        row.Padding = new Thickness(6, 0, 6, 0);
        switch (line.Kind)
        {
            case DiffLineKind.Added:
                row.Background = AddedTint;
                break;
            case DiffLineKind.Removed:
                row.Background = RemovedTint;
                break;
            case DiffLineKind.Hunk:
                row.Foreground = Blue;
                row.Margin = new Thickness(0, 4, 0, 0);
                break;
            case DiffLineKind.Note:
                row.FontStyle = FontStyles.Italic;
                break;
        }
        return row;
    }

    void ScrollToDiff(string path)
    {
        while (!_diffHeadings.ContainsKey(path) && AddDiffRows())
        {
        }
        if (!_diffHeadings.TryGetValue(path, out var heading))
            return;
        // Enough below the heading that it can reach the top of the pane.
        AddDiffRows();
        _scroller.UpdateLayout();
        _scroller.ScrollToVerticalOffset(heading.TranslatePoint(default, _body).Y);
    }

    static DockPanel FileRow(FileChange file, LineCount? lines)
    {
        var code = Line();
        code.FontFamily = Mono;
        code.Width = 26;
        code.Margin = default;
        if (file.Kind == ChangeKind.Tracked)
        {
            code.Inlines.Add(new Run(file.Code[..1]) { Foreground = file.Staged ? Green : Brushes.Gray });
            code.Inlines.Add(new Run(file.Code[1..]) { Foreground = file.Modified ? Red : Brushes.Gray });
        }
        else
        {
            code.Inlines.Add(new Run(file.Code) { Foreground = file.Kind == ChangeKind.Conflicted ? Red : Blue });
        }

        var delta = Line();
        delta.Margin = new Thickness(8, 0, 0, 0);
        if (lines is { Added: null })
            delta.Inlines.Add(new Run("binary"));
        if (lines is { Added: > 0 })
            delta.Inlines.Add(new Run($"+{lines.Added}") { Foreground = Green });
        if (lines is { Deleted: > 0 })
            delta.Inlines.Add(new Run($" −{lines.Deleted}") { Foreground = Red });

        // File name before folder, so trimming a long path never hides the name. An untracked
        // folder is listed as "dir/", hence the TrimEnd.
        var slash = file.Path.TrimEnd('/').LastIndexOf('/');
        var name = Line(new Run(file.Path[(slash + 1)..]));
        if (slash >= 0)
            name.Inlines.Add(new Run($"  {file.Path[..slash]}") { Foreground = Brushes.Gray });
        name.Margin = default;
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = file.Path;

        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        DockPanel.SetDock(code, Dock.Left);
        DockPanel.SetDock(delta, Dock.Right);
        row.Children.Add(code);
        row.Children.Add(delta);
        row.Children.Add(name);
        return row;
    }

    static TextBlock Line(string text, double opacity = 1)
    {
        var line = Line(new Run(text));
        line.Opacity = opacity;
        return line;
    }

    /// <summary>Text styled by the current Flow theme; a theme without this style leaves the default one.</summary>
    static TextBlock Line(params Inline[] inlines)
    {
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap };
        line.SetResourceReference(StyleProperty, "PreviewItemSubTitleStyle");
        line.Inlines.AddRange(inlines);
        return line;
    }

    static Brush Solid(byte r, byte g, byte b, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, r, g, b));
        brush.Freeze();
        return brush;
    }
}
