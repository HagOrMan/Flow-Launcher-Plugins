using System.Text.Json;

namespace SpotifyPlayer.Core.Api;

/// <summary>
/// Turns Spotify Web API JSON into the records in Models.cs.
///
/// Every field is optional here on purpose. Spotify renames and removes fields without a
/// version bump (February 2026: playlist <c>tracks</c> became <c>items</c>, and a playlist
/// entry's <c>track</c> became <c>item</c>), so each read accepts every known spelling and a
/// missing field degrades to a default instead of throwing. Add new spellings to the
/// <c>Any(...)</c> lists; the fixture tests cover both shapes.
/// </summary>
public static class SpotifyJson
{
    public static TrackInfo? Track(JsonElement e, AlbumInfo? album = null)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return null;
        var uri = e.Str("uri");
        if (string.IsNullOrEmpty(uri) || e.Bool("is_local") || uri.StartsWith("spotify:local:", StringComparison.Ordinal))
            return null;

        var isEpisode = e.Str("type") == "episode";
        string artists;
        Artwork art;
        string? albumName, albumUri;
        if (isEpisode)
        {
            var show = e.Obj("show");
            artists = show?.Str("name") ?? "";
            art = Images(e);
            if (art.Large is null)
                art = Images(show);
            albumName = show?.Str("name");
            albumUri = show?.Str("uri");
        }
        else
        {
            artists = ArtistNames(e);
            var al = e.Obj("album");
            art = al is { } alEl ? Images(alEl) : album?.Art ?? Artwork.None;
            albumName = al?.Str("name") ?? album?.Name;
            albumUri = al?.Str("uri") ?? album?.Uri;
        }

        return new TrackInfo(
            uri,
            e.Str("id"),
            e.Str("name") ?? "(untitled)",
            artists,
            albumName,
            albumUri,
            art,
            e.Int("duration_ms"),
            isEpisode);
    }

    /// <summary>An entry of GET /playlists/{id}/items: <c>{ added_at, item }</c> (formerly <c>track</c>).</summary>
    public static TrackInfo? PlaylistEntry(JsonElement e) =>
        e.Any("item", "track") is { } t ? Track(t) : null;

    /// <summary>An entry of GET /me/tracks: <c>{ added_at, track }</c>.</summary>
    public static TrackInfo? SavedTrack(JsonElement e) =>
        e.Any("track", "item") is { } t ? Track(t) : null;

    public static PlaylistInfo? Playlist(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || e.Str("id") is not { } id)
            return null;
        var owner = e.Obj("owner");
        var count = e.Any("items", "tracks") is { } t && t.ValueKind == JsonValueKind.Object ? t.Int("total") : 0;
        return new PlaylistInfo(
            id,
            e.Str("uri") ?? $"spotify:playlist:{id}",
            e.Str("name") ?? "(untitled)",
            owner?.Str("id"),
            owner?.Str("display_name") ?? owner?.Str("id"),
            count,
            Images(e),
            e.Str("snapshot_id"));
    }

    /// <summary>Accepts a saved-album wrapper (<c>{ added_at, album }</c>) or a bare album.</summary>
    public static AlbumInfo? Album(JsonElement e)
    {
        if (e.Obj("album") is { } inner)
            e = inner;
        if (e.ValueKind != JsonValueKind.Object || e.Str("id") is not { } id)
            return null;
        var count = e.Int("total_tracks");
        if (count == 0 && e.Any("tracks", "items") is { ValueKind: JsonValueKind.Object } t)
            count = t.Int("total");
        return new AlbumInfo(
            id,
            e.Str("uri") ?? $"spotify:album:{id}",
            e.Str("name") ?? "(untitled)",
            ArtistNames(e),
            count,
            Images(e),
            e.Str("release_date"));
    }

    public static DeviceInfo? Device(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return null;
        int? volume = e.Has("volume_percent") ? e.Int("volume_percent") : null;
        return new DeviceInfo(
            e.Str("id"),
            e.Str("name") ?? "Unknown device",
            e.Str("type") ?? "Unknown",
            e.Bool("is_active"),
            e.Bool("is_restricted"),
            volume);
    }

    public static IReadOnlyList<DeviceInfo> Devices(JsonElement root) =>
        root.Arr("devices").Select(Device).OfType<DeviceInfo>().ToList();

    public static PlaybackState Playback(JsonElement e, DateTimeOffset fetchedAt)
    {
        var repeat = e.Str("repeat_state") switch
        {
            "track" => RepeatMode.Track,
            "context" => RepeatMode.Context,
            _ => RepeatMode.Off,
        };
        return new PlaybackState(
            e.Bool("is_playing"),
            e.Int("progress_ms"),
            e.Obj("item") is { } item ? Track(item) : null,
            e.Obj("device") is { } d ? Device(d) : null,
            e.Bool("shuffle_state"),
            repeat,
            e.Obj("context")?.Str("uri"),
            fetchedAt);
    }

    public static QueueSnapshot Queue(JsonElement e) => new(
        e.Obj("currently_playing") is { } c ? Track(c) : null,
        e.Arr("queue").Select(t => Track(t)).OfType<TrackInfo>().ToList());

    public static UserInfo User(JsonElement e) =>
        new(e.Str("id") ?? "", e.Str("display_name"));

    /// <summary>Picks the largest image and the smallest one at least 64 px wide.</summary>
    public static Artwork Images(JsonElement? e)
    {
        if (e is not { } el)
            return Artwork.None;
        var images = el.Arr("images")
            .Select(i => (Url: i.Str("url"), Width: i.Int("width")))
            .Where(i => !string.IsNullOrEmpty(i.Url))
            .ToList();
        if (images.Count == 0)
            return Artwork.None;
        // Spotify sends 0/null widths for some user-uploaded playlist covers: treat as unknown.
        var known = images.Where(i => i.Width > 0).OrderBy(i => i.Width).ToList();
        if (known.Count == 0)
            return new Artwork(images[^1].Url, images[0].Url);
        var small = known.FirstOrDefault(i => i.Width >= 64);
        return new Artwork(small.Url ?? known[^1].Url, known[^1].Url);
    }

    static string ArtistNames(JsonElement e) =>
        string.Join(", ", e.Arr("artists").Select(a => a.Str("name")).Where(n => !string.IsNullOrEmpty(n)));

    // ---- tolerant accessors ------------------------------------------------------------

    internal static JsonElement? Obj(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object
            ? v
            : null;

    internal static JsonElement? Any(this JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                return v;
        return null;
    }

    internal static bool Has(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null;

    internal static string? Str(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    internal static int Int(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt64(out var n)
            ? (int)Math.Clamp(n, int.MinValue, int.MaxValue)
            : 0;

    internal static bool Bool(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    internal static IEnumerable<JsonElement> Arr(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray()
            : [];

    internal static JsonElement? Obj(this JsonElement? e, string name) => e is { } el ? el.Obj(name) : null;

    internal static string? Str(this JsonElement? e, string name) => e is { } el ? el.Str(name) : null;
}
