"""Flow Launcher plugin: list local git repos with branch and dirty state, and open them.

Enter opens the repo in Git Bash + Zed; the context menu offers Git Bash, Zed,
VS Code, or the origin remote in the browser.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only.
"""

import json
import os
import re
import subprocess
import sys
import webbrowser
from concurrent.futures import ThreadPoolExecutor

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import dirsearch  # noqa: E402
import launch  # noqa: E402

ICON = "Images\\app.png"
GIT_TIMEOUT = 3  # seconds per git call
# An empty query runs one `git status` per repo; run them in parallel.
MAX_WORKERS = 16


def _git(path, *args):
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
            creationflags=launch.NO_WINDOW,
        )
    except (OSError, subprocess.SubprocessError):
        return None
    if proc.returncode != 0:
        return None
    return proc.stdout.decode("utf-8", errors="replace")


def repo_status(path):
    """Return "<branch> • <changes>" for the repo at path.

    One `git status --porcelain=v2 --branch` call gives both the branch and
    the changed-file list, so each repo costs one process instead of two.
    """
    out = _git(path, "status", "--porcelain=v2", "--branch")
    if out is None:
        return "git status failed"

    head = oid = None
    ahead = behind = 0
    changes = 0
    for line in out.splitlines():
        if line.startswith("# branch.head "):
            head = line[len("# branch.head "):]
        elif line.startswith("# branch.oid "):
            oid = line[len("# branch.oid "):]
        elif line.startswith("# branch.ab "):
            m = re.match(r"# branch\.ab \+(\d+) -(\d+)", line)
            if m:
                ahead, behind = int(m.group(1)), int(m.group(2))
        elif line and not line.startswith("#"):
            changes += 1

    if head == "(detached)":
        branch = "detached @ " + (oid or "?")[:7]
    else:
        branch = head or "?"
    if ahead:
        branch += " ↑" + str(ahead)
    if behind:
        branch += " ↓" + str(behind)

    if changes == 0:
        state = "clean"
    elif changes == 1:
        state = "1 uncommitted change"
    else:
        state = str(changes) + " uncommitted changes"
    return branch + " • " + state


def query(q):
    repos = dirsearch.search_repos(q)
    if not repos:
        return []
    with ThreadPoolExecutor(max_workers=min(MAX_WORKERS, len(repos))) as pool:
        statuses = list(pool.map(repo_status, [path for _, path, _ in repos]))
    return [
        {
            "Title": title,
            "SubTitle": status + " • " + path,
            "IcoPath": ICON,
            "Score": score,
            "ContextData": path,
            "JsonRPCAction": {
                "method": "open_default",
                "parameters": [path],
                "dontHideAfterAction": False,
            },
        }
        for (title, path, score), status in zip(repos, statuses)
    ]


def remote_web_url(path):
    """Return the browser URL for the repo's origin remote, or None if there isn't one."""
    out = _git(path, "remote", "get-url", "origin")
    url = (out or "").strip()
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


def _item(title, subtitle, method, path):
    return {
        "Title": title,
        "SubTitle": subtitle,
        "IcoPath": ICON,
        "JsonRPCAction": {
            "method": method,
            "parameters": [path],
            "dontHideAfterAction": False,
        },
    }


def context_menu(path):
    url = remote_web_url(path)
    items = [
        _item("Open in Zed & Git Bash", "Launch both Zed editor and Windows Terminal (Git Bash)", "open_default", path),
        _item("Open in Git Bash", 'wt.exe -p "' + launch.WT_PROFILE + '" -d ' + path, "open_git_bash", path),
        _item("Open in Zed", "Open directory in Zed editor", "open_zed", path),
        _item("Open in VS Code", "Open directory in Visual Studio Code (code)", "open_vscode", path),
    ]
    if url:
        items.append(_item("Open Remote URL", url, "open_remote_url", path))
    else:
        # Picking this does nothing; it is shown so a missing remote is visible.
        items.append(_item("Open Remote URL", "No 'origin' remote with a web URL for this repo", "noop", path))
    return items


def open_default(path):
    launch.open_git_bash_and_zed(path)


def open_git_bash(path):
    launch.open_git_bash(path)


def open_zed(path):
    launch.open_zed(path)


def open_vscode(path):
    launch.open_vscode(path)


def open_remote_url(path):
    url = remote_web_url(path)
    if url:
        webbrowser.open(url)


def noop(*_):
    pass


METHODS = {
    "query": query,
    "context_menu": context_menu,
    "open_default": open_default,
    "open_git_bash": open_git_bash,
    "open_zed": open_zed,
    "open_vscode": open_vscode,
    "open_remote_url": open_remote_url,
    "noop": noop,
}

# Methods whose return value Flow reads as a result list.
RESULT_METHODS = {"query", "context_menu"}


def main():
    if len(sys.argv) < 2:
        return
    request = json.loads(sys.argv[1])
    name = request.get("method")
    method = METHODS.get(name)
    if method is None:
        return
    params = request.get("parameters") or []
    output = method(*params)
    if name in RESULT_METHODS:
        print(json.dumps({"result": output}))


if __name__ == "__main__":
    main()
