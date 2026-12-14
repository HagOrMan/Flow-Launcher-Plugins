namespace SpotifyPlayer;

/// <summary>Paths relative to the plugin folder, as Flow expects for IcoPath.</summary>
static class Icons
{
    /// <summary>Set at init. Results resolve relative icon paths against the plugin folder; ShowMsg is given absolute ones.</summary>
    public static string PluginDirectory { get; set; } = "";

    public static string Full(string relative) => System.IO.Path.Combine(PluginDirectory, relative);

    /// <summary>
    /// The glowing version of an icon, for a result where Enter does something. Without the glow Enter
    /// only opens a sub-list, or does nothing. _tools/make_icons.py draws both.
    /// </summary>
    public static string Ready(string icon) => icon.Replace(".png", "-ready.png");

    public const string App = @"Images\app.png";
    public const string Play = @"Images\play.png";
    public const string Pause = @"Images\pause.png";
    public const string Next = @"Images\next.png";
    public const string Previous = @"Images\previous.png";
    public const string Shuffle = @"Images\shuffle.png";
    public const string ShuffleOff = @"Images\shuffle-off.png";
    public const string Repeat = @"Images\repeat.png";
    public const string RepeatOne = @"Images\repeat-one.png";
    public const string RepeatOff = @"Images\repeat-off.png";
    public const string Queue = @"Images\queue.png";
    public const string Playlist = @"Images\playlist.png";
    public const string Album = @"Images\album.png";
    public const string Liked = @"Images\liked.png";
    public const string Device = @"Images\device.png";
    public const string Volume = @"Images\volume.png";
    public const string Login = @"Images\login.png";
    public const string Refresh = @"Images\refresh.png";
    public const string Settings = @"Images\settings.png";
    public const string Warning = @"Images\warning.png";
    public const string Pending = @"Images\pending.png";
}
