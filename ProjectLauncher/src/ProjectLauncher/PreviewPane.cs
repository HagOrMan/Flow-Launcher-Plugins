using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace ProjectLauncher;

/// <summary>
/// An F1 preview: a scrolling column that loads the slow part of its content while it is on screen.
/// Flow builds it on its UI thread, so a constructor may only read small files.
/// </summary>
abstract class PreviewPane : UserControl
{
    /// <summary>Holding an arrow key creates a pane per result; only one the user stops on should load.</summary>
    static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(120);

    CancellationTokenSource? _loading;

    protected PreviewPane()
    {
        Body = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        Scroller = new ScrollViewer
        {
            Content = Body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            // Clicking the pane must not take the keyboard away from Flow's search box.
            Focusable = false,
        };
        Loaded += async (_, _) => await StartLoadingAsync();
        Unloaded += (_, _) => _loading?.Cancel();
    }

    protected StackPanel Body { get; }

    /// <summary>Holds the body. A subclass puts it in its Content, alone or with something over it.</summary>
    protected ScrollViewer Scroller { get; }

    /// <summary>Runs on the UI thread; the token is cancelled when the pane goes off screen.</summary>
    protected abstract Task LoadAsync(CancellationToken token);

    async Task StartLoadingAsync()
    {
        _loading?.Cancel();
        _loading = new CancellationTokenSource();
        var token = _loading.Token;
        try
        {
            await Task.Delay(SettleTime, token);
            await LoadAsync(token);
        }
        catch (OperationCanceledException)
        {
            // The user moved on to another result.
        }
        catch (Exception e)
        {
            Body.Children.Add(Ui.Line(new Run($"Couldn't load the preview: {e.Message}") { Foreground = Ui.Red }));
        }
    }
}
