"""Flow Launcher plugin: search project directories and open them in Zed.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only, so it
runs under whatever Python Flow Launcher is configured to use.
"""

import json
import os
import shutil
import subprocess
import sys

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.realpath(__file__))), "_shared"))
import dirsearch  # noqa: E402

ICON = "Images\\app.png"
# Zed's CLI; it hands the folder to the running Zed app (starting it if needed) and exits.
ZED_CLI = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Programs", "Zed", "bin", "Zed.exe")


def query(q):
    return [
        {
            "Title": title,
            "SubTitle": "Open in Zed: " + path,
            "IcoPath": ICON,
            "Score": score,
            "JsonRPCAction": {
                "method": "open_zed",
                "parameters": [path],
                "dontHideAfterAction": False,
            },
        }
        for title, path, score in dirsearch.search(q)
    ]


def _zed_executable():
    if os.path.isfile(ZED_CLI):
        return ZED_CLI
    return shutil.which("zed") or "zed"


def open_zed(path):
    flags = 0
    if os.name == "nt":
        flags = subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP
    subprocess.Popen(
        [_zed_executable(), path],
        creationflags=flags,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        close_fds=True,
    )


METHODS = {
    "query": query,
    "open_zed": open_zed,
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
