using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SpotifyPlayer.Core.Auth;

namespace SpotifyPlayer.Core.Api;

/// <summary>Thin HttpClient wrapper over the Spotify Web API.</summary>
public sealed class SpotifyClient : ISpotifyApi
{
    /// <summary>Stops a runaway "next" chain: 200 pages of 50 = 10,000 items.</summary>
    const int MaxPages = 200;

    /// <summary>A 429 that asks for a longer wait than this is surfaced instead of retried.</summary>
    static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(5);

    readonly HttpClient _http;
    readonly IAccessTokenProvider _tokens;
    readonly Func<DateTimeOffset> _now;

    public SpotifyClient(HttpClient http, IAccessTokenProvider tokens, Func<DateTimeOffset>? now = null)
    {
        _http = http;
        _tokens = tokens;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    // ---- player -------------------------------------------------------------------------

    public async Task<UserInfo> GetMeAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync(Endpoints.Me, ct);
        return SpotifyJson.User(doc!.RootElement);
    }

    public async Task<PlaybackState?> GetPlaybackAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"{Endpoints.Player}?additional_types=track,episode", ct);
        return doc is null ? null : SpotifyJson.Playback(doc.RootElement, _now());
    }

    public async Task<QueueSnapshot> GetQueueAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync(Endpoints.Queue, ct);
        return doc is null ? new QueueSnapshot(null, []) : SpotifyJson.Queue(doc.RootElement);
    }

    public async Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync(Endpoints.Devices, ct);
        return doc is null ? [] : SpotifyJson.Devices(doc.RootElement);
    }

    public Task PlayAsync(PlayRequest request, string? deviceId, CancellationToken ct)
    {
        JsonObject? body = null;
        if (!request.IsResume)
        {
            body = new JsonObject();
            if (request.ContextUri is not null)
                body["context_uri"] = request.ContextUri;
            if (request.Uris is not null)
                body["uris"] = new JsonArray(request.Uris.Select(u => (JsonNode)JsonValue.Create(u)!).ToArray());
            if (request.OffsetUri is not null)
                body["offset"] = new JsonObject { ["uri"] = request.OffsetUri };
            else if (request.OffsetPosition is not null)
                body["offset"] = new JsonObject { ["position"] = request.OffsetPosition };
            if (request.PositionMs is not null)
                body["position_ms"] = request.PositionMs;
        }
        return SendAsync(HttpMethod.Put, WithDevice(Endpoints.Play, deviceId), body, ct);
    }

    public Task PauseAsync(CancellationToken ct) => SendAsync(HttpMethod.Put, Endpoints.Pause, null, ct);

    public Task NextAsync(CancellationToken ct) => SendAsync(HttpMethod.Post, Endpoints.Next, null, ct);

    public Task PreviousAsync(CancellationToken ct) => SendAsync(HttpMethod.Post, Endpoints.Previous, null, ct);

    public Task SeekAsync(int positionMs, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"{Endpoints.Seek}?position_ms={Math.Max(0, positionMs)}", null, ct);

    public Task SetShuffleAsync(bool on, string? deviceId, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, WithDevice($"{Endpoints.Shuffle}?state={(on ? "true" : "false")}", deviceId), null, ct);

    public Task SetRepeatAsync(RepeatMode mode, string? deviceId, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, WithDevice($"{Endpoints.Repeat}?state={mode.ToString().ToLowerInvariant()}", deviceId), null, ct);

    public Task SetVolumeAsync(int percent, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, $"{Endpoints.Volume}?volume_percent={Math.Clamp(percent, 0, 100)}", null, ct);

    public Task AddToQueueAsync(string uri, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, $"{Endpoints.Queue}?uri={Uri.EscapeDataString(uri)}", null, ct);

    public Task TransferAsync(string deviceId, bool play, CancellationToken ct) =>
        SendAsync(HttpMethod.Put, Endpoints.Player,
            new JsonObject { ["device_ids"] = new JsonArray(JsonValue.Create(deviceId)), ["play"] = play }, ct);

    // ---- library ------------------------------------------------------------------------

    public Task<IReadOnlyList<PlaylistInfo>> GetMyPlaylistsAsync(CancellationToken ct) =>
        GetAllPagesAsync($"{Endpoints.MyPlaylists}?limit={Endpoints.PageSize}", SpotifyJson.Playlist, ct);

    public Task<IReadOnlyList<TrackInfo>> GetPlaylistTracksAsync(string playlistId, CancellationToken ct) =>
        GetAllPagesAsync(
            $"{Endpoints.PlaylistItems(playlistId)}?limit={Endpoints.PageSize}&additional_types=track,episode",
            SpotifyJson.PlaylistEntry, ct);

    public Task<IReadOnlyList<AlbumInfo>> GetSavedAlbumsAsync(CancellationToken ct) =>
        GetAllPagesAsync($"{Endpoints.SavedAlbums}?limit={Endpoints.PageSize}", SpotifyJson.Album, ct);

    public Task<IReadOnlyList<TrackInfo>> GetAlbumTracksAsync(AlbumInfo album, CancellationToken ct) =>
        GetAllPagesAsync($"{Endpoints.AlbumTracks(album.Id)}?limit={Endpoints.PageSize}",
            e => SpotifyJson.Track(e, album), ct);

    public Task<IReadOnlyList<TrackInfo>> GetLikedTracksAsync(CancellationToken ct) =>
        GetAllPagesAsync($"{Endpoints.LikedTracks}?limit={Endpoints.PageSize}", SpotifyJson.SavedTrack, ct);

    public async Task<int> GetLikedCountAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"{Endpoints.LikedTracks}?limit=1", ct);
        return doc is null ? 0 : doc.RootElement.Int("total");
    }

    // ---- plumbing -----------------------------------------------------------------------

    static string WithDevice(string path, string? deviceId) =>
        deviceId is null ? path : $"{path}{(path.Contains('?') ? '&' : '?')}device_id={Uri.EscapeDataString(deviceId)}";

    async Task<IReadOnlyList<T>> GetAllPagesAsync<T>(string first, Func<JsonElement, T?> parse, CancellationToken ct)
        where T : class
    {
        var list = new List<T>();
        string? url = first;
        for (var page = 0; url is not null && page < MaxPages; page++)
        {
            using var doc = await GetJsonAsync(url, ct);
            if (doc is null)
                break;
            var root = doc.RootElement;
            foreach (var item in root.Arr("items"))
                if (parse(item) is { } parsed)
                    list.Add(parsed);
            url = root.Str("next");
        }
        return list;
    }

    async Task<JsonDocument?> GetJsonAsync(string pathOrUrl, CancellationToken ct)
    {
        using var response = await SendRawAsync(HttpMethod.Get, pathOrUrl, null, ct);
        if (response.StatusCode == HttpStatusCode.NoContent)
            return null;
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        if (response.Content.Headers.ContentLength == 0)
            return null;
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    async Task SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var _ = await SendRawAsync(method, path, body, ct);
    }

    async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string pathOrUrl, JsonNode? body, CancellationToken ct)
    {
        var uri = pathOrUrl.StartsWith("https://", StringComparison.Ordinal)
            ? new Uri(pathOrUrl)
            : new Uri(new Uri(Endpoints.ApiBase), pathOrUrl);

        var refreshed = false;
        var rateLimited = false;
        while (true)
        {
            var token = refreshed ? await _tokens.RefreshAsync(ct) : await _tokens.GetAccessTokenAsync(ct);
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
                request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            else if (method != HttpMethod.Get)
                request.Content = new ByteArrayContent([]); // Spotify rejects bodiless PUT/POST without Content-Length.

            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.IsSuccessStatusCode)
                return response;

            if (response.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
            {
                response.Dispose();
                refreshed = true;
                continue;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests && !rateLimited)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(1);
                if (wait <= MaxRetryAfter)
                {
                    response.Dispose();
                    rateLimited = true;
                    await Task.Delay(wait, ct);
                    continue;
                }
            }

            using (response)
                throw await ToExceptionAsync(response, ct);
        }
    }

    internal static async Task<SpotifyApiException> ToExceptionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        string message = response.ReasonPhrase ?? $"HTTP {status}";
        string? reason = null;
        try
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!string.IsNullOrWhiteSpace(text))
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.Obj("error") is { } err)
                {
                    message = err.Str("message") ?? message;
                    reason = err.Str("reason");
                }
            }
        }
        catch (JsonException)
        {
        }

        if (status == 429)
            message = "Spotify rate limit reached. Try again in a minute.";
        else if (status == 403 && reason == "PREMIUM_REQUIRED")
            message = "Spotify Premium is required for playback control.";
        return new SpotifyApiException(status, message, reason);
    }
}
