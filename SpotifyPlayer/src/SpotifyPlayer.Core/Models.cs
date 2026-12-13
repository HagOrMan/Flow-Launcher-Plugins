namespace SpotifyPlayer.Core;

/// <summary>Cover art: <see cref="Small"/> for result icons, <see cref="Large"/> for the preview pane.</summary>
public sealed record Artwork(string? Small, string? Large)
{
    public static readonly Artwork None = new(null, null);
}

public sealed record TrackInfo(
    string Uri,
    string? Id,
    string Name,
    string Artists,
    string? AlbumName,
    string? AlbumUri,
    Artwork Art,
    int DurationMs,
    bool IsEpisode = false);

public sealed record PlaylistInfo(
    string Id,
    string Uri,
    string Name,
    string? OwnerId,
    string? OwnerName,
    int TrackCount,
    Artwork Art,
    string? SnapshotId)
{
    /// <summary>The user's Liked Songs, shown as a playlist. It has no real playlist id.</summary>
    public bool IsLikedSongs { get; init; }

    public const string LikedSongsId = "__liked__";
}

public sealed record AlbumInfo(
    string Id,
    string Uri,
    string Name,
    string Artists,
    int TrackCount,
    Artwork Art,
    string? ReleaseDate);

public sealed record DeviceInfo(
    string? Id,
    string Name,
    string Type,
    bool IsActive,
    bool IsRestricted,
    int? VolumePercent);

public enum RepeatMode { Off, Context, Track }

public sealed record PlaybackState(
    bool IsPlaying,
    int ProgressMs,
    TrackInfo? Item,
    DeviceInfo? Device,
    bool Shuffle,
    RepeatMode Repeat,
    string? ContextUri,
    DateTimeOffset FetchedAt)
{
    /// <summary>Progress extrapolated from the last fetch, so the scrubber can move between polls.</summary>
    public int ProgressAt(DateTimeOffset now)
    {
        if (!IsPlaying)
            return ProgressMs;
        var elapsed = (long)(now - FetchedAt).TotalMilliseconds;
        var p = ProgressMs + Math.Max(0, elapsed);
        var max = Item?.DurationMs ?? int.MaxValue;
        return (int)Math.Min(p, max);
    }
}

public sealed record QueueSnapshot(TrackInfo? Current, IReadOnlyList<TrackInfo> Queue);

public sealed record UserInfo(string Id, string? DisplayName);

/// <summary>Body of PUT /me/player/play. All null means "resume".</summary>
public sealed record PlayRequest(
    string? ContextUri = null,
    IReadOnlyList<string>? Uris = null,
    string? OffsetUri = null,
    int? OffsetPosition = null,
    int? PositionMs = null)
{
    public bool IsResume => ContextUri is null && Uris is null && OffsetUri is null && OffsetPosition is null && PositionMs is null;
}
