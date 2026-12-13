using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Api;
using Xunit;

namespace SpotifyPlayer.Tests;

public class PlayerTests
{
    readonly FakeApi _api = new();
    readonly FakeLauncher _launcher = new();

    Player NewPlayer() => new(_api, _launcher);

    static DeviceInfo Device(string id, string name, string type, bool active = false, bool restricted = false) =>
        new(id, name, type, active, restricted, 50);

    static SpotifyApiException NoDevice() => new(404, "No active device found", "NO_ACTIVE_DEVICE");

    [Fact]
    public void Picks_active_then_this_pc_then_any_computer()
    {
        var p = NewPlayer();
        Assert.Equal("phone", p.PickDevice([Device("pc2", "OTHER-PC", "Computer"), Device("phone", "Phone", "Smartphone", active: true)]));
        Assert.Equal("pc", p.PickDevice([Device("pc2", "OTHER-PC", "Computer"), Device("pc", "test-pc", "Computer")]));
        Assert.Equal("pc2", p.PickDevice([Device("phone", "Phone", "Smartphone"), Device("pc2", "OTHER-PC", "Computer")]));
        Assert.Null(p.PickDevice([Device("spk", "Speaker", "Speaker", restricted: true)]));
    }

    [Fact]
    public async Task Resume_with_no_active_device_transfers_to_this_pc()
    {
        _api.PlayError = (_, _) => NoDevice();
        _api.Devices = [Device("pc", "TEST-PC", "Computer")];

        await NewPlayer().ResumeAsync();

        Assert.Contains("transfer:pc:True", _api.Calls);
        Assert.Equal(0, _launcher.Launches);
    }

    [Fact]
    public async Task Launches_spotify_when_there_are_no_devices()
    {
        _launcher.OnLaunch = () => _api.Devices = [Device("pc", "TEST-PC", "Computer")];

        await NewPlayer().PlayContextAsync("spotify:playlist:p", null, true, 10);

        Assert.Equal(1, _launcher.Launches);
        var (request, device) = _api.Plays.Single();
        Assert.Equal("pc", device);
        Assert.Equal("spotify:playlist:p", request.ContextUri);
        Assert.InRange(request.OffsetPosition!.Value, 0, 9); // shuffle starts at a random song
        Assert.Contains("shuffle:True:pc", _api.Calls);
    }

    [Fact]
    public async Task Starting_at_a_song_uses_its_uri_not_a_random_position()
    {
        _api.Devices = [Device("pc", "TEST-PC", "Computer", active: true)];
        await NewPlayer().PlayContextAsync("spotify:album:a", "spotify:track:t", true, 10);
        var (request, _) = _api.Plays.Single();
        Assert.Equal("spotify:track:t", request.OffsetUri);
        Assert.Null(request.OffsetPosition);
    }

    [Fact]
    public async Task Liked_songs_fall_back_to_a_track_list_when_the_collection_uri_is_refused()
    {
        _api.Devices = [Device("pc", "TEST-PC", "Computer", active: true)];
        _api.PlayError = (r, _) => r.ContextUri?.EndsWith(":collection") == true ? new SpotifyApiException(400, "Invalid context uri") : null;
        var liked = Enumerable.Range(0, 5).Select(i => T.Track($"l{i}")).ToList();

        await NewPlayer().PlayLikedAsync(liked.Count, _ => Task.FromResult<IReadOnlyList<TrackInfo>>(liked), "spotify:track:l2", null);

        var (request, _) = _api.Plays.Single();
        Assert.Equal(["l2", "l3", "l4", "l0", "l1"], request.Uris!.Select(u => u.Split(':')[^1]));
    }

    [Fact]
    public async Task Liked_songs_use_the_collection_context_when_accepted()
    {
        _api.Devices = [Device("pc", "TEST-PC", "Computer", active: true)];
        await NewPlayer().PlayLikedAsync(5, _ => throw new InvalidOperationException("should not load"), null, true);
        Assert.Equal("spotify:user:user_test:collection", _api.Plays.Single().Request.ContextUri);
    }

    [Fact]
    public async Task Previous_restarts_the_song_when_past_three_seconds()
    {
        _api.Playback = T.Playing("x", progressMs: 60_000);
        var p = NewPlayer();
        await p.RefreshAsync(TimeSpan.Zero);

        await p.PreviousAsync();

        Assert.Contains("seek:0", _api.Calls);
        Assert.DoesNotContain("previous", _api.Calls);
    }

    [Fact]
    public async Task Refresh_is_cached_for_max_age()
    {
        _api.Playback = T.Playing("x");
        var p = NewPlayer();
        await p.RefreshAsync(TimeSpan.FromSeconds(30));
        await p.RefreshAsync(TimeSpan.FromSeconds(30));
        Assert.Single(_api.Calls, c => c == "playback");
    }

    [Fact]
    public async Task Pause_updates_state_immediately()
    {
        _api.Playback = T.Playing("x");
        var p = NewPlayer();
        await p.RefreshAsync(TimeSpan.Zero);
        var changed = 0;
        p.Changed += () => changed++;

        await p.PauseAsync();

        Assert.False(p.Last!.IsPlaying);
        Assert.True(changed >= 1);
    }
}
