using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;

namespace ProjectLauncher;

/// <summary>The context menu (Right Arrow) of a project folder, whichever keyword found it.</summary>
sealed class ProjectMenu(IPublicAPI api, Sites sites)
{
    /// <summary>Flow most likely calls this on its UI thread, so it only reads small files and never runs git.</summary>
    public List<Result> For(string path)
    {
        var items = new List<Result>
        {
            Open("Open in Zed & Git Bash", "Launch both the Zed editor and Windows Terminal (Git Bash)", @"Images\git-bash-zed.png", Launcher.OpenGitBashAndZed, path),
            Open("Open in Git Bash", $"Windows Terminal in {path}", @"Images\git-bash.png", Launcher.OpenGitBash, path),
            Open("Open in Zed", "Open the folder in the Zed editor", @"Images\zed.png", Launcher.OpenZed, path),
            Open("Open in VS Code", "Open the folder in Visual Studio Code", @"Images\vscode.png", Launcher.OpenVSCode, path),
        };

        var remote = RepoFiles.RemoteWebUrl(path);
        items.Add(remote is not null
            ? Link("Open Remote URL", remote)
            : new Result
            {
                // Picking this does nothing; it is shown so a missing remote is visible.
                Title = "Open Remote URL",
                SubTitle = "No 'origin' remote with a web URL for this folder",
                IcoPath = @"Images\repo.png",
                Action = _ => false,
            });

        var (live, vercel) = sites.LinksFor(path, remote);
        if (live is not null)
            items.Add(Link("Open Live Site", live));
        if (vercel is not null)
            items.Add(Link("Open Vercel Deployments", vercel));

        // Flow sorts by score; this keeps the order above.
        for (var i = 0; i < items.Count; i++)
            items[i].Score = items.Count - i;
        return items;
    }

    Result Open(string title, string subtitle, string icon, Action<string> open, string path) => new()
    {
        Title = title,
        SubTitle = subtitle,
        IcoPath = icon,
        Action = _ => Launcher.TryOpen(api, open, path),
    };

    Result Link(string title, string url) => new()
    {
        Title = title,
        SubTitle = url,
        IcoPath = @"Images\repo.png",
        Action = _ =>
        {
            api.OpenUrl(url);
            return true;
        },
    };
}
