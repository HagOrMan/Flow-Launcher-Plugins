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

    /// <summary>Next, but onto the first Up next song if there is one, not the playlist's next song.</summary>
    public async Task NextAsync()
    {
        await UpNext.SendNextNowAsync();
        await Player.NextAsync();
    }

    // ---- pins -------------------------------------------------------------------------------

    public int PinIndex(string key) => Settings.Pinned.IndexOf(key);

    public void Pin(string key)
    {
        if (!Settings.Pinned.Contains(key))
            Settings.Pinned.Add(key);
        SaveSettings();
    }

    public void Unpin(string key)
    {
        Settings.Pinned.Remove(key);
        SaveSettings();
    }

    /// <summary>Moves a pin by <paramref name="delta"/> places (negative = up).</summary>
    public void MovePin(string key, int delta)
    {
        var pins = Settings.Pinned;
        var from = pins.IndexOf(key);
        var to = Math.Clamp(from + delta, 0, pins.Count - 1);
        if (from < 0 || from == to)
            return;
        pins.RemoveAt(from);
        pins.Insert(to, key);
        SaveSettings();
    }

    /// <summary>Pinned items first, in pin order, then the rest in their original order.</summary>
    public IReadOnlyList<T> PinnedFirst<T>(IReadOnlyList<T> items, Func<T, string> key)
    {
        var pins = Settings.Pinned;
        if (pins.Count == 0)
            return items;
        return items
            .Select((item, i) => (item, i, pin: pins.IndexOf(key(item))))
            .OrderBy(x => x.pin < 0 ? int.MaxValue : x.pin)
            .ThenBy(x => x.i)
            .Select(x => x.item)
            .ToList();
    }

    public void Dispose()
    {
        UpNext.Dispose();
        _http.Dispose();
    }
}
