namespace ProjectLauncher;

/// <summary>Updates a result list that is already on screen while background work fills in its subtitles.</summary>
static class LiveList
{
    /// <summary>How often long work sends what it has so far.</summary>
    static readonly TimeSpan PushInterval = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Until all the work is done, calls <paramref name="push"/> with the current subtitles whenever they
    /// differ from the ones <paramref name="shown"/>. Stops quietly when the query is replaced.
    /// </summary>
    public static async Task PushAsync(
        IEnumerable<Task> work, Func<List<string>> subtitles, List<string> shown, Action<List<string>> push, CancellationToken token)
    {
        var all = Task.WhenAll(work);
        while (true)
        {
            await Task.WhenAny(all, Task.Delay(PushInterval, token));
            // Flow cancels a query's token when the next keystroke replaces it.
            if (token.IsCancellationRequested)
                return;
            var done = all.IsCompleted;
            var current = subtitles();
            // Only when something changed: replacing the list may move the user's selection.
            if (!current.SequenceEqual(shown))
            {
                shown = current;
                push(current);
            }
            if (done)
            {
                await all;
                return;
            }
        }
    }
}
