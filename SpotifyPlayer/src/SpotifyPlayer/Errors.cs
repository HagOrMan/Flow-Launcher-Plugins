using System.Net.Http;
using SpotifyPlayer.Core;

namespace SpotifyPlayer;

static class Errors
{
    /// <summary>One line for a notification or result subtitle.</summary>
    public static string Describe(Exception e) => e switch
    {
        NotLoggedInException or NoDeviceException => e.Message,
        SpotifyApiException { IsNoActiveDevice: true } => "Nothing is playing. Start something first, or pick a device with \"spo dev\".",
        SpotifyApiException { Status: 403 } api when api.Reason is null => $"Spotify refused this: {api.Message}",
        SpotifyApiException api => api.Message,
        HttpRequestException => "Can't reach Spotify. Check your internet connection.",
        TaskCanceledException => "Spotify took too long to answer.",
        _ => e.Message,
    };

    /// <summary>Errors that are about the user's situation, not a bug, so they aren't logged as exceptions.</summary>
    public static bool IsExpected(Exception e) =>
        e is NotLoggedInException or NoDeviceException or SpotifyApiException or HttpRequestException or TaskCanceledException;
}
