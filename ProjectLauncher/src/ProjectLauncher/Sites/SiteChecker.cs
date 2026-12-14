using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;

namespace ProjectLauncher.Sites;

enum SiteHealth
{
    Checking,
    Up,
    /// <summary>The server answered but turned the check away, as it does for a page behind a sign-in or bot protection.</summary>
    Refused,
    Down,
}

sealed record SiteCheck(SiteHealth Health, string Summary)
{
    public static readonly SiteCheck Pending = new(SiteHealth.Checking, "Checking…");
}

/// <summary>
/// `site up`: asks a site for its page and times the answer. The only thing in this plugin that uses the
/// network, and it only runs when asked.
/// </summary>
sealed class SiteChecker
{
    /// <summary>How long a result is shown before the site is asked again.</summary>
    static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);

    static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(10);

    static readonly HttpClient Http = CreateClient();

    readonly ConcurrentDictionary<string, (SiteCheck Check, DateTime TakenAt)> _checks = new();

    static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = MaxWait };
        // Some hosts refuse a request that names no client.
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; SiteCheck/1.0)");
        return http;
    }

    /// <summary>A recent result, or Pending if there is none.</summary>
    public SiteCheck Get(string url) =>
        _checks.TryGetValue(url, out var entry) && DateTime.UtcNow - entry.TakenAt < MaxAge ? entry.Check : SiteCheck.Pending;

    public void Forget(string url) => _checks.TryRemove(url, out _);

    /// <summary>A failed check is a result, not an exception; only cancelling throws, and records nothing.</summary>
    public async Task CheckAsync(string url, CancellationToken token) =>
        _checks[url] = (await AskAsync(url, token), DateTime.UtcNow);

    static async Task<SiteCheck> AskAsync(string url, CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            // Headers only: the page itself isn't downloaded.
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            var code = (int)response.StatusCode;
            return response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests =>
                    new SiteCheck(SiteHealth.Refused, $"Answers, but refused the check ({code})"),
                _ when code >= 400 => new SiteCheck(SiteHealth.Down, $"Error {code}"),
                _ => new SiteCheck(SiteHealth.Up, $"Up, {timer.ElapsedMilliseconds} ms"),
            };
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new SiteCheck(SiteHealth.Down, $"No answer in {MaxWait.TotalSeconds:0} s");
        }
        catch (HttpRequestException e)
        {
            return new SiteCheck(SiteHealth.Down, e.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "Domain not found, or you're offline",
                HttpRequestError.ConnectionError => "Can't connect",
                HttpRequestError.SecureConnectionError => "Secure connection failed (certificate?)",
                _ => $"Failed: {e.Message}",
            });
        }
        catch (Exception e) when (e is InvalidOperationException or UriFormatException or NotSupportedException)
        {
            return new SiteCheck(SiteHealth.Down, "Not a web address");
        }
    }
}
