"""Flow Launcher plugin: run `teamclaude server` in Windows Terminal (Command Prompt).

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only.
"""

import json
import os
import subprocess
import sys

ICON = "Images\\app.png"
WT_PROFILE = "Command Prompt"
# Passed as separate tokens so cmd receives `/k teamclaude server` unquoted.
COMMAND = ["teamclaude", "server"]


def query(q):
    return [
        {
            "Title": "Start TeamClaude server",
            "SubTitle": "Windows Terminal (" + WT_PROFILE + "): " + " ".join(COMMAND),
            "IcoPath": ICON,
            "Score": 100,
            "JsonRPCAction": {
                "method": "run_server",
                "parameters": [],
                "dontHideAfterAction": False,
            },
        }
    ]


def run_server():
    flags = 0
    if os.name == "nt":
        flags = subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP
    # /k keeps the tab open after the server exits so its output stays readable.
    subprocess.Popen(
        ["wt.exe", "-p", WT_PROFILE, "cmd", "/k"] + COMMAND,
        creationflags=flags,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        close_fds=True,
    )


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
