namespace SpotifyPlayer;

/// <summary>Paths relative to the plugin folder, as Flow expects for IcoPath.</summary>
static class Icons
{
    /// <summary>Set at init. Results resolve relative icon paths against the plugin folder; ShowMsg is given absolute ones.</summary>
    public static string PluginDirectory { get; set; } = "";

    public static string Full(string relative) => System.IO.Path.Combine(PluginDirectory, relative);

    public const string App = @"Images\app.svg";
    public const string Play = @"Images\play.svg";
    public const string Pause = @"Images\pause.svg";
    public const string Next = @"Images\next.svg";
    public const string Previous = @"Images\previous.svg";
    public const string Shuffle = @"Images\shuffle.svg";
    public const string ShuffleOff = @"Images\shuffle-off.svg";
    public const string Repeat = @"Images\repeat.svg";
    public const string RepeatOne = @"Images\repeat-one.svg";
    public const string RepeatOff = @"Images\repeat-off.svg";
    public const string Queue = @"Images\queue.svg";
    public const string Playlist = @"Images\playlist.svg";
    public const string Album = @"Images\album.svg";
    public const string Liked = @"Images\liked.svg";
    public const string Device = @"Images\device.svg";
    public const string Volume = @"Images\volume.svg";
    public const string Login = @"Images\login.svg";
    public const string Refresh = @"Images\refresh.svg";
    public const string Settings = @"Images\settings.svg";
    public const string Warning = @"Images\warning.svg";
    public const string Pending = @"Images\pending.svg";
}
