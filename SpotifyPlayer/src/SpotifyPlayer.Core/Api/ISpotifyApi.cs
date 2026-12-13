namespace SpotifyPlayer.Core.Api;

/// <summary>The Spotify Web API calls this plugin makes. Faked in tests.</summary>
public interface ISpotifyApi
{
    Task<UserInfo> GetMeAsync(CancellationToken ct);

    /// <summary>Null when no device is active (Spotify answers 204).</summary>
    Task<PlaybackState?> GetPlaybackAsync(CancellationToken ct);

    Task<QueueSnapshot> GetQueueAsync(CancellationToken ct);
    Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken ct);

    Task PlayAsync(PlayRequest request, string? deviceId, CancellationToken ct);
    Task PauseAsync(CancellationToken ct);
    Task NextAsync(CancellationToken ct);
    Task PreviousAsync(CancellationToken ct);
    Task SeekAsync(int positionMs, CancellationToken ct);
    Task SetShuffleAsync(bool on, string? deviceId, CancellationToken ct);
    Task SetRepeatAsync(RepeatMode mode, string? deviceId, CancellationToken ct);
    Task SetVolumeAsync(int percent, CancellationToken ct);
    Task AddToQueueAsync(string uri, CancellationToken ct);
    Task TransferAsync(string deviceId, bool play, CancellationToken ct);

    Task<IReadOnlyList<PlaylistInfo>> GetMyPlaylistsAsync(CancellationToken ct);
    Task<IReadOnlyList<TrackInfo>> GetPlaylistTracksAsync(string playlistId, CancellationToken ct);
    Task<IReadOnlyList<AlbumInfo>> GetSavedAlbumsAsync(CancellationToken ct);
    Task<IReadOnlyList<TrackInfo>> GetAlbumTracksAsync(AlbumInfo album, CancellationToken ct);
    Task<IReadOnlyList<TrackInfo>> GetLikedTracksAsync(CancellationToken ct);

    /// <summary>Size of Liked Songs from a one-item page, without loading them all.</summary>
    Task<int> GetLikedCountAsync(CancellationToken ct);
}
