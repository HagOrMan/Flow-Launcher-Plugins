using System.Windows.Controls;
using Flow.Launcher.Plugin;
using SpotifyPlayer.Core;

namespace SpotifyPlayer;

/// <summary>Flow Launcher entry point. Loaded once into Flow's process; everything here must stay non-blocking.</summary>
public class Main : IAsyncPlugin, IContextMenu, ISettingProvider, IDisposable
{
    Services? _s;
    Handler? _handler;
    int _prefetched;

    // The query on screen, and the playback it showed. Flow cancels a query's token when the
    // next query starts, so an uncancelled token means that query is still the current one.
    CancellationToken _shownToken = new(canceled: true);
    string? _shownPlayback;
    int _requeryQueued;

    public Task InitAsync(PluginInitContext context)
    {
        Icons.PluginDirectory = context.CurrentPluginMetadata.PluginDirectory;
        _s = new Services(context);
        _handler = new Handler(_s);
        _s.UpNext.Start();
        _s.Player.Changed += OnPlaybackChanged;
        return Task.CompletedTask;
    }

    public async Task<List<Result>> QueryAsync(Query query, CancellationToken token)
    {
        var s = _s!;
        if (!s.Auth.IsConfigured)
            return [SetupResult()];
        if (!s.Auth.IsLoggedIn)
            return [ConnectResult(null)];

        Prefetch(s);
        try
        {
            var results = await _handler!.QueryAsync(query, token);
            _shownPlayback = PlaybackKey(s.Player.Last);
            _shownToken = token;
            return results;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return [];
        }
        catch (NotLoggedInException e)
        {
            return [ConnectResult(e.Message)];
        }
        catch (Exception e)
        {
            if (!Errors.IsExpected(e))
                s.Api.LogException(nameof(SpotifyPlayer), $"Query '{query.Search}' failed", e);
            return
            [
                new Result
                {
                    Title = "Spotify error",
                    SubTitle = Errors.Describe(e),
                    IcoPath = Icons.Warning,
                    Action = _ => false,
                },
            ];
        }
    }

    /// <summary>What the result list shows about playback; a change here is worth re-querying for.</summary>
    static string PlaybackKey(PlaybackState? st) =>
        st is null ? "" : $"{st.Item?.Uri}|{st.IsPlaying}|{st.Shuffle}|{st.Repeat}|{st.Device?.Id}|{st.Device?.VolumePercent}";

    /// <summary>
    /// Results are static once returned, so when the song (or play state) changes while a `spo`
    /// list is on screen, re-run that query. Progress alone never triggers this; the preview
    /// pane shows it live.
    /// </summary>
    void OnPlaybackChanged()
    {
        var s = _s!;
        if (_shownToken.IsCancellationRequested || PlaybackKey(s.Player.Last) == _shownPlayback)
            return;
        if (Interlocked.Exchange(ref _requeryQueued, 1) == 1)
            return;
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            Interlocked.Exchange(ref _requeryQueued, 0);
            if (!_shownToken.IsCancellationRequested && s.Api.IsMainWindowVisible())
                s.Api.ReQuery(false);
        });
    }

    /// <summary>Loads the library in the background on the first query of a session, so browsing is instant.</summary>
    void Prefetch(Services s)
    {
        if (Interlocked.Exchange(ref _prefetched, 1) == 1)
            return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.WhenAll(
                    s.Library.PlaylistsAsync(CancellationToken.None),
                    s.Library.AlbumsAsync(CancellationToken.None),
                    s.Library.LikedCountAsync(CancellationToken.None));
            }
            catch (Exception)
            {
                // Each list retries when it is opened.
                Interlocked.Exchange(ref _prefetched, 0);
            }
        });
    }

    Result SetupResult() => new()
    {
        Title = "Set up Spotify",
        SubTitle = "Enter: open settings. Under Plugins → Spotify Player, paste your Spotify app's Client ID",
        IcoPath = Icons.Ready(Icons.Settings),
        Action = _ =>
        {
            _s!.Api.OpenSettingDialog();
            return true;
        },
    };

    Result ConnectResult(string? reason) => new()
    {
        Title = "Connect to Spotify",
        SubTitle = reason ?? "Enter: sign in with Spotify in your browser",
        IcoPath = Icons.Ready(Icons.Login),
        Action = _ =>
        {
            Task.Run(() => ConnectAsync(_s!));
            return true;
        },
    };

    internal static async Task ConnectAsync(Services s)
    {
        try
        {
            await s.Auth.LoginAsync(url => s.Api.OpenUrl(url), CancellationToken.None);
            s.Library.Invalidate();
            s.Api.ShowMsg("Spotify", "Connected. Type \"spo\" to start.", Icons.Full(Icons.App));
        }
        catch (Exception e)
        {
            var message = e is OperationCanceledException ? "Sign-in timed out. Try again." : Errors.Describe(e);
            s.Api.ShowMsg("Spotify", message, Icons.Full(Icons.Warning));
            if (!Errors.IsExpected(e) && e is not OperationCanceledException)
                s.Api.LogException(nameof(SpotifyPlayer), "Sign-in failed", e);
        }
    }

    public List<Result> LoadContextMenus(Result selectedResult) => _handler?.ContextMenu(selectedResult) ?? [];

    public Control CreateSettingPanel() => new SettingsPanel(_s!);

    public void Dispose() => _s?.Dispose();
}
