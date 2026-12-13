"""Flow Launcher's persistent plugin protocol ("Language": "python_v2"), standard library only.

Flow starts the plugin once (pythonw.exe with stdin/stdout piped, working
directory = plugin folder) and keeps it running until Flow exits. Each line on
stdin is one JSON-RPC 2.0 message; each reply is one line on stdout. What Flow
sends (read from Flow 2.1.4's JsonRPCPluginV2.cs):

- initialize(context)             once, after start
- query([query, settings])        query is an object (search, actionKeyword,
                                  ...); settings is SettingsTemplate.yaml's
                                  values. Reply {"result": [items]}.
- context_menu([context_data])    reply {"result": [items]}
- <action>([parameters])          the method a result's JsonRPCAction names,
                                  called when it is picked. The whole
                                  parameters list arrives as one argument.
                                  Reply {"hide": bool}.
- close()                         before Flow kills the process
- $/cancelRequest                 when a newer keystroke supersedes a query

Requests can overlap (a query per keystroke), so each runs on its own thread.
"""

import json
import os
import sys
import tempfile
import threading
import time
import traceback

LOG_MAX_BYTES = 256 * 1024
CLOSE_GRACE = 2.0  # seconds close() waits for requests still being answered


def _open_log(name):
    path = os.path.join(tempfile.gettempdir(), name + ".log")
    try:
        if os.path.getsize(path) > LOG_MAX_BYTES:
            os.remove(path)
    except OSError:
        pass
    return open(path, "a", encoding="utf-8", buffering=1)


def serve(methods, result_methods, on_settings=None, log_name="flow-plugin"):
    """Answer Flow's requests on stdin/stdout until close() or end of input.

    methods maps method names to functions called with the request's
    positional parameters; "query" gets the search text (the part after the
    action keyword). result_methods names those whose return value is a result
    list; any other method is an action and its return value is ignored.
    on_settings, if given, is called with the settings dict of every query.
    """
    if sys.stdin is None or sys.stdout is None:
        return
    # Flow reads the plugin's stderr only after the process exits, so a
    # traceback written there would eventually fill the pipe and block the
    # plugin. Keep stderr in a log file instead (%TEMP%\<log_name>.log).
    try:
        sys.stderr = _open_log(log_name)
    except OSError:
        sys.stderr = open(os.devnull, "w")

    stdin = sys.stdin.buffer
    stdout = sys.stdout.buffer
    write_lock = threading.Lock()

    def send(message):
        data = (json.dumps(message) + "\n").encode("utf-8")
        with write_lock:
            stdout.write(data)
            stdout.flush()

    def reply(msg_id, result=None, error=None):
        if msg_id is None:
            return
        message = {"jsonrpc": "2.0", "id": msg_id}
        if error:
            message["error"] = error
        else:
            message["result"] = result
        send(message)

    def handle(msg):
        msg_id = msg.get("id")
        name = msg.get("method")
        params = msg.get("params")
        args = params if isinstance(params, list) else ([] if params is None else [params])
        try:
            if name == "initialize":
                reply(msg_id, {})
            elif name == "query":
                query = args[0] if args else ""
                if on_settings and len(args) > 1 and isinstance(args[1], dict):
                    on_settings(args[1])
                text = query.get("search", "") if isinstance(query, dict) else (query or "")
                reply(msg_id, {"result": methods["query"](text)})
            elif name in methods:
                # An action's parameters list arrives nested: params is [[...]].
                if name not in result_methods and len(args) == 1 and isinstance(args[0], list):
                    args = args[0]
                output = methods[name](*args)
                reply(msg_id, {"result": output} if name in result_methods else {"hide": True})
            else:
                # Flow treats "method not found" as "not implemented" (e.g. reload_data).
                reply(msg_id, error={"code": -32601, "message": "Method not found: " + str(name)})
        except Exception as exc:  # noqa: BLE001 - every request must get a reply or Flow waits forever
            traceback.print_exc()
            reply(msg_id, error={"code": -32603, "message": type(exc).__name__ + ": " + str(exc)})

    running = []
    for line in stdin:
        line = line.strip()
        if not line:
            continue
        try:
            msg = json.loads(line.decode("utf-8"))
        except ValueError:
            continue
        name = msg.get("method") if isinstance(msg, dict) else None
        if not name or name.startswith("$/"):
            # Replies to requests we never send, and cancellations: a cancelled
            # query still runs to the end; Flow has stopped waiting for it.
            continue
        if name == "close":
            # Let requests already being answered finish (briefly): Flow kills the process after this.
            deadline = time.monotonic() + CLOSE_GRACE
            for thread in running:
                thread.join(max(0.0, deadline - time.monotonic()))
            reply(msg.get("id"), {})
            return
        thread = threading.Thread(target=handle, args=(msg,), daemon=True)
        thread.start()
        running[:] = [t for t in running if t.is_alive()] + [thread]
