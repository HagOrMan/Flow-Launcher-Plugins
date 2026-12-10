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


def git_dirs(path):
    """Return (git_dir, common_dir) for the checkout at path, read from disk without running git.

    They differ only in a linked worktree, whose own git dir holds per-worktree
    files (HEAD, FETCH_HEAD) while refs and stashes live in the common dir.
    Returns (None, None) if path has no readable .git.
    """
    dot_git = os.path.join(path, ".git")
    if os.path.isdir(dot_git):
        return dot_git, dot_git
    try:
        with open(dot_git, encoding="utf-8") as f:
            first = f.readline().strip()
    except OSError:
        return None, None
    if not first.startswith("gitdir:"):
        return None, None
    git_dir = first[len("gitdir:"):].strip()
    if not os.path.isabs(git_dir):
        git_dir = os.path.join(path, git_dir)
    git_dir = os.path.normpath(git_dir)
    try:
        with open(os.path.join(git_dir, "commondir"), encoding="utf-8") as f:
            common = f.readline().strip()
    except OSError:
        # A submodule's git dir has no commondir file: it is its own common dir.
        return git_dir, git_dir
    if not os.path.isabs(common):
        common = os.path.join(git_dir, common)
    return git_dir, os.path.normpath(common)


def status(path):
    """Parse `git status --porcelain=v2 --branch` for path, or return None if it fails.

    Returns a dict with head (branch name, or "(detached)"), oid, upstream
    (None without one), ab (None when there is no upstream or it is gone,
    else (ahead, behind)), and files: [(kind, xy, path)] where kind is
    "1" changed, "2" renamed/copied, "u" unmerged or "?" untracked, and xy is
    porcelain's two-letter staged/worktree code with "." for unchanged.
    """
    # -z keeps paths with spaces or non-ASCII characters unquoted.
    out = git(path, "status", "--porcelain=v2", "--branch", "-z")
    if out is None:
        return None
    info = {"head": None, "oid": None, "upstream": None, "ab": None, "files": []}
    records = out.split("\0")
    i = 0
    while i < len(records):
        rec = records[i]
        i += 1
        if not rec:
            continue
        if rec.startswith("# "):
            key, _, value = rec[2:].partition(" ")
            if key == "branch.head":
                info["head"] = value
            elif key == "branch.oid":
                info["oid"] = value
            elif key == "branch.upstream":
                info["upstream"] = value
            elif key == "branch.ab":
                m = re.match(r"\+(\d+) -(\d+)", value)
                if m:
                    info["ab"] = (int(m.group(1)), int(m.group(2)))
            continue
        kind = rec[0]
        if kind == "1":
            parts = rec.split(" ", 8)
        elif kind == "2":
            parts = rec.split(" ", 9)
            # With -z a rename's original path is the next record, not a tab-separated field.
            i += 1
        elif kind == "u":
            parts = rec.split(" ", 10)
        elif kind == "?":
            info["files"].append(("?", "??", rec[2:]))
            continue
        else:
            continue
        if len(parts) >= 2:
            info["files"].append((kind, parts[1], parts[-1]))
    return info


def numstat(path):
    """Return {path: (added, deleted)} for tracked changes against HEAD, or None if that fails.

    Binary files map to (None, None). Fails in a repo with no commits yet.
    """
    out = git(path, "diff", "HEAD", "--numstat", "--no-renames", "-z")
    if out is None:
        return None
    stats = {}
    for rec in out.split("\0"):
        parts = rec.split("\t", 2)
        if len(parts) != 3:
            continue
        added, deleted, name = parts
        if added == "-":
            stats[name] = (None, None)
        else:
            try:
                stats[name] = (int(added), int(deleted))
            except ValueError:
                continue
    return stats


def last_commit(path):
    """Return (short_hash, subject, relative_date) for HEAD, or None if there is no commit."""
    out = git(path, "log", "-1", "--format=%h%x1f%s%x1f%cr")
    if not out:
        return None
    parts = out.rstrip("\n").split("\x1f")
    if len(parts) != 3:
        return None
    return tuple(parts)


def stash_count(path):
    """Return the number of stash entries, read from the stash reflog without running git."""
    _, common = git_dirs(path)
    if not common:
        return 0
    try:
        with open(os.path.join(common, "logs", "refs", "stash"), "rb") as f:
            return sum(1 for line in f if line.strip())
    except OSError:
        return 0


def last_fetch_time(path):
    """Return the mtime of FETCH_HEAD (when this checkout last fetched), or None if it never has."""
    git_dir, common = git_dirs(path)
    times = []
    for d in {git_dir, common} - {None}:
        try:
            times.append(os.path.getmtime(os.path.join(d, "FETCH_HEAD")))
        except OSError:
            pass
    return max(times) if times else None


def _read_head(git_dir):
    """Return the branch HEAD in git_dir points at, "detached @ <hash>", or None if unreadable."""
    try:
        with open(os.path.join(git_dir, "HEAD"), encoding="utf-8") as f:
            head = f.readline().strip()
    except OSError:
        return None
    if head.startswith("ref: refs/heads/"):
        return head[len("ref: refs/heads/"):]
    if head.startswith("ref: "):
        return head[len("ref: "):]
    return "detached @ " + head[:7] if head else None


def head_branch(path):
    """Return the checked-out branch at path, read from disk without running git."""
    git_dir, _ = git_dirs(path)
    return _read_head(git_dir) if git_dir else None


def linked_worktrees(path):
    """Return [(worktree_path, branch, exists)] for the repo's linked worktrees, without running git.

    Reads <common dir>/worktrees/*/gitdir, which holds "<worktree>/.git".
    exists is False for a worktree whose folder was deleted without
    `git worktree remove` (what `git worktree prune` would clean up).
    """
    _, common = git_dirs(path)
    if not common:
        return []
    base = os.path.join(common, "worktrees")
    found = []
    try:
        names = sorted(os.listdir(base), key=str.lower)
    except OSError:
        return []
    for name in names:
        admin = os.path.join(base, name)
        try:
            with open(os.path.join(admin, "gitdir"), encoding="utf-8") as f:
                dot_git = f.readline().strip()
        except OSError:
            continue
        tree = os.path.normpath(os.path.dirname(dot_git))
        found.append((tree, _read_head(admin) or "?", os.path.isdir(tree)))
    return found
