"""Flow Launcher Python JSON-RPC plugin boilerplate.

Flow Launcher runs: python main.py '{"method": "<name>", "parameters": [...]}'

- "query" gets the typed text and must print {"result": [...]}.
- "context_menu" is called when the user presses Right Arrow (or Shift+Enter)
  on a result. Its single parameter is that result's "ContextData", and it
  must print {"result": [...]} too: the menu items, in order.
- Any method named in a result's JsonRPCAction is called the same way when the
  user picks that result. Its output is ignored.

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
            "SubTitle": "Enter runs the example action; Right Arrow opens the context menu",
            "IcoPath": ICON,
            "ContextData": q,
            "JsonRPCAction": {
                "method": "example_action",
                "parameters": [q],
                "dontHideAfterAction": False,
            },
        }
    ]


def context_menu(data):
    return [
        {
            "Title": "Example context action",
            "SubTitle": "Runs example_action with this result's ContextData: " + str(data),
            "IcoPath": ICON,
            "JsonRPCAction": {
                "method": "example_action",
                "parameters": [data],
                "dontHideAfterAction": False,
            },
        }
    ]


def example_action(value):
    pass


METHODS = {
    "query": query,
    "context_menu": context_menu,
    "example_action": example_action,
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
