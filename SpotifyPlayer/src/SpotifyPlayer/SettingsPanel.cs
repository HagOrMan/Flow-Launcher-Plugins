using System.Windows;
using System.Windows.Controls;
using SpotifyPlayer.Core.Auth;

namespace SpotifyPlayer;

/// <summary>Plugin settings page in Flow (Settings → Plugins → Spotify Player).</summary>
sealed class SettingsPanel : UserControl
{
    readonly Services _s;
    readonly TextBlock _status = new() { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly TextBox _redirect = new() { IsReadOnly = true, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
    readonly Button _connect = new() { Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
    readonly Button _disconnect = new() { Content = "Sign out", Padding = new Thickness(12, 4, 12, 4) };

    public SettingsPanel(Services services)
    {
        _s = services;
        var settings = _s.Settings;

        var root = new StackPanel { Margin = new Thickness(24, 12, 24, 12), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        root.Children.Add(Para(
            "This plugin talks to Spotify through your own Spotify developer app, so nothing is shared with anyone else.\n" +
            "1. Go to developer.spotify.com/dashboard and click Create app.\n" +
            "2. Tick Web API, and add the redirect URI shown below exactly.\n" +
            "3. Copy the app's Client ID into the box below, then click Connect.\n" +
            "Spotify Premium is required for playback control."));

        root.Children.Add(Label("Client ID"));
        var clientId = new TextBox { Text = settings.ClientId, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        clientId.TextChanged += (_, _) =>
        {
            settings.ClientId = clientId.Text.Trim();
            _s.SaveSettings();
            Refresh();
        };
        root.Children.Add(clientId);

        root.Children.Add(Label("Redirect URI (add this to your Spotify app)"));
        root.Children.Add(_redirect);

        root.Children.Add(Label("Redirect port"));
        var port = new TextBox { Text = settings.RedirectPort.ToString(), Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
        port.TextChanged += (_, _) =>
        {
            if (int.TryParse(port.Text, out var p) && p is > 1024 and < 65536)
            {
                settings.RedirectPort = p;
                _s.SaveSettings();
                Refresh();
            }
        };
        root.Children.Add(port);

        var shuffle = new CheckBox
        {
            Content = "Shuffle when playing from a playlist or Liked Songs (also when you pick a song)",
            IsChecked = settings.ShuffleOnPlay,
            Margin = new Thickness(0, 14, 0, 0),
        };
        shuffle.Checked += (_, _) => { settings.ShuffleOnPlay = true; _s.SaveSettings(); };
        shuffle.Unchecked += (_, _) => { settings.ShuffleOnPlay = false; _s.SaveSettings(); };
        root.Children.Add(shuffle);

        var repeat = new CheckBox
        {
            Content = "Repeat (all) whenever the plugin starts music",
            IsChecked = settings.RepeatOnPlay,
            Margin = new Thickness(0, 6, 0, 0),
        };
        repeat.Checked += (_, _) => { settings.RepeatOnPlay = true; _s.SaveSettings(); };
        repeat.Unchecked += (_, _) => { settings.RepeatOnPlay = false; _s.SaveSettings(); };
        root.Children.Add(repeat);

        var close = new CheckBox
        {
            Content = "Close Flow after starting music (otherwise it stays open; Esc closes it)",
            IsChecked = settings.CloseAfterPlay,
            Margin = new Thickness(0, 6, 0, 0),
        };
        close.Checked += (_, _) => { settings.CloseAfterPlay = true; _s.SaveSettings(); };
        close.Unchecked += (_, _) => { settings.CloseAfterPlay = false; _s.SaveSettings(); };
        root.Children.Add(close);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(_connect);
        buttons.Children.Add(_disconnect);
        root.Children.Add(buttons);
        root.Children.Add(_status);

        _connect.Click += async (_, _) =>
        {
            _connect.IsEnabled = false;
            _status.Text = "Waiting for you to approve in the browser…";
            await Main.ConnectAsync(_s);
            Refresh();
        };
        _disconnect.Click += (_, _) =>
        {
            _s.Auth.Logout();
            _s.Library.Invalidate();
            Refresh();
        };

        Content = root;
        Refresh();
    }

    void Refresh()
    {
        _redirect.Text = SpotifyAuth.RedirectUriFor(_s.Settings.RedirectPort);
        var configured = _s.Auth.IsConfigured;
        var loggedIn = _s.Auth.IsLoggedIn;
        _connect.Content = loggedIn ? "Reconnect" : "Connect";
        _connect.IsEnabled = configured;
        _disconnect.IsEnabled = loggedIn;
        _status.Text = !configured ? "Enter a Client ID to continue."
            : loggedIn ? "Connected. Sign-in is stored encrypted for this Windows account."
            : "Not connected.";
    }

    static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 12, 0, 4), FontWeight = FontWeights.SemiBold };

    static TextBlock Para(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
}
