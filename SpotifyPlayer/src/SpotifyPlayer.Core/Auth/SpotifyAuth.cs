using System.Text.Json;
using SpotifyPlayer.Core.Api;

namespace SpotifyPlayer.Core.Auth;

public interface IAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken ct);

    /// <summary>Forces a refresh, e.g. after a 401.</summary>
    Task<string> RefreshAsync(CancellationToken ct);
}

public sealed class TokenSet
{
    public string AccessToken { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>Where tokens live. The plugin stores them DPAPI-encrypted in Flow's settings folder.</summary>
public interface ITokenStore
{
    TokenSet? Load();
    void Save(TokenSet? tokens);
}

/// <summary>Authorization-code flow with PKCE: no client secret exists anywhere.</summary>
public sealed class SpotifyAuth : IAccessTokenProvider
{
    public const string Scopes =
        "user-read-playback-state user-modify-playback-state user-read-currently-playing " +
        "playlist-read-private playlist-read-collaborative user-library-read";

    public const string CallbackPath = "/callback";

    /// <summary>Refresh this long before expiry so a request never races the deadline.</summary>
    static readonly TimeSpan ExpirySlack = TimeSpan.FromMinutes(2);

    readonly HttpClient _http;
    readonly ITokenStore _store;
    readonly Func<string> _clientId;
    readonly Func<int> _port;
    readonly Func<DateTimeOffset> _now;
    readonly SemaphoreSlim _gate = new(1, 1);
    TokenSet? _tokens;
    bool _loaded;

    public SpotifyAuth(HttpClient http, ITokenStore store, Func<string> clientId, Func<int> port, Func<DateTimeOffset>? now = null)
    {
        _http = http;
        _store = store;
        _clientId = clientId;
        _port = port;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public string RedirectUri => RedirectUriFor(_port());

    public static string RedirectUriFor(int port) => $"http://127.0.0.1:{port}{CallbackPath}";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_clientId());

    public bool IsLoggedIn => Tokens is { RefreshToken.Length: > 0 };

    TokenSet? Tokens
    {
        get
        {
            if (!_loaded)
            {
                _tokens = _store.Load();
                _loaded = true;
            }
            return _tokens;
        }
    }

    public string BuildAuthorizeUrl(string challenge, string state) =>
        Endpoints.Authorize
        + "?response_type=code"
        + "&client_id=" + Uri.EscapeDataString(_clientId().Trim())
        + "&scope=" + Uri.EscapeDataString(Scopes)
        + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri)
        + "&code_challenge_method=S256"
        + "&code_challenge=" + challenge
        + "&state=" + state;

    /// <summary>Opens the Spotify consent page and waits (up to 3 minutes) for the redirect.</summary>
    public async Task LoginAsync(Action<string> openBrowser, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new NotLoggedInException("Enter your Spotify app's Client ID in the plugin settings first.");

        var verifier = Pkce.NewVerifier();
        var state = Pkce.NewState();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));

        var wait = LoopbackReceiver.WaitAsync(_port(), CallbackPath, timeout.Token);
        openBrowser(BuildAuthorizeUrl(Pkce.Challenge(verifier), state));
        var query = await wait;

        if (query.TryGetValue("error", out var error))
            throw new NotLoggedInException($"Spotify sign-in failed: {error}");
        if (!query.TryGetValue("state", out var returned) || returned != state)
            throw new NotLoggedInException("Spotify sign-in failed: the response did not match the request.");
        if (!query.TryGetValue("code", out var code))
            throw new NotLoggedInException("Spotify sign-in failed: no code was returned.");

        await RequestTokensAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = RedirectUri,
            ["client_id"] = _clientId().Trim(),
            ["code_verifier"] = verifier,
        }, ct);
    }

    public void Logout()
    {
        _tokens = null;
        _loaded = true;
        _store.Save(null);
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        var t = Tokens ?? throw NotLoggedIn();
        if (t.AccessToken.Length > 0 && _now() < t.ExpiresAt - ExpirySlack)
            return t.AccessToken;
        return await RefreshAsync(ct);
    }

    public async Task<string> RefreshAsync(CancellationToken ct)
    {
        var before = Tokens;
        await _gate.WaitAsync(ct);
        try
        {
            // Another caller refreshed while this one waited.
            if (!ReferenceEquals(before, _tokens) && _tokens is { } fresh && _now() < fresh.ExpiresAt - ExpirySlack)
                return fresh.AccessToken;

            var refresh = _tokens?.RefreshToken;
            if (string.IsNullOrEmpty(refresh))
                throw NotLoggedIn();

            await RequestTokensAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh,
                ["client_id"] = _clientId().Trim(),
            }, ct);
            return _tokens!.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    async Task RequestTokensAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        using var response = await _http.PostAsync(Endpoints.Token, new FormUrlEncodedContent(form), ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
        var root = doc.RootElement;

        if (!response.IsSuccessStatusCode)
        {
            var error = root.Str("error");
            if (error == "invalid_grant" && form["grant_type"] == "refresh_token")
            {
                // Refresh token revoked or expired: only a fresh sign-in fixes this.
                Logout();
                throw NotLoggedIn();
            }
            var description = root.Str("error_description") ?? error ?? $"HTTP {(int)response.StatusCode}";
            throw new NotLoggedInException($"Spotify sign-in failed: {description}");
        }

        var tokens = new TokenSet
        {
            AccessToken = root.Str("access_token") ?? "",
            // Spotify rotates refresh tokens for PKCE clients; keep the old one if none is sent.
            RefreshToken = root.Str("refresh_token") ?? _tokens?.RefreshToken ?? "",
            ExpiresAt = _now().AddSeconds(root.Int("expires_in") is > 0 and var s ? s : 3600),
        };
        _tokens = tokens;
        _loaded = true;
        _store.Save(tokens);
    }

    static NotLoggedInException NotLoggedIn() =>
        new("Not connected to Spotify. Open the plugin settings and click Connect.");
}
