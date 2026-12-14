using Flow.Launcher.Plugin;

namespace ProjectLauncher;

/// <summary>Builds the items of a context menu (Right Arrow).</summary>
static class MenuItems
{
    public static Result Open(IPublicAPI api, string title, string subtitle, string icon, Action<string> open, string path) => new()
    {
        Title = title,
        SubTitle = subtitle,
        IcoPath = Icons.Ready(icon),
        Action = _ => Launcher.TryOpen(api, open, path),
    };

    public static Result Link(IPublicAPI api, string title, string url, string icon) => new()
    {
        Title = title,
        SubTitle = url,
        IcoPath = Icons.Ready(icon),
        Action = _ =>
        {
            api.OpenUrl(url);
            return true;
        },
    };

    /// <summary>Scores the items so that Flow, which sorts by score, keeps the list's order.</summary>
    public static List<Result> InOrder(List<Result> items)
    {
        for (var i = 0; i < items.Count; i++)
            items[i].Score = items.Count - i;
        return items;
    }
}
