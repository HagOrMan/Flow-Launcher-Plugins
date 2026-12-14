using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using static ProjectLauncher.Repos.RepoPanel;

namespace ProjectLauncher.Repos;

/// <summary>
/// One file's diff in the preview: a heading that opens and closes it, and a row per line. The heading
/// can stick to the top of the pane while the rows scroll under it.
/// </summary>
sealed class DiffSection : StackPanel
{
    static readonly Brush AddedTint = Solid(0x2E, 0xA0, 0x43, 0x30);
    static readonly Brush RemovedTint = Solid(0xE5, 0x53, 0x4B, 0x30);
    static readonly Brush HeadingTint = Solid(0x80, 0x80, 0x80, 0x30);

    /// <summary>Larger than any section, so a clip only cuts at the top and survives the pane being resized.</summary>
    const double Unbounded = 1_000_000;

    readonly TextBlock _heading;
    readonly Run _arrow = new();
    readonly TranslateTransform _shift = new();
    readonly StackPanel _rows = new() { Margin = new Thickness(0, 2, 0, 0) };

    public DiffSection(FileDiff file, bool isOpen, Action<DiffSection> onHeadingClick)
    {
        Path = file.Path;
        Margin = new Thickness(0, 10, 0, 0);
        _heading = Line(_arrow, new Run(file.Path) { FontWeight = FontWeights.Bold });
        _heading.Background = HeadingTint;
        _heading.Margin = default;
        _heading.Padding = new Thickness(6, 3, 6, 3);
        _heading.Cursor = Cursors.Hand;
        _heading.RenderTransform = _shift;
        _heading.MouseLeftButtonDown += (_, e) =>
        {
            // Flow drags its window on any mouse press that reaches it.
            e.Handled = true;
            onHeadingClick(this);
        };
        foreach (var line in file.Lines)
            _rows.Children.Add(Row(line));
        Children.Add(_heading);
        Children.Add(_rows);
        IsOpen = isOpen;
    }

    public string Path { get; }

    public int RowCount => _rows.Children.Count;

    public bool IsOpen
    {
        get => _rows.Visibility == Visibility.Visible;
        set
        {
            _rows.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            _arrow.Text = value ? "▾ " : "▸ ";
        }
    }

    /// <summary>
    /// Keeps the heading in view while any of the section is. Top is the section's position in the pane,
    /// negative once it has scrolled past the top edge.
    /// </summary>
    public void Stick(double top)
    {
        // Stopping at the section's end lets the next heading push this one out.
        var shift = Math.Clamp(-top, 0, Math.Max(0, ActualHeight - _heading.ActualHeight));
        if (shift == _shift.Y)
            return;
        _shift.Y = shift;
        // The heading is see-through, as the theme's background colour isn't known, so the rows
        // under it are cut away instead of covered.
        _rows.Clip = shift == 0 ? null : new RectangleGeometry(new Rect(0, shift, Unbounded, Unbounded));
    }

    static TextBlock Row(DiffLine line)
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
}
