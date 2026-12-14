using System.Windows.Controls;
using Flow.Launcher.Plugin;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Queue;
using SpotifyPlayer.Preview;

namespace SpotifyPlayer;

/// <summary>Where a song was picked from, so playing it continues through that list.</summary>
sealed record Source(PlaylistInfo? Playlist, AlbumInfo? Album)
{
    public string? ContextUri => Playlist is { IsLikedSongs: false } p ? p.Uri : Album?.Uri;
    public string Name => Playlist?.Name ?? Album?.Name ?? "";
}

sealed record TrackRef(TrackInfo Track, Source Source);

sealed record UpNextRef(int Index, UpNextItem Item);

/// <summary>Builds every result list and context menu. Stateless apart from <see cref="Services"/>.</summary>
sealed partial class Handler
{
    /// <summary>Flow renders every result; past this, long lists get sluggish and nobody scrolls that far.</summary>
    const int MaxResults = 300;

    /// <summary>"spo pl Chill > love" browses the songs of Chill, filtered by "love".</summary>
    const char BrowseSeparator = '>';

    const string GreenBar = "#1DB954";

    readonly Services _s;

    public Handler(Services services) => _s = services;

    IPublicAPI Api => _s.Api;

    // ---- routing ------------------------------------------------------------------------------

    public async Task<List<Result>> QueryAsync(Query query, CancellationToken ct)
    {
        var search = query.Search.Trim();
        var space = search.IndexOf(' ');
        var head = (space < 0 ? search : search[..space]).ToLowerInvariant();
        var rest = space < 0 ? "" : search[(space + 1)..].Trim();

        return head switch
        {
            "" => await HomeAsync("", ct),
            "pl" or "playlist" or "playlists" => await PlaylistsAsync(rest, ct),
            "al" or "album" or "albums" => await AlbumsAsync(rest, ct),
            "liked" or "ls" => await BrowsePlaylistAsync(await LikedSongsAsync(ct), rest, ct),
            "q" or "queue" => await QueueAsync(rest, ct),
            "dev" or "device" or "devices" => await DevicesAsync(ct),
            "vol" or "volume" => await VolumeAsync(rest, ct),
            "seek" => await SeekAsync(rest, ct),
            _ => await HomeAsync(search, ct),
        };
    }

    // ---- home ---------------------------------------------------------------------------------

    async Task<List<Result>> HomeAsync(string filter, CancellationToken ct)
    {
        var st = await _s.Player.RefreshAsync(TimeSpan.FromSeconds(2), ct);
        var playing = st?.IsPlaying == true;
        var upNextCount = _s.UpNext.Items.Count + (_s.UpNext.Pending is null ? 0 : 1);

        var commands = new List<(Result Result, string Keywords)>
        {
            (Stay("cmd:playpause", playing ? "Pause" : "Play", playing ? "Pause playback" : "Resume playback (starts Spotify on this PC if needed)",
                playing ? Icons.Pause : Icons.Play, () => _s.Player.TogglePlayPauseAsync()), "play pause resume stop toggle"),
            (Stay("cmd:next", "Next", "Skip to the next song (your Up next first, if any)", Icons.Next, () => _s.NextAsync(), settle: true), "next skip forward"),
            (Stay("cmd:previous", "Previous", "Restart this song, or go back if it just started", Icons.Previous, () => _s.Player.PreviousAsync(), settle: true), "previous back prev restart"),
            (Stay("cmd:shuffle", $"Shuffle: {(st?.Shuffle == true ? "on" : "off")}", "Toggle shuffle",
                st?.Shuffle == true ? Icons.Shuffle : Icons.ShuffleOff, () => _s.Player.SetShuffleAsync(!(st?.Shuffle ?? false))), "shuffle random"),
            (Stay("cmd:repeat", $"Repeat: {RepeatLabel(st?.Repeat ?? RepeatMode.Off)}", "Cycle repeat: off → all → one",
                RepeatIcon(st?.Repeat ?? RepeatMode.Off), async () => { await _s.Player.CycleRepeatAsync(); }), "repeat loop"),
            (Nav("cmd:queue", "Queue", upNextCount == 0 ? "View Spotify's queue and your Up next list" : $"{upNextCount} in Up next · view and edit",
                Icons.Queue, "q"), "queue up next upcoming"),
            (Nav("cmd:playlists", "Playlists", "Your playlists, plus Liked Songs. Enter shuffle-plays, Tab browses songs", Icons.Playlist, "pl"), "playlists pl"),
            (Nav("cmd:albums", "Albums", "Your saved albums", Icons.Album, "al"), "albums al saved"),
            (Nav("cmd:liked", "Liked Songs", "Browse your Liked Songs", Icons.Liked, "liked"), "liked songs favorites hearts"),
            (Nav("cmd:devices", "Devices", st?.Device is { } d ? $"Playing on {d.Name}" : "Choose where to play", Icons.Device, "dev"), "devices speaker output transfer"),
            (Nav("cmd:volume", "Volume", st?.Device?.VolumePercent is { } v ? $"{v}%" : "Set the volume", Icons.Volume, "vol"), "volume loud quiet"),
            (Nav("cmd:seek", "Seek", "Jump to a time, e.g. \"spo seek 1:30\"", Icons.Next, "seek"), "seek jump scrub time position"),
            (Command("cmd:refresh", "Refresh library", "Reload playlists and albums from Spotify", Icons.Refresh, () =>
            {
                _s.Library.Invalidate();
                Api.ShowMsg("Spotify", "Library will reload on next use.", Icons.Full(Icons.Refresh));
                return Task.FromResult(false);
            }), "refresh reload library sync"),
            (Command("cmd:settings", "Spotify settings", "Client ID, sign in and options", Icons.Settings, () =>
            {
                Api.OpenSettingDialog();
                return Task.FromResult(true);
            }), "settings options setup client"),
            (Command("cmd:logout", "Sign out of Spotify", "Forget the saved sign-in on this PC", Icons.Login, () =>
            {
                _s.Auth.Logout();
                _s.Library.Invalidate();
                Api.ShowMsg("Spotify", "Signed out.", Icons.Full(Icons.Login));
                return Task.FromResult(true);
            }), "logout sign out disconnect"),
        };

        var results = new List<Result>();
        if (filter.Length == 0)
        {
            results.Add(NowPlaying(st));
            for (var i = 0; i < commands.Count; i++)
            {
                commands[i].Result.Score = 1000 - i;
                results.Add(commands[i].Result);
            }
            return results;
        }

        foreach (var (r, keywords) in commands)
        {
            var score = Math.Max(Match(filter, r.Title), Match(filter, keywords));
            if (score > 0)
            {
                r.Score = 2000 + score;
                results.Add(r);
            }
        }

        // Typing a name at the top level also finds playlists and albums.
        if (filter.Length >= 2)
        {
            var playlists = await PlaylistListAsync(ct);
            var albums = await _s.Library.AlbumsAsync(ct);
            results.AddRange(Filter(playlists, filter, p => p.Name, (p, score) => PlaylistResult(p, score)));
            results.AddRange(Filter(albums, filter, a => a.Name + " " + a.Artists, (a, score) => AlbumResult(a, score)));
        }
        return results.Take(MaxResults).ToList();
    }

    Result NowPlaying(PlaybackState? st)
    {
        if (st?.Item is not { } item)
        {
            return new Result
            {
                Title = "Nothing playing",
                SubTitle = "Enter: resume on this PC · Tab: browse playlists",
                IcoPath = Icons.Ready(Icons.App),
                Score = 2000,
                RecordKey = "nowplaying",
                AutoCompleteText = _s.Q("pl"),
                AddSelectedCount = false,
                PreviewPanel = NowPlayingPreview(),
                AsyncAction = Start(() => _s.Player.ResumeAsync()),
            };
        }

        return new Result
        {
            Title = item.Name,
            SubTitle = $"{(st.IsPlaying ? "▶" : "⏸")} {item.Artists}{(item.AlbumName is { } a ? " · " + a : "")} · Enter: {(st.IsPlaying ? "pause" : "play")}",
            IcoPath = item.Art.Small ?? Icons.Ready(Icons.App),
            RoundedIcon = false,
            Score = 2000,
            RecordKey = "nowplaying",
            AddSelectedCount = false,
            CopyText = $"{item.Name} - {item.Artists}",
            AutoCompleteText = _s.Q("q"),
            PreviewPanel = NowPlayingPreview(),
            AsyncAction = Start(() => _s.Player.TogglePlayPauseAsync()),
        };
    }

    // ---- result builders ----------------------------------------------------------------------

    Lazy<UserControl> NowPlayingPreview() => new(() => new NowPlayingPanel(_s));

    /// <summary>A command that keeps Flow open and refreshes the list, for repeatable actions.</summary>
    Result Stay(string key, string title, string sub, string icon, Func<Task> work, bool settle = false) => new()
    {
        Title = title,
        SubTitle = sub,
        IcoPath = Icons.Ready(icon),
        RecordKey = key,
        AddSelectedCount = false,
        PreviewPanel = NowPlayingPreview(),
        AsyncAction = async _ =>
        {
            await Ui.Safe(Api, async () =>
            {
                await work();
                if (settle)
                {
                    // Spotify reports the old song for a moment after next/previous.
                    await Task.Delay(450);
                    await _s.Player.RefreshAsync(TimeSpan.Zero);
                }
            });
            Api.ReQuery(false);
            return false;
        },
    };

    /// <summary>A command that opens a sub-list ("spo pl", "spo q", ...). Tab does the same.</summary>
    Result Nav(string key, string title, string sub, string icon, string subCommand) => new()
    {
        Title = title,
        SubTitle = sub,
        IcoPath = icon,
        RecordKey = key,
        AddSelectedCount = false,
        AutoCompleteText = _s.Q(subCommand),
        PreviewPanel = NowPlayingPreview(),
        Action = _ =>
        {
            Api.ChangeQuery(_s.Q(subCommand), requery: true);
            return false;
        },
    };

    Result Command(string key, string title, string sub, string icon, Func<Task<bool>> work) => new()
    {
        Title = title,
        SubTitle = sub,
        IcoPath = Icons.Ready(icon),
        RecordKey = key,
        AddSelectedCount = false,
        PreviewPanel = NowPlayingPreview(),
        AsyncAction = async _ =>
        {
            try
            {
                return await work();
            }
            catch (Exception e)
            {
                Notify(e);
                return false;
            }
        },
    };

    /// <summary>
    /// Starts playback in the background and returns at once, so a slow start (launching
    /// Spotify can take seconds) never holds up Flow. Flow closes or stays open per the
    /// "close after playing" setting; if it stays open, the list refreshes itself once the
    /// song changes (see Main.OnPlaybackChanged). Failures become a notification.
    /// </summary>
    Func<ActionContext, ValueTask<bool>> Start(Func<Task> work) => _ =>
    {
        RunInBackground(work);
        return ValueTask.FromResult(_s.Settings.CloseAfterPlay);
    };

    void RunInBackground(Func<Task> work) => _ = Task.Run(async () =>
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            Notify(e);
        }
    });

    void Notify(Exception e)
    {
        Api.ShowMsg("Spotify", Errors.Describe(e), Icons.Full(Icons.Warning));
        if (!Errors.IsExpected(e))
            Api.LogException(nameof(SpotifyPlayer), "Action failed", e);
    }

    static string RepeatLabel(RepeatMode m) => m switch
    {
        RepeatMode.Context => "all",
        RepeatMode.Track => "one",
        _ => "off",
    };

    static string RepeatIcon(RepeatMode m) => m switch
    {
        RepeatMode.Context => Icons.Repeat,
        RepeatMode.Track => Icons.RepeatOne,
        _ => Icons.RepeatOff,
    };

    // ---- matching -----------------------------------------------------------------------------

    /// <summary>Flow's own fuzzy matcher, so results rank like the rest of Flow. 0 = no match.</summary>
    int Match(string filter, string text)
    {
        if (filter.Length == 0)
            return 1;
        var m = Api.FuzzySearch(filter, text);
        return m.Success && m.IsSearchPrecisionScoreMet() ? Math.Max(1, m.Score) : 0;
    }

    /// <summary>
    /// Keeps list order when there is no filter; otherwise ranks by match and then list order.
    /// </summary>
    IEnumerable<Result> Filter<T>(IReadOnlyList<T> items, string filter, Func<T, string> text, Func<T, int, Result> build)
    {
        var n = items.Count;
        var picked = new List<Result>();
        for (var i = 0; i < n && picked.Count < MaxResults; i++)
        {
            var m = Match(filter, text(items[i]));
            if (m == 0)
                continue;
            var order = n - i;
            picked.Add(build(items[i], filter.Length == 0 ? order : m * 100_000 + order));
        }
        return picked;
    }

    static (string Name, string? Filter) SplitBrowse(string rest)
    {
        var at = rest.IndexOf(BrowseSeparator);
        return at < 0 ? (rest, null) : (rest[..at].Trim(), rest[(at + 1)..].Trim());
    }
}
