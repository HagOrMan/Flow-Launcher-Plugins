using System.Diagnostics;
using System.IO;
using Flow.Launcher.Plugin;

namespace ProjectLauncher;

/// <summary>Opens a folder in a terminal or editor. The Open methods throw if the program can't be started.</summary>
static class Launcher
{
    /// <summary>The Windows Terminal profile to use; it must exist under exactly this name.</summary>
    const string TerminalProfile = "Git Bash";

    /// <summary>The terminal profile runs this same program.</summary>
    static readonly string GitBashExe = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe");

    static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>Zed's CLI; it hands the path to the running Zed app (starting it if needed) and exits.</summary>
    static readonly string ZedCli = Path.Combine(LocalAppData, "Programs", "Zed", "bin", "Zed.exe");

    /// <summary>Code.exe forwards a folder to an already-running VS Code; code.cmd would add a cmd.exe in between.</summary>
    static readonly string VSCodeExe = Path.Combine(LocalAppData, "Programs", "Microsoft VS Code", "Code.exe");

    /// <summary>A result's action: runs <paramref name="open"/>, reporting a failure in Flow. Always hides Flow.</summary>
    public static bool TryOpen(IPublicAPI api, Action<string> open, string path)
    {
        try
        {
            open(path);
        }
        catch (Exception e)
        {
            api.ShowMsgError($"Couldn't open {Path.GetFileName(path)}", e.Message);
        }
        return true;
    }

    public static void OpenGitBash(string path) => Start("wt.exe", "-p", TerminalProfile, "-d", path);

    /// <summary>
    /// Opens a Git Bash tab in path that runs script with ~/.bashrc loaded; args become $1, $2, … in it.
    /// Keep ";" out of script: wt.exe uses it to separate its own subcommands.
    /// </summary>
    public static void RunInGitBash(string path, string script, string[] args) =>
        Start("wt.exe", ["-p", TerminalProfile, "-d", path, GitBashExe, "-i", "-l", "-c", script, "bash", .. args]);

    public static void OpenZed(string path) => StartOrFindOnPath(ZedCli, "zed", path);

    public static void OpenVSCode(string path) => StartOrFindOnPath(VSCodeExe, "code", path);

    /// <summary>Opens both; if Git Bash can't be started, Zed still opens before the error is reported.</summary>
    public static void OpenGitBashAndZed(string path)
    {
        try
        {
            OpenGitBash(path);
        }
        finally
        {
            OpenZed(path);
        }
    }

    static void StartOrFindOnPath(string exe, string command, string path)
    {
        if (File.Exists(exe))
        {
            Start(exe, path);
            return;
        }
        // Only the shell resolves a bare name to a .cmd, which is what "code" is on PATH.
        Run(new ProcessStartInfo(command, new[] { path }) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
    }

    // CreateNoWindow: Flow has no console, so a console program would otherwise open its own window.
    static void Start(string exe, params string[] args) =>
        Run(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });

    static void Run(ProcessStartInfo info)
    {
        // Not Flow's folder, which an update has to replace, nor the project's, which a
        // long-running editor would then keep locked against renaming and deleting.
        info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Process.Start(info)?.Dispose();
    }
}
