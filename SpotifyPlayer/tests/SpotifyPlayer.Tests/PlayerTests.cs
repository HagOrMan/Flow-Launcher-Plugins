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
    public async Task Picking_a_song_applies_shuffle_before_play_and_repeat_after()
    {
        _api.Devices = [Device("pc", "TEST-PC", "Computer", active: true)];
        await NewPlayer().PlayContextAsync("spotify:playlist:p", "spotify:track:t", true, 10, RepeatMode.Context);

        var shuffle = _api.Calls.IndexOf("shuffle:True:pc");
        var play = _api.Calls.IndexOf("play");
        var repeat = _api.Calls.IndexOf("repeat:Context:pc");
        Assert.True(shuffle >= 0 && shuffle < play && play < repeat, string.Join(", ", _api.Calls));
        Assert.Equal("spotify:track:t", _api.Plays.Single().Request.OffsetUri);
    }

    [Fact]
    public async Task Null_repeat_leaves_repeat_alone()
    {
        _api.Devices = [Device("pc", "TEST-PC", "Computer", active: true)];
        await NewPlayer().PlayContextAsync("spotify:album:a", null, false, 10);
        Assert.DoesNotContain(_api.Calls, c => c.StartsWith("repeat"));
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
    public async Task Stale_state_from_spotify_does_not_undo_a_pause()
    {
        _api.Playback = T.Playing("x");
        var p = NewPlayer();
        await p.RefreshAsync(TimeSpan.Zero);

        await p.PauseAsync();
        await p.RefreshAsync(TimeSpan.Zero); // Spotify still says playing

        Assert.False(p.Last!.IsPlaying);
    }

    [Fact]
    public async Task Stale_volume_does_not_snap_back()
    {
        _api.Playback = T.Playing("x");
        var p = NewPlayer();
        await p.RefreshAsync(TimeSpan.Zero);

        await p.SetVolumeAsync(90);
        await p.RefreshAsync(TimeSpan.Zero); // Spotify still says 50

        Assert.Equal(90, p.Last!.Device!.VolumePercent);
    }

    [Fact]
    public async Task Shared_fetch_survives_the_first_caller_being_cancelled()
    {
        var gate = new TaskCompletionSource();
        var api = new SlowPlaybackApi(gate.Task) { Playback = T.Playing("x") };
        var p = new Player(api, _launcher);
        using var first = new CancellationTokenSource();

        var a = p.RefreshAsync(TimeSpan.Zero, first.Token);
        var b = p.RefreshAsync(TimeSpan.Zero, CancellationToken.None);
        first.Cancel();
        gate.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.Equal("Song x", (await b)!.Item!.Name);
    }

    sealed class SlowPlaybackApi(Task gate) : ISpotifyApi
    {
        readonly FakeApi _inner = new();
        public PlaybackState? Playback { set => _inner.Playback = value; }

        public async Task<PlaybackState?> GetPlaybackAsync(CancellationToken ct)
        {
            await gate;
            ct.ThrowIfCancellationRequested();
            return await _inner.GetPlaybackAsync(ct);
        }

        public Task<UserInfo> GetMeAsync(CancellationToken ct) => _inner.GetMeAsync(ct);
        public Task<QueueSnapshot> GetQueueAsync(CancellationToken ct) => _inner.GetQueueAsync(ct);
        public Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken ct) => _inner.GetDevicesAsync(ct);
        public Task PlayAsync(PlayRequest r, string? d, CancellationToken ct) => _inner.PlayAsync(r, d, ct);
        public Task PauseAsync(CancellationToken ct) => _inner.PauseAsync(ct);
        public Task NextAsync(CancellationToken ct) => _inner.NextAsync(ct);
        public Task PreviousAsync(CancellationToken ct) => _inner.PreviousAsync(ct);
        public Task SeekAsync(int ms, CancellationToken ct) => _inner.SeekAsync(ms, ct);
        public Task SetShuffleAsync(bool on, string? d, CancellationToken ct) => _inner.SetShuffleAsync(on, d, ct);
        public Task SetRepeatAsync(RepeatMode m, string? d, CancellationToken ct) => _inner.SetRepeatAsync(m, d, ct);
        public Task SetVolumeAsync(int v, CancellationToken ct) => _inner.SetVolumeAsync(v, ct);
        public Task AddToQueueAsync(string uri, CancellationToken ct) => _inner.AddToQueueAsync(uri, ct);
        public Task TransferAsync(string d, bool play, CancellationToken ct) => _inner.TransferAsync(d, play, ct);
        public Task<IReadOnlyList<PlaylistInfo>> GetMyPlaylistsAsync(CancellationToken ct) => _inner.GetMyPlaylistsAsync(ct);
        public Task<IReadOnlyList<TrackInfo>> GetPlaylistTracksAsync(string id, CancellationToken ct) => _inner.GetPlaylistTracksAsync(id, ct);
        public Task<IReadOnlyList<AlbumInfo>> GetSavedAlbumsAsync(CancellationToken ct) => _inner.GetSavedAlbumsAsync(ct);
        public Task<IReadOnlyList<TrackInfo>> GetAlbumTracksAsync(AlbumInfo a, CancellationToken ct) => _inner.GetAlbumTracksAsync(a, ct);
        public Task<IReadOnlyList<TrackInfo>> GetLikedTracksAsync(CancellationToken ct) => _inner.GetLikedTracksAsync(ct);
        public Task<int> GetLikedCountAsync(CancellationToken ct) => _inner.GetLikedCountAsync(ct);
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
