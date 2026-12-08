"""Flow Launcher plugin: search project directories and open them in Git Bash.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only, so it
runs under whatever Python Flow Launcher is configured to use.
"""

import json
import os
import subprocess
import sys

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import dirsearch  # noqa: E402

ICON = "Images\\app.png"
WT_PROFILE = "Git Bash"


def query(q):
    return [
        {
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
        for title, path, score in dirsearch.search(q)
    ]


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
