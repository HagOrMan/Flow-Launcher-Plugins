using System.IO;
using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;

namespace ProjectLauncher;

/// <summary>A site with what was found for it on this machine. Checkout is its local repo's path.</summary>
sealed record SiteTarget(Site Site, string? Checkout, string? Remote, string? Vercel);

/// <summary>`site`: the sites in sites.json. Reads files only and never runs git.</summary>
sealed class SiteList(IPublicAPI api, Sites sites)
{
    const string Icon = @"Images\site.png";
    const string SitesFile = "_shared/sites.json";

    public List<Result> Search(string search)
    {
        search = search.Trim();
        var all = sites.Load();
        if (all.Count == 0)
            return [new Result { Title = "No sites configured", SubTitle = $"Add them to {SitesFile}", IcoPath = Icon, Action = _ => false }];

        // One folder scan for every site. Two repos can share a folder name; the first one wins.
        var checkouts = ProjectSearch.SearchRepos("")
            .DistinctBy(p => Path.GetFileName(p.Path), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => Path.GetFileName(p.Path), p => p.Path, StringComparer.OrdinalIgnoreCase);

        // With no search, descending scores keep the file's order.
        return all
            .Select((site, index) => (site, score: search.Length == 0 ? 1000 - index : Score(site, search)))
            .Where(x => x.score > 0)
            .Select(x => ToResult(Find(x.site, checkouts), x.score))
            .ToList();
    }

    static int Score(Site site, string search) =>
        new[] { site.Name, site.Repo, Host(site.LiveUrl) }
            .Max(text => string.IsNullOrEmpty(text) ? 0 : ProjectSearch.MatchScore(search, text));

    static string? Host(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : null;

    static SiteTarget Find(Site site, Dictionary<string, string> checkouts)
    {
        var checkout = checkouts.GetValueOrDefault(site.Repo ?? "");
        var remote = checkout is null ? null : RepoFiles.RemoteWebUrl(checkout);
        return new SiteTarget(site, checkout, remote, Sites.VercelUrl(site, checkout, remote));
    }

    Result ToResult(SiteTarget target, int score)
    {
        var url = target.Site.LiveUrl ?? target.Vercel ?? target.Remote;
        return new Result
        {
            Title = target.Site.Name,
            SubTitle = target.Site.LiveUrl
                ?? $"No live URL yet; add \"url\" in {SitesFile}" + (url is null ? "" : $". Enter opens {url}"),
            IcoPath = Icon,
            Score = score,
            ContextData = target,
            Preview = new Result.PreviewInfo { Description = Describe(target) },
            Action = _ =>
            {
                if (url is null)
                    return false;
                api.OpenUrl(url);
                return true;
            },
        };
    }

    static string Describe(SiteTarget target)
    {
        var lines = new List<string> { target.Site.LiveUrl ?? "No live URL" };
        lines.AddRange((target.Site.Links ?? []).Select(link => $"{link.Key}: {link.Value}"));
        if (target.Vercel is not null)
            lines.Add($"Vercel: {target.Vercel}");
        if (target.Remote is not null)
            lines.Add($"GitHub: {target.Remote}");
        lines.Add("");
        lines.Add(target.Checkout is null
            ? $"No local checkout of '{target.Site.Repo ?? "?"}' under ~/GitHub"
            : $"{target.Checkout} (on {RepoFiles.HeadBranch(target.Checkout) ?? "?"})");
        return string.Join("\n", lines);
    }

    public List<Result> Menu(SiteTarget target)
    {
        var items = new List<Result>();
        if (target.Site.LiveUrl is { } live)
            items.Add(MenuItems.Link(api, "Open Live Site", live, Icon));
        items.AddRange((target.Site.Links ?? []).Select(link => MenuItems.Link(api, $"Open {link.Key}", link.Value, Icon)));
        if (target.Vercel is not null)
            items.Add(MenuItems.Link(api, "Open Vercel Deployments", target.Vercel, Icon));
        if (target.Remote is not null)
            items.Add(MenuItems.Link(api, "Open GitHub Repo", target.Remote, @"Images\repo.png"));
        if (target.Checkout is { } checkout)
            items.Add(MenuItems.Open(api, "Open Repo in Zed & Git Bash", checkout, @"Images\git-bash-zed.png", Launcher.OpenGitBashAndZed, checkout));
        return MenuItems.InOrder(items);
    }
}
