using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ProjectLauncher;

/// <summary>Colours and building blocks shared by the previews.</summary>
static class Ui
{
    // Mid-tones, readable on both light and dark Flow themes.
    public static readonly Brush Green = Solid(0x2E, 0xA0, 0x43);
    public static readonly Brush Red = Solid(0xE5, 0x53, 0x4B);
    public static readonly Brush Yellow = Solid(0xC6, 0x90, 0x26);
    public static readonly Brush Blue = Solid(0x41, 0x84, 0xE4);

    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas");

    public static Brush Solid(byte r, byte g, byte b, byte alpha = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, r, g, b));
        brush.Freeze();
        return brush;
    }

    public static TextBlock Title(string text)
    {
        var title = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
        title.SetResourceReference(FrameworkElement.StyleProperty, "PreviewItemTitleStyle");
        title.FontSize = 18;
        return title;
    }

    public static TextBlock Line(string text, double opacity = 1)
    {
        var line = Line(new Run(text));
        line.Opacity = opacity;
        return line;
    }

    /// <summary>Text styled by the current Flow theme; a theme without this style leaves the default one.</summary>
    public static TextBlock Line(params Inline[] inlines)
    {
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap };
        line.SetResourceReference(FrameworkElement.StyleProperty, "PreviewItemSubTitleStyle");
        line.Inlines.AddRange(inlines);
        return line;
    }

    /// <summary>A horizontal line between two parts of a preview.</summary>
    public static Border Divider() =>
        new() { Height = 1, Background = Brushes.Gray, Opacity = 0.4, Margin = new Thickness(0, 10, 0, 6) };

    public static void OnClick(FrameworkElement element, Action action)
    {
        element.Cursor = Cursors.Hand;
        element.MouseLeftButtonDown += (_, e) =>
        {
            // Flow drags its window on any mouse press that reaches it.
            e.Handled = true;
            action();
        };
    }
}
