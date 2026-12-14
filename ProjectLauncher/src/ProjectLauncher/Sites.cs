using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectLauncher;

/// <summary>
/// Deployed sites, from this repo's _shared/sites.json. The file format is documented in
/// _shared/sites.py, which `site` uses; keep the two in step.
/// </summary>
sealed class Sites
{
    sealed class SitesFile
    {
        [JsonPropertyName("vercel_team")] public string? VercelTeam { get; set; }
        [JsonPropertyName("sites")] public List<Site>? Entries { get; set; }
    }

    sealed class Site
    {
        [JsonPropertyName("repo")] public string? Repo { get; set; }
        [JsonPropertyName("url")] public string? Url { get; set; }
        [JsonPropertyName("vercel_team")] public string? VercelTeam { get; set; }

        /// <summary>A project name, or false for "never show a Vercel link".</summary>
        [JsonPropertyName("vercel")] public JsonElement Vercel { get; set; }
    }

    /// <summary>Files whose presence in a repo's root suggests it deploys to Vercel.</summary>
    static readonly string[] VercelMarkers = ["vercel.json", "next.config.js", "next.config.mjs", "next.config.ts"];

    readonly string _file;

    public Sites(string pluginDirectory)
    {
        // Flow's plugin folder is a junction to <repo>\ProjectLauncher\bin\plugin.
        var built = new DirectoryInfo(pluginDirectory).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? pluginDirectory;
        _file = Path.GetFullPath(Path.Combine(built, "..", "..", "..", "_shared", "sites.json"));
    }

    /// <summary>The live site and Vercel page for the repo at <paramref name="path"/>; null for each it doesn't have.</summary>
    public (string? Live, string? Vercel) LinksFor(string path, string? remoteWebUrl)
    {
        var data = Load();
        var folder = Path.GetFileName(path);
        var site = data.Entries?.FirstOrDefault(s => string.Equals(s.Repo, folder, StringComparison.OrdinalIgnoreCase));
        var live = site?.Url is { Length: > 0 } url ? url : null;

        if (site?.Vercel.ValueKind == JsonValueKind.False)
            return (live, null);
        var project = site?.Vercel.ValueKind == JsonValueKind.String ? site.Vercel.GetString() : null;
        if (string.IsNullOrEmpty(project) && !VercelMarkers.Any(name => File.Exists(Path.Combine(path, name))))
            return (live, null);

        var team = Slug(site?.VercelTeam) ?? Slug(data.VercelTeam);
        if (team is not null)
        {
            // Vercel project names are lowercase; repos keep their case.
            var name = string.IsNullOrEmpty(project) ? folder : project;
            return (live, $"https://vercel.com/{team}/{name.ToLowerInvariant()}");
        }
        var onGitHub = remoteWebUrl?.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) == true;
        return (live, onGitHub ? remoteWebUrl + "/deployments" : null);
    }

    static string? Slug(string? team) => team?.Trim().Trim('/') is { Length: > 0 } slug ? slug : null;

    SitesFile Load()
    {
        try
        {
            return JsonSerializer.Deserialize<SitesFile>(File.ReadAllText(_file)) ?? new SitesFile();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Without a readable file there are simply no site links to offer.
            return new SitesFile();
        }
    }
}
