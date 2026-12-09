# Terminal (Git Bash + Windows Terminal)

Git Bash rewrites arguments that look like POSIX paths before passing them to Windows
programs, so a Windows `/flag` must be written `//flag` (e.g. `taskkill //F`), or prefix
the command with `MSYS_NO_PATHCONV=1`.

## Navigation & paths

- `cd -` — Back to the previous directory.
- `pwd -W` — Current directory as a Windows path (`C:/Users/...`).
- `cygpath -w /c/Users/me` — POSIX path to Windows (`-u` the other way, `-m` for forward slashes).
- `cd "$(cygpath -u 'C:\Users\me\Downloads')"` — cd into a pasted Windows path.
- `start .` — Open the current folder in Explorer (`explorer .` also works).
- `start file.pdf` — Open a file with its default app.
- `code .` — Open the folder in VS Code.
- `which -a python` — Every `python` on PATH, in order.
- `type ll` — Is it an alias, function, builtin or file?
- `echo $PATH | tr ':' '\n'` — PATH one entry per line.
- `wt -w 0 nt -p "Git Bash" -d .` — New Windows Terminal tab here, in the current window.
- `wt -w 0 sp -V -p "Git Bash" -d .` — Split the current pane vertically.

## Files & search

- `find . -name "*.py" -not -path "*/node_modules/*"` — Files by name, skipping node_modules.
- `find . -type f -mtime -1` — Files changed in the last day.
- `find . -type d -name __pycache__ -prune -exec rm -rf {} +` — Delete every `__pycache__` folder.
- `find . -size +100M` — Files over 100 MB.
- `grep -rn "TODO" src/` — Recursive search with line numbers.
- `grep -rli "text" .` — Only the names of files containing text (case-insensitive).
- `grep -rn --include="*.ts" "useEffect" .` — Search only some file types.
- `rg "pattern"` — ripgrep: fast recursive search that respects .gitignore.
- `rg -t py "def main"` — Only Python files.
- `rg -l "pattern"` — Only file names.
- `rg --hidden -g '!.git' "pattern"` — Include dotfiles.
- `rg -F "a.b(c)"` — Literal string, no regex.
- `wc -l file` — Count lines.
- `head -n 20 file` — First 20 lines (`tail -n 20`; `tail -f log` to follow).
- `diff -u a.txt b.txt` — Unified diff of two files.
- `du -sh * | sort -h` — Size of each item here, largest last.
- `du -h --max-depth=1 .` — Size of each subfolder.
- `du -ah --max-depth=1 .` — Size of everything, hidden files included.
- `df -h` — Disk usage per drive.

## Archives

- `tar -czf out.tar.gz folder/` — Create a gzipped tarball.
- `tar -xzf file.tar.gz` — Extract (`-C dir` to choose where).
- `tar -tzf file.tar.gz` — List contents without extracting.
- `unzip file.zip -d out/` — Extract a zip into a folder (`unzip -l` lists).
- `/c/Windows/System32/tar.exe -xf file.zip` — Extract a zip with Windows' own tar (Git Bash's GNU tar can't read zips).
- [PowerShell] `Compress-Archive -Path folder -DestinationPath out.zip` — Make a zip (Git Bash has no `zip` by default).
- [PowerShell] `Expand-Archive file.zip -DestinationPath out` — Extract a zip.

## Permissions

- `chmod +x script.sh` — Make a script executable. On NTFS Git Bash mostly fakes this (files with a `#!` line already count as executable).
- `git update-index --chmod=+x script.sh` — Record the executable bit in git from Windows (what actually matters for Linux/CI).
- [Linux] `chmod -R 755 dir` — rwx for owner, rx for everyone else.
- [Linux] `sudo chmod -R 777 /mnt` — Open /mnt to everyone (quick fix, not secure).
- [Linux] `sudo chown -R $USER:$USER dir` — Take ownership of a folder.

## Processes & ports

- `ps aux | grep node` — Find a process (Git Bash `ps` only shows MSYS processes; use `tasklist` for all).
- `tasklist | grep -i node` — All Windows processes matching a name.
- `netstat -ano | grep :3000` — Which PID is listening on port 3000.
- `taskkill //F //PID 1234` — Force-kill a PID (double slashes in Git Bash).
- `taskkill //F //IM node.exe` — Kill every process with that image name.
- [CMD] `taskkill /F /PID 1234` — Same from Command Prompt (single slashes).
- [PowerShell] `Get-NetTCPConnection -LocalPort 3000 | Select OwningProcess` — PID on a port.
- [PowerShell] `Stop-Process -Id (Get-NetTCPConnection -LocalPort 3000).OwningProcess -Force` — Kill whatever holds port 3000.
- `kill -9 PID` — Force-kill (MSYS processes; for Windows ones use `taskkill`).
- `jobs` — Background jobs of this shell; `fg %1` resumes one; `Ctrl-z` then `bg` backgrounds the current one.
- `time command` — How long a command takes.

## Symlinks & junctions

- [CMD] `mklink /J link target` — Directory junction: no admin needed, folders only, local drives only.
- [CMD] `mklink /D link target` — Directory symlink (admin or Developer Mode).
- [CMD] `mklink link target.txt` — File symlink (admin or Developer Mode).
- `cmd //c mklink /J link target` — Make a junction from Git Bash (Windows paths, double slash for `/c`).
- [PowerShell] `New-Item -ItemType Junction -Path link -Target target` — Junction from PowerShell.
- [PowerShell] `New-Item -ItemType SymbolicLink -Path link -Target target` — Symlink from PowerShell (admin or Developer Mode).
- `MSYS=winsymlinks:nativestrict ln -s target link` — Real Windows symlink from Git Bash; without the variable `ln -s` silently copies. Needs Developer Mode or admin.
- [CMD] `rmdir link` — Remove a junction/dir symlink without touching the target (don't use `rm -rf link/` on a junction).
- [CMD] `dir /AL` — List the links in a folder and where they point.

## Clipboard

- `echo "text" | clip` — Copy to the clipboard (clip.exe; adds the trailing newline echo prints, and may garble non-ASCII text).
- `printf %s "text" > /dev/clipboard` — Copy exactly, UTF-8 safe (Git Bash's clipboard device).
- `cat /dev/clipboard` — Paste the clipboard to stdout.
- `pwd -W | tr -d '\n' > /dev/clipboard` — Copy the current Windows path.
- [PowerShell] `Get-Clipboard` — Paste; `Set-Clipboard "text"` or `... | Set-Clipboard` to copy.

## Environment variables

- `export FOO=bar` — Set for this shell session and its children.
- `env | sort` — All environment variables.
- [CMD] `setx FOO bar` — Persist a user variable (new shells only; never use setx on PATH: it truncates at 1024 chars).
- [PowerShell] `[Environment]::SetEnvironmentVariable("FOO", "bar", "User")` — Persist a user variable safely.
- [PowerShell] `$env:FOO = "bar"` — Set for this PowerShell session.
- [CMD] `set FOO=bar` — Set for this cmd session (no spaces around `=`).
- `rundll32 sysdm.cpl,EditEnvironmentVariables` — Open the Environment Variables dialog.

## Remote Linux server

- [Linux] `watch -n0.1 nvidia-smi` — Live GPU usage.
- [Linux] `htop` — CPU/memory per process (F9 kill, F6 sort).
- [Linux] `free -h` — RAM usage.
- [Linux] `screen -S screen_name` — New named screen session for a long-running job.
- [Linux] `screen -ls` — List screens.
- [Linux] `screen -r screen_id` — Reattach a screen (ID from `screen -ls`).
- [Linux] `Ctrl-a d` — Detach from the current screen (it keeps running).
- [Linux] `screen -S 12345.my_python_app -X quit` — Kill a screen by the name from `screen -ls`.
- [Linux] `screen -dmS agent bash -c 'cd ~/ga-agent; source /opt/venvs/ga_agent/bin/activate; python reload_data.py; exec bash'` — Start a detached screen that runs a script and leaves a shell open afterwards (put it in a `.sh` with `#!/bin/bash` and `chmod +x` to reuse).
- [Linux] `tmux new -s name` — tmux equivalent (`Ctrl-b d` detach, `tmux attach -t name`).
- [Linux] `nohup python job.py > job.log 2>&1 &` — Run a job that survives logout without screen.
- [Linux] `journalctl -u service -f` — Follow a systemd service's logs.
- [Linux] `sudo systemctl restart service` — Restart a service (`status` to check it).
