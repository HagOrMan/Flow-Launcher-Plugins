using System.Windows;
using System.Windows.Controls;

namespace SpotifyPlayer.Preview;

/// <summary>The right-hand pane for a playlist, album or song: cover, details and its keys.</summary>
sealed class ItemPanel : UserControl
{
    public ItemPanel(Services s, string? imageUrl, string title, IEnumerable<string> details, IEnumerable<string> keys)
    {
        var root = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        var cover = new Image
        {
            MaxWidth = 280,
            MaxHeight = 280,
            Stretch = System.Windows.Media.Stretch.Uniform,
            Margin = new Thickness(0, 0, 0, 12),
        };
        Ui.LoadImage(s.Api, cover, imageUrl);
        root.Children.Add(cover);
        root.Children.Add(Ui.Text(title, title: true, size: 18));
        foreach (var d in details.Where(d => !string.IsNullOrEmpty(d)))
            root.Children.Add(Ui.Text(d, opacity: 0.8));

        var keyList = keys.ToList();
        if (keyList.Count > 0)
        {
            var header = Ui.Text("Keys", title: true, size: 13);
            header.Margin = new Thickness(0, 16, 0, 2);
            root.Children.Add(header);
            foreach (var k in keyList)
                root.Children.Add(Ui.Text(k, size: 12, opacity: 0.75));
        }
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
