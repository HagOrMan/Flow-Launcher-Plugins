using System.Net;
using System.Text;
using System.Text.Json;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Api;
using SpotifyPlayer.Core.Auth;

namespace SpotifyPlayer.Tests;

static class Fixture
{
    public static string Text(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    public static JsonElement Json(string name) => JsonDocument.Parse(Text(name)).RootElement;
}

static class T
{
    public static TrackInfo Track(string id, int durationMs = 180_000) =>
        new($"spotify:track:{id}", id, $"Song {id}", "Artist", "Album", "spotify:album:x", Artwork.None, durationMs);

    public static PlaybackState Playing(string id, int progressMs = 0, bool isPlaying = true, int durationMs = 180_000) =>
        new(isPlaying, progressMs, Track(id, durationMs),
            new DeviceInfo("dev", "PC", "Computer", true, false, 50),
            false, RepeatMode.Off, null, DateTimeOffset.UtcNow);
}

/// <summary>Records calls; state is set directly by each test.</summary>
sealed class FakeApi : ISpotifyApi
{
    public PlaybackState? Playback;
    public List<TrackInfo> Queue = [];
    public List<DeviceInfo> Devices = [];
    public readonly List<string> Calls = [];
    public readonly List<string> Queued = [];
    public readonly List<(PlayRequest Request, string? Device)> Plays = [];
    public Func<PlayRequest, string?, Exception?>? PlayError;
    public int MeCalls;

    public Task<UserInfo> GetMeAsync(CancellationToken ct)
    {
        MeCalls++;
        return Task.FromResult(new UserInfo("user_test", "Test"));
    }

    public Task<PlaybackState?> GetPlaybackAsync(CancellationToken ct)
    {
        Calls.Add("playback");
        return Task.FromResult(Playback);
    }

    public Task<QueueSnapshot> GetQueueAsync(CancellationToken ct)
    {
        Calls.Add("queue");
        return Task.FromResult(new QueueSnapshot(Playback?.Item, Queue.ToList()));
    }

    public Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken ct)
    {
        Calls.Add("devices");
        return Task.FromResult<IReadOnlyList<DeviceInfo>>(Devices);
    }

    public Task PlayAsync(PlayRequest request, string? deviceId, CancellationToken ct)
    {
        Calls.Add("play");
        if (PlayError?.Invoke(request, deviceId) is { } e)
            throw e;
        Plays.Add((request, deviceId));
        return Task.CompletedTask;
    }

    public Task PauseAsync(CancellationToken ct) => Record("pause");
    public Task NextAsync(CancellationToken ct) => Record("next");
    public Task PreviousAsync(CancellationToken ct) => Record("previous");
    public Task SeekAsync(int positionMs, CancellationToken ct) => Record($"seek:{positionMs}");
    public Task SetShuffleAsync(bool on, string? deviceId, CancellationToken ct) => Record($"shuffle:{on}:{deviceId}");
    public Task SetRepeatAsync(RepeatMode mode, string? deviceId, CancellationToken ct) => Record($"repeat:{mode}:{deviceId}");
    public Task SetVolumeAsync(int percent, CancellationToken ct) => Record($"volume:{percent}");

    public Action<string>? OnAdd;

    public Task AddToQueueAsync(string uri, CancellationToken ct)
    {
        Calls.Add("add");
        OnAdd?.Invoke(uri);
        Queued.Add(uri);
        Queue.Add(T.Track(uri.Split(':')[^1]));
        return Task.CompletedTask;
    }

    public Task TransferAsync(string deviceId, bool play, CancellationToken ct) => Record($"transfer:{deviceId}:{play}");

    public Func<IReadOnlyList<PlaylistInfo>> Playlists = () => [];
    public Func<IReadOnlyList<TrackInfo>> Liked = () => [];
    public int PlaylistCalls;
    public int PlaylistTrackCalls;

    /// <summary>When set, playlist fetches wait for it, to simulate a slow network.</summary>
    public Task? PlaylistsGate;

    public async Task<IReadOnlyList<PlaylistInfo>> GetMyPlaylistsAsync(CancellationToken ct)
    {
        PlaylistCalls++;
        if (PlaylistsGate is { } gate)
            await gate;
        return Playlists();
    }

    public Task<IReadOnlyList<TrackInfo>> GetPlaylistTracksAsync(string playlistId, CancellationToken ct)
    {
        PlaylistTrackCalls++;
        return Task.FromResult<IReadOnlyList<TrackInfo>>([T.Track(playlistId + "_t")]);
    }

    public Task<IReadOnlyList<AlbumInfo>> GetSavedAlbumsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<AlbumInfo>>([]);
    public Task<IReadOnlyList<TrackInfo>> GetAlbumTracksAsync(AlbumInfo album, CancellationToken ct) => Task.FromResult<IReadOnlyList<TrackInfo>>([]);
    public Task<IReadOnlyList<TrackInfo>> GetLikedTracksAsync(CancellationToken ct) => Task.FromResult(Liked());
    public Task<int> GetLikedCountAsync(CancellationToken ct) => Task.FromResult(Liked().Count);

    Task Record(string call)
    {
        Calls.Add(call);
        return Task.CompletedTask;
    }
}

sealed class FakeLauncher : IDeviceLauncher
{
    public int Launches;
    public Action? OnLaunch;
    public string ThisComputerName { get; set; } = "TEST-PC";

    public bool TryLaunch()
    {
        Launches++;
        OnLaunch?.Invoke();
        return true;
    }
}

/// <summary>Answers HTTP requests from a queue of canned responses and records what was sent.</summary>
sealed class FakeHandler : HttpMessageHandler
{
    public readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> Responses = new();
    public readonly List<(HttpMethod Method, string Url, string? Body, string? Auth)> Requests = [];

    public FakeHandler Respond(HttpStatusCode status, string? json = null, Action<HttpResponseMessage>? tweak = null)
    {
        Responses.Enqueue(_ =>
        {
            var r = new HttpResponseMessage(status);
            if (json is not null)
                r.Content = new StringContent(json, Encoding.UTF8, "application/json");
            tweak?.Invoke(r);
            return r;
        });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Requests.Add((request.Method, request.RequestUri!.AbsoluteUri, body, request.Headers.Authorization?.Parameter));
        if (Responses.Count == 0)
            throw new InvalidOperationException($"Unexpected request {request.Method} {request.RequestUri}");
        return Responses.Dequeue()(request);
    }
}

sealed class FakeTokens : IAccessTokenProvider
{
    public int Refreshes;
    public string Current = "token-1";

    public Task<string> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult(Current);

    public Task<string> RefreshAsync(CancellationToken ct)
    {
        Refreshes++;
        Current = $"token-{Refreshes + 1}";
        return Task.FromResult(Current);
    }
}

sealed class MemoryTokenStore : ITokenStore
{
    public TokenSet? Tokens;
    public int Saves;

    public TokenSet? Load() => Tokens;

    public void Save(TokenSet? tokens)
    {
        Saves++;
        Tokens = tokens;
    }
}
