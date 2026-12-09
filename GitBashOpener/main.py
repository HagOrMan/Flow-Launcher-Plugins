"""Flow Launcher plugin: search project directories and open them in Git Bash.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only, so it
runs under whatever Python Flow Launcher is configured to use.
"""

import json
import os
import sys

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import dirsearch  # noqa: E402
import launch  # noqa: E402

ICON = "Images\\app.png"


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
    launch.open_git_bash(path)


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
