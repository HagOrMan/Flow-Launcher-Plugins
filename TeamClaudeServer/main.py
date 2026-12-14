"""Flow Launcher plugin: run `teamclaude server` in Windows Terminal (Command Prompt).

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only.
"""

import json
import os
import sys

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import launch  # noqa: E402

# With a glow: Enter does something.
READY_ICON = "Images\\app-ready.png"
WT_PROFILE = "Command Prompt"
# Passed as separate tokens so cmd receives `/k teamclaude server` unquoted.
COMMAND = ["teamclaude", "server"]


def query(q):
    return [
        {
            "Title": "Start TeamClaude server",
            "SubTitle": "Windows Terminal (" + WT_PROFILE + "): " + " ".join(COMMAND),
            "IcoPath": READY_ICON,
            "Score": 100,
            "JsonRPCAction": {
                "method": "run_server",
                "parameters": [],
                "dontHideAfterAction": False,
            },
        }
    ]


def run_server():
    # /k keeps the tab open after the server exits so its output stays readable.
    launch.launch_detached(["wt.exe", "-p", WT_PROFILE, "cmd", "/k"] + COMMAND)


METHODS = {
    "query": query,
    "run_server": run_server,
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
