namespace SpotifyPlayer.Core;

public class SpotifyApiException : Exception
{
    public int Status { get; }

    /// <summary>Spotify's machine-readable reason, e.g. NO_ACTIVE_DEVICE or PREMIUM_REQUIRED, when given.</summary>
    public string? Reason { get; }

    public SpotifyApiException(int status, string message, string? reason = null)
        : base(message)
    {
        Status = status;
        Reason = reason;
    }

    public bool IsNoActiveDevice =>
        Reason == "NO_ACTIVE_DEVICE" || (Status == 404 && Message.Contains("device", StringComparison.OrdinalIgnoreCase));
}

public sealed class NotLoggedInException : Exception
{
    public NotLoggedInException(string message) : base(message) { }
}

public sealed class NoDeviceException : Exception
{
    public NoDeviceException(string message) : base(message) { }
}
