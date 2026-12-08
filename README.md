# Flow Launcher Plugins

A monorepo of personal [Flow Launcher](https://www.flowlauncher.com/) plugins. Each top-level
folder with a `plugin.json` is one plugin, linked into Flow Launcher with an NTFS directory
junction so edits here take effect without copying files.

| Plugin | Keyword | Description |
| --- | --- | --- |
| [GitBashOpener](GitBashOpener/) | `gb` | Search project folders and open them in Windows Terminal with the Git Bash profile. |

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

## Reloading in Flow Launcher

- **New plugin, or changes to `plugin.json`:** restart Flow Launcher (type `Restart Flow Launcher`
  in Flow, or quit it from the tray and start it again).
- **Refresh plugin data/caches:** type `Reload Plugin Data` in Flow Launcher and press Enter.
- **Changes to `main.py`:** Python plugins are started fresh for each query, so edits usually apply
  on the next keystroke.

## Testing a plugin from the command line

```powershell
python GitBashOpener/main.py '{\"method\": \"query\", \"parameters\": [\"\"]}'
```

It should print `{"result": [...]}` with no traceback.

## GitBashOpener

- `gb` lists the folders directly inside `~/GitHub`, alphabetically.
- `gb <text>` matches folder names up to two levels deep (case-insensitive substring, then fuzzy
  subsequence), skipping hidden folders like `.git`.
- `gb C:\Some\Folder` or `gb ~/Downloads`: an existing directory path is offered as the top result.
- Enter runs `wt.exe -p "Git Bash" -d "<path>"`. Windows Terminal needs a profile named exactly
  `Git Bash`.

Search roots are set in `SEARCH_ROOTS` at the top of `GitBashOpener/main.py`.
