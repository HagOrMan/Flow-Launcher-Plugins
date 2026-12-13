using System.Net.Http;
using Flow.Launcher.Plugin;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Api;
using SpotifyPlayer.Core.Auth;
using SpotifyPlayer.Core.Library;
using SpotifyPlayer.Core.Queue;

namespace SpotifyPlayer;

/// <summary>Everything the plugin's results and panels share, created once at init.</summary>
sealed class Services : IDisposable
{
    public IPublicAPI Api { get; }
    public PluginMetadata Metadata { get; }
    public Settings Settings { get; }
    public SpotifyAuth Auth { get; }
    public ISpotifyApi Spotify { get; }
    public Player Player { get; }
    public LibraryCache Library { get; }
    public UpNextQueue UpNext { get; }

    readonly HttpClient _http;

    public Services(PluginInitContext context)
    {
        Api = context.API;
        Metadata = context.CurrentPluginMetadata;
        Settings = Api.LoadSettingJsonStorage<Settings>();
        var upNextStorage = Api.LoadSettingJsonStorage<UpNextStorage>();

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        Auth = new SpotifyAuth(
            _http,
            new DpapiTokenStore(Settings, SaveSettings),
            () => Settings.ClientId,
            () => Settings.RedirectPort);
        Spotify = new SpotifyClient(_http, Auth);
        Player = new Player(Spotify, new WindowsLauncher());
        Library = new LibraryCache(Spotify);
        UpNext = new UpNextQueue(
            upNextStorage.State,
            Spotify,
            Player,
            () => Api.SaveSettingJsonStorage<UpNextStorage>(),
            e =>
            {
                if (!Errors.IsExpected(e))
                    Api.LogException(nameof(SpotifyPlayer), "Up next pump failed", e);
            });
    }

    /// <summary>The keyword the user has assigned (may differ from "spo").</summary>
    public string Keyword => Metadata.ActionKeywords?.FirstOrDefault(k => k != Query.GlobalPluginWildcardSign) ?? "spo";

    /// <summary>A query string for this plugin, e.g. Q("pl", "Chill >") → "spo pl Chill >".</summary>
    public string Q(params string[] parts) => string.Join(' ', new[] { Keyword }.Concat(parts.Where(p => p.Length > 0))) + " ";

    public void SaveSettings() => Api.SaveSettingJsonStorage<Settings>();

    public void Dispose()
    {
        UpNext.Dispose();
        _http.Dispose();
    }
}
