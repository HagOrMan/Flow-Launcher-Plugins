# Flow Launcher Plugins

A monorepo of personal [Flow Launcher](https://www.flowlauncher.com/) plugins. Each top-level
folder with a `plugin.json` is one plugin, linked into Flow Launcher with an NTFS directory
junction so edits here take effect without copying files.

| Plugin | Keyword | Description |
| --- | --- | --- |
| [GitBashOpener](GitBashOpener/) | `gb` | Search project folders and open them in Windows Terminal with the Git Bash profile. |
| [ZedOpener](ZedOpener/) | `zd` | Same search; opens the folder in Zed. |
| [GitBashZedOpener](GitBashZedOpener/) | `gz` | Same search; opens the folder in both Git Bash and Zed. |
| [TeamClaudeServer](TeamClaudeServer/) | `tcs` | Runs `teamclaude server` in a Windows Terminal Command Prompt tab. |

The three folder openers share their search code in [`_shared/dirsearch.py`](_shared/dirsearch.py).
Each `main.py` resolves its junction back to this repo to import it, so these plugins only work
when linked from the repo, not when copied out on their own.

All plugins use Flow Launcher's Python JSON-RPC protocol and the Python standard library only,
so they run under the Python configured in Flow Launcher with no `pip install`.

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
   and implement `query()` plus any action methods in `main.py`.

4. Run `./install-links.ps1` (below) and restart Flow Launcher.

## Linking plugins into Flow Launcher

```powershell
./install-links.ps1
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

| You change | Takes effect |
| --- | --- |
| `main.py` or `_shared/*.py` | On the next query, since Flow starts a fresh `python main.py` process for each one. (Not yet confirmed here: edit a `SubTitle` and retype the keyword to check.) |
| `plugin.json` (keyword, name, ID) | After restarting Flow Launcher. It is read at startup. |
| `Images/app.png` | Likely after a restart, since Flow preloads and caches images at startup. |
| A new plugin folder | After `./install-links.ps1` and a restart. |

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

To also test the junction and the `_shared` import, run the plugin through its link in Flow's
Plugins folder instead (portable mode shown):

```powershell
python "$env:LOCALAPPDATA\FlowLauncher\app-2.1.4\UserData\Plugins\GitBashOpener\main.py" '{\"method\": \"query\", \"parameters\": [\"\"]}'
```

## Folder search (`gb`, `zd`, `gz`)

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
`Git Bash`. `zd` opens the folder with Zed's CLI, and `gz` does both.

## TeamClaude server (`tcs`)

Type `tcs` and press Enter. Flow only runs a result on Enter, but this plugin always returns that
one result, so it is already selected. It opens a Windows Terminal tab with the `Command Prompt`
profile and runs `cmd /k teamclaude server`, so the tab stays open after the server exits.
