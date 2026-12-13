using System.Net;
using System.Text.Json;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Api;
using Xunit;

namespace SpotifyPlayer.Tests;

public class SpotifyClientTests
{
    readonly FakeHandler _http = new();
    readonly FakeTokens _tokens = new();

    SpotifyClient Client() => new(new HttpClient(_http), _tokens);

    [Fact]
    public async Task Play_sends_context_offset_and_device()
    {
        _http.Respond(HttpStatusCode.NoContent);
        await Client().PlayAsync(new PlayRequest(ContextUri: "spotify:playlist:p", OffsetUri: "spotify:track:t"), "dev 1", default);

        var (method, url, body, auth) = _http.Requests.Single();
        Assert.Equal(HttpMethod.Put, method);
        Assert.Equal("https://api.spotify.com/v1/me/player/play?device_id=dev%201", url);
        Assert.Equal("token-1", auth);
        using var doc = JsonDocument.Parse(body!);
        Assert.Equal("spotify:playlist:p", doc.RootElement.GetProperty("context_uri").GetString());
        Assert.Equal("spotify:track:t", doc.RootElement.GetProperty("offset").GetProperty("uri").GetString());
        Assert.False(doc.RootElement.TryGetProperty("uris", out _));
    }

    [Fact]
    public async Task Resume_sends_an_empty_body()
    {
        _http.Respond(HttpStatusCode.NoContent);
        await Client().PlayAsync(new PlayRequest(), null, default);
        Assert.Equal("", _http.Requests.Single().Body);
    }

    [Fact]
    public async Task No_content_playback_means_nothing_playing()
    {
        _http.Respond(HttpStatusCode.NoContent);
        Assert.Null(await Client().GetPlaybackAsync(default));
    }

    [Fact]
    public async Task Unauthorized_refreshes_once_and_retries()
    {
        _http.Respond(HttpStatusCode.Unauthorized, """{"error":{"status":401,"message":"The access token expired"}}""")
             .Respond(HttpStatusCode.OK, Fixture.Text("playback.json"));

        var st = await Client().GetPlaybackAsync(default);

        Assert.Equal("First Song", st!.Item!.Name);
        Assert.Equal(1, _tokens.Refreshes);
        Assert.Equal(["token-1", "token-2"], _http.Requests.Select(r => r.Auth));
    }

    [Fact]
    public async Task Second_unauthorized_is_an_error()
    {
        _http.Respond(HttpStatusCode.Unauthorized).Respond(HttpStatusCode.Unauthorized);
        var e = await Assert.ThrowsAsync<SpotifyApiException>(() => Client().GetPlaybackAsync(default));
        Assert.Equal(401, e.Status);
    }

    [Fact]
    public async Task No_active_device_reason_is_parsed()
    {
        _http.Respond(HttpStatusCode.NotFound, """{"error":{"status":404,"message":"Player command failed: No active device found","reason":"NO_ACTIVE_DEVICE"}}""");
        var e = await Assert.ThrowsAsync<SpotifyApiException>(() => Client().NextAsync(default));
        Assert.True(e.IsNoActiveDevice);
        Assert.Equal("NO_ACTIVE_DEVICE", e.Reason);
    }

    [Fact]
    public async Task Short_rate_limit_is_retried()
    {
        _http.Respond(HttpStatusCode.TooManyRequests, null, r => r.Headers.RetryAfter = new(TimeSpan.FromMilliseconds(10)))
             .Respond(HttpStatusCode.NoContent);
        await Client().PauseAsync(default);
        Assert.Equal(2, _http.Requests.Count);
    }

    [Fact]
    public async Task Long_rate_limit_is_surfaced()
    {
        _http.Respond(HttpStatusCode.TooManyRequests, """{"error":{"status":429,"message":"Too many requests","reason":"QUOTA_EXCEEDED"}}""",
            r => r.Headers.RetryAfter = new(TimeSpan.FromMinutes(5)));
        var e = await Assert.ThrowsAsync<SpotifyApiException>(() => Client().PauseAsync(default));
        Assert.Equal(429, e.Status);
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task Paging_follows_next_and_uses_the_items_endpoint()
    {
        var page1 = Fixture.Text("playlist_items_2026.json").Replace("\"next\": null",
            "\"next\": \"https://api.spotify.com/v1/playlists/p1/items?offset=50&limit=50\"");
        _http.Respond(HttpStatusCode.OK, page1)
             .Respond(HttpStatusCode.OK, Fixture.Text("playlist_items_legacy.json"));

        var tracks = await Client().GetPlaylistTracksAsync("p1", default);

        Assert.Equal(3, tracks.Count);
        Assert.StartsWith("https://api.spotify.com/v1/playlists/p1/items?limit=50", _http.Requests[0].Url);
        Assert.Equal("https://api.spotify.com/v1/playlists/p1/items?offset=50&limit=50", _http.Requests[1].Url);
    }

    [Fact]
    public async Task Add_to_queue_escapes_the_uri()
    {
        _http.Respond(HttpStatusCode.NoContent);
        await Client().AddToQueueAsync("spotify:track:abc", default);
        Assert.Equal("https://api.spotify.com/v1/me/player/queue?uri=spotify%3Atrack%3Aabc", _http.Requests.Single().Url);
        Assert.Equal(HttpMethod.Post, _http.Requests.Single().Method);
    }
}
