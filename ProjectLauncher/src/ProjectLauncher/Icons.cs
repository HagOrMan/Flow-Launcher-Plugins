namespace ProjectLauncher;

static class Icons
{
    /// <summary>
    /// The glowing version of an icon, for a result where Enter does something. Without the glow Enter
    /// only fills in the query, or does nothing. _tools/make_icons.py draws both.
    /// </summary>
    public static string Ready(string icon) => icon.Replace(".png", "-ready.png");
}
