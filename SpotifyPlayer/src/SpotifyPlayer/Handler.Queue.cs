using Flow.Launcher.Plugin;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Queue;
using SpotifyPlayer.Preview;

namespace SpotifyPlayer;

sealed partial class Handler
{
    // ---- queue --------------------------------------------------------------------------------

    async Task<List<Result>> QueueAsync(string filter, CancellationToken ct)
    {
        var stTask = _s.Player.RefreshAsync(TimeSpan.FromSeconds(2), ct);
        var spotifyQueue = await _s.Spotify.GetQueueAsync(ct);
        var st = await stTask;

        var results = new List<Result>();
        var score = 100_000;
        bool Keep(string text) => Match(filter, text) > 0;

        if (filter.Length == 0)
            results.Add(NowPlaying(st));

        var pending = _s.UpNext.Pending;
        if (pending is not null && Keep($"{pending.Name} {pending.Artists}"))
        {
            results.Add(new Result
            {
                Title = pending.Name,
                SubTitle = $"{pending.Artists} · Next · already sent to Spotify's queue, so it can't be removed",
                IcoPath = pending.ImageUrl ?? Icons.Pending,
                Score = score--,
                AddSelectedCount = false,
                PreviewPanel = NowPlayingPreview(),
                Action = _ => false,
            });
        }

        var items = _s.UpNext.Items;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!Keep($"{item.Name} {item.Artists}"))
                continue;
            results.Add(UpNextResult(new UpNextRef(i, item), items.Count, score--));
        }

        // Spotify's own queue, minus the one song we already show as pending.
        var skippedPending = false;
        foreach (var t in spotifyQueue.Queue)
        {
            if (!skippedPending && pending is not null && t.Uri == pending.Uri)
            {
                skippedPending = true;
                continue;
            }
            if (!Keep(TrackText(t)))
                continue;
            results.Add(new Result
            {
                Title = t.Name,
                SubTitle = $"{t.Artists} · from Spotify (read-only: Spotify's API can't remove or reorder these)",
                IcoPath = t.Art.Small ?? Icons.App,
                Score = score--,
                AddSelectedCount = false,
                PreviewPanel = NowPlayingPreview(),
                Action = _ => false,
            });
        }

        if (items.Count > 0 && filter.Length == 0)
        {
            results.Add(new Result
            {
                Title = "Clear Up next",
                SubTitle = $"Remove all {items.Count} songs you queued here",
                IcoPath = Icons.Ready(Icons.Refresh),
                Score = 0,
                AddSelectedCount = false,
                PreviewPanel = NowPlayingPreview(),
                Action = _ =>
                {
                    _s.UpNext.Clear();
                    Api.ReQuery(false);
                    return false;
                },
            });
        }

        if (results.Count <= 1 && filter.Length == 0)
            results.Add(Info("The queue is empty", "Browse a playlist (spo pl) and press Ctrl+Enter on songs to add them.", Icons.Queue, null));
        return results;
    }

    Result UpNextResult(UpNextRef r, int count, int score) => new()
    {
        Title = $"{r.Index + 1}. {r.Item.Name}",
        SubTitle = $"{r.Item.Artists} · Up next · Enter: play now · Ctrl+Enter: remove · Shift+Enter: move",
        IcoPath = r.Item.ImageUrl ?? Icons.Ready(Icons.Queue),
        Score = score,
        AddSelectedCount = false,
        ContextData = r,
        PreviewPanel = NowPlayingPreview(),
        AsyncAction = c =>
        {
            if (c.SpecialKeyState.CtrlPressed)
            {
                RemoveUpNext(r);
                Api.ReQuery(false);
                return ValueTask.FromResult(false);
            }
            return Start(() => PlayUpNextNowAsync(r))(c);
        },
    };

    /// <summary>Finds the item by identity in case the list changed since the results were built.</summary>
    int IndexOf(UpNextRef r)
    {
        var items = _s.UpNext.Items;
        for (var i = 0; i < items.Count; i++)
            if (ReferenceEquals(items[i], r.Item))
                return i;
        return -1;
    }

    void RemoveUpNext(UpNextRef r) => _s.UpNext.RemoveAt(IndexOf(r));

    async Task PlayUpNextNowAsync(UpNextRef r)
    {
        var item = _s.UpNext.Take(IndexOf(r)) ?? r.Item;
        if (item.ContextUri is { } ctx)
            await _s.Player.PlayContextAsync(ctx, item.Uri,
                ctx.StartsWith("spotify:playlist:", StringComparison.Ordinal) ? PlaylistShuffle : null, 0, DefaultRepeat);
        else
            await _s.Player.PlayTracksAsync([item.Uri]);
    }

    // ---- devices, volume, seek ----------------------------------------------------------------

    async Task<List<Result>> DevicesAsync(CancellationToken ct)
    {
        var devices = await _s.Spotify.GetDevicesAsync(ct);
        var results = new List<Result>();
        var score = 1000;
        foreach (var d in devices)
        {
            var canSwitch = d.Id is not null && !d.IsActive && !d.IsRestricted;
            results.Add(new Result
            {
                Title = d.Name,
                SubTitle = $"{d.Type}{(d.IsActive ? " · playing here" : "")}{(d.IsRestricted ? " · can't be controlled" : "")}",
                IcoPath = canSwitch ? Icons.Ready(Icons.Device) : Icons.Device,
                Score = score--,
                AddSelectedCount = false,
                PreviewPanel = NowPlayingPreview(),
                AsyncAction = async _ =>
                {
                    if (!canSwitch)
                        return false;
                    await Ui.Safe(Api, () => _s.Player.TransferAsync(d.Id!));
                    await Task.Delay(400);
                    Api.ReQuery(false);
                    return false;
                },
            });
        }
        if (devices.Count == 0)
        {
            results.Add(new Result
            {
                Title = "No devices found",
                SubTitle = "Enter: start Spotify on this PC",
                IcoPath = Icons.Ready(Icons.Warning),
                Score = score,
                Action = _ =>
                {
                    new WindowsLauncher().TryLaunch();
                    return true;
                },
            });
        }
        return results;
    }

    async Task<List<Result>> VolumeAsync(string rest, CancellationToken ct)
    {
        var st = await _s.Player.RefreshAsync(TimeSpan.FromSeconds(2), ct);
        var current = st?.Device?.VolumePercent;
        var levels = new List<int>();
        if (int.TryParse(rest.TrimEnd('%'), out var typed))
            levels.Add(Math.Clamp(typed, 0, 100));
        else if (rest.Length == 0)
        {
            if (current is { } c)
            {
                levels.Add(Math.Min(100, c + 10));
                levels.Add(Math.Max(0, c - 10));
            }
            levels.AddRange([100, 75, 50, 25, 10, 0]);
        }

        var score = 1000;
        return levels.Distinct().Select(v => new Result
        {
            Title = $"Volume {v}%",
            SubTitle = current is { } now ? $"Now {now}%{(st?.Device is { } d ? " on " + d.Name : "")}" : "Enter: set",
            IcoPath = Icons.Ready(Icons.Volume),
            Score = score--,
            AddSelectedCount = false,
            ProgressBar = v,
            ProgressBarColor = GreenBar,
            PreviewPanel = NowPlayingPreview(),
            AsyncAction = async _ =>
            {
                await Ui.Safe(Api, () => _s.Player.SetVolumeAsync(v));
                Api.ReQuery(false);
                return false;
            },
        }).ToList();
    }

    async Task<List<Result>> SeekAsync(string rest, CancellationToken ct)
    {
        var st = await _s.Player.RefreshAsync(TimeSpan.FromSeconds(2), ct);
        var position = Format.ParseTime(rest);
        if (position is null || st?.Item is not { } item)
            return [Info("Seek to a time", "Type a time after \"seek\", e.g. 1:30 or 90.", Icons.Next, null)];
        return
        [
            new Result
            {
                Title = $"Seek to {Format.Time(position.Value)}",
                SubTitle = $"{item.Name} · {Format.Time(item.DurationMs)} long",
                IcoPath = Icons.Ready(Icons.Next),
                Score = 1000,
                ProgressBar = item.DurationMs > 0 ? (int)(100L * position.Value / item.DurationMs) : 0,
                ProgressBarColor = GreenBar,
                PreviewPanel = NowPlayingPreview(),
                AsyncAction = Start(() => _s.Player.SeekAsync(Math.Min(position.Value, item.DurationMs))),
            },
        ];
    }

    // ---- context menus (Shift+Enter) ----------------------------------------------------------

    public List<Result> ContextMenu(Result selected) => selected.ContextData switch
    {
        TrackRef t => TrackMenu(t),
        PlaylistInfo p => PlaylistMenu(p),
        AlbumInfo a => AlbumMenu(a),
        UpNextRef u => UpNextMenu(u),
        _ => [],
    };

    List<Result> TrackMenu(TrackRef r) =>
    [
        MenuItem("Play now", $"Then continue through {r.Source.Name}", Icons.Play, () => { RunInBackground(() => PlayTrackAsync(r)); return _s.Settings.CloseAfterPlay; }),
        MenuItem("Add to Up next", "Plays after the songs already in Up next", Icons.Queue, () =>
        {
            _s.UpNext.Add(UpNextItem.From(r.Track, r.Source.ContextUri));
            Api.ReQuery(false);
            return false;
        }),
        MenuItem("Play next", "Put it first in Up next", Icons.Pending, () =>
        {
            _s.UpNext.AddNext(UpNextItem.From(r.Track, r.Source.ContextUri));
            Api.ReQuery(false);
            return false;
        }),
    ];

    List<Result> PlaylistMenu(PlaylistInfo p) =>
    [
        MenuItem("Shuffle play", p.Name, Icons.Shuffle, () => { RunInBackground(() => PlayPlaylistAsync(p, null, true)); return _s.Settings.CloseAfterPlay; }),
        MenuItem("Play in order", p.Name, Icons.Play, () => { RunInBackground(() => PlayPlaylistAsync(p, null, false)); return _s.Settings.CloseAfterPlay; }),
        AddAllMenuItem(p.Name, ct => _s.Library.PlaylistTracksAsync(p, ct), p.IsLikedSongs ? null : p.Uri),
        .. PinMenu(PinKey(p), p.Name),
    ];

    List<Result> AlbumMenu(AlbumInfo a) =>
    [
        MenuItem("Play", a.Name, Icons.Play, () => { RunInBackground(() => PlayAlbumAsync(a, null, false)); return _s.Settings.CloseAfterPlay; }),
        MenuItem("Shuffle play", a.Name, Icons.Shuffle, () => { RunInBackground(() => PlayAlbumAsync(a, null, true)); return _s.Settings.CloseAfterPlay; }),
        AddAllMenuItem(a.Name, ct => _s.Library.AlbumTracksAsync(a, ct), a.Uri),
        .. PinMenu(a.Uri, a.Name),
    ];

    /// <summary>Pin to top, or for a pinned item: move it among the pins, or unpin.</summary>
    List<Result> PinMenu(string key, string name)
    {
        var index = _s.PinIndex(key);
        if (index < 0)
            return [MenuItem("Pin to top", $"Keep {name} above the rest of the list", Icons.Pending, () => PinAndRefresh(() => _s.Pin(key)))];
        var items = new List<Result>();
        if (index > 0)
            items.Add(MenuItem("Move pin up", name, Icons.Previous, () => PinAndRefresh(() => _s.MovePin(key, -1))));
        if (index < _s.Settings.Pinned.Count - 1)
            items.Add(MenuItem("Move pin down", name, Icons.Next, () => PinAndRefresh(() => _s.MovePin(key, 1))));
        items.Add(MenuItem("Unpin", name, Icons.Warning, () => PinAndRefresh(() => _s.Unpin(key))));
        return items;
    }

    bool PinAndRefresh(Action change)
    {
        change();
        Api.ReQuery(false);
        return false;
    }

    Result AddAllMenuItem(string name, Func<CancellationToken, Task<IReadOnlyList<TrackInfo>>> load, string? contextUri) => new()
    {
        Title = "Add all to Up next",
        SubTitle = name,
        IcoPath = Icons.Ready(Icons.Queue),
        AsyncAction = async _ =>
        {
            await Ui.Safe(Api, async () =>
            {
                var tracks = await load(CancellationToken.None);
                _s.UpNext.AddRange(tracks.Select(t => UpNextItem.From(t, contextUri)));
                Api.ShowMsg("Spotify", $"Added {Format.Songs(tracks.Count)} to Up next.", Icons.Full(Icons.Queue));
            });
            return false;
        },
    };

    List<Result> UpNextMenu(UpNextRef r) =>
    [
        MenuItem("Play now", r.Item.Name, Icons.Play, () => { RunInBackground(() => PlayUpNextNowAsync(r)); return _s.Settings.CloseAfterPlay; }),
        MenuItem("Move to top", "Play it next", Icons.Pending, () => MoveAndRefresh(r, 0)),
        MenuItem("Move up", "", Icons.Previous, () => MoveAndRefresh(r, IndexOf(r) - 1)),
        MenuItem("Move down", "", Icons.Next, () => MoveAndRefresh(r, IndexOf(r) + 1)),
        MenuItem("Move to bottom", "", Icons.Next, () => MoveAndRefresh(r, _s.UpNext.Items.Count - 1)),
        MenuItem("Remove", "Take it out of Up next", Icons.Warning, () =>
        {
            RemoveUpNext(r);
            Api.ReQuery(false);
            return false;
        }),
        MenuItem("Clear Up next", "Remove every song you queued here", Icons.Refresh, () =>
        {
            _s.UpNext.Clear();
            Api.ReQuery(false);
            return false;
        }),
    ];

    bool MoveAndRefresh(UpNextRef r, int to)
    {
        _s.UpNext.Move(IndexOf(r), to);
        Api.ReQuery(false);
        return false;
    }

    Result MenuItem(string title, string sub, string icon, Func<bool> action) => new()
    {
        Title = title,
        SubTitle = sub,
        IcoPath = Icons.Ready(icon),
        Action = _ => action(),
    };
}
