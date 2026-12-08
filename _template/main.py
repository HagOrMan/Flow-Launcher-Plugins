"""Flow Launcher Python JSON-RPC plugin boilerplate.

Flow Launcher runs: python main.py '{"method": "<name>", "parameters": [...]}'
A "query" call must print {"result": [...]} to stdout. Any method named in a
result's JsonRPCAction is called the same way when the user picks that result.
Standard library only.
"""

import json
import sys

ICON = "Images\\app.png"


def query(q):
    q = (q or "").strip()
    return [
        {
            "Title": "Hello, " + (q or "world"),
            "SubTitle": "Press Enter to run the example action",
            "IcoPath": ICON,
            "JsonRPCAction": {
                "method": "example_action",
                "parameters": [q],
                "dontHideAfterAction": False,
            },
        }
    ]


def example_action(value):
    pass


METHODS = {
    "query": query,
    "example_action": example_action,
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
