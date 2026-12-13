using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Flow.Launcher.Plugin;

namespace SpotifyPlayer.Preview;

/// <summary>Small builders for the code-only WPF panels (no XAML, so nothing to keep in sync).</summary>
static class Ui
{
    /// <summary>Windows 11 icon font, with the Windows 10 one as fallback.</summary>
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public const string GlyphPlay = "";
    public const string GlyphPause = "";
    public const string GlyphNext = "";
    public const string GlyphPrevious = "";
    public const string GlyphShuffle = "";
    public const string GlyphRepeatAll = "";
    public const string GlyphRepeatOne = "";
    public const string GlyphVolume = "";
    public const string GlyphQueue = "";

    public static readonly Brush Accent = Frozen(new SolidColorBrush(Color.FromRgb(0x1D, 0xB9, 0x54)));

    static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    /// <summary>
    /// Text styled by the current Flow theme where it defines these keys; a missing key
    /// leaves the default style, so this never throws on a theme without them.
    /// </summary>
    public static TextBlock Text(string text, bool title = false, double? size = null, double opacity = 1)
    {
        var tb = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity };
        tb.SetResourceReference(FrameworkElement.StyleProperty, title ? "PreviewItemTitleStyle" : "PreviewItemSubTitleStyle");
        if (size is { } s)
            tb.FontSize = s;
        return tb;
    }

    /// <summary>A flat clickable glyph. Returns focus to Flow's search box after a click.</summary>
    public static Border IconButton(IPublicAPI api, string glyph, string tooltip, double size, Func<Task> onClick)
    {
        var label = Text(glyph, size: size);
        label.FontFamily = IconFont;
        label.TextWrapping = TextWrapping.NoWrap;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;

        var border = new Border
        {
            Child = label,
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(size),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Opacity = 0.85,
        };
        border.MouseEnter += (_, _) => border.Opacity = 1;
        border.MouseLeave += (_, _) => border.Opacity = 0.85;
        border.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            await Safe(api, onClick);
            api.FocusQueryTextBox();
        };
        return border;
    }

    /// <summary>Runs a UI-triggered Spotify call; failures become a Flow notification, never a crash.</summary>
    public static async Task Safe(IPublicAPI api, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            api.ShowMsg("Spotify", Errors.Describe(e), Icons.Full(Icons.Warning));
            if (!Errors.IsExpected(e))
                api.LogException(nameof(SpotifyPlayer), "Preview action failed", e);
        }
    }

    public static async void LoadImage(IPublicAPI api, Image target, string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            target.Source = null;
            return;
        }
        target.Tag = url;
        try
        {
            var source = await api.LoadImageAsync(url, loadFullImage: true, cacheImage: true);
            // A newer track may have started loading while this one downloaded.
            if (Equals(target.Tag, url))
                target.Source = source;
        }
        catch (Exception)
        {
            // Missing cover art is cosmetic.
        }
    }
}
