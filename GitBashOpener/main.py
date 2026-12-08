"""Flow Launcher plugin: search project directories and open them in Git Bash.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only, so it
runs under whatever Python Flow Launcher is configured to use.
"""

import json
import os
import subprocess
import sys

SEARCH_ROOTS = [
    os.path.join(os.path.expanduser("~"), "GitHub"),
]

# Levels below each search root that are scanned for matches (1 = immediate children).
MAX_DEPTH = 2
MAX_RESULTS = 50

ICON = "Images\\app.png"
WT_PROFILE = "Git Bash"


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


def _walk(root, max_depth):
    """Yield (name, full_path, depth) for directories up to max_depth below root."""
    frontier = [root]
    for depth in range(1, max_depth + 1):
        next_frontier = []
        for parent in frontier:
            for name, path in _subdirs(parent):
                yield name, path, depth
                next_frontier.append(path)
        frontier = next_frontier


def _match_score(query, name):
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


def _result(title, path, score=0):
    return {
        "Title": title,
        "SubTitle": "Open in Git Bash: " + path,
        "IcoPath": ICON,
        "Score": score,
        "JsonRPCAction": {
            "method": "open_git_bash",
            "parameters": [path],
            "dontHideAfterAction": False,
        },
    }


def _as_directory(query):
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


def query(q):
    q = (q or "").strip()
    results = []
    seen = set()

    direct = _as_directory(q)
    if direct:
        name = os.path.basename(direct) or direct
        results.append(_result(name, direct, score=10000))
        seen.add(os.path.normcase(direct))

    roots = [r for r in SEARCH_ROOTS if os.path.isdir(r)]

    if not q:
        entries = []
        for root in roots:
            entries.extend(_subdirs(root))
        entries.sort(key=lambda e: e[0].lower())
        for name, path in entries:
            key = os.path.normcase(path)
            if key not in seen:
                seen.add(key)
                results.append(_result(name, path))
        return results

    scored = []
    for root in roots:
        for name, path, depth in _walk(root, MAX_DEPTH):
            score = _match_score(q, name)
            if score:
                # Prefer top-level projects over nested folders with the same score.
                scored.append((score - (depth - 1) * 50, name, path))
    scored.sort(key=lambda s: (-s[0], s[1].lower()))

    for score, name, path in scored:
        key = os.path.normcase(path)
        if key in seen:
            continue
        seen.add(key)
        results.append(_result(name, path, score))
        if len(results) >= MAX_RESULTS:
            break
    return results


def open_git_bash(path):
    flags = 0
    if os.name == "nt":
        flags = subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP
    subprocess.Popen(
        ["wt.exe", "-p", WT_PROFILE, "-d", path],
        creationflags=flags,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        close_fds=True,
    )


METHODS = {
    "query": query,
    "open_git_bash": open_git_bash,
}


def main():
    if len(sys.argv) < 2:
        return
    request = json.loads(sys.argv[1])
    method = METHODS.get(request.get("method"))
    if method is None:
        return
    params = request.get("parameters") or []
    output = method(*params)
    if request.get("method") == "query":
        print(json.dumps({"result": output}))


if __name__ == "__main__":
    main()
