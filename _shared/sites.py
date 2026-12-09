"""Deployed sites and their dashboards, from sites.json next to this file.

sites.json:
  "vercel_team": the team slug in your Vercel dashboard URLs (vercel.com/<slug>/...).
                 Empty means Vercel links go to the repo's GitHub Deployments page,
                 which lists each Vercel deployment with links into Vercel.
  "sites": [{"name", "repo" (folder name under ~/GitHub), "url" (live site, may be ""),
             optional "vercel" (Vercel project name if it isn't the lowercased repo name,
                                or false to never show a Vercel link for this site),
             optional "vercel_team" (overrides the top-level one, for another team's project),
             optional "links" ({"label": "url"}, shown in the context menu)}]

Standard library only.
"""

import json
import os

import dirsearch
import repoinfo

SITES_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "sites.json")
# Files whose presence in a repo's root suggests it deploys to Vercel.
VERCEL_MARKERS = ("vercel.json", "next.config.js", "next.config.mjs", "next.config.ts")


def load():
    """Return {"vercel_team": str, "sites": [dict]}; a missing or invalid file gives no sites."""
    try:
        with open(SITES_FILE, encoding="utf-8") as f:
            data = json.load(f)
    except (OSError, ValueError):
        data = {}
    sites = [s for s in data.get("sites") or [] if isinstance(s, dict) and s.get("name")]
    return {"vercel_team": (data.get("vercel_team") or "").strip().strip("/"), "sites": sites}


def find_repo(name):
    """Return the full path of the local repo folder called name (case-insensitive), or None."""
    if not name:
        return None
    target = name.lower()
    for _, path, _ in dirsearch.search_repos(""):
        if os.path.basename(path).lower() == target:
            return path
    return None


def site_for_repo(path, data):
    base = os.path.basename(os.path.normpath(path)).lower()
    for site in data["sites"]:
        if (site.get("repo") or "").lower() == base:
            return site
    return None


def deploys_to_vercel(path, site=None):
    if site and site.get("vercel") is False:
        return False
    if site and site.get("vercel"):
        return True
    if not path:
        return False
    return any(os.path.isfile(os.path.join(path, name)) for name in VERCEL_MARKERS)


def vercel_url(data, path=None, site=None):
    """Return the Vercel project page, or the GitHub Deployments page without a team slug."""
    team = ((site or {}).get("vercel_team") or "").strip().strip("/") or data["vercel_team"]
    if team:
        project = (site or {}).get("vercel") or (site or {}).get("repo") or (
            os.path.basename(os.path.normpath(path)) if path else "")
        if project:
            # Vercel project names are lowercase; repos keep their case.
            return "https://vercel.com/" + team + "/" + project.lower()
    if path:
        web = repoinfo.remote_web_url(path)
        if web and web.startswith("https://github.com/"):
            return web + "/deployments"
    return None
