# Moving the plugins to C#

| Step | What                                                                    | State                     |
| ---- | ----------------------------------------------------------------------- | ------------------------- |
| 1    | `gb`, `zd`, `gz`, `code` in one plugin, [`ProjectLauncher`](../ProjectLauncher/) | done                      |
| 2    | `repo` in the same plugin: list, cached git status, actions, basic native preview | done                      |
| 3    | A scrollable diff in `repo`'s preview                                     | done                      |
| 3b   | New files in the diff, sticky headings that close a file, back-to-top button | written, not yet built |
| 4    | `wt` and `site`, after which the Python copies of shared code can go    | undecided                 |

`cheat` and `tcs` stay in Python. The all-Python version of the repo is the `v1-python` tag; to get
one plugin back: `git checkout v1-python -- ZedOpener _shared`, then `./install-links.ps1`.

Code: the list is `Repos/RepoList.cs`, the status cache `Repos/RepoCache.cs`, the preview
`Repos/RepoPanel.cs` with a `Repos/DiffSection.cs` per
file, the diff parser `Repos/RepoDiff.cs` and untracked files `Repos/NewFiles.cs`, all under `ProjectLauncher/src/ProjectLauncher/`.

## 1. Why

- **Per-keystroke startup.** A `"python"` plugin starts a new process on every keystroke: about
  0.27 s for `repo` with git turned off (measured 2026-12-09 from Git Bash).
- **Memory.** `"python_v2"` avoids the startup but keeps one `pythonw.exe` per plugin running; `repo`'s
  held about 24 MB. That is not wanted, so no other plugin moves to `python_v2`. A C# plugin also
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

## 3. Build, install and the edit loop

Quit Flow → `dotnet build ProjectLauncher -c Release` → start Flow. Flow locks the plugin DLL while
running. `./install-links.ps1` is only needed the first time.

## 4. Risks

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
6. **Pushed updates and the selection.** `repo` re-sends its list when a status changes
   (`IResultUpdated`). Flow may then move the selection back to the first result, so updates are only
   sent when a subtitle differs.

## 5. Left over until step 4

`_shared/repopreview.py` still has the SVG card that only the Python `repo` used; `wt` and `site` use
its text version.
