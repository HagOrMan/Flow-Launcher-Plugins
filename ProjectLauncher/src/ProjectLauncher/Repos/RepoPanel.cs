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

    /// <summary>
    /// Diff lines added at a time, as the user scrolls toward the end of what is there. A file is
    /// always added whole, so a chunk can be larger.
    /// </summary>
    const int DiffChunk = 200;

    /// <summary>How close to the end, in pixels, the next chunk is added.</summary>
    const double DiffMargin = 800;

    /// <summary>How far down, in pixels, the button back to the top appears.</summary>
    const double TopButtonOffset = 100;

    // Mid-tones, readable on both light and dark Flow themes.
    static readonly Brush Green = Solid(0x2E, 0xA0, 0x43);
    static readonly Brush Red = Solid(0xE5, 0x53, 0x4B);
    static readonly Brush Yellow = Solid(0xC6, 0x90, 0x26);
    internal static readonly Brush Blue = Solid(0x41, 0x84, 0xE4);

    internal static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    readonly Project _repo;
    readonly RepoCache _cache;
    readonly StackPanel _body = new() { Margin = new Thickness(16, 12, 16, 12) };
    readonly ScrollViewer _scroller;
    readonly Border _topButton;
    readonly List<DiffSection> _sections = [];
    /// <summary>Files the user has closed; kept here because the sections are rebuilt on every render.</summary>
    readonly HashSet<string> _closed = [];
    CancellationTokenSource? _loading;
    RepoDiff? _diff;
    /// <summary>The part of the diff not on screen yet.</summary>
    IEnumerator<FrameworkElement>? _pending;

    public RepoPanel(Project repo, RepoCache cache)
    {
        _repo = repo;
        _cache = cache;
        _scroller = new ScrollViewer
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
                AddDiffChunk();
            foreach (var section in _sections)
                section.Stick(TopOf(section));
            _topButton!.Visibility = e.VerticalOffset > TopButtonOffset ? Visibility.Visible : Visibility.Collapsed;
        };
        _topButton = TopButton();
        Content = new Grid { Children = { _scroller, _topButton } };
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
            _diff = _cache.Get(_repo.Path)?.Status is { } status
                ? await Task.Run(() => LoadDiffAsync(status, token), token)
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

    /// <summary>Tracked changes followed by new files; null if there is nothing to show.</summary>
    async Task<RepoDiff?> LoadDiffAsync(RepoStatus status, CancellationToken token)
    {
        var hasTracked = status.Files.Any(f => f.Kind != ChangeKind.Untracked);
        var tracked = hasTracked
            ? await Git.DiffAsync(_repo.Path, token)
            : null;
        var added = status.Files.Any(f => f.Kind == ChangeKind.Untracked)
            ? NewFiles.Read(_repo.Path, await Git.UntrackedFilesAsync(_repo.Path, token), token)
            : null;
        var diff = new RepoDiff(
            [.. tracked?.Files ?? [], .. added?.Files ?? []],
            CutOff: tracked?.CutOff == true || added?.CutOff == true,
            Failed: hasTracked && tracked is null);
        return diff.Files.Count > 0 ? diff : null;
    }

    void Render(bool loading)
    {
        _body.Children.Clear();
        _sections.Clear();
        _pending = null;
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
        AddDiff(files.Select(x => x.file.Path), loading);
    }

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
        var listed = files.Select(f => f.File.Path).ToHashSet();
        var withDiff = (_diff?.Files ?? []).Select(f => ListedAs(f.Path, listed)).ToHashSet();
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
                    OpenDiff(file.Path);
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
        _pending = DiffParts(_diff, order).GetEnumerator();
        AddDiffChunk();
    }

    /// <summary>
    /// The entry of the file list that covers a file: its own, or that of an untracked folder it is in
    /// ("dir/"). Null if there is none.
    /// </summary>
    static string? ListedAs(string path, IReadOnlySet<string> listed)
    {
        if (listed.Contains(path))
            return path;
        for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
        {
            if (listed.Contains(path[..(slash + 1)]))
                return path[..(slash + 1)];
        }
        return null;
    }

    /// <summary>Adds the next files of the diff below what is there; false if there was nothing left.</summary>
    bool AddDiffChunk()
    {
        var added = 0;
        while (added < DiffChunk && _pending?.MoveNext() == true)
        {
            _body.Children.Add(_pending.Current);
            added++;
            if (_pending.Current is not DiffSection section)
                continue;
            _sections.Add(section);
            if (section.IsOpen)
                added += section.RowCount;
        }
        return added > 0;
    }

    /// <summary>A section per file, in the same order as the list above them, then a note if any are missing.</summary>
    IEnumerable<FrameworkElement> DiffParts(RepoDiff diff, Dictionary<string, int> order)
    {
        var listed = order.Keys.ToHashSet();
        foreach (var file in diff.Files.OrderBy(f => ListedAs(f.Path, listed) is { } entry ? order[entry] : int.MaxValue))
        {
            var section = new DiffSection(file, isOpen: !_closed.Contains(file.Path), ToggleSection);
            // Scrolling doesn't cover a section that is rebuilt or resized without the pane moving.
            section.SizeChanged += (_, _) => section.Stick(TopOf(section));
            yield return section;
        }
        if (diff.Failed)
            yield return Line("Git couldn't compare the tracked files with the last commit", opacity: 0.6);
        if (diff.CutOff)
            yield return Line("Some changes are too large to show", opacity: 0.6);
    }

    /// <summary>Where a section starts in the pane, negative if that is above the top edge.</summary>
    double TopOf(DiffSection section) => section.TranslatePoint(default, _scroller).Y;

    void ToggleSection(DiffSection section)
    {
        var startsAbove = TopOf(section) < 0;
        SetOpen(section, !section.IsOpen);
        // The rows that filled the pane are gone, so put the closed heading at the top with the next
        // file under it. Near the end of the diff the files before it fill the pane instead.
        if (startsAbove)
            ScrollTo(section);
    }

    void SetOpen(DiffSection section, bool open)
    {
        section.IsOpen = open;
        if (open)
            _closed.Remove(section.Path);
        else
            _closed.Add(section.Path);
    }

    /// <summary>Scrolls to the diff of an entry in the file list, or to the first one in it if it is a folder.</summary>
    void OpenDiff(string entry)
    {
        var listed = new HashSet<string> { entry };
        DiffSection? section;
        while ((section = _sections.Find(s => ListedAs(s.Path, listed) is not null)) is null && AddDiffChunk())
        {
        }
        if (section is null)
            return;
        SetOpen(section, true);
        ScrollTo(section);
    }

    void ScrollTo(DiffSection section)
    {
        // Enough below the heading that it can reach the top of the pane.
        AddDiffChunk();
        _scroller.UpdateLayout();
        _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + TopOf(section));
    }

    Border TopButton()
    {
        var button = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Background = Blue,
            // The right margin keeps it clear of the scroll bar.
            Margin = new Thickness(0, 0, 24, 12),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            Cursor = Cursors.Hand,
            ToolTip = "Back to top",
            Child = new TextBlock
            {
                Text = "↑",
                FontSize = 18,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _scroller.ScrollToTop();
        };
        // It lies over the scroll viewer rather than in it, so the wheel has to be passed on.
        button.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            _scroller.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
        };
        return button;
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

    internal static TextBlock Line(string text, double opacity = 1)
    {
        var line = Line(new Run(text));
        line.Opacity = opacity;
        return line;
    }

    /// <summary>Text styled by the current Flow theme; a theme without this style leaves the default one.</summary>
    internal static TextBlock Line(params Inline[] inlines)
    {
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap };
        line.SetResourceReference(StyleProperty, "PreviewItemSubTitleStyle");
        line.Inlines.AddRange(inlines);
        return line;
    }

    internal static Brush Solid(byte r, byte g, byte b, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, r, g, b));
        brush.Freeze();
        return brush;
    }
}
