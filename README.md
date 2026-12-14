# Flow Launcher Plugins

A monorepo of personal [Flow Launcher](https://www.flowlauncher.com/) plugins. Each top-level
folder with a `plugin.json` is one plugin, linked into Flow Launcher with an NTFS directory
junction so edits here take effect without copying files.

| Plugin                                | Keyword | Description                                                                                                                                                                             |
| ------------------------------------- | ------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| [ProjectLauncher](ProjectLauncher/) | `gb`, `zd`, `gz`, `code`, `repo`, `wt`, `site` | C# plugin. Searches project folders and opens them in Windows Terminal with the Git Bash profile (`gb`), Zed (`zd`), both (`gz`) or VS Code (`code`). `repo` lists every git repo with its branch and uncommitted changes, those with uncommitted or unpushed work first; F1 shows its full status and a scrollable diff, including new files. `wt` creates a git worktree, `site` opens your deployed sites and `site up` checks that they answer. Needs a build. |
| [TeamClaudeServer](TeamClaudeServer/) | `tcs`   | Runs `teamclaude server` in a Windows Terminal Command Prompt tab.                                                                                                                      |
| [DevCheatSheet](DevCheatSheet/)       | `cheat` | Searches the Markdown cheat sheets in `DevCheatSheet/sheets/` and your `~/bash_helpers` aliases; Enter copies the command. F1 shows the full description, source and function bodies.   |
| [SpotifyPlayer](SpotifyPlayer/)   | `spo`   | C# plugin for Spotify Premium: now-playing pane with scrubber and controls, shuffle-play playlists, albums and Liked Songs, pick songs, and an editable Up next queue. Needs a build; see its README. |

In every plugin, a glowing icon means Enter does something. A plain icon means it only fills in the query,
opens a sub-list or does nothing. Cover art in `spo` never glows: Enter plays it, except for the songs in
`spo q` marked as read-only or already sent.

[`_shared/`](_shared/) holds `launch.py`, which starts terminals and editors without console flashes for the
Python plugins.
How the C# plugins are built, and when to choose C# over Python, is in [`docs/csharp-plugins.md`](docs/csharp-plugins.md).
Each `main.py` resolves its junction back to this repo to import `launch.py`, so the Python plugins only work when linked from the repo,
not when copied out on their own.

SpotifyPlayer and ProjectLauncher are C# plugins that run inside Flow's own process. To build one,
**quit Flow first**, then run `dotnet build <plugin> -c Release` (.NET 10 SDK), and then
`install-links.ps1`, which links its `bin\plugin` output. The build refuses to run while Flow is open.

The rest use Flow Launcher's Python JSON-RPC protocol and the Python standard library only, so they
run under the Python configured in Flow Launcher with no `pip install`. The Python versions of `gb`,
`zd`, `gz`, `code`, `repo`, `wt` and `site` are in the `v1-python` tag.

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
real (non-junction) folder with the same name is left alone with a warning. Links into this repo whose
plugin has been deleted are removed.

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
| `main.py` or `_shared/launch.py` | On the next query, since Flow starts a fresh `python main.py` process for each one. (Not yet confirmed here: edit a `SubTitle` and retype the keyword to check.) |
| `plugin.json` (keyword, name, ID) | After restarting Flow Launcher. It is read at startup.                                                                                                           |
| `Images/app.png`                  | Likely after a restart, since Flow preloads and caches images at startup.                                                                                        |
| A new plugin folder               | After `./install-links.ps1` and a restart.                                                                                                                       |

To restart, type `Restart Flow Launcher` in Flow, or quit it from the tray and start it again.
`Reload Plugin Data` refreshes plugin data without a full restart.

Flow saves each plugin's keywords in its own settings, and most likely prefers those over
`plugin.json`. After adding a keyword to an already linked plugin, give it a new `ID` so Flow reads
them afresh.

- Flow runs whatever is checked out. If you switch to a branch with a half-finished plugin, that
  is what Flow runs.
- A plugin that crashes doesn't show an error in Flow; it just returns no results. If a keyword
  suddenly shows nothing, run the command-line test below to see the traceback.

## Testing a plugin from the command line

Git Bash or PowerShell 7.3+:

```bash
python DevCheatSheet/main.py '{"method": "query", "parameters": [""]}'
```

Windows PowerShell 5.1 strips the inner quotes when calling a native program, so they must be escaped:

```powershell
python DevCheatSheet/main.py '{\"method\": \"query\", \"parameters\": [\"\"]}'
```

It should print `{"result": [...]}` with no traceback.

`context_menu` is called the same way, with the result's `ContextData` as the one parameter
(Git Bash):

```bash
python DevCheatSheet/main.py '{"method": "query", "parameters": ["docker prune"]}'
python DevCheatSheet/main.py '{"method": "context_menu", "parameters": [["docker system prune", "C:\\path\\to\\docker.md", 12, null]]}'
```

Pipe any of these into `python -m json.tool` to check the output is valid JSON. Console-window
flashes only happen when Flow (which has no console) runs the plugin, so check those by using the
keyword in Flow itself, not from a terminal.

To also test the junction and the `_shared` import, run the plugin through its link in Flow's
Plugins folder instead (portable mode shown):

```powershell
python "$env:LOCALAPPDATA\FlowLauncher\app-2.1.4\UserData\Plugins\DevCheatSheet\main.py" '{\"method\": \"query\", \"parameters\": [\"\"]}'
```

## Folder search (`gb`, `zd`, `gz`, `code`)

- With no text, lists the folders directly inside `~/GitHub`, alphabetically.
- With text, matches folder names case-insensitively (substring first, then fuzzy subsequence)
  across:
  - every top-level folder in `~/GitHub`;
  - the children of top-level folders that are **not** git repos (containers such as `worktrees`);
  - the children of repos listed in `DescendInto` (currently `Undergrad-Course-Work`).

  Nothing else inside a repo is searched, so `src`, `node_modules` and similar never show up.
  Second-level results are titled `Parent / Child`. Hidden folders (`.git`, ...) are skipped.

- An existing directory path (`C:\Some\Folder`, `~/Downloads`) is offered as the top result.

The rules are at the top of `ProjectLauncher/src/ProjectLauncher/ProjectSearch.cs`.

`gb` runs `wt.exe -p "Git Bash" -d "<path>"`, so Windows Terminal needs a profile named exactly
`Git Bash`. `zd` opens the folder with Zed's CLI, and `gz` does both. `code` starts VS Code's
`Code.exe` directly (falling back to `code` on PATH), which reuses an open VS Code window.

## Repo dashboard (`repo`)

Same search as above, but only git repos are listed, and an empty query lists every repo
(nested ones like `worktrees / ...` included). The subtitle is
`branch [↑ahead ↓behind] • N uncommitted changes | clean • path`. Ahead/behind compare against the
last fetch; nothing is fetched.

The list appears at once with the last known status. Repos not checked in the last 10 seconds are
re-checked with `git status` in the background, and the list updates if anything changed. Ctrl+R
re-checks straight away. Git never runs unless you are using `repo`.

**F1** opens the preview pane: branch and sync state, staged / modified / untracked counts, line
totals, last commit, fetch age, stashes and the changed files with their line counts.

- **Enter**: open in Git Bash + Zed (same as `gz`).
- **Right Arrow** (also on `gb`, `zd`, `gz` and `code` results): Git Bash + Zed, Git Bash, Zed, VS Code, or Open Remote URL (the `origin`
  remote turned into an `https://` URL; shows "No 'origin' remote" if there isn't one). Then,
  when they apply:
  - **Open Live Site**, if the repo has a `url` in `ProjectLauncher/sites.json`.
  - **Open Vercel Deployments**, if the repo has a `vercel.json` or `next.config.*` (or a
    `vercel` entry in `sites.json`). With `vercel_team` set in `sites.json` this opens
    `vercel.com/<team>/<project>`, where the project is the lowercased repo name unless the site
    sets `vercel`. Without it, it opens the repo's GitHub Deployments page, which links to each
    Vercel deployment. `"vercel": false` on a site hides the item (used for repos deployed
    under someone else's Vercel team).

## Worktrees (`wt`)

`wt` alone lists every repo (main checkouts only). `wt <repo> <feature name>`: the first word
searches repos, the rest is the feature name, previewed as `~/GitHub/worktrees/<repo>-<slug>` with
the same slug rules as the bash function. Enter opens a Windows Terminal tab in the repo and runs
`bash -i -l -c 'wt <slug> ...'`, so everything comes from `~/bash_helpers/worktrees.bashrc`.
The tab stays open afterwards, in the new worktree if it worked. Right Arrow adds
`--no-code` / `--no-install` variants. If the worktree already exists, Enter opens it in
Git Bash + Zed instead, and Right Arrow has the same actions as in `repo`.

The icon glows once Enter would create or open something. Until then Enter only fills in the repo's name, or
does nothing because the feature name is still to be typed.

**F1** shows:

- on a repo: its current branch and its worktrees, each with its branch, uncommitted changes and last
  commit, flagging any whose folder was deleted;
- on a new worktree: the branch and what it starts from, what gets copied and installed, and a
  warning if the branch already exists or is checked out somewhere, then the repo's worktrees;
- on an existing worktree: the same as in `repo`, diff included.

## Sites (`site`)

Lists the sites in `ProjectLauncher/sites.json`, in file order, searchable by
name, repo or domain. Enter opens the live URL, or the Vercel deployments link if there is no
`url` yet (or the GitHub repo if there is neither). Right Arrow: live site, any extra `links`, Vercel deployments, GitHub repo, and the
local checkout in Git Bash + Zed.

`site up [name]` is the same list with whether each site answers and how fast, e.g. `Up, 240 ms`,
`Error 500` or `No answer in 10 s`. It asks once you pause typing and stops when you type on; a
result is kept for 30 seconds, and Ctrl+R asks again. This is the only command here that uses the network.

`sites.json` is ignored by git, as the list is private. Start from
[`sites.example.json`](ProjectLauncher/sites.example.json), and keep your own backup. It has:

- `vercel_team`: the team slug in your Vercel dashboard URLs (`vercel.com/<slug>/...`). Empty means
  Vercel links go to the repo's GitHub Deployments page instead.
- `sites`: a list, each with `name`, `repo` (the folder name under `~/GitHub`) and `url` (may be
  `""`), and optionally:
  - `vercel`: the Vercel project name if it isn't the lowercased repo name, or `false` to never show
    a Vercel link;
  - `vercel_team`: overrides the top-level one, for another team's project;
  - `links`: `{"label": "url"}`, shown in the Right Arrow menu.

Changes apply on the next search.

**F1** shows the same links as buttons, then what isn't live yet: commits and uncommitted files in the
local checkout that aren't on the remote's default branch. It assumes that pushing to that branch is
what deploys the site, and compares with the last fetch.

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

`python _tools/make_icons.py` redraws `Images/app.png` for DevCheatSheet, the result icons of SpotifyPlayer,
ProjectLauncher's `vscode.png`, `repo.png`, `worktree.png` and `site.png`, and the glowing `*-ready.png`
version of every icon that needs one (128x128 RGBA, standard library only).

## TeamClaude server (`tcs`)

Type `tcs` and press Enter. Flow only runs a result on Enter, but this plugin always returns that
one result, so it is already selected. It opens a Windows Terminal tab with the `Command Prompt`
profile and runs `cmd /k teamclaude server`, so the tab stays open after the server exits.
