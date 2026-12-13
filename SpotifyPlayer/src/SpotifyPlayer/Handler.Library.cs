using Flow.Launcher.Plugin;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Queue;
using SpotifyPlayer.Preview;

namespace SpotifyPlayer;

sealed partial class Handler
{
    // ---- playlists ----------------------------------------------------------------------------

    async Task<PlaylistInfo> LikedSongsAsync(CancellationToken ct) =>
        new(PlaylistInfo.LikedSongsId, "", "Liked Songs", null, null, await _s.Library.LikedCountAsync(ct), Artwork.None, null)
        {
            IsLikedSongs = true,
        };

    /// <summary>Liked Songs first, then the user's playlists in Spotify's order.</summary>
    async Task<IReadOnlyList<PlaylistInfo>> PlaylistListAsync(CancellationToken ct)
    {
        var liked = LikedSongsAsync(ct);
        var playlists = await _s.Library.PlaylistsAsync(ct);
        return [await liked, .. playlists];
    }

    async Task<List<Result>> PlaylistsAsync(string rest, CancellationToken ct)
    {
        var (name, filter) = SplitBrowse(rest);
        var playlists = await PlaylistListAsync(ct);
        if (filter is not null)
        {
            var match = playlists.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return await BrowsePlaylistAsync(match, filter, ct);
        }
        return Filter(playlists, rest, p => p.Name, PlaylistResult).ToList();
    }

    Result PlaylistResult(PlaylistInfo p, int score)
    {
        var owner = p.IsLikedSongs ? "Your Liked Songs" : p.OwnerName is { } o ? $"by {o}" : "";
        var browse = _s.Q(p.IsLikedSongs ? "liked" : "pl", p.IsLikedSongs ? "" : $"{p.Name} {BrowseSeparator}");
        return new Result
        {
            Title = p.Name,
            SubTitle = $"{Format.Songs(p.TrackCount)} · {owner} · Enter: {(_s.Settings.ShuffleOnPlay ? "shuffle play" : "play")} · Tab: browse songs",
            IcoPath = p.Art.Small ?? (p.IsLikedSongs ? Icons.Liked : Icons.Playlist),
            Score = score,
            AddSelectedCount = false,
            ContextData = p,
            AutoCompleteText = browse,
            PreviewPanel = new(() => new ItemPanel(_s, p.Art.Large, p.Name,
                [Format.Songs(p.TrackCount), owner],
                [
                    $"Enter: {(_s.Settings.ShuffleOnPlay ? "shuffle play" : "play from the start")}",
                    "Ctrl+Enter or Tab: browse songs",
                    "Shift+Enter: more (play in order, add all to Up next)",
                ])),
            AsyncAction = c =>
            {
                if (c.SpecialKeyState.CtrlPressed)
                {
                    Api.ChangeQuery(browse, requery: true);
                    return ValueTask.FromResult(false);
                }
                return Hide(() => PlayPlaylistAsync(p, null, _s.Settings.ShuffleOnPlay))(c);
            },
        };
    }

    Task PlayPlaylistAsync(PlaylistInfo p, string? startUri, bool? shuffle) =>
        p.IsLikedSongs
            ? _s.Player.PlayLikedAsync(p.TrackCount, ct => _s.Library.LikedAsync(ct), startUri, shuffle)
            : _s.Player.PlayContextAsync(p.Uri, startUri, shuffle, p.TrackCount);

    async Task<List<Result>> BrowsePlaylistAsync(PlaylistInfo p, string filter, CancellationToken ct)
    {
        IReadOnlyList<TrackInfo> tracks;
        try
        {
            tracks = await _s.Library.PlaylistTracksAsync(p, ct);
        }
        catch (SpotifyApiException e) when (e.Status is 403 or 404)
        {
            return [Info("Spotify won't list this playlist's songs",
                "Since February 2026 Spotify only returns songs for playlists you own. Enter still shuffle-plays it.",
                Icons.Warning, Hide(() => PlayPlaylistAsync(p, null, true)))];
        }

        var source = new Source(p, null);
        var results = new List<Result>();
        if (filter.Length == 0)
        {
            results.Add(PlayAllResult($"Shuffle play {p.Name}", Icons.Shuffle, int.MaxValue - 1, () => PlayPlaylistAsync(p, null, true)));
            results.Add(PlayAllResult($"Play {p.Name} in order", Icons.Play, int.MaxValue - 2, () => PlayPlaylistAsync(p, null, false)));
        }
        if (tracks.Count == 0)
            results.Add(Info("No songs", "This list is empty, or Spotify returned no playable songs.", Icons.Warning, null));
        results.AddRange(Filter(tracks, filter, TrackText, (t, score) => TrackResult(new TrackRef(t, source), score)));
        return results;
    }

    // ---- albums -------------------------------------------------------------------------------

    async Task<List<Result>> AlbumsAsync(string rest, CancellationToken ct)
    {
        var (name, filter) = SplitBrowse(rest);
        var albums = await _s.Library.AlbumsAsync(ct);
        if (filter is not null)
        {
            var match = albums.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
                return await BrowseAlbumAsync(match, filter, ct);
        }
        if (albums.Count == 0)
            return [Info("No saved albums", "Albums you save in Spotify show up here.", Icons.Album, null)];
        return Filter(albums, rest, a => a.Name + " " + a.Artists, AlbumResult).ToList();
    }

    Result AlbumResult(AlbumInfo a, int score)
    {
        var browse = _s.Q("al", $"{a.Name} {BrowseSeparator}");
        var year = a.ReleaseDate is { Length: >= 4 } d ? d[..4] : null;
        return new Result
        {
            Title = a.Name,
            SubTitle = $"{a.Artists} · {Format.Songs(a.TrackCount)}{(year is null ? "" : " · " + year)} · Enter: play · Tab: browse songs",
            IcoPath = a.Art.Small ?? Icons.Album,
            Score = score,
            AddSelectedCount = false,
            ContextData = a,
            AutoCompleteText = browse,
            PreviewPanel = new(() => new ItemPanel(_s, a.Art.Large, a.Name,
                [a.Artists, $"{Format.Songs(a.TrackCount)}{(year is null ? "" : " · " + year)}"],
                ["Enter: play from the start", "Ctrl+Enter or Tab: browse songs", "Shift+Enter: more (shuffle, add all to Up next)"])),
            AsyncAction = c =>
            {
                if (c.SpecialKeyState.CtrlPressed)
                {
                    Api.ChangeQuery(browse, requery: true);
                    return ValueTask.FromResult(false);
                }
                return Hide(() => _s.Player.PlayContextAsync(a.Uri, null, false, a.TrackCount))(c);
            },
        };
    }

    async Task<List<Result>> BrowseAlbumAsync(AlbumInfo a, string filter, CancellationToken ct)
    {
        var tracks = await _s.Library.AlbumTracksAsync(a, ct);
        var source = new Source(null, a);
        var results = new List<Result>();
        if (filter.Length == 0)
        {
            results.Add(PlayAllResult($"Play {a.Name}", Icons.Play, int.MaxValue - 1, () => _s.Player.PlayContextAsync(a.Uri, null, false, a.TrackCount)));
            results.Add(PlayAllResult($"Shuffle play {a.Name}", Icons.Shuffle, int.MaxValue - 2, () => _s.Player.PlayContextAsync(a.Uri, null, true, a.TrackCount)));
        }
        results.AddRange(Filter(tracks, filter, TrackText, (t, score) => TrackResult(new TrackRef(t, source), score)));
        return results;
    }

    // ---- songs --------------------------------------------------------------------------------

    static string TrackText(TrackInfo t) => $"{t.Name} {t.Artists} {t.AlbumName}";

    Result TrackResult(TrackRef r, int score)
    {
        var t = r.Track;
        var pos = _s.UpNext.PositionOf(t.Uri);
        var queued = pos > 0 ? $" · #{pos} in Up next" : "";
        return new Result
        {
            Title = t.Name,
            SubTitle = $"{t.Artists}{(t.AlbumName is { } al && r.Source.Album is null ? " · " + al : "")} · {Format.Time(t.DurationMs)}{queued}",
            IcoPath = t.Art.Small ?? Icons.App,
            Score = score,
            AddSelectedCount = false,
            ContextData = r,
            CopyText = $"{t.Name} - {t.Artists}",
            PreviewPanel = new(() => new ItemPanel(_s, t.Art.Large, t.Name,
                [t.Artists, t.AlbumName ?? "", Format.Time(t.DurationMs), pos > 0 ? $"#{pos} in Up next" : ""],
                [$"Enter: play now, then continue through {r.Source.Name}", "Ctrl+Enter: add to Up next", "Shift+Enter: more (play next)"])),
            AsyncAction = c =>
            {
                if (c.SpecialKeyState.CtrlPressed)
                {
                    _s.UpNext.Add(UpNextItem.From(t, r.Source.ContextUri));
                    Api.ReQuery(false);
                    return ValueTask.FromResult(false);
                }
                return Hide(() => PlayTrackAsync(r))(c);
            },
        };
    }

    Task PlayTrackAsync(TrackRef r)
    {
        if (r.Source.Playlist is { } p)
            return PlayPlaylistAsync(p, r.Track.Uri, null);
        if (r.Source.Album is { } a)
            return _s.Player.PlayContextAsync(a.Uri, r.Track.Uri, null, a.TrackCount);
        return _s.Player.PlayTracksAsync([r.Track.Uri]);
    }

    Result PlayAllResult(string title, string icon, int score, Func<Task> play) => new()
    {
        Title = title,
        SubTitle = "Enter: play",
        IcoPath = icon,
        Score = score,
        AddSelectedCount = false,
        PreviewPanel = NowPlayingPreview(),
        AsyncAction = Hide(play),
    };

    Result Info(string title, string sub, string icon, Func<ActionContext, ValueTask<bool>>? action) => new()
    {
        Title = title,
        SubTitle = sub,
        IcoPath = icon,
        Score = int.MaxValue,
        AddSelectedCount = false,
        AsyncAction = action ?? (_ => ValueTask.FromResult(false)),
    };
}
