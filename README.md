# Flow Launcher Plugins

A monorepo of personal [Flow Launcher](https://www.flowlauncher.com/) plugins. Each top-level
folder with a `plugin.json` is one plugin, linked into Flow Launcher with an NTFS directory
junction so edits here take effect without copying files.

| Plugin                                | Keyword | Description                                                                                                                                                                             |
| ------------------------------------- | ------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| [GitBashOpener](GitBashOpener/)       | `gb`    | Search project folders and open them in Windows Terminal with the Git Bash profile.                                                                                                     |
| [ZedOpener](ZedOpener/)               | `zd`    | Same search; opens the folder in Zed.                                                                                                                                                   |
| [GitBashZedOpener](GitBashZedOpener/) | `gz`    | Same search; opens the folder in both Git Bash and Zed.                                                                                                                                 |
| [VSCodeOpener](VSCodeOpener/)         | `code`  | Same search; opens the folder in VS Code.                                                                                                                                               |
| [TeamClaudeServer](TeamClaudeServer/) | `tcs`   | Runs `teamclaude server` in a Windows Terminal Command Prompt tab.                                                                                                                      |
| [RepoDashboard](RepoDashboard/)       | `repo`  | Lists git repos with branch and uncommitted-change count; opens them in Git Bash + Zed, or (context menu) Git Bash, Zed, VS Code or the GitHub page. F1 shows a colour git-status card. |
| [WorktreeCreator](WorktreeCreator/)   | `wt`    | `wt <repo> <feature>` runs your `wt` bash function for that repo in a new Git Bash tab. F1 lists the repo's existing worktrees and what will be created.                                |
| [SiteLauncher](SiteLauncher/)         | `site`  | Opens the sites in `_shared/sites.json`, their Vercel deployments, GitHub repos or local checkouts. F1 shows the site's links and its repo's git status.                                |
| [DevCheatSheet](DevCheatSheet/)       | `cheat` | Searches the Markdown cheat sheets in `DevCheatSheet/sheets/` and your `~/bash_helpers` aliases; Enter copies the command. F1 shows the full description, source and function bodies.   |
| [SpotifyPlayer](SpotifyPlayer/)   | `spo`   | C# plugin for Spotify Premium: now-playing pane with scrubber and controls, shuffle-play playlists, albums and Liked Songs, pick songs, and an editable Up next queue. Needs a build; see its README. |

Shared code lives in [`_shared/`](_shared/): folder search (`dirsearch.py`), launching terminals
and editors without console flashes (`launch.py`, used by every plugin), git queries
(`repoinfo.py`), the git-status preview used by `repo`, `wt` and `site` (`repopreview.py`), the
persistent-process protocol used by `repo` (`flowrpc.py`) and the site list (`sites.py` +
`sites.json`). Plans for a C# version of `repo` are in [`docs/`](docs/csharp-migration.md).
Each `main.py` resolves its
junction back to this repo to import them, so these plugins only work when linked from the repo,
not when copied out on their own.

All plugins except SpotifyPlayer use Flow Launcher's Python JSON-RPC protocol and the Python
standard library only, so they run under the Python configured in Flow Launcher with no
`pip install`. SpotifyPlayer is a C# plugin: **quit Flow first**, then build it with
`dotnet build SpotifyPlayer -c Release` (.NET 10 SDK) before running `install-links.ps1`, which
links its `bin\plugin` output. The build refuses to run while Flow is open.

## Adding a new plugin

1. Copy the template:

   ```powershell
   Copy-Item -Recurse _template MyNewPlugin
   ```

2. **Generate a new plugin ID.** The template ships with the placeholder
   `00000000-0000-0000-0000-000000000000`; two plugins with the same ID conflict in Flow Launcher.

   ```powershell
   [guid]::NewGuid().ToString().ToUpper()
   ```

   Paste the result into `"ID"` in `MyNewPlugin/plugin.json`.

3. Edit `plugin.json` (`Name`, `ActionKeyword`, `Description`, ...), replace `Images/app.png`,
   and implement `query()` plus any action methods in `main.py`. For a context menu (Right Arrow
   on a result), give results a `ContextData` value and return the menu items from
   `context_menu(data)`; the template shows both.

4. Run `./install-links.ps1` (below) and restart Flow Launcher.

## Linking plugins into Flow Launcher

```powershell
./install-links.ps1
```

Or in bash

```bash
powershell -ExecutionPolicy Bypass -File ./install-links.ps1
```

The script finds every top-level folder except `_template` and `.git` that contains a
`plugin.json` and creates a junction for it in Flow Launcher's user plugins folder:

- Installed mode: `%APPDATA%\FlowLauncher\Plugins`
- Portable mode (used if the above doesn't exist): `%LOCALAPPDATA%\FlowLauncher\app-<newest>\UserData\Plugins`

Pass `-PluginsDir <path>` to override. Re-running is safe: existing junctions are replaced, and a
real (non-junction) folder with the same name is left alone with a warning.

If PowerShell refuses to run the script, allow it for the current session:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
```

> **Portable mode and updates:** the plugins folder lives under the versioned `app-x.y.z` directory.
> After a Flow Launcher update moves to a new `app-*` folder, run `./install-links.ps1` again.

## Editing a linked plugin

The junction makes Flow Launcher read the plugin straight from this repo, so there is nothing to
copy or reinstall after an edit:

| You change                        | Takes effect                                                                                                                                                     |
| --------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `main.py` or `_shared/*.py`       | On the next query, since Flow starts a fresh `python main.py` process for each one. (Not yet confirmed here: edit a `SubTitle` and retype the keyword to check.) |
| `plugin.json` (keyword, name, ID) | After restarting Flow Launcher. It is read at startup.                                                                                                           |
| `Images/app.png`                  | Likely after a restart, since Flow preloads and caches images at startup.                                                                                        |
| A new plugin folder               | After `./install-links.ps1` and a restart.                                                                                                                       |

To restart, type `Restart Flow Launcher` in Flow, or quit it from the tray and start it again.
`Reload Plugin Data` refreshes plugin data without a full restart.

- Flow runs whatever is checked out. If you switch to a branch with a half-finished plugin, that
  is what `gb` runs.
- A plugin that crashes doesn't show an error in Flow; it just returns no results. If a keyword
  suddenly shows nothing, run the command-line test below to see the traceback.

## Testing a plugin from the command line

Git Bash or PowerShell 7.3+:

```bash
python GitBashOpener/main.py '{"method": "query", "parameters": [""]}'
```

Windows PowerShell 5.1 strips the inner quotes when calling a native program, so they must be escaped:

```powershell
python GitBashOpener/main.py '{\"method\": \"query\", \"parameters\": [\"\"]}'
```

It should print `{"result": [...]}` with no traceback.

`context_menu` is called the same way, with the result's `ContextData` as the one parameter
(Git Bash):

```bash
python RepoDashboard/main.py '{"method": "context_menu", "parameters": ["C:\\Users\\me\\GitHub\\Some-Repo"]}'
python DevCheatSheet/main.py '{"method": "query", "parameters": ["docker prune"]}'
python DevCheatSheet/main.py '{"method": "context_menu", "parameters": [["docker system prune", "C:\\path\\to\\docker.md", 12, null]]}'
```

Pipe any of these into `python -m json.tool` to check the output is valid JSON. Console-window
flashes only happen when Flow (which has no console) runs the plugin, so check those by using the
keyword in Flow itself, not from a terminal.

To also test the junction and the `_shared` import, run the plugin through its link in Flow's
Plugins folder instead (portable mode shown):

```powershell
python "$env:LOCALAPPDATA\FlowLauncher\app-2.1.4\UserData\Plugins\GitBashOpener\main.py" '{\"method\": \"query\", \"parameters\": [\"\"]}'
```

## Folder search (`gb`, `zd`, `gz`, `code`)

- With no text, lists the folders directly inside `~/GitHub`, alphabetically.
- With text, matches folder names case-insensitively (substring first, then fuzzy subsequence)
  across:
  - every top-level folder in `~/GitHub`;
  - the children of top-level folders that are **not** git repos (containers such as `worktrees`);
  - the children of repos listed in `DESCEND_INTO` (currently `Undergrad-Course-Work`).

  Nothing else inside a repo is searched, so `src`, `node_modules` and similar never show up.
  Second-level results are titled `Parent / Child`. Hidden folders (`.git`, ...) are skipped.

- An existing directory path (`C:\Some\Folder`, `~/Downloads`) is offered as the top result.

`SEARCH_ROOTS` and `DESCEND_INTO` are at the top of `_shared/dirsearch.py`.

`gb` runs `wt.exe -p "Git Bash" -d "<path>"`, so Windows Terminal needs a profile named exactly
`Git Bash`. `zd` opens the folder with Zed's CLI, and `gz` does both. `code` starts VS Code's
`Code.exe` directly (falling back to `code` on PATH), which reuses an open VS Code window.

## Repo dashboard (`repo`)

Same search as above, but only git repos are listed, and an empty query lists every repo
(nested ones like `worktrees / ...` included), alphabetically. For the top 5 results, the
subtitle is `branch [↑ahead ↓behind] • N uncommitted changes | clean • path`, from one
`git status --porcelain=v2 --branch` per repo, run in parallel; the rest show only their path.
Ahead/behind compare against the last fetch; nothing is fetched.

**F1** opens the preview pane: a colour card with branch and sync state, staged / modified /
untracked counts, last commit, fetch age, stashes and the changed files. Once you
type a search (`repo a`, not bare `repo`), it also shows line counts (`git diff HEAD --numstat`)
and the last commit, at two more git calls per repo.

Settings (Flow → Settings → Plugins → Repo Dashboard, from `RepoDashboard/SettingsTemplate.yaml`):

- **Results with git status** (default 5): how many of the top results run git. 0 turns git off.
- **Reuse git results for** (default 10 s): a repo's status is reused for this long instead of
  running git again. 0 always re-runs git.
- **Preview style**: `image` (the card, an SVG written to `%TEMP%\flow-repo-preview`) or `text`
  (plain text under the title).

### Persistent process (`python_v2`)

Unlike the other plugins, `repo` is `"Language": "python_v2"` in its `plugin.json`: Flow starts
one `pythonw.exe` for it and keeps it running, talking JSON-RPC over stdin/stdout
([`_shared/flowrpc.py`](_shared/flowrpc.py)). That skips Python's startup on every keystroke and
lets git results be reused between keystrokes.

- **Code changes need a Flow restart.** Edits to `RepoDashboard/` or `_shared/` are not picked
  up by the running process. (Flow 2.1.4's "reload plugin data" most likely does not restart a
  v2 plugin correctly; restart Flow instead.)
- **Errors** go to `%TEMP%\flow-repo-dashboard.log`, since Flow does not show a v2 plugin's stderr.
- **Fallback:** set `"Language": "python"` in `RepoDashboard/plugin.json` and restart Flow to go
  back to one process per keystroke. `main.py` supports both.
- **From the command line:** `python RepoDashboard/main.py '{"method":"query","parameters":["flow"]}'`
  runs the per-keystroke mode. To exercise the persistent mode, pipe it one request per line:

  ```bash
  printf '%s\n' '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}' \
    '{"jsonrpc":"2.0","id":2,"method":"query","params":[{"search":"flow"},{}]}' \
    '{"jsonrpc":"2.0","id":3,"method":"close"}' | python RepoDashboard/main.py
  ```

- **Enter**: open in Git Bash + Zed (same as `gz`).
- **Right Arrow**: Git Bash + Zed, Git Bash, Zed, VS Code, or Open Remote URL (the `origin`
  remote turned into an `https://` URL; shows "No 'origin' remote" if there isn't one). Then,
  when they apply:
  - **Open Live Site**, if the repo has a `url` in `_shared/sites.json`.
  - **Open Vercel Deployments**, if the repo has a `vercel.json` or `next.config.*` (or a
    `vercel` entry in `sites.json`). With `vercel_team` set in `sites.json` this opens
    `vercel.com/<team>/<project>`, where the project is the lowercased repo name unless the site
    sets `vercel`. Without it, it opens the repo's GitHub Deployments page, which links to each
    Vercel deployment. `"vercel": false` on a site hides the item (used for repos deployed
    under someone else's Vercel team).

## Worktrees (`wt`)

`wt <repo> <feature name>`: the first word searches repos (main checkouts only), the rest is the
feature name, previewed as `~/GitHub/worktrees/<repo>-<slug>` with the same slug rules as the
bash function. Enter opens a Windows Terminal tab in the repo and runs
`bash -i -l -c 'wt <slug> ...'`, so everything comes from `~/bash_helpers/worktrees.bashrc`.
The tab stays open afterwards, in the new worktree if it worked. Right Arrow adds
`--no-code` / `--no-install` variants. If the worktree already exists, Enter opens it in
Git Bash + Zed instead.

**F1** lists the repo's current branch and existing worktrees with their branches (read from
`.git/worktrees`, no git call), flagging any whose folder was deleted. On a new worktree it
also shows the command, folder and branch; on an existing one, that worktree's git status.

## Sites (`site`)

Lists the sites in [`_shared/sites.json`](_shared/sites.json), in file order, searchable by
name, repo or domain. Enter opens the live URL, or the Vercel deployments link if there is no
`url` yet. Right Arrow: live site, any extra `links`, Vercel deployments, GitHub repo, and the
local checkout in Git Bash + Zed. The file format is at the top of
[`_shared/sites.py`](_shared/sites.py).

**F1** shows the live URL, extra links, the Vercel link and the local checkout's path and branch.
Once you type a search it adds the GitHub link and the checkout's full git status; bare `site`
runs no git.

## Cheat sheet (`cheat`)

- `cheat` alone lists the topics; Enter on one fills in `cheat <topic> `.
- `cheat docker prune`: if the first word names a topic (a sheet's file name or any
  dash-separated part of it, like `python` or `conda`), only that topic is searched. If that
  finds nothing, all topics are searched instead.
- `cheat alias` (or `helpers`) lists every alias and function in `~/bash_helpers/*.bashrc` and
  `~/.bashrc`, read straight from those files with their comments as descriptions. Typing an
  alias name exactly (`cheat gpshn`) puts it first. `cheat git` includes the git aliases.
- **Enter** copies the command (for an alias, the alias name).
- **Right Arrow**: Copy Command, Copy Expanded Command (aliases only), and Open Sheet in Zed,
  which opens the `.md` or `.bashrc` file at that entry's line.
- **F1**: the full description, what an alias expands to, shell, topic › section and source
  `file:line`; for a function, its body (up to 30 lines). On the topic list, each topic's sections
  with their command counts.

The sheet format is described in [`DevCheatSheet/sheets/README.md`](DevCheatSheet/sheets/README.md).

## Icons

`python _tools/make_icons.py` redraws `Images/app.png` for RepoDashboard, DevCheatSheet,
VSCodeOpener, WorktreeCreator and SiteLauncher (128x128 RGBA, standard library only).

## TeamClaude server (`tcs`)

Type `tcs` and press Enter. Flow only runs a result on Enter, but this plugin always returns that
one result, so it is already selected. It opens a Windows Terminal tab with the `Command Prompt`
profile and runs `cmd /k teamclaude server`, so the tab stays open after the server exits.
