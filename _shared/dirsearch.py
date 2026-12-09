"""Project-folder search shared by the folder-opener plugins.

A git repo is a project: it is offered as a result and never searched inside.
A top-level folder that is not a repo (e.g. ``worktrees``) is a container, and
its children are offered as projects too. Repos listed in DESCEND_INTO are the
exception: they are offered themselves and their children are offered as well.

Standard library only.
"""

import os

# Roots that don't exist are skipped.
SEARCH_ROOTS = [
    os.path.join(os.path.expanduser("~"), "GitHub"),
    os.path.join(os.path.expanduser("~"), "Projects"),
]

# Repos whose immediate subfolders are also projects. Matched case-insensitively.
DESCEND_INTO = {
    "undergrad-course-work",
}

MAX_RESULTS = 50

# Applied to second-level folders so a top-level project outranks an equally
# good match nested inside a container.
NESTED_PENALTY = 50


def _subdirs(path):
    """Yield (name, full_path) for non-hidden subdirectories of path, ignoring unreadable ones."""
    try:
        with os.scandir(path) as entries:
            for entry in entries:
                if entry.name.startswith("."):
                    continue
                try:
                    if entry.is_dir():
                        yield entry.name, entry.path
                except OSError:
                    continue
    except OSError:
        return


def is_repo(path):
    # .git is a directory in a normal clone and a file in a worktree or submodule.
    return os.path.exists(os.path.join(path, ".git"))


def _candidates(root):
    """Yield (title, name, full_path, nested) for every folder offered as a project under root."""
    for name, path in _subdirs(root):
        yield name, name, path, False
        if name.lower() in DESCEND_INTO or not is_repo(path):
            for child, child_path in _subdirs(path):
                yield name + " / " + child, child, child_path, True


def match_score(query, name):
    """Return a score > 0 if name matches query (case-insensitive), else 0.

    Substring matches rank above subsequence ("fuzzy") matches; earlier and
    tighter matches rank higher.
    """
    q = query.lower()
    n = name.lower()
    if n == q:
        return 1000
    idx = n.find(q)
    if idx == 0:
        return 900 - len(n)
    if idx > 0:
        return 700 - idx - len(n)

    pos = 0
    first = -1
    for ch in q:
        pos = n.find(ch, pos)
        if pos < 0:
            return 0
        if first < 0:
            first = pos
        pos += 1
    span = pos - first
    return max(1, 400 - span - first)


def as_directory(query):
    """Return the normalized absolute path if query names an existing directory, else None."""
    text = query.strip().strip('"').strip("'")
    if not text:
        return None
    expanded = os.path.expandvars(os.path.expanduser(text))
    # A bare word like "foo" would otherwise resolve against the cwd.
    if not (os.path.isabs(expanded) or text.startswith(("~", ".", "%", "$"))):
        return None
    if os.path.isdir(expanded):
        return os.path.normpath(os.path.abspath(expanded))
    return None


def search(q):
    """Return [(title, full_path, score)] for query q, best first.

    An existing directory typed as q comes first. An empty q lists the
    top-level folders of each search root alphabetically.
    """
    q = (q or "").strip()
    found = []
    seen = set()

    def add(title, path, score):
        key = os.path.normcase(path)
        if key not in seen:
            seen.add(key)
            found.append((title, path, score))

    direct = as_directory(q)
    if direct:
        add(os.path.basename(direct) or direct, direct, 10000)

    roots = [r for r in SEARCH_ROOTS if os.path.isdir(r)]

    if not q:
        entries = []
        for root in roots:
            entries.extend(_subdirs(root))
        entries.sort(key=lambda e: e[0].lower())
        for name, path in entries:
            add(name, path, 0)
        return found

    scored = []
    for root in roots:
        for title, name, path, nested in _candidates(root):
            score = match_score(q, name)
            if score:
                if nested:
                    score -= NESTED_PENALTY
                scored.append((score, title, path))
    scored.sort(key=lambda s: (-s[0], s[1].lower()))

    for score, title, path in scored:
        add(title, path, score)
        if len(found) >= MAX_RESULTS:
            break
    return found


def search_repos(q):
    """Return [(title, full_path, score)] for git repos only, best first.

    Searches the same folders as search(). Unlike search(), an empty q lists
    every repo, nested ones included, alphabetically by title, and is not
    capped at MAX_RESULTS.
    """
    q = (q or "").strip()
    found = []
    seen = set()

    def add(title, path, score):
        key = os.path.normcase(path)
        if key not in seen:
            seen.add(key)
            found.append((title, path, score))

    direct = as_directory(q)
    if direct and is_repo(direct):
        add(os.path.basename(direct) or direct, direct, 10000)

    scored = []
    for root in SEARCH_ROOTS:
        if not os.path.isdir(root):
            continue
        for title, name, path, nested in _candidates(root):
            if not is_repo(path):
                continue
            if not q:
                scored.append((0, title, path))
                continue
            score = match_score(q, name)
            if score:
                if nested:
                    score -= NESTED_PENALTY
                scored.append((score, title, path))
    scored.sort(key=lambda s: (-s[0], s[1].lower()))

    for score, title, path in scored:
        add(title, path, score)
        if q and len(found) >= MAX_RESULTS:
            break
    return found
