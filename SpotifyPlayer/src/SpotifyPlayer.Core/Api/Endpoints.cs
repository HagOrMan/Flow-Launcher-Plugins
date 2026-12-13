namespace SpotifyPlayer.Core.Api;

/// <summary>
/// Every Spotify URL the plugin uses, in one place, so an endpoint rename is a one-line fix.
/// Checked against the Web API changelog through July 2026.
/// </summary>
public static class Endpoints
{
    public const string ApiBase = "https://api.spotify.com/v1/";
    public const string Authorize = "https://accounts.spotify.com/authorize";
    public const string Token = "https://accounts.spotify.com/api/token";

    /// <summary>Spotify caps every paged endpoint used here at 50.</summary>
    public const int PageSize = 50;

    public const string Me = "me";
    public const string Player = "me/player";
    public const string Devices = "me/player/devices";
    public const string Queue = "me/player/queue";
    public const string Play = "me/player/play";
    public const string Pause = "me/player/pause";
    public const string Next = "me/player/next";
    public const string Previous = "me/player/previous";
    public const string Seek = "me/player/seek";
    public const string Shuffle = "me/player/shuffle";
    public const string Repeat = "me/player/repeat";
    public const string Volume = "me/player/volume";

    public const string MyPlaylists = "me/playlists";
    public const string SavedAlbums = "me/albums";
    public const string LikedTracks = "me/tracks";

    /// <summary>Was <c>playlists/{id}/tracks</c> before February 2026.</summary>
    public static string PlaylistItems(string id) => $"playlists/{Uri.EscapeDataString(id)}/items";

    public static string AlbumTracks(string id) => $"albums/{Uri.EscapeDataString(id)}/tracks";

    /// <summary>
    /// Context URI for Liked Songs. Spotify does not document one; this form has worked for
    /// years, and <see cref="Player"/> falls back to a track list if it is refused.
    /// </summary>
    public static string LikedSongsContext(string userId) => $"spotify:user:{userId}:collection";
}
