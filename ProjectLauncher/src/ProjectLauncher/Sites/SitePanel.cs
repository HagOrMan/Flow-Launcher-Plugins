using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;
using static ProjectLauncher.Ui;

namespace ProjectLauncher.Sites;

/// <summary>
/// The F1 preview of a site: whether it is up (`site up` only), buttons for its pages, and what the local
/// checkout has that isn't deployed yet. That last part assumes that pushing to the remote's default
/// branch is what deploys the site, and compares with the last fetch.
/// </summary>
sealed class SitePanel : PreviewPane
{
    readonly IPublicAPI _api;
    readonly SiteTarget _target;
    readonly RepoCache _cache;
    readonly SiteCheck? _check;

    public SitePanel(IPublicAPI api, SiteTarget target, RepoCache cache, SiteCheck? check)
    {
        _api = api;
        _target = target;
        _cache = cache;
        _check = check;
        Content = Scroller;
        Render();
    }

    protected override async Task LoadAsync(CancellationToken token)
    {
        if (_target.Checkout is not { } checkout)
            return;
        await Task.Run(() => _cache.LoadGapAsync(checkout, token), token);
        Render();
    }

    void Render()
    {
        Body.Children.Clear();
        Body.Children.Add(Title(_target.Site.Name));
        if (_check is not null)
            Body.Children.Add(CheckLine(_check));
        Body.Children.Add(Line(_target.Site.LiveUrl ?? "No live URL", opacity: 0.7));
        Body.Children.Add(Buttons());
        Body.Children.Add(Divider());
        if (_target.Checkout is { } checkout)
            AddCheckout(checkout);
        else
            Body.Children.Add(Line($"No local checkout of '{_target.Site.Repo ?? "?"}' under ~/GitHub", opacity: 0.6));
    }

    static TextBlock CheckLine(SiteCheck check)
    {
        var line = Line(new Run(check.Summary) { FontWeight = FontWeights.Bold });
        line.FontSize = 16;
        line.Foreground = check.Health switch
        {
            SiteHealth.Up => Green,
            SiteHealth.Refused => Yellow,
            SiteHealth.Down => Red,
            _ => Brushes.Gray,
        };
        return line;
    }

    WrapPanel Buttons()
    {
        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (label, url, _) in SiteList.Links(_target))
        {
            var button = new Border
            {
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 5, 10, 5),
                CornerRadius = new CornerRadius(6),
                Background = Blue,
                ToolTip = url,
                Child = new TextBlock { Text = label, FontSize = 13, Foreground = Brushes.White },
            };
            OnClick(button, () =>
            {
                _api.HideMainWindow();
                _api.OpenUrl(url);
            });
            buttons.Children.Add(button);
        }
        return buttons;
    }

    void AddCheckout(string checkout)
    {
        if (!_cache.TryGetGap(checkout, out var gap))
        {
            Body.Children.Add(Line("Comparing your checkout with what's pushed…", opacity: 0.6));
            return;
        }
        if (_cache.Get(checkout)?.Status is not { } status)
        {
            Body.Children.Add(Line("git status failed"));
            Body.Children.Add(Line(checkout, opacity: 0.6));
            return;
        }

        var waiting = new List<string>();
        if (gap is { Ahead: > 0 })
            waiting.Add(Phrase.Count(gap.Ahead, "commit"));
        if (status.Files.Count > 0)
            waiting.Add(Phrase.Count(status.Files.Count, "uncommitted file"));
        if (waiting.Count > 0)
            Body.Children.Add(Line(new Run($"Not live yet: {string.Join(" and ", waiting)}") { Foreground = Yellow, FontWeight = FontWeights.Bold }));
        else if (gap is not null)
            Body.Children.Add(Line(new Run("Nothing waiting to go live") { Foreground = Green, FontWeight = FontWeights.Bold }));

        if (gap is null)
            Body.Children.Add(Line("No main branch on origin to compare commits with", opacity: 0.7));
        else if (gap.Behind > 0)
            Body.Children.Add(Line($"{Phrase.Count(gap.Behind, "commit")} on {gap.Main} not in this checkout", opacity: 0.7));

        var fetched = RepoFiles.LastFetch(checkout) is { } time ? $"fetched {Phrase.Ago(DateTime.UtcNow - time)}" : "never fetched";
        Body.Children.Add(Line($"on {status.Branch} • {fetched}", opacity: 0.7));
        Body.Children.Add(Line(checkout, opacity: 0.6));
    }
}
