using SpotifyPlayer.Core.Api;

namespace SpotifyPlayer.Core;

/// <summary>Starts the Spotify desktop app when no device is available. Implemented by the plugin.</summary>
public interface IDeviceLauncher
{
    /// <summary>Starts Spotify (minimized if possible). False if it is not installed.</summary>
    bool TryLaunch();

    /// <summary>Name Spotify gives this PC's device: the computer name.</summary>
    string ThisComputerName { get; }
}

/// <summary>
/// Playback commands plus the last known playback state, shared by queries, the preview pane
/// and the Up next pump so they don't each poll Spotify.
/// </summary>
public sealed class Player
{
    static readonly TimeSpan LaunchWait = TimeSpan.FromSeconds(20);
    static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(600);

    /// <summary>
    /// How long a command's expected result overrides what Spotify reports. Spotify keeps
    /// answering with the old state for a second or two after a change (volume is the slowest),
    /// and without this the UI flips back, e.g. "Pause" still showing after pausing.
    /// </summary>
    static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(3);

    readonly ISpotifyApi _api;
    readonly IDeviceLauncher _launcher;
    readonly Func<DateTimeOffset> _now;
    readonly object _gate = new();
    readonly List<(DateTimeOffset Until, Func<PlaybackState, PlaybackState> Apply)> _holds = [];
    Task<PlaybackState?>? _inflight;
    PlaybackState? _last;
    DateTimeOffset _lastFetch = DateTimeOffset.MinValue;
    string? _userId;

    public Player(ISpotifyApi api, IDeviceLauncher launcher, Func<DateTimeOffset>? now = null)
    {
        _api = api;
        _launcher = launcher;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Raised (on a worker thread) when <see cref="Last"/> is set, changed or not.</summary>
    public event Action? Changed;

    public PlaybackState? Last
    {
        get { lock (_gate) return _last; }
    }

    /// <summary>Fetches playback state unless the cached one is younger than <paramref name="maxAge"/>.</summary>
    public Task<PlaybackState?> RefreshAsync(TimeSpan maxAge, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_now() - _lastFetch < maxAge)
                return Task.FromResult(_last);
            // The fetch is shared by every caller, so it must not die with the first caller's
            // token: Flow cancels a query on each keystroke, and the next query awaits this task.
            if (_inflight is null || _inflight.IsCompleted)
                _inflight = FetchAsync();
            return _inflight.WaitAsync(ct);
        }
    }

    async Task<PlaybackState?> FetchAsync()
    {
        var state = await _api.GetPlaybackAsync(CancellationToken.None).ConfigureAwait(false);
        return Set(state);
    }

    PlaybackState? Set(PlaybackState? state)
    {
        lock (_gate)
        {
            var now = _now();
            _holds.RemoveAll(h => h.Until <= now);
            if (state is not null)
                foreach (var (_, apply) in _holds)
                    state = apply(state);
            _last = state;
            _lastFetch = now;
        }
        Changed?.Invoke();
        return state;
    }

    /// <summary>
    /// Applies an expected change now, and to every state fetched in the next <see cref="HoldFor"/>,
    /// so the UI shows the result of a command at once and doesn't flip back.
    /// </summary>
    void Optimistic(Func<PlaybackState, PlaybackState> change)
    {
        PlaybackState? updated = null;
        lock (_gate)
        {
            var now = _now();
            _holds.Add((now + HoldFor, change));
            if (_last is not null)
                _last = updated = change(_last with { ProgressMs = _last.ProgressAt(now), FetchedAt = now });
        }
        if (updated is not null)
            Changed?.Invoke();
    }

    /// <summary>Re-reads state once Spotify has caught up with a command.</summary>
    void RefreshSoon()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(SettleDelay).ConfigureAwait(false);
                await RefreshAsync(TimeSpan.Zero).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Background refresh: the next poll will try again.
            }
        });
    }

    // ---- commands ------------------------------------------------------------------------

    public async Task TogglePlayPauseAsync(CancellationToken ct = default)
    {
        var state = Last ?? await RefreshAsync(TimeSpan.Zero, ct).ConfigureAwait(false);
        if (state is { IsPlaying: true })
            await PauseAsync(ct).ConfigureAwait(false);
        else
            await ResumeAsync(ct).ConfigureAwait(false);
    }

    public async Task PauseAsync(CancellationToken ct = default)
    {
        await _api.PauseAsync(ct).ConfigureAwait(false);
        Optimistic(s => s with { IsPlaying = false });
        RefreshSoon();
    }

    public async Task ResumeAsync(CancellationToken ct = default)
    {
        try
        {
            await _api.PlayAsync(new PlayRequest(), null, ct).ConfigureAwait(false);
        }
        catch (SpotifyApiException e) when (e.IsNoActiveDevice)
        {
            // Nothing active: move playback here, which resumes the last thing played.
            var device = await FindOrLaunchDeviceAsync(ct).ConfigureAwait(false);
            await _api.TransferAsync(device, play: true, ct).ConfigureAwait(false);
        }
        Optimistic(s => s with { IsPlaying = true });
        RefreshSoon();
    }

    public async Task NextAsync(CancellationToken ct = default)
    {
        await _api.NextAsync(ct).ConfigureAwait(false);
        RefreshSoon();
    }

    /// <summary>Like Spotify's own button: restarts the song if more than 3 s in, otherwise goes back.</summary>
    public async Task PreviousAsync(CancellationToken ct = default)
    {
        if (Last is { } s && s.ProgressAt(_now()) > 3000)
        {
            await SeekAsync(0, ct).ConfigureAwait(false);
            return;
        }
        await _api.PreviousAsync(ct).ConfigureAwait(false);
        RefreshSoon();
    }

    public async Task SeekAsync(int positionMs, CancellationToken ct = default)
    {
        await _api.SeekAsync(positionMs, ct).ConfigureAwait(false);
        var song = Last?.Item?.Uri;
        var seekedAt = _now();
        // Held states keep moving from the new position; a different song means the hold no longer applies.
        Optimistic(s => s.Item?.Uri != song ? s : s with
        {
            ProgressMs = positionMs + (s.IsPlaying ? (int)Math.Max(0, (s.FetchedAt - seekedAt).TotalMilliseconds) : 0),
        });
        RefreshSoon();
    }

    public async Task SetShuffleAsync(bool on, CancellationToken ct = default)
    {
        await _api.SetShuffleAsync(on, null, ct).ConfigureAwait(false);
        Optimistic(s => s with { Shuffle = on });
        RefreshSoon();
    }

    public async Task<RepeatMode> CycleRepeatAsync(CancellationToken ct = default)
    {
        var next = (Last?.Repeat ?? RepeatMode.Off) switch
        {
            RepeatMode.Off => RepeatMode.Context,
            RepeatMode.Context => RepeatMode.Track,
            _ => RepeatMode.Off,
        };
        await _api.SetRepeatAsync(next, null, ct).ConfigureAwait(false);
        Optimistic(s => s with { Repeat = next });
        RefreshSoon();
        return next;
    }

    public async Task SetVolumeAsync(int percent, CancellationToken ct = default)
    {
        percent = Math.Clamp(percent, 0, 100);
        await _api.SetVolumeAsync(percent, ct).ConfigureAwait(false);
        Optimistic(s => s with { Device = s.Device is { } d ? d with { VolumePercent = percent } : null });
        RefreshSoon();
    }

    public async Task TransferAsync(string deviceId, CancellationToken ct = default)
    {
        await _api.TransferAsync(deviceId, play: Last?.IsPlaying ?? true, ct).ConfigureAwait(false);
        RefreshSoon();
    }

    /// <summary>
    /// Plays a playlist or album. <paramref name="startUri"/> starts at that song; otherwise
    /// <paramref name="shuffle"/> starts at a random song of <paramref name="trackCount"/>,
    /// because Spotify starts a shuffled context at its first song.
    /// A null <paramref name="shuffle"/> or <paramref name="repeat"/> leaves that setting as it is.
    /// </summary>
    public async Task PlayContextAsync(
        string contextUri,
        string? startUri,
        bool? shuffle,
        int trackCount,
        RepeatMode? repeat = null,
        CancellationToken ct = default)
    {
        int? position = startUri is null && shuffle == true && trackCount > 1 ? Random.Shared.Next(trackCount) : null;
        await PlayAsync(new PlayRequest(ContextUri: contextUri, OffsetUri: startUri, OffsetPosition: position), shuffle, repeat, ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Plays Liked Songs, as a context if Spotify accepts the collection URI, otherwise as a
    /// list of up to <see cref="MaxUris"/> songs (which loses "continue through all liked songs").
    /// </summary>
    public async Task PlayLikedAsync(
        int likedCount,
        Func<CancellationToken, Task<IReadOnlyList<TrackInfo>>> loadLiked,
        string? startUri,
        bool? shuffle,
        RepeatMode? repeat = null,
        CancellationToken ct = default)
    {
        _userId ??= (await _api.GetMeAsync(ct).ConfigureAwait(false)).Id;
        try
        {
            await PlayContextAsync(Endpoints.LikedSongsContext(_userId), startUri, shuffle, likedCount, repeat, ct).ConfigureAwait(false);
        }
        catch (SpotifyApiException e) when (e.Status is 400 or 403 or 404 && !e.IsNoActiveDevice)
        {
            var liked = await loadLiked(ct).ConfigureAwait(false);
            var uris = liked.Select(t => t.Uri).ToList();
            if (startUri is not null)
            {
                var i = uris.IndexOf(startUri);
                if (i > 0)
                    uris = uris.Skip(i).Concat(uris.Take(i)).ToList();
            }
            else if (shuffle == true)
            {
                uris = uris.OrderBy(_ => Random.Shared.Next()).ToList();
            }
            await PlayAsync(new PlayRequest(Uris: uris.Take(MaxUris).ToList()), shuffle, repeat, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Upper bound for a uris list in one play request; Spotify documents no limit.</summary>
    public const int MaxUris = 100;

    public Task PlayTracksAsync(IReadOnlyList<string> uris, CancellationToken ct = default) =>
        PlayAsync(new PlayRequest(Uris: uris.Take(MaxUris).ToList()), null, null, ct);

    async Task PlayAsync(PlayRequest request, bool? shuffle, RepeatMode? repeat, CancellationToken ct)
    {
        string? device = null;
        if (Last?.Device is not { IsActive: true })
            device = await FindOrLaunchDeviceAsync(ct).ConfigureAwait(false);

        if (shuffle is { } on)
        {
            try
            {
                await _api.SetShuffleAsync(on, device, ct).ConfigureAwait(false);
            }
            catch (SpotifyApiException e) when (e.IsNoActiveDevice)
            {
                // Our cached state was stale; find a device and carry on.
                device ??= await FindOrLaunchDeviceAsync(ct).ConfigureAwait(false);
                await _api.SetShuffleAsync(on, device, ct).ConfigureAwait(false);
            }
        }

        try
        {
            await _api.PlayAsync(request, device, ct).ConfigureAwait(false);
        }
        catch (SpotifyApiException e) when (e.IsNoActiveDevice && device is null)
        {
            device = await FindOrLaunchDeviceAsync(ct).ConfigureAwait(false);
            await _api.PlayAsync(request, device, ct).ConfigureAwait(false);
        }

        // After play, not before: by now the device is certainly active.
        if (repeat is { } mode)
            await _api.SetRepeatAsync(mode, device, ct).ConfigureAwait(false);

        Optimistic(s => s with { IsPlaying = true, Shuffle = shuffle ?? s.Shuffle, Repeat = repeat ?? s.Repeat });
        RefreshSoon();
    }

    /// <summary>The active device, else this PC's Spotify app, else any device; launches Spotify if none.</summary>
    async Task<string> FindOrLaunchDeviceAsync(CancellationToken ct)
    {
        if (PickDevice(await _api.GetDevicesAsync(ct).ConfigureAwait(false)) is { } id)
            return id;

        if (!_launcher.TryLaunch())
            throw new NoDeviceException("No Spotify device is available and the Spotify app could not be started.");

        var deadline = _now() + LaunchWait;
        while (_now() < deadline)
        {
            await Task.Delay(1000, ct).ConfigureAwait(false);
            if (PickDevice(await _api.GetDevicesAsync(ct).ConfigureAwait(false)) is { } found)
                return found;
        }
        throw new NoDeviceException("Started Spotify, but it did not show up as a device. Try again in a few seconds.");
    }

    internal string? PickDevice(IReadOnlyList<DeviceInfo> devices)
    {
        var usable = devices.Where(d => d.Id is not null && !d.IsRestricted).ToList();
        return (usable.FirstOrDefault(d => d.IsActive)
                ?? usable.FirstOrDefault(d => d.Type == "Computer" && string.Equals(d.Name, _launcher.ThisComputerName, StringComparison.OrdinalIgnoreCase))
                ?? usable.FirstOrDefault(d => d.Type == "Computer")
                ?? usable.FirstOrDefault())?.Id;
    }
}
