using System.IO;
using System.Windows.Controls;
using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;

namespace ProjectLauncher.Sites;

/// <summary>A site with what was found for it on this machine. Checkout is its local repo's path.</summary>
sealed record SiteTarget(Site Site, string? Checkout, string? Remote, string? Vercel);

/// <summary>
/// `site`: opens the sites in sites.json. `site up`: the same list, with whether each one answers; it
/// appears at once and goes to Flow again through <paramref name="push"/> as the answers come in.
/// </summary>
sealed class SiteList(IPublicAPI api, SiteConfig sites, RepoCache cache, Action<ResultUpdatedEventArgs> push)
{
    const string Icon = @"Images\site.png";
    const string UpCommand = "up";

    /// <summary>Typing a name would otherwise ask every site that matches so far, once per letter.</summary>
    static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(300);

    readonly SiteChecker _checker = new();

    public List<Result> Search(Query query, CancellationToken token)
    {
        var words = query.Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var checkUp = words.Length > 0 && words[0].Equals(UpCommand, StringComparison.OrdinalIgnoreCase);
        var search = string.Join(' ', checkUp ? words.Skip(1) : words);

        var all = sites.Load();
        if (all.Count == 0)
            return [new Result { Title = "No sites configured", SubTitle = $"Add them to {sites.FilePath}", IcoPath = Icon, Action = _ => false }];

        // One folder scan for every site. Two repos can share a folder name; the first one wins.
        var checkouts = ProjectSearch.SearchRepos("")
            .DistinctBy(p => Path.GetFileName(p.Path), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => Path.GetFileName(p.Path), p => p.Path, StringComparer.OrdinalIgnoreCase);

        // With no search, descending scores keep the file's order.
        var found = all
            .Select((site, index) => (site, score: search.Length == 0 ? 1000 - index : Score(site, search)))
            .Where(x => x.score > 0)
            .Select(x => (Target: Find(x.site, checkouts), Score: x.score))
            .ToList();
        return checkUp ? CheckUp(query, found, token) : found.Select(x => ToResult(x.Target, x.Score)).ToList();
    }

    static int Score(Site site, string search) =>
        new[] { site.Name, site.Repo, Host(site.LiveUrl) }
            .Max(text => string.IsNullOrEmpty(text) ? 0 : ProjectSearch.MatchScore(search, text));

    static string? Host(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : null;

    static SiteTarget Find(Site site, Dictionary<string, string> checkouts)
    {
        var checkout = checkouts.GetValueOrDefault(site.Repo ?? "");
        var remote = checkout is null ? null : RepoFiles.RemoteWebUrl(checkout);
        return new SiteTarget(site, checkout, remote, SiteConfig.VercelUrl(site, checkout, remote));
    }

    List<Result> CheckUp(Query query, List<(SiteTarget Target, int Score)> found, CancellationToken token)
    {
        var live = found.Where(x => x.Target.Site.LiveUrl is not null).ToList();
        var urls = live.Select(x => x.Target.Site.LiveUrl!).Distinct().ToList();
        // Ctrl+R asks for current data.
        if (query.IsReQuery)
            urls.ForEach(_checker.Forget);

        var waiting = urls.Where(url => _checker.Get(url) == SiteCheck.Pending).ToList();
        var shown = Subtitles();
        if (waiting.Count > 0)
            _ = PushChecksAsync();
        return Results();

        List<string> Subtitles() => live.Select(x => UpSubtitle(x.Target)).ToList();

        List<Result> Results() => live.Select(x => ToResult(x.Target, x.Score, _checker.Get(x.Target.Site.LiveUrl!))).ToList();

        async Task PushChecksAsync()
        {
            try
            {
                await Task.Delay(TypingPause, token);
                await LiveList.PushAsync(
                    waiting.Select(url => _checker.CheckAsync(url, token)).ToList(),
                    Subtitles,
                    shown,
                    _ => push(new ResultUpdatedEventArgs { Query = query, Results = Results(), Token = token }),
                    token);
            }
            catch (OperationCanceledException)
            {
                // The user typed on or left.
            }
            catch (Exception e)
            {
                api.LogException(nameof(SiteList), "Checking sites failed", e);
            }
        }
    }

    string UpSubtitle(SiteTarget target) => UpSubtitle(target, _checker.Get(target.Site.LiveUrl!));

    static string UpSubtitle(SiteTarget target, SiteCheck check) => $"{check.Summary} • {target.Site.LiveUrl}";

    /// <summary>Check is only set for `site up`.</summary>
    Result ToResult(SiteTarget target, int score, SiteCheck? check = null)
    {
        var url = target.Site.LiveUrl ?? target.Vercel ?? target.Remote;
        return new Result
        {
            Title = target.Site.Name,
            SubTitle = check is not null
                ? UpSubtitle(target, check)
                : target.Site.LiveUrl ?? "No live URL yet; add \"url\" in sites.json" + (url is null ? "" : $". Enter opens {url}"),
            IcoPath = url is null ? Icon : Icons.Ready(Icon),
            Score = score,
            ContextData = target,
            // Flow otherwise identifies a result by its subtitle too, which changes with the check.
            RecordKey = $"site {target.Site.Name}",
            PreviewPanel = new Lazy<UserControl>(() => new SitePanel(api, target, cache, check)),
            Action = _ =>
            {
                if (url is null)
                    return false;
                api.OpenUrl(url);
                return true;
            },
        };
    }

    public List<Result> Menu(SiteTarget target)
    {
        var items = Links(target).Select(link => MenuItems.Link(api, $"Open {link.Label}", link.Url, link.Icon)).ToList();
        if (target.Checkout is { } checkout)
            items.Add(MenuItems.Open(api, "Open Repo in Zed & Git Bash", checkout, @"Images\git-bash-zed.png", Launcher.OpenGitBashAndZed, checkout));
        return MenuItems.InOrder(items);
    }

    /// <summary>Every page known for a site, in the order the menu and the preview show them.</summary>
    public static List<(string Label, string Url, string Icon)> Links(SiteTarget target)
    {
        var links = new List<(string Label, string Url, string Icon)>();
        if (target.Site.LiveUrl is { } live)
            links.Add(("Live Site", live, Icon));
        links.AddRange((target.Site.Links ?? []).Select(link => (link.Key, link.Value, Icon)));
        if (target.Vercel is not null)
            links.Add(("Vercel Deployments", target.Vercel, Icon));
        if (target.Remote is not null)
            links.Add(("GitHub Repo", target.Remote, @"Images\repo.png"));
        return links;
    }
}
