using System.Windows.Controls;
using System.Windows.Threading;

namespace SpotifyPlayer.Preview;

/// <summary>
/// A slider the user edits while Spotify state keeps arriving. A user change is committed once
/// the mouse is released and the value has been still for <see cref="Settle"/>. While the user
/// holds the slider or a commit is waiting, updates from Spotify don't move it.
/// </summary>
sealed class SliderEdit
{
    static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

    readonly Slider _slider;
    readonly Func<int, Task> _commit;
    readonly DispatcherTimer _debounce;
    bool _programmatic;
    bool _dirty;

    public SliderEdit(Slider slider, Func<int, Task> commit)
    {
        _slider = slider;
        _commit = commit;
        _debounce = new DispatcherTimer(DispatcherPriority.Input, slider.Dispatcher) { Interval = Settle };
        _debounce.Tick += async (_, _) =>
        {
            // Still dragging: keep ticking until the thumb is let go.
            if (_slider.IsMouseCaptureWithin)
                return;
            _debounce.Stop();
            if (!_dirty)
                return;
            _dirty = false;
            await _commit((int)Math.Round(_slider.Value));
        };

        slider.ValueChanged += (_, _) =>
        {
            if (_programmatic)
                return;
            _dirty = true;
            Restart();
        };
        slider.LostMouseCapture += (_, _) =>
        {
            if (_dirty)
                Restart();
        };
    }

    /// <summary>The user is holding the slider or has a change waiting to be sent.</summary>
    public bool Busy => _dirty || _slider.IsMouseCaptureWithin;

    /// <summary>
    /// Shows a value from Spotify, unless the user is busy with the slider. The maximum is set
    /// here too: changing it can coerce Value, which must not count as a user edit.
    /// </summary>
    public void Set(double value, double? maximum = null)
    {
        if (Busy)
            return;
        _programmatic = true;
        try
        {
            if (maximum is { } max)
                _slider.Maximum = max;
            _slider.Value = value;
        }
        finally
        {
            _programmatic = false;
        }
    }

    void Restart()
    {
        _debounce.Stop();
        _debounce.Start();
    }
}
