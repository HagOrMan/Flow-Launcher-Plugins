using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SpotifyPlayer.Core.Auth;

/// <summary>
/// Waits for Spotify's redirect to http://127.0.0.1:{port}{path} and returns its query string.
///
/// Uses a raw TcpListener, not HttpListener: HttpListener needs an admin-registered URL ACL
/// for any prefix other than "localhost", and Spotify no longer accepts "localhost" as a
/// redirect URI (loopback IP literals only, since April 2025).
/// </summary>
public static class LoopbackReceiver
{
    public static async Task<IReadOnlyDictionary<string, string>> WaitAsync(int port, string path, CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        try
        {
            listener.Start();
        }
        catch (SocketException e)
        {
            throw new InvalidOperationException(
                $"Port {port} is in use. Pick another port in the plugin settings and update the redirect URI in your Spotify app to match.", e);
        }

        try
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync(ct);
                await using var stream = client.GetStream();
                var target = await ReadRequestTargetAsync(stream, ct);
                var (reqPath, query) = ParseTarget(target ?? "");
                if (!string.Equals(reqPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    await RespondAsync(stream, "404 Not Found", "Not found.", ct);
                    continue;
                }

                var ok = !query.ContainsKey("error");
                await RespondAsync(stream, "200 OK",
                    ok ? "Spotify is connected to Flow Launcher. You can close this tab."
                       : "Spotify sign-in was cancelled. You can close this tab.", ct);
                return query;
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    static async Task<string?> ReadRequestTargetAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(total), ct);
            if (n == 0)
                break;
            total += n;
            var text = Encoding.ASCII.GetString(buffer, 0, total);
            var eol = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (eol >= 0)
            {
                // "GET /callback?code=... HTTP/1.1"
                var parts = text[..eol].Split(' ');
                return parts.Length >= 2 ? parts[1] : null;
            }
        }
        return null;
    }

    internal static (string Path, Dictionary<string, string> Query) ParseTarget(string target)
    {
        var q = target.IndexOf('?');
        var path = q < 0 ? target : target[..q];
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        if (q >= 0)
        {
            foreach (var pair in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                var key = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
                var value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
                query[key] = value;
            }
        }
        return (path, query);
    }

    static async Task RespondAsync(NetworkStream stream, string status, string message, CancellationToken ct)
    {
        var html = $"<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Flow Launcher Spotify</title></head>"
                 + $"<body style=\"font-family:sans-serif;padding:3em\"><p>{WebUtility.HtmlEncode(message)}</p></body></html>";
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, ct);
        await stream.WriteAsync(body, ct);
    }
}
