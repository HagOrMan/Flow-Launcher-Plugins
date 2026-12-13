using SpotifyPlayer.Core.Api;

namespace SpotifyPlayer.Core.Queue;

public sealed class UpNextItem
{
    public string Uri { get; set; } = "";
    public string Name { get; set; } = "";
    public string Artists { get; set; } = "";
    public string? ImageUrl { get; set; }
    public int DurationMs { get; set; }

    /// <summary>Playlist or album it was picked from, so "Play now" can continue in that list.</summary>
    public string? ContextUri { get; set; }

    public static UpNextItem From(TrackInfo t, string? contextUri) => new()
    {
        Uri = t.Uri,
        Name = t.Name,
        Artists = t.Artists,
        ImageUrl = t.Art.Small,
        DurationMs = t.DurationMs,
        ContextUri = contextUri,
    };
}

/// <summary>Persisted by the plugin (Flow's settings folder), so the queue survives a restart.</summary>
public sealed class UpNextState
{
    public List<UpNextItem> Items { get; set; } = [];

    /// <summary>Already sent to Spotify's queue: Spotify can't take it back, so it is no longer editable.</summary>
    public UpNextItem? Pending { get; set; }
}

/// <summary>
/// An editable queue layered on Spotify's, which can only be appended to.
///
/// Spotify's queue holds at most one song from here (<see cref="UpNextState.Pending"/>), and
/// only from <see cref="SendWindow"/> before the current song ends (or when Next is pressed in
/// the plugin, see <see cref="SendNextNowAsync"/>). Until then every item can be removed or
/// reordered freely. Songs queued in the Spotify app itself are untouched and play first,
/// because they are already ahead in Spotify's queue.
/// </summary>
public sealed class UpNextQueue : IDisposable
{
    static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(15);
    static readonly TimeSpan MaxPlayingDelay = TimeSpan.FromSeconds(10);
    static readonly TimeSpan MinDelay = TimeSpan.FromSeconds(2);
    static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(30);

    /// <summary>The next song is handed to Spotify this long before the current one ends.</summary>
    internal static readonly TimeSpan SendWindow = TimeSpan.FromSeconds(15);

    readonly UpNextState _state;
    readonly ISpotifyApi _api;
    readonly Player _player;
    readonly Action _save;
    readonly Action<Exception>? _onError;
    readonly object _gate = new();
    readonly SemaphoreSlim _tickGate = new(1, 1);
    readonly CancellationTokenSource _stop = new();
    readonly SemaphoreSlim _wake = new(0, 1);
    string? _lastSeenUri;
    Task? _pump;

    public UpNextQueue(UpNextState state, ISpotifyApi api, Player player, Action save, Action<Exception>? onError = null)
    {
        _state = state;
        _api = api;
        _player = player;
        _save = save;
        _onError = onError;
    }

    public event Action? Changed;

    public IReadOnlyList<UpNextItem> Items
    {
        get { lock (_gate) return _state.Items.ToList(); }
    }

    public UpNextItem? Pending
    {
        get { lock (_gate) return _state.Pending; }
    }

    bool HasWork
    {
        get { lock (_gate) return _state.Items.Count > 0 || _state.Pending is not null; }
    }

    // ---- editing --------------------------------------------------------------------------

    public int Add(UpNextItem item) => Edit(l => { l.Add(item); return l.Count; });

    /// <summary>Puts the item first among the editable items (after any pending one).</summary>
    public void AddNext(UpNextItem item) => Edit(l => { l.Insert(0, item); return 0; });

    public void AddRange(IEnumerable<UpNextItem> items) => Edit(l => { l.AddRange(items); return 0; });

    public bool RemoveAt(int index) => Edit(l =>
    {
        if (index < 0 || index >= l.Count)
            return false;
        l.RemoveAt(index);
        return true;
    });

    public bool Move(int from, int to) => Edit(l =>
    {
        if (from < 0 || from >= l.Count || to < 0 || to >= l.Count || from == to)
            return false;
        var item = l[from];
        l.RemoveAt(from);
        l.Insert(to, item);
        return true;
    });

    public void Clear() => Edit(l => { l.Clear(); return 0; });

    public UpNextItem? Take(int index) => Edit(l =>
    {
        if (index < 0 || index >= l.Count)
            return null;
        var item = l[index];
        l.RemoveAt(index);
        return item;
    });

    /// <summary>Position (1-based) of a song among the editable items, or 0.</summary>
    public int PositionOf(string uri)
    {
        lock (_gate)
            return _state.Items.FindIndex(i => i.Uri == uri) + 1;
    }

    T Edit<T>(Func<List<UpNextItem>, T> change)
    {
        T result;
        lock (_gate)
            result = change(_state.Items);
        _save();
        Changed?.Invoke();
        Kick();
        return result;
    }

    // ---- pump -----------------------------------------------------------------------------

    /// <summary>Starts the background loop. It sleeps while there is nothing to send.</summary>
    public void Start()
    {
        _pump ??= Task.Run(PumpAsync);
        Kick();
    }

    /// <summary>Wakes the loop now, e.g. after an edit.</summary>
    public void Kick()
    {
        try
        {
            if (_wake.CurrentCount == 0)
                _wake.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    async Task PumpAsync()
    {
        var ct = _stop.Token;
        while (!ct.IsCancellationRequested)
        {
            TimeSpan? delay;
            try
            {
                delay = HasWork ? await TickAsync(ct).ConfigureAwait(false) : null;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                _onError?.Invoke(e);
                delay = ErrorDelay;
            }

            try
            {
                if (delay is { } d)
                    await _wake.WaitAsync(d, ct).ConfigureAwait(false);
                else
                    await _wake.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>One reconcile step. Returns how long to wait before the next one.</summary>
    public async Task<TimeSpan> TickAsync(CancellationToken ct)
    {
        await _tickGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var playback = await _player.RefreshAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
            if (playback?.Item is null)
                return IdleDelay;

            var current = playback.Item.Uri;
            var changed = current != _lastSeenUri;
            _lastSeenUri = current;

            var pending = Pending;
            if (pending is not null)
            {
                if (current == pending.Uri)
                {
                    SetPending(null);
                }
                else if (changed)
                {
                    // Only a track change can make the pending song vanish (skipped past, or
                    // Spotify restarted and lost its queue), so the queue is only read then.
                    var queue = await _api.GetQueueAsync(ct).ConfigureAwait(false);
                    if (!queue.Queue.Any(t => t.Uri == pending.Uri))
                        SetPending(null);
                }
            }

            var now = DateTimeOffset.UtcNow;
            if (Pending is null && ShouldSend(playback, now))
                await SendFirstAsync(ct).ConfigureAwait(false);

            return NextDelay(playback, now, waitingToSend: Pending is null && Peek() is not null);
        }
        finally
        {
            _tickGate.Release();
        }
    }

    /// <summary>
    /// Hands the first item to Spotify now, so a skip lands on it rather than on the next song
    /// of the playlist. No-op if a song is already pending or the list is empty.
    /// </summary>
    public async Task SendNextNowAsync(CancellationToken ct = default)
    {
        await _tickGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Pending is null)
                await SendFirstAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _tickGate.Release();
        }
    }

    async Task SendFirstAsync(CancellationToken ct)
    {
        if (Peek() is not { } next)
            return;
        await _api.AddToQueueAsync(next.Uri, ct).ConfigureAwait(false);
        lock (_gate)
        {
            // Edits may have happened during the await; remove the sent item by identity.
            _state.Items.Remove(next);
            _state.Pending = next;
        }
        _save();
        Changed?.Invoke();
    }

    internal static bool ShouldSend(PlaybackState playback, DateTimeOffset now) =>
        playback is { IsPlaying: true, Item: { } item } && item.DurationMs - playback.ProgressAt(now) <= SendWindow.TotalMilliseconds;

    UpNextItem? Peek()
    {
        lock (_gate)
            return _state.Items.Count > 0 ? _state.Items[0] : null;
    }

    void SetPending(UpNextItem? item)
    {
        lock (_gate)
            _state.Pending = item;
        _save();
        Changed?.Invoke();
    }

    /// <summary>
    /// Wakes when the send window opens (if a song is waiting to be sent) or just after the
    /// current song ends (to see the pending one start), capped so skips are noticed.
    /// </summary>
    internal static TimeSpan NextDelay(PlaybackState playback, DateTimeOffset now, bool waitingToSend)
    {
        if (!playback.IsPlaying || playback.Item is null)
            return IdleDelay;
        var remaining = TimeSpan.FromMilliseconds(playback.Item.DurationMs - playback.ProgressAt(now));
        var delay = waitingToSend && remaining > SendWindow
            ? remaining - SendWindow
            : remaining + TimeSpan.FromSeconds(1);
        if (delay < MinDelay)
            return MinDelay;
        return delay > MaxPlayingDelay ? MaxPlayingDelay : delay;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
