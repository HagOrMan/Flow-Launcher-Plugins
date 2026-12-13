using SpotifyPlayer.Core;
using SpotifyPlayer.Core.Queue;
using Xunit;

namespace SpotifyPlayer.Tests;

public class UpNextQueueTests
{
    readonly FakeApi _api = new();
    readonly UpNextState _state = new();
    int _saves;
    DateTimeOffset _clock = DateTimeOffset.UtcNow;

    UpNextQueue NewQueue() => new(_state, _api, new Player(_api, new FakeLauncher(), () => _clock), () => _saves++);

    /// <summary>Player caches playback state for 1 s; step past it.</summary>
    void Later() => _clock = _clock.AddSeconds(2);

    static UpNextItem Item(string id) => UpNextItem.From(T.Track(id), null);

    /// <summary>10 s left of a 180 s song: inside the send window.</summary>
    const int NearEnd = 170_000;

    [Fact]
    public async Task Keeps_items_editable_until_the_song_is_nearly_over()
    {
        _api.Playback = T.Playing("current", progressMs: 60_000);
        var q = NewQueue();
        q.Add(Item("a"));

        await q.TickAsync(default);

        Assert.Empty(_api.Queued);
        Assert.Null(q.Pending);
        q.AddNext(Item("b"));
        Assert.Equal("ba", Ids(q));
    }

    [Fact]
    public async Task Does_not_send_while_paused_even_near_the_end()
    {
        _api.Playback = T.Playing("current", NearEnd, isPlaying: false);
        var q = NewQueue();
        q.Add(Item("a"));
        await q.TickAsync(default);
        Assert.Empty(_api.Queued);
    }

    [Fact]
    public async Task Send_next_now_sends_the_first_item_at_once_but_only_one()
    {
        _api.Playback = T.Playing("current", progressMs: 1_000);
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));

        await q.SendNextNowAsync();
        await q.SendNextNowAsync();

        Assert.Equal(["spotify:track:a"], _api.Queued);
        Assert.Equal("spotify:track:a", q.Pending!.Uri);
    }

    [Fact]
    public async Task Sends_first_item_and_marks_it_pending()
    {
        _api.Playback = T.Playing("current", NearEnd);
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));

        await q.TickAsync(default);

        Assert.Equal(["spotify:track:a"], _api.Queued);
        Assert.Equal("spotify:track:a", q.Pending!.Uri);
        Assert.Equal(["spotify:track:b"], q.Items.Select(i => i.Uri));
    }

    [Fact]
    public async Task Sends_only_one_at_a_time()
    {
        _api.Playback = T.Playing("current", NearEnd);
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));

        await q.TickAsync(default);
        await q.TickAsync(default);

        Assert.Single(_api.Queued);
    }

    [Fact]
    public async Task When_pending_starts_playing_sends_the_next()
    {
        _api.Playback = T.Playing("current", NearEnd);
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));
        await q.TickAsync(default);

        _api.Playback = T.Playing("a", NearEnd);
        Later();
        await q.TickAsync(default);

        Assert.Equal(["spotify:track:a", "spotify:track:b"], _api.Queued);
        Assert.Equal("spotify:track:b", q.Pending!.Uri);
        Assert.Empty(q.Items);
    }

    [Fact]
    public async Task Pending_that_vanished_from_spotify_queue_is_dropped_on_track_change()
    {
        _api.Playback = T.Playing("current", NearEnd);
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));
        await q.TickAsync(default);

        // Spotify restarted: its queue is gone and another song plays.
        _api.Queue.Clear();
        _api.Playback = T.Playing("other", NearEnd);
        Later();
        await q.TickAsync(default);

        Assert.Equal("spotify:track:b", q.Pending!.Uri);
    }

    [Fact]
    public async Task Pending_still_in_spotify_queue_is_kept_on_track_change()
    {
        _api.Playback = T.Playing("current", NearEnd);
        _api.Queue.Add(T.Track("users-own")); // queued in the Spotify app, ahead of ours
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));
        await q.TickAsync(default);

        _api.Playback = T.Playing("users-own", NearEnd);
        Later();
        await q.TickAsync(default);

        Assert.Equal("spotify:track:a", q.Pending!.Uri);
        Assert.Single(_api.Queued);
    }

    [Fact]
    public async Task Does_nothing_when_nothing_is_playing()
    {
        _api.Playback = null;
        var q = NewQueue();
        q.Add(Item("a"));

        await q.TickAsync(default);

        Assert.Empty(_api.Queued);
        Assert.Null(q.Pending);
    }

    [Fact]
    public void Editing()
    {
        var q = NewQueue();
        foreach (var id in new[] { "a", "b", "c", "d" })
            q.Add(Item(id));

        Assert.True(q.Move(3, 0));
        Assert.Equal("dabc", Ids(q));
        Assert.True(q.RemoveAt(1));
        Assert.Equal("dbc", Ids(q));
        Assert.False(q.RemoveAt(9));
        Assert.False(q.Move(0, 9));
        q.AddNext(Item("e"));
        Assert.Equal("edbc", Ids(q));
        Assert.Equal(3, q.PositionOf("spotify:track:b"));
        Assert.Equal(0, q.PositionOf("spotify:track:zzz"));
        Assert.Equal("d", q.Take(1)!.Name[^1..]);
        q.Clear();
        Assert.Empty(q.Items);
        Assert.True(_saves >= 7);
    }

    [Fact]
    public async Task Item_removed_during_send_is_still_recorded_as_pending()
    {
        _api.Playback = T.Playing("current", NearEnd);
        var q = NewQueue();
        q.Add(Item("a"));
        q.Add(Item("b"));
        // The user removes "a" while it is being sent: Spotify already has it, so it is pending.
        _api.OnAdd = _ => { _api.OnAdd = null; q.RemoveAt(0); };
        await q.TickAsync(default);
        Assert.Equal("b", Ids(q));
        Assert.Equal("spotify:track:a", q.Pending!.Uri);
    }

    [Fact]
    public void Next_delay_follows_the_song_end()
    {
        var now = DateTimeOffset.UtcNow;
        PlaybackState At(int progressMs, bool playing = true) => T.Playing("x", progressMs, playing, 180_000) with { FetchedAt = now };

        Assert.Equal(TimeSpan.FromSeconds(15), UpNextQueue.NextDelay(At(0, playing: false), now, waitingToSend: true));
        Assert.Equal(TimeSpan.FromSeconds(10), UpNextQueue.NextDelay(At(0), now, waitingToSend: false));
        // Waiting to send: the window opens in 156 s, past the 10 s cap; at 160 s it opens in 5 s.
        Assert.Equal(TimeSpan.FromSeconds(10), UpNextQueue.NextDelay(At(9_000), now, waitingToSend: true));
        Assert.Equal(TimeSpan.FromSeconds(5), UpNextQueue.NextDelay(At(160_000), now, waitingToSend: true));
        // Pending: wake just after the song ends.
        Assert.Equal(TimeSpan.FromSeconds(6), UpNextQueue.NextDelay(At(175_000), now, waitingToSend: false));
        Assert.Equal(TimeSpan.FromSeconds(2), UpNextQueue.NextDelay(At(180_000), now, waitingToSend: false));
    }

    static string Ids(UpNextQueue q) => string.Concat(q.Items.Select(i => i.Uri[^1..]));
}
