"""Start editors and terminals from a plugin without blocking it or flashing a console.

Standard library only.
"""

import os
import shutil
import subprocess

WT_PROFILE = "Git Bash"
# The Windows Terminal "Git Bash" profile's commandline is `"<GIT_BASH>" -i -l`.
GIT_BASH = os.path.join(os.environ.get("ProgramFiles", r"C:\Program Files"), "Git", "bin", "bash.exe")
_LOCAL = os.environ.get("LOCALAPPDATA", "")
# Zed's CLI; it hands the path to the running Zed app (starting it if needed) and exits.
ZED_CLI = os.path.join(_LOCAL, "Programs", "Zed", "bin", "Zed.exe")
# Code.exe forwards a folder argument to an already-running VS Code window, like
# Explorer's "Open with Code". Using it directly avoids code.cmd and its cmd.exe.
VSCODE_EXE = os.path.join(_LOCAL, "Programs", "Microsoft VS Code", "Code.exe")

# Give child console programs (git, cmd) no console at all. Flow runs plugins
# without one, so otherwise Windows creates a visible console window for them.
NO_WINDOW = subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0


def launch_detached(args):
    """Start args without waiting for it. Raises OSError if it cannot be started."""
    flags = 0
    if os.name == "nt":
        if args[0].lower().endswith((".cmd", ".bat")):
            # A batch file runs inside cmd.exe, which needs a (hidden) console.
            flags = subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP
        else:
            flags = subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP
    subprocess.Popen(
        args,
        creationflags=flags,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        close_fds=True,
    )


def zed_executable():
    if os.path.isfile(ZED_CLI):
        return ZED_CLI
    return shutil.which("zed") or "zed"


def vscode_executable():
    if os.path.isfile(VSCODE_EXE):
        return VSCODE_EXE
    return shutil.which("code") or "code"


def open_git_bash(path):
    launch_detached(["wt.exe", "-p", WT_PROFILE, "-d", path])


def run_in_git_bash(path, script, args=()):
    """Open a Git Bash tab in path that runs script with ~/.bashrc loaded.

    args become $1, $2, ... in script. Keep ';' out of script: wt.exe uses it
    to separate its own subcommands, so don't rely on it reaching bash.
    """
    launch_detached(
        ["wt.exe", "-p", WT_PROFILE, "-d", path, GIT_BASH, "-i", "-l", "-c", script, "bash"] + list(args)
    )


def open_zed(path):
    """Open a folder, or a file (optionally as "file:line"), in Zed."""
    launch_detached([zed_executable(), path])


def open_vscode(path):
    launch_detached([vscode_executable(), path])


def open_git_bash_and_zed(path):
    # Each launch is independent: a missing Zed must not stop Git Bash from opening.
    errors = []
    for opener in (open_git_bash, open_zed):
        try:
            opener(path)
        except OSError as exc:
            errors.append(exc)
    if errors:
        raise errors[0]
