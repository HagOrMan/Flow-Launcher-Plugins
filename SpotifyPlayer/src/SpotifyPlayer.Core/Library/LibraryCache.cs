using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SpotifyPlayer.Core.Api;

namespace SpotifyPlayer.Core.Library;

/// <summary>
/// In-memory cache of the user's playlists, saved albums and Liked Songs.
///
/// Stale data is returned at once while a refresh runs in the background, so typing in Flow
/// never waits on Spotify after the first load. Nothing is written to disk.
/// </summary>
public sealed class LibraryCache
{
    static readonly TimeSpan ListTtl = TimeSpan.FromMinutes(10);

    readonly ISpotifyApi _api;
    readonly Func<DateTimeOffset> _now;
    readonly Cached<IReadOnlyList<PlaylistInfo>> _playlists;
    readonly Cached<IReadOnlyList<AlbumInfo>> _albums;
    readonly Cached<IReadOnlyList<TrackInfo>> _liked;
    readonly Cached<UserInfo> _me;
    readonly Cached<StrongBox<int>> _likedCount;

    /// <summary>Keyed by playlist id + snapshot id, so an edited playlist is refetched and an unchanged one never is.</summary>
    readonly ConcurrentDictionary<string, Task<IReadOnlyList<TrackInfo>>> _playlistTracks = new();

    /// <summary>Albums don't change; cached for the session.</summary>
    readonly ConcurrentDictionary<string, Task<IReadOnlyList<TrackInfo>>> _albumTracks = new();

    public LibraryCache(ISpotifyApi api, Func<DateTimeOffset>? now = null)
    {
        _api = api;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _playlists = new(ct => _api.GetMyPlaylistsAsync(ct), ListTtl, _now);
        _albums = new(ct => _api.GetSavedAlbumsAsync(ct), ListTtl, _now);
        _liked = new(ct => _api.GetLikedTracksAsync(ct), ListTtl, _now);
        _me = new(ct => _api.GetMeAsync(ct), TimeSpan.FromDays(1), _now);
        _likedCount = new(async ct => new StrongBox<int>(await _api.GetLikedCountAsync(ct).ConfigureAwait(false)), ListTtl, _now);
    }

    /// <summary>Raised when a background refresh lands, so open results can be re-queried.</summary>
    public event Action? Refreshed
    {
        add { _playlists.Refreshed += value; _albums.Refreshed += value; _liked.Refreshed += value; }
        remove { _playlists.Refreshed -= value; _albums.Refreshed -= value; _liked.Refreshed -= value; }
    }

    public Task<IReadOnlyList<PlaylistInfo>> PlaylistsAsync(CancellationToken ct) => _playlists.GetAsync(ct);
    public Task<IReadOnlyList<AlbumInfo>> AlbumsAsync(CancellationToken ct) => _albums.GetAsync(ct);
    public Task<IReadOnlyList<TrackInfo>> LikedAsync(CancellationToken ct) => _liked.GetAsync(ct);
    public Task<UserInfo> MeAsync(CancellationToken ct) => _me.GetAsync(ct);

    /// <summary>Liked Songs count: from the loaded list if there is one, else a one-item request.</summary>
    public async Task<int> LikedCountAsync(CancellationToken ct) =>
        _liked.Peek()?.Count ?? (await _likedCount.GetAsync(ct).ConfigureAwait(false)).Value;

    /// <summary>Already-loaded Liked Songs, or null; never triggers a request.</summary>
    public IReadOnlyList<TrackInfo>? LikedIfLoaded => _liked.Peek();

    public Task<IReadOnlyList<TrackInfo>> PlaylistTracksAsync(PlaylistInfo playlist, CancellationToken ct)
    {
        if (playlist.IsLikedSongs)
            return LikedAsync(ct);
        var key = playlist.Id + "@" + playlist.SnapshotId;
        return Memo(_playlistTracks, key, () => _api.GetPlaylistTracksAsync(playlist.Id, CancellationToken.None));
    }

    public Task<IReadOnlyList<TrackInfo>> AlbumTracksAsync(AlbumInfo album, CancellationToken ct) =>
        Memo(_albumTracks, album.Id, () => _api.GetAlbumTracksAsync(album, CancellationToken.None));

    /// <summary>Drops everything; the next request refetches.</summary>
    public void Invalidate()
    {
        _playlists.Invalidate();
        _albums.Invalidate();
        _liked.Invalidate();
        _likedCount.Invalidate();
        _playlistTracks.Clear();
        _albumTracks.Clear();
    }

    /// <summary>
    /// Shares one fetch per key between callers. The fetch is not tied to any query's token:
    /// Flow cancels a query on every keystroke, and the result is still wanted. Failed
    /// fetches are evicted so the next call retries.
    /// </summary>
    static Task<T> Memo<T>(ConcurrentDictionary<string, Task<T>> map, string key, Func<Task<T>> fetch)
    {
        var task = map.GetOrAdd(key, _ => fetch());
        if (task.IsFaulted || task.IsCanceled)
        {
            map.TryRemove(new KeyValuePair<string, Task<T>>(key, task));
            task = map.GetOrAdd(key, _ => fetch());
        }
        return task;
    }

    sealed class Cached<T> where T : class
    {
        readonly Func<CancellationToken, Task<T>> _fetch;
        readonly TimeSpan _ttl;
        readonly Func<DateTimeOffset> _now;
        readonly object _gate = new();
        T? _value;
        DateTimeOffset _fetchedAt;
        Task<T>? _inflight;

        public Cached(Func<CancellationToken, Task<T>> fetch, TimeSpan ttl, Func<DateTimeOffset> now)
        {
            _fetch = fetch;
            _ttl = ttl;
            _now = now;
        }

        public event Action? Refreshed;

        public T? Peek()
        {
            lock (_gate)
                return _value;
        }

        public void Invalidate()
        {
            lock (_gate)
                _fetchedAt = DateTimeOffset.MinValue;
        }

        public Task<T> GetAsync(CancellationToken ct)
        {
            lock (_gate)
            {
                var fresh = _now() - _fetchedAt < _ttl;
                if (_value is not null && fresh)
                    return Task.FromResult(_value);

                // A fetch that completes synchronously finishes before this assignment, so a
                // completed task here is spent, not in flight.
                if (_inflight is null || _inflight.IsCompleted)
                    _inflight = StartFetch();
                if (_value is not null)
                    return Task.FromResult(_value); // stale: serve it, refresh behind
                return _inflight.WaitAsync(ct);
            }
        }

        async Task<T> StartFetch()
        {
            try
            {
                var value = await _fetch(CancellationToken.None).ConfigureAwait(false);
                bool hadValue;
                lock (_gate)
                {
                    hadValue = _value is not null;
                    _value = value;
                    _fetchedAt = _now();
                }
                if (hadValue)
                    Refreshed?.Invoke();
                return value;
            }
            finally
            {
                lock (_gate)
                    _inflight = null;
            }
        }
    }
}
