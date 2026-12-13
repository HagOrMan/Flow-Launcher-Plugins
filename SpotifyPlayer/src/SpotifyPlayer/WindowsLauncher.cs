using System.Diagnostics;
using System.IO;
using SpotifyPlayer.Core;

namespace SpotifyPlayer;

/// <summary>Starts the Spotify desktop app: the classic installer's exe, else the Store app, else the spotify: URI.</summary>
sealed class WindowsLauncher : IDeviceLauncher
{
    const string StoreAppId = @"shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";

    public string ThisComputerName => Environment.MachineName;

    public bool TryLaunch()
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spotify", "Spotify.exe");
        if (File.Exists(exe) && Start(new ProcessStartInfo(exe, "--minimized") { UseShellExecute = false }))
            return true;

        var storePackage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0");
        if (Directory.Exists(storePackage) && Start(new ProcessStartInfo("explorer.exe", StoreAppId) { UseShellExecute = false }))
            return true;

        return Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
    }

    static bool Start(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info)?.Dispose();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
