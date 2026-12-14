using Flow.Launcher.Plugin;
using ProjectLauncher.Repos;
using ProjectLauncher.Sites;

namespace ProjectLauncher;

/// <summary>The context menu (Right Arrow) of a project folder, whichever keyword found it.</summary>
sealed class ProjectMenu(IPublicAPI api, SiteConfig sites)
{
    const string Icon = @"Images\repo.png";

    /// <summary>Flow most likely calls this on its UI thread, so it only reads small files and never runs git.</summary>
    public List<Result> For(string path)
    {
        var items = new List<Result>
        {
            MenuItems.Open(api, "Open in Zed & Git Bash", "Launch both the Zed editor and Windows Terminal (Git Bash)", @"Images\git-bash-zed.png", Launcher.OpenGitBashAndZed, path),
            MenuItems.Open(api, "Open in Git Bash", $"Windows Terminal in {path}", @"Images\git-bash.png", Launcher.OpenGitBash, path),
            MenuItems.Open(api, "Open in Zed", "Open the folder in the Zed editor", @"Images\zed.png", Launcher.OpenZed, path),
            MenuItems.Open(api, "Open in VS Code", "Open the folder in Visual Studio Code", @"Images\vscode.png", Launcher.OpenVSCode, path),
        };

        var remote = RepoFiles.RemoteWebUrl(path);
        items.Add(remote is not null
            ? MenuItems.Link(api, "Open Remote URL", remote, Icon)
            : new Result
            {
                // Picking this does nothing; it is shown so a missing remote is visible.
                Title = "Open Remote URL",
                SubTitle = "No 'origin' remote with a web URL for this folder",
                IcoPath = Icon,
                Action = _ => false,
            });

        var (live, vercel) = sites.LinksFor(path, remote);
        if (live is not null)
            items.Add(MenuItems.Link(api, "Open Live Site", live, Icon));
        if (vercel is not null)
            items.Add(MenuItems.Link(api, "Open Vercel Deployments", vercel, Icon));

        return MenuItems.InOrder(items);
    }
}
