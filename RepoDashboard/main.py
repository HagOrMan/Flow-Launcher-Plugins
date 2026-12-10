"""Flow Launcher plugin: list local git repos with branch and dirty state, and open them.

Enter opens the repo in Git Bash + Zed; the context menu offers Git Bash, Zed,
VS Code, the origin remote in the browser, and the live site and Vercel
deployments when the repo has them. The preview pane (F1) shows the repo's
sync state, change counts, line totals, last commit and changed files, as a
coloured card or as text (SettingsTemplate.yaml: preview_style). Only the top
status_limit results run git at all.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only.
"""

import json
import os
import sys
import webbrowser
from concurrent.futures import ThreadPoolExecutor

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import dirsearch  # noqa: E402
import launch  # noqa: E402
import repoinfo  # noqa: E402
import repopreview  # noqa: E402
import sites  # noqa: E402

ICON = "Images\\app.png"
MAX_WORKERS = 16

# Fallbacks for SettingsTemplate.yaml's values when Flow sends none.
DEFAULT_STATUS_LIMIT = 5
DEFAULT_PREVIEW_STYLE = "image"

# Filled from the request by main(); Flow sends the plugin's settings with every call.
SETTINGS = {}


def status_limit():
    try:
        return max(0, int(str(SETTINGS.get("status_limit", DEFAULT_STATUS_LIMIT)).strip()))
    except ValueError:
        return DEFAULT_STATUS_LIMIT


def preview_style():
    style = str(SETTINGS.get("preview_style") or DEFAULT_PREVIEW_STYLE).strip().lower()
    return style if style in ("image", "text") else DEFAULT_PREVIEW_STYLE


def query(q):
    repos = dirsearch.search_repos(q)
    if not repos:
        return []
    limit = status_limit()
    style = preview_style()
    # A bare `repo` lists every repo, so it skips the line counts and last commit.
    detailed = bool((q or "").strip())
    head = [path for _, path, _ in repos[:limit]]
    views = []
    if head:
        with ThreadPoolExecutor(max_workers=min(MAX_WORKERS, len(head))) as pool:
            views = list(pool.map(lambda p: repopreview.repo_view(p, detailed, style), head))
        if style == "image":
            repopreview.prune_cards()
    skipped = ("Git status is loaded for the top " + str(limit) + " results only; "
               "type more to narrow the list, or raise the limit in Repo Dashboard's settings")
    views += [(None, {"Description": skipped})] * (len(repos) - len(views))
    return [
        {
            "Title": title,
            "SubTitle": (status + " • " + path) if status else path,
            "IcoPath": ICON,
            "Score": score,
            "ContextData": path,
            "Preview": preview,
            "JsonRPCAction": {
                "method": "open_default",
                "parameters": [path],
                "dontHideAfterAction": False,
            },
        }
        for (title, path, score), (status, preview) in zip(repos, views)
    ]


def _item(title, subtitle, method, argument):
    return {
        "Title": title,
        "SubTitle": subtitle,
        "IcoPath": ICON,
        "JsonRPCAction": {
            "method": method,
            "parameters": [argument],
            "dontHideAfterAction": False,
        },
    }


def context_menu(path):
    url = repoinfo.remote_web_url(path)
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

    data = sites.load()
    site = sites.site_for_repo(path, data)
    if site and site.get("url"):
        items.append(_item("Open Live Site", site["url"], "open_url", site["url"]))
    if sites.deploys_to_vercel(path, site):
        vercel = sites.vercel_url(data, path, site)
        if vercel:
            items.append(_item("Open Vercel Deployments", vercel, "open_url", vercel))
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
    url = repoinfo.remote_web_url(path)
    if url:
        webbrowser.open(url)


def open_url(url):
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
    "open_url": open_url,
    "noop": noop,
}

# Methods whose return value Flow reads as a result list.
RESULT_METHODS = {"query", "context_menu"}


def main():
    if len(sys.argv) < 2:
        return
    request = json.loads(sys.argv[1])
    SETTINGS.update(request.get("settings") or request.get("Settings") or {})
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
