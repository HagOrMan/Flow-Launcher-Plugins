using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectLauncher.Sites;

/// <summary>One entry of sites.json. The README's "Sites" section documents the format.</summary>
sealed class Site
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";

    /// <summary>The folder name of the local checkout.</summary>
    [JsonPropertyName("repo")] public string? Repo { get; set; }

    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("vercel_team")] public string? VercelTeam { get; set; }

    /// <summary>A project name, or false for "never show a Vercel link".</summary>
    [JsonPropertyName("vercel")] public JsonElement Vercel { get; set; }

    /// <summary>Extra links: label to URL.</summary>
    [JsonPropertyName("links")] public Dictionary<string, string>? Links { get; set; }

    [JsonIgnore] public string? LiveUrl => string.IsNullOrWhiteSpace(Url) ? null : Url;
}

/// <summary>Deployed sites, from ProjectLauncher/sites.json in this repo. Git ignores that file, as the list is private.</summary>
sealed class SiteConfig
{
    sealed class SitesFile
    {
        [JsonPropertyName("vercel_team")] public string? VercelTeam { get; set; }
        [JsonPropertyName("sites")] public List<Site>? Entries { get; set; }
    }

    /// <summary>Files whose presence in a repo's root suggests it deploys to Vercel.</summary>
    static readonly string[] VercelMarkers = ["vercel.json", "next.config.js", "next.config.mjs", "next.config.ts"];

    /// <summary>Where the list is read from.</summary>
    public string FilePath { get; }

    public SiteConfig(string pluginDirectory)
    {
        // Flow's plugin folder is a junction to <repo>\ProjectLauncher\bin\plugin.
        var built = new DirectoryInfo(pluginDirectory).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? pluginDirectory;
        FilePath = Path.GetFullPath(Path.Combine(built, "..", "..", "sites.json"));
    }

    /// <summary>Every site, in the file's order; none if the file can't be read.</summary>
    public List<Site> Load() => Read().Sites;

    /// <summary>The sites, with the file's team filled in where a site sets none, and that team.</summary>
    (List<Site> Sites, string? Team) Read()
    {
        SitesFile? data;
        try
        {
            data = JsonSerializer.Deserialize<SitesFile>(File.ReadAllText(FilePath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return ([], null);
        }
        var team = Slug(data?.VercelTeam);
        var sites = (data?.Entries ?? []).Where(site => !string.IsNullOrEmpty(site.Name)).ToList();
        foreach (var site in sites)
            site.VercelTeam = Slug(site.VercelTeam) ?? team;
        return (sites, team);
    }

    /// <summary>The live site and Vercel page for the repo at <paramref name="path"/>; null for each it doesn't have.</summary>
    public (string? Live, string? Vercel) LinksFor(string path, string? remoteWebUrl)
    {
        var folder = Path.GetFileName(path);
        var (sites, team) = Read();
        // A repo that isn't in the file can still deploy to Vercel, under the same team as the others.
        var site = sites.Find(s => string.Equals(s.Repo, folder, StringComparison.OrdinalIgnoreCase))
            ?? new Site { Repo = folder, VercelTeam = team };
        return (site.LiveUrl, VercelUrl(site, path, remoteWebUrl));
    }

    /// <summary>
    /// The site's Vercel project page, or its repo's GitHub Deployments page if no team is set. Null if
    /// it doesn't seem to deploy to Vercel. Path is the local checkout, if there is one.
    /// </summary>
    public static string? VercelUrl(Site site, string? path, string? remoteWebUrl)
    {
        if (site.Vercel.ValueKind == JsonValueKind.False)
            return null;
        var project = site.Vercel.ValueKind == JsonValueKind.String ? site.Vercel.GetString() : null;
        if (string.IsNullOrEmpty(project))
        {
            if (path is null || !VercelMarkers.Any(name => File.Exists(Path.Combine(path, name))))
                return null;
            project = Path.GetFileName(path);
        }
        // Vercel project names are lowercase; repos keep their case.
        if (site.VercelTeam is not null)
            return $"https://vercel.com/{site.VercelTeam}/{project.ToLowerInvariant()}";
        return remoteWebUrl?.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) == true
            ? remoteWebUrl + "/deployments"
            : null;
    }

    static string? Slug(string? team) => team?.Trim().Trim('/') is { Length: > 0 } slug ? slug : null;
}
