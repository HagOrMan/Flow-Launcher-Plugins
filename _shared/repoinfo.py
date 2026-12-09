"""Read-only git queries for the plugins, run without a console window.

Standard library only.
"""

import os
import re
import subprocess

from launch import NO_WINDOW

GIT_TIMEOUT = 3  # seconds per git call


def git(path, *args):
    """Run git in path and return stdout, or None if it fails, times out or git is missing."""
    try:
        proc = subprocess.run(
            # --no-optional-locks: don't take index.lock, so this never races a
            # commit running in a terminal at the same moment.
            ["git", "--no-optional-locks", "-C", path] + list(args),
            stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,
            stderr=subprocess.DEVNULL,
            timeout=GIT_TIMEOUT,
            creationflags=NO_WINDOW,
        )
    except (OSError, subprocess.SubprocessError):
        return None
    if proc.returncode != 0:
        return None
    return proc.stdout.decode("utf-8", errors="replace")


def is_main_checkout(path):
    # In a linked worktree (or submodule) .git is a file, not a directory.
    return os.path.isdir(os.path.join(path, ".git"))


def remote_web_url(path):
    """Return the browser URL for the repo's origin remote, or None if there isn't one."""
    url = (git(path, "remote", "get-url", "origin") or "").strip()
    if not url:
        return None
    # git@github.com:user/repo.git and ssh://git@github.com[:22]/user/repo.git
    m = re.match(r"^(?:ssh://)?[^@/\s]+@([^:/\s]+)(?::\d+)?[:/](.+)$", url)
    if m:
        url = "https://" + m.group(1) + "/" + m.group(2)
    elif not url.startswith(("http://", "https://")):
        return None
    # https://user:token@host/... -> drop credentials before showing or opening.
    url = re.sub(r"^(https?://)[^@/]+@", r"\1", url)
    url = url.rstrip("/")
    if url.endswith(".git"):
        url = url[:-4]
    return url
