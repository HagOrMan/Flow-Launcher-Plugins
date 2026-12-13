using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Api;
using Xunit;

namespace SpotifyPlayer.Tests;

public class SpotifyJsonTests
{
    [Fact]
    public void Playlists_current_shape_reads_count_from_items()
    {
        var items = Fixture.Json("playlists_2026.json").GetProperty("items").EnumerateArray()
            .Select(SpotifyJson.Playlist).ToList();

        var mix = items[0]!;
        Assert.Equal("pl_owned_1", mix.Id);
        Assert.Equal("Test Mix", mix.Name);
        Assert.Equal(42, mix.TrackCount);
        Assert.Equal("user_test", mix.OwnerId);
        Assert.Equal("snap_a", mix.SnapshotId);
        Assert.Equal("https://example.invalid/pl1-640.jpg", mix.Art.Large);
        Assert.Equal("https://example.invalid/pl1-300.jpg", mix.Art.Small); // smallest >= 64 px

        var followed = items[1]!;
        Assert.Equal(7, followed.TrackCount);
        Assert.Equal("other_user", followed.OwnerName); // falls back to id when display_name is null
        Assert.Equal("https://example.invalid/pl2.jpg", followed.Art.Small);
    }

    [Fact]
    public void Playlists_legacy_shape_reads_count_from_tracks()
    {
        var p = SpotifyJson.Playlist(Fixture.Json("playlists_legacy.json").GetProperty("items")[0])!;
        Assert.Equal(3, p.TrackCount);
        Assert.Null(p.Art.Large);
    }

    [Fact]
    public void Playlist_items_current_shape_skips_local_and_null_and_reads_episodes()
    {
        var tracks = Fixture.Json("playlist_items_2026.json").GetProperty("items").EnumerateArray()
            .Select(SpotifyJson.PlaylistEntry).OfType<TrackInfo>().ToList();

        Assert.Equal(2, tracks.Count);
        var song = tracks[0];
        Assert.Equal("spotify:track:trk1", song.Uri);
        Assert.Equal("Artist A, Artist B", song.Artists);
        Assert.Equal("Album One", song.AlbumName);
        Assert.Equal(187000, song.DurationMs);
        Assert.Equal("https://example.invalid/alb1-64.jpg", song.Art.Small);

        var episode = tracks[1];
        Assert.True(episode.IsEpisode);
        Assert.Equal("A Podcast", episode.Artists);
        Assert.Equal("https://example.invalid/ep1.jpg", episode.Art.Large);
    }

    [Fact]
    public void Playlist_items_legacy_shape_reads_track_key()
    {
        var t = SpotifyJson.PlaylistEntry(Fixture.Json("playlist_items_legacy.json").GetProperty("items")[0]);
        Assert.Equal("Old Shape Song", t!.Name);
    }

    [Fact]
    public void Saved_album_wrapper_and_album_tracks_inherit_album_art()
    {
        var album = SpotifyJson.Album(Fixture.Json("saved_albums.json").GetProperty("items")[0])!;
        Assert.Equal("alb1", album.Id);
        Assert.Equal(12, album.TrackCount);
        Assert.Equal("2019-05-17", album.ReleaseDate);

        var tracks = Fixture.Json("album_tracks.json").GetProperty("items").EnumerateArray()
            .Select(e => SpotifyJson.Track(e, album)).OfType<TrackInfo>().ToList();
        Assert.Equal(2, tracks.Count);
        Assert.All(tracks, t => Assert.Equal(album.Art, t.Art));
        Assert.All(tracks, t => Assert.Equal("Album One", t.AlbumName));
    }

    [Fact]
    public void Playback_state()
    {
        var now = DateTimeOffset.UtcNow;
        var st = SpotifyJson.Playback(Fixture.Json("playback.json"), now);
        Assert.True(st.IsPlaying);
        Assert.True(st.Shuffle);
        Assert.Equal(RepeatMode.Context, st.Repeat);
        Assert.Equal("spotify:playlist:pl_owned_1", st.ContextUri);
        Assert.Equal(64, st.Device!.VolumePercent);
        Assert.Equal("First Song", st.Item!.Name);

        Assert.Equal(32_000, st.ProgressAt(now.AddSeconds(2)));
        Assert.Equal(187_000, st.ProgressAt(now.AddHours(1))); // clamped to duration
        Assert.Equal(30_000, (st with { IsPlaying = false }).ProgressAt(now.AddSeconds(5)));
    }

    [Fact]
    public void Queue_and_devices()
    {
        var q = SpotifyJson.Queue(Fixture.Json("queue.json"));
        Assert.Equal("spotify:track:trk1", q.Current!.Uri);
        Assert.Equal(["spotify:track:q1", "spotify:track:q2"], q.Queue.Select(t => t.Uri));

        var devices = SpotifyJson.Devices(Fixture.Json("devices.json"));
        Assert.Equal(3, devices.Count);
        Assert.Null(devices[2].Id);
        Assert.Null(devices[2].VolumePercent);
        Assert.True(devices[2].IsRestricted);
    }

    [Fact]
    public void Garbage_degrades_to_null_instead_of_throwing()
    {
        var e = System.Text.Json.JsonDocument.Parse("""{ "id": 5, "name": [], "images": "nope" }""").RootElement;
        Assert.Null(SpotifyJson.Track(e));
        Assert.Null(SpotifyJson.Playlist(e));
        Assert.Equal(Artwork.None, SpotifyJson.Images(e));
    }
}
