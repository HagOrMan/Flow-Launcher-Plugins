"""Flow Launcher plugin: open your deployed sites, their Vercel/GitHub pages, or their repos.

Sites are listed in _shared/sites.json (format in _shared/sites.py).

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
SITES_FILE_HINT = "_shared/sites.json"


def _host(url):
    return url.split("://", 1)[-1].split("/", 1)[0]


def _preview(data, site, path, detailed):
    """Links first, then the local checkout; detailed adds the remote and git status (git processes)."""
    lines = [site.get("url") or "No live URL"]
    for label, url in (site.get("links") or {}).items():
        lines.append(label + ": " + url)
    if sites.deploys_to_vercel(path, site):
        # Without a path, vercel_url never shells out to git for the remote.
        vercel = sites.vercel_url(data, path if detailed else None, site)
        if vercel:
            lines.append("Vercel: " + vercel)
    lines.append("")
    if not path:
        lines.append("No local checkout of '" + (site.get("repo") or "?") + "' under ~/GitHub")
        return "\n".join(lines)
    if not detailed:
        lines.append(path + " (on " + (repoinfo.head_branch(path) or "?") + ")")
        lines.append("Type a search to add git status")
        return "\n".join(lines)
    remote = repoinfo.remote_web_url(path)
    if remote:
        lines.append("GitHub: " + remote)
    lines.append(path)
    lines.append("")
    lines.append(repopreview.repo_view(path, detailed=True)[1]["Description"])
    return "\n".join(lines)


def query(q):
    q = (q or "").strip()
    data = sites.load()
    # One folder scan for every site, instead of sites.find_repo per site.
    repos = {}
    for _, p, _ in dirsearch.search_repos(""):
        # First match wins, as in sites.find_repo.
        repos.setdefault(os.path.basename(p).lower(), p)
    matched = []
    for index, site in enumerate(data["sites"]):
        url = site.get("url") or ""
        if q:
            score = max(dirsearch.match_score(q, site["name"]),
                        dirsearch.match_score(q, site.get("repo") or ""),
                        dirsearch.match_score(q, _host(url)) if url else 0)
            if not score:
                continue
        else:
            # Keep the file's order.
            score = 1000 - index
        matched.append((site, score))

    detailed = bool(q)

    def preview(site):
        return _preview(data, site, repos.get((site.get("repo") or "").lower()), detailed)

    with ThreadPoolExecutor(max_workers=max(1, len(matched))) as pool:
        previews = list(pool.map(preview, [site for site, _ in matched]))

    results = []
    for (site, score), description in zip(matched, previews):
        url = site.get("url") or ""
        subtitle = url or ("No live URL yet; Enter opens its deployments. Add \"url\" in " + SITES_FILE_HINT)
        results.append({
            "Title": site["name"],
            "SubTitle": subtitle,
            "IcoPath": ICON,
            "Score": score,
            "ContextData": site["name"],
            "Preview": {"Description": description},
            "JsonRPCAction": {
                "method": "open_site",
                "parameters": [site["name"]],
                "dontHideAfterAction": False,
            },
        })
    if not results and not data["sites"]:
        results.append({"Title": "No sites configured", "SubTitle": "Add them to " + SITES_FILE_HINT, "IcoPath": ICON})
    return results


def _find(name):
    data = sites.load()
    for site in data["sites"]:
        if site["name"] == name:
            return data, site, sites.find_repo(site.get("repo"))
    return data, None, None


def _url_item(title, url):
    return {
        "Title": title,
        "SubTitle": url,
        "IcoPath": ICON,
        "JsonRPCAction": {"method": "open_url", "parameters": [url], "dontHideAfterAction": False},
    }


def context_menu(name):
    data, site, path = _find(name)
    if site is None:
        return []
    items = []
    if site.get("url"):
        items.append(_url_item("Open Live Site", site["url"]))
    for label, url in (site.get("links") or {}).items():
        items.append(_url_item("Open " + label, url))
    if sites.deploys_to_vercel(path, site):
        vercel = sites.vercel_url(data, path, site)
        if vercel:
            items.append(_url_item("Open Vercel Deployments", vercel))
    if path:
        remote = repoinfo.remote_web_url(path)
        if remote:
            items.append(_url_item("Open GitHub Repo", remote))
        items.append({
            "Title": "Open Repo in Zed & Git Bash",
            "SubTitle": path,
            "IcoPath": ICON,
            "JsonRPCAction": {"method": "open_repo", "parameters": [path], "dontHideAfterAction": False},
        })
    return items


def open_site(name):
    data, site, path = _find(name)
    if site is None:
        return
    url = site.get("url") or sites.vercel_url(data, path, site)
    if url:
        webbrowser.open(url)


def open_url(url):
    webbrowser.open(url)


def open_repo(path):
    launch.open_git_bash_and_zed(path)


METHODS = {
    "query": query,
    "context_menu": context_menu,
    "open_site": open_site,
    "open_url": open_url,
    "open_repo": open_repo,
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
