using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using SpotifyPlayer.Core;

namespace SpotifyPlayer.Preview;

/// <summary>
/// The right-hand pane for commands: cover, title, scrubber, transport buttons, volume and
/// what's up next. It reads <see cref="Player.Last"/> and only polls Spotify while it is on screen.
/// </summary>
sealed class NowPlayingPanel : UserControl
{
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(500);
    static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(3);

    readonly Services _s;
    readonly DispatcherTimer _timer;
    readonly Image _cover = new() { MaxWidth = 280, MaxHeight = 280, Stretch = System.Windows.Media.Stretch.Uniform, Margin = new Thickness(0, 0, 0, 12) };
    readonly TextBlock _title = Ui.Text("", title: true, size: 18);
    readonly TextBlock _artist = Ui.Text("", opacity: 0.85);
    readonly TextBlock _album = Ui.Text("", size: 12, opacity: 0.65);
    readonly Slider _progress = new() { Minimum = 0, IsMoveToPointEnabled = true, Margin = new Thickness(0, 10, 0, 0) };
    readonly TextBlock _elapsed = Ui.Text("0:00", size: 11, opacity: 0.7);
    readonly TextBlock _duration = Ui.Text("0:00", size: 11, opacity: 0.7);
    readonly TextBlock _playGlyph;
    readonly Border _shuffle;
    readonly Border _repeat;
    readonly TextBlock _repeatGlyph;
    readonly Slider _volume = new() { Minimum = 0, Maximum = 100, Width = 140, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _device = Ui.Text("", size: 11, opacity: 0.6);
    readonly StackPanel _upNext = new() { Margin = new Thickness(0, 14, 0, 0) };
    readonly StackPanel _body;
    readonly TextBlock _empty = Ui.Text("Nothing is playing.\nPress Enter on \"Play\" to resume on this PC.", opacity: 0.75);

    readonly SliderEdit _seek;
    readonly SliderEdit _volumeEdit;
    DateTime _lastPoll = DateTime.MinValue;

    public NowPlayingPanel(Services services)
    {
        _s = services;
        var api = _s.Api;

        var times = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(_elapsed, Dock.Left);
        DockPanel.SetDock(_duration, Dock.Right);
        times.Children.Add(_elapsed);
        times.Children.Add(_duration);

        var prev = Ui.IconButton(api, Ui.GlyphPrevious, "Previous", 18, () => _s.Player.PreviousAsync());
        var play = Ui.IconButton(api, Ui.GlyphPlay, "Play / Pause", 26, () => _s.Player.TogglePlayPauseAsync());
        _playGlyph = (TextBlock)play.Child;
        var next = Ui.IconButton(api, Ui.GlyphNext, "Next", 18, () => _s.NextAsync());
        _shuffle = Ui.IconButton(api, Ui.GlyphShuffle, "Shuffle", 16,
            () => _s.Player.SetShuffleAsync(!(_s.Player.Last?.Shuffle ?? false)));
        _repeat = Ui.IconButton(api, Ui.GlyphRepeatAll, "Repeat", 16, () => _s.Player.CycleRepeatAsync());
        _repeatGlyph = (TextBlock)_repeat.Child;
        var transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var b in new[] { _shuffle, prev, play, next, _repeat })
        {
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Margin = new Thickness(4, 0, 4, 0);
            transport.Children.Add(b);
        }

        var volGlyph = Ui.Text(Ui.GlyphVolume, size: 14, opacity: 0.8);
        volGlyph.FontFamily = Ui.IconFont;
        volGlyph.VerticalAlignment = VerticalAlignment.Center;
        volGlyph.Margin = new Thickness(0, 0, 8, 0);
        var volumeRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        volumeRow.Children.Add(volGlyph);
        volumeRow.Children.Add(_volume);

        var queueButton = Ui.IconButton(api, Ui.GlyphQueue, "Open queue", 14, () =>
        {
            _s.Api.ChangeQuery(_s.Q("q"), requery: true);
            return Task.CompletedTask;
        });
        queueButton.HorizontalAlignment = HorizontalAlignment.Left;

        var upNextHeader = new DockPanel();
        var header = Ui.Text("Up next", title: true, size: 13);
        header.VerticalAlignment = VerticalAlignment.Center;
        upNextHeader.Children.Add(header);
        upNextHeader.Children.Add(queueButton);
        DockPanel.SetDock(queueButton, Dock.Right);

        _body = new StackPanel();
        foreach (var e in new UIElement[] { _cover, _title, _artist, _album, _progress, times, transport, volumeRow, _device, upNextHeader, _upNext })
            _body.Children.Add(e);
        upNextHeader.Margin = new Thickness(0, 14, 0, 0);
        _upNext.Margin = new Thickness(0, 4, 0, 0);
        _device.HorizontalAlignment = HorizontalAlignment.Center;
        _device.Margin = new Thickness(0, 6, 0, 0);

        var root = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
        root.Children.Add(_body);
        root.Children.Add(_empty);
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        _seek = new SliderEdit(_progress, async v =>
        {
            await Ui.Safe(api, () => _s.Player.SeekAsync(v));
            api.FocusQueryTextBox();
        });
        _volumeEdit = new SliderEdit(_volume, async v =>
        {
            await Ui.Safe(api, () => _s.Player.SetVolumeAsync(v));
            api.FocusQueryTextBox();
        });
        _progress.PreviewKeyDown += SwallowKeys;
        _volume.PreviewKeyDown += SwallowKeys;

        // Most likely Flow drags its window on a left mouse-down that reaches it, which also
        // swallows the mouse-up the buttons here act on. Stop the press inside this pane.
        MouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
                e.Handled = true;
        };

        _timer = new DispatcherTimer(Tick, DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
        _timer.Stop();
        Loaded += (_, _) =>
        {
            _s.Player.Changed += OnChanged;
            _s.UpNext.Changed += OnChanged;
            _timer.Start();
            Render();
            OnTick();
        };
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            _s.Player.Changed -= OnChanged;
            _s.UpNext.Changed -= OnChanged;
        };
    }

    /// <summary>Arrow keys belong to Flow's result list, not the sliders.</summary>
    static void SwallowKeys(object sender, KeyEventArgs e) => e.Handled = true;

    void OnChanged() => Dispatcher.InvokeAsync(Render);

    void OnTick()
    {
        if (DateTime.UtcNow - _lastPoll >= PollEvery || NearTrackEnd())
        {
            _lastPoll = DateTime.UtcNow;
            _ = Poll();
        }
        UpdateProgress();
    }

    async Task Poll()
    {
        try
        {
            await _s.Player.RefreshAsync(TimeSpan.FromSeconds(1));
        }
        catch (Exception)
        {
            // The pane just shows the last known state; the next poll retries.
        }
    }

    bool NearTrackEnd() =>
        _s.Player.Last is { IsPlaying: true, Item: { } item } st
        && st.ProgressAt(DateTimeOffset.UtcNow) >= item.DurationMs - 300
        && DateTime.UtcNow - _lastPoll > TimeSpan.FromSeconds(1);

    void UpdateProgress()
    {
        var st = _s.Player.Last;
        if (st?.Item is not { } item)
            return;
        if (_seek.Busy)
        {
            _elapsed.Text = Format.Time((int)_progress.Value);
            return;
        }
        var p = st.ProgressAt(DateTimeOffset.UtcNow);
        _seek.Set(p, Math.Max(1, item.DurationMs));
        _elapsed.Text = Format.Time(p);
    }

    /// <summary>Green when on; otherwise back to the theme's colour (ClearValue: SetValue rejects UnsetValue).</summary>
    static void Tint(TextBlock glyph, bool on)
    {
        if (on)
            glyph.Foreground = Ui.Accent;
        else
            glyph.ClearValue(TextBlock.ForegroundProperty);
    }

    void Render()
    {
        var st = _s.Player.Last;
        var item = st?.Item;
        _body.Visibility = item is null ? Visibility.Collapsed : Visibility.Visible;
        _empty.Visibility = item is null ? Visibility.Visible : Visibility.Collapsed;
        if (st is null || item is null)
            return;

        if (!Equals(_cover.Tag, item.Art.Large))
            Ui.LoadImage(_s.Api, _cover, item.Art.Large);
        _title.Text = item.Name;
        _artist.Text = item.Artists;
        _album.Text = item.AlbumName ?? "";
        _duration.Text = Format.Time(item.DurationMs);
        _playGlyph.Text = st.IsPlaying ? Ui.GlyphPause : Ui.GlyphPlay;

        _shuffle.Opacity = st.Shuffle ? 1 : 0.4;
        Tint((TextBlock)_shuffle.Child, st.Shuffle);
        _repeat.Opacity = st.Repeat == RepeatMode.Off ? 0.4 : 1;
        _repeatGlyph.Text = st.Repeat == RepeatMode.Track ? Ui.GlyphRepeatOne : Ui.GlyphRepeatAll;
        Tint(_repeatGlyph, st.Repeat != RepeatMode.Off);

        if (st.Device is { } d)
        {
            _device.Text = $"Playing on {d.Name}";
            if (d.VolumePercent is { } v)
                _volumeEdit.Set(v);
            _volume.IsEnabled = d.VolumePercent is not null;
        }

        _upNext.Children.Clear();
        var lines = new List<string>();
        if (_s.UpNext.Pending is { } pending)
            lines.Add($"{pending.Name} · {pending.Artists}");
        lines.AddRange(_s.UpNext.Items.Take(4).Select(i => $"{i.Name} · {i.Artists}"));
        if (lines.Count == 0)
            lines.Add("Your Up next list is empty. Ctrl+Enter on a song adds it.");
        foreach (var line in lines)
        {
            var tb = Ui.Text(line, size: 12, opacity: 0.8);
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            tb.TextWrapping = TextWrapping.NoWrap;
            _upNext.Children.Add(tb);
        }
        UpdateProgress();
    }
}
