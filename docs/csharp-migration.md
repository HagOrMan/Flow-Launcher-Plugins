# Porting `repo` (RepoDashboard) to a C# plugin

Status: **not started**. This is the plan and reference for moving RepoDashboard from a
Python JSON-RPC plugin to a native C# plugin. `repo` already runs as a persistent Python
process (`python_v2`, see the README), which removes the per-keystroke startup and caches git
results; the main remaining reason to port is the native WPF preview (§3). Nothing here has
been compiled; code blocks are sketches to check against the real API before use.

The measurements in §1 were taken before the switch to `python_v2`.

Only `repo` is worth porting. `wt`, `site` and `cheat` run no git on their bare keyword and
are already fast; they stay in Python.

## 1. Why

Measured on this machine (Git Bash `time`, bare `repo`, SVG preview):

| `status_limit` | Time   | Over no-git |
| -------------- | ------ | ----------- |
| 0              | 0.27 s | –           |
| 5              | 0.37 s | +0.10 s     |
| 10             | 0.52 s | +0.25 s     |

Every keystroke starts a new Python (≈0.27 s) and one `git status` per repo (≈25 ms each,
parallel). Nothing survives between keystrokes, so nothing can be cached. Flow adds a 150 ms
search delay on top.

A C# plugin is loaded into Flow's own process once. It removes the per-keystroke startup,
can keep git results in memory and refresh them in the background, and can draw a real WPF
preview instead of an SVG image.

## 2. Environment (checked 2026-12-09)

| Item                       | Found                                                                 |
| -------------------------- | --------------------------------------------------------------------- |
| Flow Launcher              | 2.1.4, `%LOCALAPPDATA%\FlowLauncher\app-2.1.4`                         |
| Flow runtime               | `net9.0` + `Microsoft.WindowsDesktop.App` 9.0.10 (runtimeconfig)       |
| Plugin API package         | `Flow.Launcher.Plugin` **5.3.2** (from `Flow.Launcher.deps.json`)      |
| Interfaces present         | `IAsyncPlugin`, `IContextMenu`, `IResultUpdated`, `ISettingProvider`, `IAsyncReloadable`, `IPluginI18n`; `Result.PreviewPanel`; `IPublicAPI.LoadSettingJsonStorage` |
| Built-in C# plugin example | `Plugins\Flow.Launcher.Plugin.Explorer\plugin.json`: `"Language": "csharp"`, `"ExecuteFileName": "<name>.dll"` |
| .NET SDK                   | **only 5.0.202 installed: install the .NET 9 SDK first**              |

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

```
RepoDashboard.CSharp/
  RepoDashboard.CSharp.csproj
  plugin.json
  Images/app.png              (copy of RepoDashboard/Images/app.png)
  Main.cs                     IAsyncPlugin, IContextMenu, IResultUpdated, ISettingProvider
  Settings.cs                 persisted settings (LoadSettingJsonStorage)
  Git/GitRunner.cs            starts git with no window, timeout, cancellation
  Git/StatusParser.cs         porcelain v2 -z parser (port of repoinfo.status)
  Git/RepoInfo.cs             numstat, last commit, stash count, fetch time, git dirs
  Git/StatusCache.cs          per-repo cache + background refresh
  Search/RepoSearch.cs        port of dirsearch.search_repos + match_score
  Sites/Sites.cs              port of _shared/sites.py, reads _shared/sites.json
  Launch/Launcher.cs          port of _shared/launch.py
  Preview/RepoPreview.xaml(.cs)  the F1 panel
  SettingsPanel.xaml(.cs)     settings UI
```

The Python `RepoDashboard/` stays in the repo until the C# one has replaced it. Give the C#
plugin a **new GUID** and, while both exist, a different action keyword (e.g. `repo2`) so
they can be compared side by side.

### csproj (sketch)

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net9.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Flow loads the plugin into its own AssemblyLoadContext. -->
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
    <OutputPath>bin\$(Configuration)\</OutputPath>
  </PropertyGroup>
  <ItemGroup>
    <!-- Flow supplies Flow.Launcher.Plugin.dll at runtime; don't ship a second copy. -->
    <PackageReference Include="Flow.Launcher.Plugin" Version="5.3.2" ExcludeAssets="runtime" />
  </ItemGroup>
  <ItemGroup>
    <None Include="plugin.json" CopyToOutputDirectory="PreserveNewest" />
    <None Include="Images\**" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

Check the `ExcludeAssets` / `Private=false` choice against how the built-in plugins ship
(their folders contain no `Flow.Launcher.Plugin.dll`).

### plugin.json

```json
{
  "ID": "<new GUID>",
  "ActionKeyword": "repo2",
  "Name": "Repo Dashboard (C#)",
  "Description": "Local git repos with live status; opens them in Zed, Git Bash or VS Code.",
  "Author": "Local",
  "Version": "2.0.0",
  "Language": "csharp",
  "Website": "https://github.com",
  "IcoPath": "Images\\app.png",
  "ExecuteFileName": "RepoDashboard.CSharp.dll"
}
```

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
        var repos = RepoSearch.Search(query.Search);           // cheap folder scan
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
        PreviewPanel = new Lazy<UserControl>(() => new RepoPreview(repo.Path, _cache)),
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
| `_shared/dirsearch.py` `search_repos`, `match_score`, `DESCEND_INTO`, `NESTED_PENALTY` | `RepoSearch` | Keep identical scoring so results order doesn't change. |
| `_shared/repoinfo.py` `git()`          | `GitRunner`             | `ProcessStartInfo { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }`, `--no-optional-locks`, 3 s timeout, kill on cancel. |
| `repoinfo.status()`                    | `StatusParser`          | `status --porcelain=v2 --branch -z`; rename record is followed by its orig path as a separate NUL record. |
| `numstat`, `last_commit`               | `RepoInfo`              | Only for the previewed repo. |
| `git_dirs`, `stash_count`, `last_fetch_time`, `head_branch`, `linked_worktrees` | `RepoInfo` | File reads, no git. |
| `remote_web_url`                       | `RepoInfo`              | Same regexes; strip credentials. |
| `_shared/repopreview.py`               | `RepoPreview.xaml`      | Same sections: branch/sync, staged/modified/untracked tiles, line totals + bar, last commit, fetch/stash, file list. Add a scrollable diff view. |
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

1. Install the .NET 9 SDK (`winget install Microsoft.DotNet.SDK.9`).
2. `dotnet build RepoDashboard.CSharp -c Release` produces `RepoDashboard.CSharp/bin/Release/`.
3. Link that output folder (not the project folder) into Flow's plugin directory. Extend
   `install-links.ps1` so a plugin folder containing a `*.csproj` is linked from its
   `bin\Release` instead.
4. `_shared/sites.json` is found relative to the repo: resolve the junction target of the
   plugin directory (or store the repo path in settings) and go up from `bin\Release`.
5. Add `bin/` and `obj/` to `.gitignore`.

**Edit loop:** Flow locks the plugin DLL while running. Every change is: quit Flow → build →
start Flow. Python edits, by contrast, apply on the next keystroke.

Per this repo's `CLAUDE.md`, Claude does not run builds: you run `dotnet build` and paste
errors back. Budget several round-trips for the first build.

## 9. Risks

1. **In-process.** A blocking call on Flow's UI thread freezes Flow itself. All git work must
   be async and off the UI thread; the preview control must not block in its constructor.
2. **Unhandled exceptions** in background tasks can surface in Flow's log or, worst case,
   destabilise Flow. Wrap every task continuation.
3. **API drift.** A future Flow major version may move to a new `Flow.Launcher.Plugin`
   major. 5.x has covered Flow 2.x so far.
4. **Duplicated logic.** Repo search and sites handling exist in both Python (used by `gb`,
   `zd`, `gz`, `code`, `wt`, `site`) and C#. A change to one must be mirrored.
5. **Toolchain.** Adds the .NET SDK and a build step to a repo that is currently
   standard-library Python with no build.
6. **Git is still the cost per repo.** Caching hides it; LibGit2Sharp could avoid process
   starts but adds a native dependency and is often slower than `git status` on large repos.
   Keep the git CLI.

## 10. Phases

1. Skeleton: csproj, `plugin.json` (`repo2`), `QueryAsync` returning search results with no
   git. Build, link, see results in Flow.
2. Git: `GitRunner`, `StatusParser`, `StatusCache`, `ResultsUpdated` push. Compare subtitles
   with the Python plugin.
3. Actions: Enter and context menu (Zed, Git Bash, VS Code, remote, live site, Vercel).
4. Preview: XAML panel with the same sections as the SVG card, then a scrollable diff.
5. Settings panel.
6. Swap: give the C# plugin the `repo` keyword, remove `RepoDashboard/` (or keep it unlinked
   as a fallback), update README.

Effort: roughly 1,000 lines of C# + XAML.
