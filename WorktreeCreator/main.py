"""Flow Launcher plugin: create a git worktree with the `wt` function from ~/bash_helpers/worktrees.bashrc.

Query: wt <repo search> <feature name...>
Enter opens a Git Bash tab in the repo and runs `wt <feature>` there, so the
worktree, branch, .worktreeinclude copies, install and VS Code all come from
that function. The tab then stays open in the new worktree.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only.
"""

import json
import os
import re
import sys

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import dirsearch  # noqa: E402
import launch  # noqa: E402
import repoinfo  # noqa: E402
import repopreview  # noqa: E402

ICON = "Images\\app.png"
KEYWORD = "wt"
# Must match the default of WT_ROOT in worktrees.bashrc.
WT_ROOT = os.path.join(os.path.expanduser("~"), "GitHub", "worktrees")
# $* is unquoted on purpose: the arguments are a slug and fixed flags, which
# never contain spaces, and quotes would have to survive wt.exe's re-quoting.
# Either way the tab ends in an interactive shell, in the worktree on success.
SCRIPT = "wt $* && exec bash -il || exec bash -il"
VARIANTS = [
    ("Create without opening VS Code", ["--no-code"]),
    ("Create without installing dependencies", ["--no-install"]),
    ("Create without VS Code or install", ["--no-code", "--no-install"]),
]


def slugify(name):
    """The same normalisation `wt` applies: lowercase, non-alphanumeric runs -> '-'."""
    return re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-")


def _main_repos(q):
    # wt resolves a linked worktree back to its main checkout anyway, so only
    # main checkouts are offered; that also keeps the preview path right.
    return [(title, path, score) for title, path, score in dirsearch.search_repos(q)
            if repoinfo.is_main_checkout(path)]


def _worktree_lines(path):
    """Describe the repo's main checkout and existing worktrees, read from .git without running git."""
    lines = ["Repo: " + path + " (on " + (repoinfo.head_branch(path) or "?") + ")", ""]
    trees = repoinfo.linked_worktrees(path)
    if not trees:
        lines.append("No existing worktrees")
        return lines
    lines.append(repopreview.plural(len(trees), "existing worktree") + ":")
    for tree, branch, exists in trees:
        lines.append(os.path.basename(tree) + " • " + branch + ("" if exists else " • folder missing"))
    return lines


def _hint(title, subtitle):
    return {"Title": title, "SubTitle": subtitle, "IcoPath": ICON, "Score": 0}


def query(q):
    tokens = (q or "").split()
    if not tokens:
        return [_hint("Create a worktree: wt <repo> <feature name>",
                      "e.g. wt flow add icons -> " + os.path.join(WT_ROOT, "Flow-Launcher-Plugins-add-icons"))]

    repos = _main_repos(tokens[0])
    feature = " ".join(tokens[1:])
    slug = slugify(feature)

    results = []
    for title, path, score in repos:
        name = os.path.basename(path)
        if not slug:
            results.append({
                "Title": title,
                "SubTitle": "Now type the feature name: " + KEYWORD + " " + name + " <feature>",
                "IcoPath": ICON,
                "Score": score,
                "Preview": {"Description": "\n".join(_worktree_lines(path))},
                "JsonRPCAction": {
                    # Flow runs methods named Flow.Launcher.* as its own API calls.
                    "method": "Flow.Launcher.ChangeQuery",
                    "parameters": [KEYWORD + " " + name + " ", True],
                    "dontHideAfterAction": True,
                },
            })
            continue

        target = os.path.join(WT_ROOT, name + "-" + slug)
        if os.path.exists(target):
            # Usually one or two results, so a full status is affordable here.
            status = repopreview.repo_view(target, detailed=True)[1]["Description"]
            results.append({
                "Title": "Already exists: " + name + "-" + slug,
                "SubTitle": "Open it in Git Bash + Zed: " + target,
                "IcoPath": ICON,
                "Score": score,
                "Preview": {"Description": target + "\n\n" + status},
                "JsonRPCAction": {
                    "method": "open_existing",
                    "parameters": [target],
                    "dontHideAfterAction": False,
                },
            })
            continue

        results.append({
            "Title": "New worktree: " + name + "-" + slug,
            "SubTitle": "branch " + slug + " • " + target + " • → for options",
            "IcoPath": ICON,
            "Score": score,
            "Preview": {"Description": "\n".join(
                ["Runs: wt " + slug, "Creates: " + target, "Branch: " + slug] + _worktree_lines(path))},
            "ContextData": [path, slug],
            "JsonRPCAction": {
                "method": "create",
                "parameters": [path, slug, []],
                "dontHideAfterAction": False,
            },
        })

    if not results:
        return [_hint("No repo matches '" + tokens[0] + "'",
                      "The first word picks the repo; the rest is the feature name")]
    return results


def context_menu(data):
    path, slug = data
    return [
        {
            "Title": title,
            "SubTitle": "wt " + " ".join([slug] + flags),
            "IcoPath": ICON,
            "JsonRPCAction": {
                "method": "create",
                "parameters": [path, slug, flags],
                "dontHideAfterAction": False,
            },
        }
        for title, flags in [("Create", [])] + VARIANTS
    ]


def create(path, slug, flags=()):
    slug = slugify(slug)
    if not slug:
        return
    allowed = {flag for _, fl in VARIANTS for flag in fl}
    launch.run_in_git_bash(path, SCRIPT, [slug] + [f for f in flags if f in allowed])


def open_existing(path):
    launch.open_git_bash_and_zed(path)


METHODS = {
    "query": query,
    "context_menu": context_menu,
    "create": create,
    "open_existing": open_existing,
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
