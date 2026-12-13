using System.Net;
using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Auth;
using SpotifyPlayer.Core.Library;
using Xunit;

namespace SpotifyPlayer.Tests;

public class PkceTests
{
    [Fact]
    public void Challenge_matches_rfc7636_appendix_b()
    {
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void Verifier_is_url_safe_and_long_enough()
    {
        var v = Pkce.NewVerifier();
        Assert.InRange(v.Length, 43, 128);
        Assert.Matches("^[A-Za-z0-9_-]+$", v);
    }

    [Fact]
    public void Callback_target_is_parsed()
    {
        var (path, query) = LoopbackReceiver.ParseTarget("/callback?code=abc%2F123&state=x+y&flag");
        Assert.Equal("/callback", path);
        Assert.Equal("abc/123", query["code"]);
        Assert.Equal("x y", query["state"]);
        Assert.Equal("", query["flag"]);
    }
}

public class AuthTests
{
    readonly FakeHandler _http = new();
    readonly MemoryTokenStore _store = new();
    DateTimeOffset _now = DateTimeOffset.UtcNow;

    SpotifyAuth Auth() => new(new HttpClient(_http), _store, () => "client-123", () => 5543, () => _now);

    [Fact]
    public async Task Valid_token_is_used_without_refreshing()
    {
        _store.Tokens = new TokenSet { AccessToken = "a", RefreshToken = "r", ExpiresAt = _now.AddMinutes(30) };
        Assert.Equal("a", await Auth().GetAccessTokenAsync(default));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Expiring_token_is_refreshed_and_rotated_refresh_token_saved()
    {
        _store.Tokens = new TokenSet { AccessToken = "a", RefreshToken = "r1", ExpiresAt = _now.AddSeconds(30) };
        _http.Respond(HttpStatusCode.OK, """{"access_token":"b","expires_in":3600,"refresh_token":"r2"}""");

        Assert.Equal("b", await Auth().GetAccessTokenAsync(default));

        var body = _http.Requests.Single().Body!;
        Assert.Contains("grant_type=refresh_token", body);
        Assert.Contains("refresh_token=r1", body);
        Assert.Contains("client_id=client-123", body);
        Assert.DoesNotContain("secret", body);
        Assert.Equal("r2", _store.Tokens!.RefreshToken);
    }

    [Fact]
    public async Task Refresh_keeps_old_refresh_token_when_none_is_returned()
    {
        _store.Tokens = new TokenSet { AccessToken = "a", RefreshToken = "r1", ExpiresAt = _now };
        _http.Respond(HttpStatusCode.OK, """{"access_token":"b","expires_in":3600}""");
        await Auth().GetAccessTokenAsync(default);
        Assert.Equal("r1", _store.Tokens!.RefreshToken);
    }

    [Fact]
    public async Task Revoked_refresh_token_signs_out()
    {
        _store.Tokens = new TokenSet { AccessToken = "a", RefreshToken = "r1", ExpiresAt = _now };
        _http.Respond(HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Refresh token revoked"}""");
        var auth = Auth();

        await Assert.ThrowsAsync<NotLoggedInException>(() => auth.GetAccessTokenAsync(default));

        Assert.Null(_store.Tokens);
        Assert.False(auth.IsLoggedIn);
    }

    [Fact]
    public void Authorize_url_uses_pkce_and_loopback_ip()
    {
        var url = Auth().BuildAuthorizeUrl("chal", "st");
        Assert.StartsWith("https://accounts.spotify.com/authorize?response_type=code&client_id=client-123", url);
        Assert.Contains("redirect_uri=http%3A%2F%2F127.0.0.1%3A5543%2Fcallback", url);
        Assert.Contains("code_challenge_method=S256&code_challenge=chal&state=st", url);
        Assert.Contains("user-modify-playback-state", Uri.UnescapeDataString(url));
    }
}

public class LibraryCacheTests
{
    readonly FakeApi _api = new();
    DateTimeOffset _now = DateTimeOffset.UtcNow;

    static PlaylistInfo Playlist(string id, string? snapshot = "s1") =>
        new(id, $"spotify:playlist:{id}", id, "u", "u", 1, Artwork.None, snapshot);

    [Fact]
    public async Task Fresh_list_is_served_from_cache()
    {
        _api.Playlists = () => [Playlist("a")];
        var cache = new LibraryCache(_api, () => _now);
        await cache.PlaylistsAsync(default);
        await cache.PlaylistsAsync(default);
        Assert.Equal(1, _api.PlaylistCalls);
    }

    [Fact]
    public async Task Stale_list_is_served_at_once_and_refreshed_behind()
    {
        _api.Playlists = () => [Playlist("a")];
        var cache = new LibraryCache(_api, () => _now);
        await cache.PlaylistsAsync(default);

        _api.Playlists = () => [Playlist("a"), Playlist("b")];
        var slow = new TaskCompletionSource();
        _api.PlaylistsGate = slow.Task;
        _now = _now.AddMinutes(11);
        var stale = await cache.PlaylistsAsync(default);
        Assert.Single(stale);
        Assert.Equal(2, _api.PlaylistCalls);

        var refreshed = new TaskCompletionSource();
        cache.Refreshed += () => refreshed.TrySetResult();
        slow.SetResult();
        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, (await cache.PlaylistsAsync(default)).Count);
        Assert.Equal(2, _api.PlaylistCalls);
    }

    [Fact]
    public async Task Fetch_that_completes_synchronously_is_not_mistaken_for_in_flight()
    {
        _api.Playlists = () => [Playlist("a")];
        var cache = new LibraryCache(_api, () => _now);
        await cache.PlaylistsAsync(default);
        _api.Playlists = () => [Playlist("a"), Playlist("b")];
        _now = _now.AddMinutes(11);
        Assert.Equal(2, (await cache.PlaylistsAsync(default)).Count);
        _api.Playlists = () => [Playlist("c")];
        _now = _now.AddMinutes(11);
        Assert.Equal("c", (await cache.PlaylistsAsync(default)).Single().Id);
        Assert.Equal(3, _api.PlaylistCalls);
    }

    [Fact]
    public async Task Playlist_tracks_are_refetched_only_when_the_snapshot_changes()
    {
        var cache = new LibraryCache(_api, () => _now);
        await cache.PlaylistTracksAsync(Playlist("a", "s1"), default);
        await cache.PlaylistTracksAsync(Playlist("a", "s1"), default);
        Assert.Equal(1, _api.PlaylistTrackCalls);
        await cache.PlaylistTracksAsync(Playlist("a", "s2"), default);
        Assert.Equal(2, _api.PlaylistTrackCalls);
    }
}

public class FormatTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(61_000, "1:01")]
    [InlineData(3_723_000, "1:02:03")]
    [InlineData(-5, "0:00")]
    public void Time(int ms, string expected) => Assert.Equal(expected, Format.Time(ms));

    [Theory]
    [InlineData("90", 90_000)]
    [InlineData("1:30", 90_000)]
    [InlineData(" 1:02:03 ", 3_723_000)]
    [InlineData("abc", null)]
    [InlineData("1:-2", null)]
    [InlineData("", null)]
    public void ParseTime(string text, int? expected) => Assert.Equal(expected, Format.ParseTime(text));
}
