# Moving the plugins to C#

| Step | What                                                                    | State                     |
| ---- | ----------------------------------------------------------------------- | ------------------------- |
| 1    | `gb`, `zd`, `gz`, `code` in one plugin, [`ProjectLauncher`](../ProjectLauncher/) | written, not yet built    |
| 2    | `repo` in the same plugin: list, cached git status, actions             | not started               |
| 3    | `repo`'s native preview with a scrollable diff                          | not started               |
| 4    | `wt` and `site`, after which the Python copies of shared code can go    | undecided                 |

`cheat` and `tcs` stay in Python. The all-Python version of the repo is the `v1-python` tag; to get
one plugin back: `git checkout v1-python -- ZedOpener _shared`, then `./install-links.ps1`.

The rest of this document is the plan for `repo`. Its code blocks are sketches.

## 1. Why

- **Per-keystroke startup.** A `"python"` plugin starts a new process on every keystroke: about
  0.27 s for `repo` with git turned off (measured 2026-12-09 from Git Bash).
- **Memory.** `"python_v2"` avoids the startup but keeps one `pythonw.exe` per plugin running; `repo`'s
  holds about 24 MB. That is not wanted, so no other plugin moves to `python_v2`. A C# plugin also
  stays loaded, but inside Flow's process, with no process or runtime of its own.
- **Preview.** A JSON-RPC plugin can only show text or an image, which Flow caps at 320px high and
  which can't scroll.

## 2. Environment (checked 2026-12-13)

| Item                       | Found                                                                 |
| -------------------------- | --------------------------------------------------------------------- |
| Flow Launcher              | 2.1.4, `%LOCALAPPDATA%\FlowLauncher\app-2.1.4`                         |
| Flow runtime               | `net9.0` + `Microsoft.WindowsDesktop.App` 9.0.10 (runtimeconfig)       |
| Plugin API package         | `Flow.Launcher.Plugin` **5.3.2** (from `Flow.Launcher.deps.json`)      |
| Interfaces present         | `IAsyncPlugin`, `IContextMenu`, `IResultUpdated`, `ISettingProvider`, `IAsyncReloadable`, `IPluginI18n`; `Result.PreviewPanel`; `IPublicAPI.LoadSettingJsonStorage` |
| Built-in C# plugin example | `Plugins\Flow.Launcher.Plugin.Explorer\plugin.json`: `"Language": "csharp"`, `"ExecuteFileName": "<name>.dll"` |
| .NET SDK                   | 10.0.405, which builds the `net9.0-windows` target                    |
| Search delay               | off (`SearchQueryResultsWithDelay`: false), so every keystroke queries |

## 3. What changes for the user

- `repo` results appear immediately with the last known status; fresh status is pushed into
  the list when it arrives (`IResultUpdated`). Every repo can show status, so the
  `status_limit` setting goes away (or becomes "max concurrent git processes").
- F1 shows a native, theme-aware preview that can scroll, so the full file list and real diff
  hunks (red/green lines) fit. Line counts and last commit run only for the result being
  previewed, because `PreviewPanel` is a `Lazy<UserControl>` (believed to be created only when
  the pane shows that result; confirm in practice).
- Same keyword, same Enter / context-menu actions, same `sites.json`.

## 4. Project layout

`repo` becomes a fifth keyword of `ProjectLauncher`, so it shares the folder search and launcher.
New files in `ProjectLauncher/src/ProjectLauncher/`:

```
Settings.cs            persisted settings (LoadSettingJsonStorage)
SettingsPanel.cs       settings UI
Git/GitRunner.cs       starts git with no window, timeout, cancellation
Git/StatusParser.cs    porcelain v2 -z parser (port of repoinfo.status)
Git/RepoInfo.cs        numstat, last commit, stash count, fetch time, git dirs
Git/StatusCache.cs     per-repo cache + background refresh
Sites.cs               port of _shared/sites.py, reads _shared/sites.json
Preview/RepoPanel.cs   the F1 panel, code-only WPF like SpotifyPlayer's
```

`ProjectSearch` also needs a repos-only search (port of `dirsearch.search_repos`).

## 5. API surface to use (verify signatures against 5.3.2)

```csharp
public class Main : IAsyncPlugin, IContextMenu, IResultUpdated, ISettingProvider, IDisposable
{
    PluginInitContext _context = null!;
    Settings _settings = null!;
    StatusCache _cache = null!;

    public event ResultUpdatedEventHandler? ResultsUpdated;

    public Task InitAsync(PluginInitContext context)
    {
        _context = context;
        _settings = context.API.LoadSettingJsonStorage<Settings>();
        _cache = new StatusCache(_settings);
        return Task.CompletedTask;
    }

    public async Task<List<Result>> QueryAsync(Query query, CancellationToken token)
    {
        var repos = ProjectSearch.Search(query.Search);           // cheap folder scan
        var results = repos.Select(r => ToResult(r, _cache.TryGet(r.Path))).ToList();
        // Kick off refreshes; when they land, push updated results for *this* query.
        _ = _cache.RefreshAsync(repos.Select(r => r.Path), token).ContinueWith(t =>
        {
            if (!token.IsCancellationRequested)
                ResultsUpdated?.Invoke(this, new ResultUpdatedEventArgs
                {
                    Query = query, Token = token,
                    Results = repos.Select(r => ToResult(r, _cache.TryGet(r.Path))).ToList(),
                });
        }, TaskScheduler.Default);
        return results;
    }

    Result ToResult(Repo repo, RepoStatus? status) => new()
    {
        Title = repo.Title,
        SubTitle = status is null ? repo.Path : status.Subtitle + " • " + repo.Path,
        IcoPath = "Images\\app.png",
        Score = repo.Score,
        ContextData = repo.Path,
        PreviewPanel = new Lazy<UserControl>(() => new RepoPanel(repo.Path, _cache)),
        Action = _ => { Launcher.OpenGitBashAndZed(repo.Path); return true; },
    };

    public List<Result> LoadContextMenus(Result selected) => /* port of context_menu() */ new();
    public Control CreateSettingPanel() => new SettingsPanel(_settings);
    public void Dispose() => _cache.Dispose();
}
```

Points to confirm in the API:

- `ResultUpdatedEventArgs` members (`Results`, `Query`, `Token`) and whether Flow drops
  updates for a query that is no longer current.
- Whether `PreviewPanel` is evaluated lazily per previewed result, and on which thread (the
  control must be created on the UI thread; do git work in `Loaded`, async).
- `Query.Search` vs `Query.RawQuery` for the text after the keyword.
- `LoadSettingJsonStorage<T>` persists on `API.SaveSettingJsonStorage<T>()` / on exit.

## 6. Porting map

| Python                                 | C#                      | Notes |
| -------------------------------------- | ----------------------- | ----- |
| `_shared/dirsearch.py` `search_repos`, `match_score`, `DESCEND_INTO`, `NESTED_PENALTY` | `ProjectSearch` | Keep identical scoring so results order doesn't change. |
| `_shared/repoinfo.py` `git()`          | `GitRunner`             | `ProcessStartInfo { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }`, `--no-optional-locks`, 3 s timeout, kill on cancel. |
| `repoinfo.status()`                    | `StatusParser`          | `status --porcelain=v2 --branch -z`; rename record is followed by its orig path as a separate NUL record. |
| `numstat`, `last_commit`               | `RepoInfo`              | Only for the previewed repo. |
| `git_dirs`, `stash_count`, `last_fetch_time`, `head_branch`, `linked_worktrees` | `RepoInfo` | File reads, no git. |
| `remote_web_url`                       | `RepoInfo`              | Same regexes; strip credentials. |
| `_shared/repopreview.py`               | `RepoPanel`      | Same sections: branch/sync, staged/modified/untracked tiles, line totals + bar, last commit, fetch/stash, file list. Add a scrollable diff view. |
| `_shared/sites.py`                     | `Sites`                 | Read the same `_shared/sites.json` (path from the repo root, see §8). |
| `_shared/launch.py`                    | `Launcher`              | `wt.exe -p "Git Bash" -d <path>`, Zed CLI, `Code.exe`; same fallbacks. |
| `SettingsTemplate.yaml`                | `Settings` + `SettingsPanel` | `MaxConcurrentGit` (default 4), `CacheSeconds` (default 30). |

## 7. Status cache design

- `ConcurrentDictionary<string, Entry>` keyed by normalized repo path; `Entry` holds the parsed
  status, when it was taken, and an in-flight `Task` so concurrent queries share one refresh.
- A query returns cached entries immediately (even stale), then refreshes entries older than
  `CacheSeconds`, at most `MaxConcurrentGit` git processes at a time (`SemaphoreSlim`).
- Cancellation: a refresh started by a query that has since been superseded is allowed to
  finish (its result is still useful) but its `ResultsUpdated` push is skipped.
- Optional later: a `FileSystemWatcher` on each repo's `.git` (HEAD, index, refs) to mark
  entries stale on commit/checkout. Don't watch working trees (node_modules etc.).
- No timer-driven polling: refreshes happen only when `repo` is queried, so the plugin idles
  at zero CPU.

## 8. Build, install and the edit loop

Quit Flow → `dotnet build ProjectLauncher -c Release` → start Flow. Flow locks the plugin DLL while
running. `./install-links.ps1` is only needed the first time.

`_shared/sites.json` is outside the build output: resolve the plugin directory's junction target
and go up from `ProjectLauncher\bin\plugin`.

## 9. Risks

1. **In-process.** A blocking call on Flow's UI thread freezes Flow itself. All git work must
   be async and off the UI thread; the preview control must not block in its constructor.
2. **Unhandled exceptions** in background tasks can surface in Flow's log or, worst case,
   destabilise Flow. Wrap every task continuation.
3. **API drift.** A future Flow major version may move to a new `Flow.Launcher.Plugin`
   major. 5.x has covered Flow 2.x so far.
4. **Duplicated logic.** Until step 4, folder search, launching, git queries and sites exist in both
   Python (`wt`, `site`) and C#. A change to one must be mirrored.
5. **Git is still the cost per repo.** Caching hides it; LibGit2Sharp could avoid process
   starts but adds a native dependency and is often slower than `git status` on large repos.
   Keep the git CLI.
