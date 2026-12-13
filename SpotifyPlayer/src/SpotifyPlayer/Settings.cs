using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SpotifyPlayer.Core.Auth;

namespace SpotifyPlayer;

/// <summary>
/// Persisted by Flow as JSON in its settings folder (outside this repo). Tokens are
/// DPAPI-encrypted, so the file is useless if copied to another Windows account or machine.
/// </summary>
public class Settings
{
    public const int DefaultPort = 5543;

    /// <summary>The Client ID of the user's own Spotify developer app.</summary>
    public string ClientId { get; set; } = "";

    public int RedirectPort { get; set; } = DefaultPort;

    /// <summary>Shuffle on whenever a playlist or Liked Songs is started, including from a chosen song.</summary>
    public bool ShuffleOnPlay { get; set; } = true;

    /// <summary>Repeat (all) on whenever the plugin starts music. Off leaves repeat as it is.</summary>
    public bool RepeatOnPlay { get; set; } = true;

    /// <summary>Close Flow after starting a song, playlist or album, or after play/pause on the now-playing result.</summary>
    public bool CloseAfterPlay { get; set; }

    /// <summary>Pinned playlists and albums (Spotify URIs; "liked" for Liked Songs), top first.</summary>
    public List<string> Pinned { get; set; } = [];

    /// <summary>Base64 DPAPI blob of a serialized <see cref="TokenSet"/>. Never plain text.</summary>
    public string? ProtectedTokens { get; set; }
}

/// <summary>Up next contents, in their own file so editing the queue never rewrites the settings.</summary>
public class UpNextStorage
{
    public Core.Queue.UpNextState State { get; set; } = new();
}

sealed class DpapiTokenStore : ITokenStore
{
    // Mixed into the encryption so another app running as the same user can't decrypt by accident.
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FlowLauncher.SpotifyPlayer.tokens.v1");

    readonly Settings _settings;
    readonly Action _save;

    public DpapiTokenStore(Settings settings, Action save)
    {
        _settings = settings;
        _save = save;
    }

    public TokenSet? Load()
    {
        if (string.IsNullOrEmpty(_settings.ProtectedTokens))
            return null;
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(_settings.ProtectedTokens), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<TokenSet>(bytes);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or JsonException)
        {
            // Copied from another account or corrupted: treat as signed out.
            return null;
        }
    }

    public void Save(TokenSet? tokens)
    {
        _settings.ProtectedTokens = tokens is null
            ? null
            : Convert.ToBase64String(ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(tokens), Entropy, DataProtectionScope.CurrentUser));
        _save();
    }
}
