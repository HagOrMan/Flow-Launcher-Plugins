"""Flow Launcher plugin: search CLI cheat sheets and shell aliases, copy a command to the clipboard.

Sources, read fresh on every query (they are small, so no cache is needed):
- sheets/*.md in this plugin (format: see sheets/README.md);
- the aliases and functions in ~/bash_helpers/*.bashrc and ~/.bashrc, with
  their descriptions taken from the comments beside or above them.

Speaks Flow Launcher's Python JSON-RPC protocol. Standard library only.
"""

import glob
import json
import os
import re
import sys
import time

# Flow Launcher runs this file through a junction in its Plugins folder;
# realpath resolves that back to the repo so ../_shared can be found.
PLUGIN_DIR = os.path.dirname(os.path.realpath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(PLUGIN_DIR), "_shared"))
import launch  # noqa: E402

ICON = "Images\\app.png"
# The same icon with a glow, for results where Enter does something rather than fills in the query.
READY_ICON = "Images\\app-ready.png"
KEYWORD = "cheat"
SHEETS_DIR = os.path.join(PLUGIN_DIR, "sheets")
HOME = os.path.expanduser("~")
HELPER_FILES = sorted(glob.glob(os.path.join(HOME, "bash_helpers", "*.bashrc"))) + [os.path.join(HOME, ".bashrc")]
# Words that select every alias/function from the helper files.
HELPER_KEYS = {"helpers", "helper", "alias", "aliases"}
MAX_RESULTS = 50
MAX_TOPIC_RESULTS = 300
MAX_BODY_LINES = 30

# Untagged entries are Git Bash. Unknown tags also fall back to Git Bash.
SHELL_TAGS = {
    "powershell": "PowerShell",
    "ps": "PowerShell",
    "pwsh": "PowerShell",
    "cmd": "CMD",
    "js": "Browser",
    "browser": "Browser",
    "linux": "Linux",
}
TITLE_PREFIX = {"PowerShell": "[PS] ", "CMD": "[CMD] ", "Browser": "[JS] ", "Linux": "[Linux] "}


class Entry:
    def __init__(self, topic, keys, section, command, description, shell, path, line, copy=None, name=None,
                 body=None):
        self.topic = topic
        self.keys = keys  # words that select this entry's category
        self.section = section
        self.command = command  # shown as the title
        self.description = description
        self.shell = shell
        self.path = path
        self.line = line
        self.copy = copy if copy is not None else command
        self.name = name  # alias/function name, for exact-name matches
        self.body = body  # a function's source lines, for the preview pane
        self.cmd_l = command.lower()
        self.desc_l = description.lower()
        self.meta_l = (topic + " " + section).lower()


# ---------------------------------------------------------------- sheets/*.md

# - [PowerShell] `command` — description
# The tag is optional; the separator may be an em/en dash, "-", "--" or ":".
# A command containing a backtick uses a double-backtick span: ``cmd `x` ``.
_ENTRY_RE = re.compile(
    r"^\s*[-*]\s+(?:\[(?P<tag>[^\]]+)\]\s*)?(?P<ticks>`+)\s?(?P<cmd>.+?)\s?(?P=ticks)(?P<rest>.*)$"
)
_SEPARATOR_RE = re.compile(r"^\s*(?:—|–|--|-|:)\s*")
_HEADING_RE = re.compile(r"^(#{2,6})\s+(.*?)\s*#*\s*$")


def _topic_keys(stem):
    return {stem} | set(stem.split("-"))


def parse_sheet(path):
    stem = os.path.splitext(os.path.basename(path))[0]
    keys = _topic_keys(stem)
    entries = []
    section = ""
    in_fence = False
    try:
        with open(path, encoding="utf-8") as f:
            lines = f.read().splitlines()
    except OSError:
        return entries
    for number, line in enumerate(lines, 1):
        if line.lstrip().startswith(("```", "~~~")):
            in_fence = not in_fence
            continue
        if in_fence:
            continue
        heading = _HEADING_RE.match(line)
        if heading:
            section = heading.group(2)
            continue
        m = _ENTRY_RE.match(line)
        if not m:
            continue
        tag = (m.group("tag") or "").strip().lower()
        shell = SHELL_TAGS.get(tag, "Git Bash")
        description = _SEPARATOR_RE.sub("", m.group("rest"), count=1).strip()
        entries.append(Entry(stem, keys, section, m.group("cmd"), description, shell, path, number))
    return entries


def sheet_paths():
    return sorted(p for p in glob.glob(os.path.join(SHEETS_DIR, "*.md")) if os.path.basename(p).lower() != "readme.md")


# ---------------------------------------------------------- bash helper files

_ALIAS_RE = re.compile(r"""^\s*alias\s+([^=\s]+)=('[^']*'|"(?:[^"\\]|\\.)*"|\S+)\s*(?:#\s?(.*))?$""")
# Top-level functions only: "name() {" at column 0, so helpers defined inside
# an alias body (e.g. _discard) are not picked up.
_FUNC_RE = re.compile(r"^(?:function\s+)?([A-Za-z][\w-]*)\s*\(\)")
# "# ------- Repo specific git ------- #" and "# --- Blogs" label a section.
_SECTION_RE = re.compile(r"^#\s*-{2,}\s*([^-#].*?)\s*-*\s*#?\s*$")


def _unquote(value):
    if len(value) >= 2 and value[0] == value[-1] == "'":
        return value[1:-1]
    if len(value) >= 2 and value[0] == value[-1] == '"':
        return re.sub(r"\\(.)", r"\1", value[1:-1])
    return value


def parse_helper_file(path):
    # ~/.bashrc has no stem before its extension; splitext returns ".bashrc".
    stem = os.path.splitext(os.path.basename(path))[0].lstrip(".")
    topic = "alias/" + stem
    keys = HELPER_KEYS | _topic_keys(stem)
    entries = []
    section = ""
    comments = []  # the comment block directly above the current line
    try:
        with open(path, encoding="utf-8", errors="replace") as f:
            lines = f.read().splitlines()
    except OSError:
        return entries

    for number, raw in enumerate(lines, 1):
        line = raw.strip()
        if line.startswith("#!"):
            continue
        if line.startswith("#"):
            label = _SECTION_RE.match(line)
            if label:
                section = label.group(1)
                comments = []
            elif re.match(r"^#\s*-+\s*#?$", line):
                comments = []
            else:
                text = line.lstrip("#").strip()
                if text:
                    comments.append(text)
            continue

        above = " ".join(comments)
        comments = []

        alias = _ALIAS_RE.match(raw)
        if alias:
            name, value, inline = alias.group(1), _unquote(alias.group(2)), alias.group(3)
            description = (inline or "").strip() or above or "alias"
            entries.append(Entry(topic, keys, section, name + "  →  " + value, description,
                                 "Git Bash", path, number, copy=name, name=name))
            continue

        func = _FUNC_RE.match(raw)
        if func:
            name = func.group(1)
            entries.append(Entry(topic, keys, section, name + "  (function)", above or "function",
                                 "Git Bash", path, number, copy=name, name=name,
                                 body=_function_body(lines, number - 1)))
    return entries


def _function_body(lines, start):
    """Return the function starting at lines[start], up to its closing "}" at column 0.

    Capped at MAX_BODY_LINES; the preview pane clips anything longer anyway.
    """
    body = []
    for raw in lines[start:start + MAX_BODY_LINES]:
        body.append(raw.rstrip())
        if raw.startswith("}") or (len(body) == 1 and raw.rstrip().endswith("}")):
            return body
    if start + MAX_BODY_LINES < len(lines):
        body.append("…")
    return body


def alias_expansion(entry):
    """Return what an alias entry expands to, or None for other entries."""
    sep = "  →  "
    if entry.name and sep in entry.command:
        return entry.command.split(sep, 1)[1]
    return None


def load_entries():
    entries = []
    for path in sheet_paths():
        entries.extend(parse_sheet(path))
    for path in HELPER_FILES:
        if os.path.isfile(path):
            entries.extend(parse_helper_file(path))
    return entries


# ---------------------------------------------------------------------- search

def _is_subsequence(needle, haystack):
    pos = 0
    for ch in needle:
        pos = haystack.find(ch, pos)
        if pos < 0:
            return False
        pos += 1
    return True


def score_entry(entry, tokens):
    """Return > 0 if every token matches the entry somewhere, else 0."""
    total = 0
    for t in tokens:
        if entry.name and t == entry.name.lower():
            total += 300
        elif re.search(r"(?<![\w-])" + re.escape(t), entry.cmd_l):
            total += 120
        elif t in entry.cmd_l:
            total += 90
        elif t in entry.desc_l:
            total += 60
        elif t in entry.meta_l:
            total += 40
        elif len(t) >= 3 and _is_subsequence(t, entry.cmd_l):
            total += 10
        else:
            return 0
    if len(tokens) > 1:
        phrase = " ".join(tokens)
        if phrase in entry.cmd_l:
            total += 100
        elif phrase in entry.desc_l:
            total += 50
    return total


def _rank(entries, tokens, limit):
    scored = []
    for index, entry in enumerate(entries):
        s = score_entry(entry, tokens)
        if s:
            scored.append((s, index, entry))
    scored.sort(key=lambda x: (-x[0], x[1]))
    return [(s, e) for s, _, e in scored[:limit]]


def _preview(entry):
    """Everything the result row truncates: the description, origin and, for helpers, what runs."""
    lines = [entry.description, ""]
    expansion = alias_expansion(entry)
    if expansion:
        lines.append("Expands to: " + expansion)
    lines.append("Shell: " + entry.shell)
    lines.append("Topic: " + entry.topic + (" › " + entry.section if entry.section else ""))
    lines.append("Source: " + os.path.basename(entry.path) + ":" + str(entry.line))
    if entry.body:
        lines.append("")
        lines.extend(entry.body)
    return "\n".join(lines)


def _result(entry, score):
    return {
        "Title": TITLE_PREFIX.get(entry.shell, "") + entry.command,
        "SubTitle": "[" + entry.topic + "] " + entry.description,
        "IcoPath": READY_ICON,
        "Score": score,
        "Preview": {"Description": _preview(entry)},
        "ContextData": [entry.copy, entry.path, entry.line, alias_expansion(entry)],
        "JsonRPCAction": {
            "method": "copy_to_clipboard",
            "parameters": [entry.copy],
            "dontHideAfterAction": False,
        },
    }


def _section_summary(entries):
    """Return "<section> (<count>)" lines in file order, for a topic's preview."""
    counts = {}
    for e in entries:
        if e.topic.startswith("alias/"):
            label = e.topic + (" › " + e.section if e.section else "")
        else:
            label = e.section or "(no section)"
        counts[label] = counts.get(label, 0) + 1
    return "\n".join(label + " (" + str(n) + ")" for label, n in counts.items())


def _topic_overview(entries):
    counts = {}
    by_topic = {}
    for e in entries:
        counts[e.topic] = counts.get(e.topic, 0) + 1
        by_topic.setdefault(e.topic, []).append(e)
    topics = sorted(t for t in counts if not t.startswith("alias/"))
    alias_total = sum(n for t, n in counts.items() if t.startswith("alias/"))
    rows = [(t, t, str(counts[t]) + " commands", _section_summary(by_topic[t])) for t in topics]
    if alias_total:
        aliases = [e for e in entries if e.topic.startswith("alias/")]
        rows.append(("aliases", "alias", str(alias_total) + " aliases and functions from ~/bash_helpers and ~/.bashrc",
                     _section_summary(aliases)))
    return [
        {
            "Title": title,
            "SubTitle": subtitle + " • Enter to browse",
            "IcoPath": ICON,
            "Score": 1000 - i,
            "Preview": {"Description": sections},
            "JsonRPCAction": {
                # Flow runs methods named Flow.Launcher.* as its own API calls.
                "method": "Flow.Launcher.ChangeQuery",
                "parameters": [KEYWORD + " " + key + " ", True],
                "dontHideAfterAction": True,
            },
        }
        for i, (title, key, subtitle, sections) in enumerate(rows)
    ]


def query(q):
    entries = load_entries()
    tokens = (q or "").lower().split()
    if not tokens:
        return _topic_overview(entries)

    topic_keys = set(HELPER_KEYS)
    for e in entries:
        if not e.topic.startswith("alias/"):
            topic_keys |= e.keys

    first, rest = tokens[0], tokens[1:]
    if first in topic_keys:
        in_topic = [e for e in entries if first in e.keys]
        if not rest:
            # Browse the whole category in file order.
            n = min(len(in_topic), MAX_TOPIC_RESULTS)
            return [_result(e, n - i) for i, e in enumerate(in_topic[:n])]
        ranked = _rank(in_topic, rest, MAX_RESULTS)
        if ranked:
            return [_result(e, s) for s, e in ranked]
    return [_result(e, s) for s, e in _rank(entries, tokens, MAX_RESULTS)]


def context_menu(data):
    copy, path, line, expansion = (list(data) + [None] * 4)[:4]
    items = [
        {
            "Title": "Copy Command",
            "SubTitle": copy,
            "IcoPath": READY_ICON,
            "JsonRPCAction": {"method": "copy_to_clipboard", "parameters": [copy], "dontHideAfterAction": False},
        }
    ]
    if expansion:
        items.append({
            "Title": "Copy Expanded Command",
            "SubTitle": expansion,
            "IcoPath": READY_ICON,
            "JsonRPCAction": {"method": "copy_to_clipboard", "parameters": [expansion], "dontHideAfterAction": False},
        })
    if path:
        items.append({
            "Title": "Open Sheet in Zed",
            "SubTitle": path + (":" + str(line) if line else ""),
            "IcoPath": READY_ICON,
            "JsonRPCAction": {"method": "open_sheet_in_zed", "parameters": [path, line], "dontHideAfterAction": False},
        })
    return items


# --------------------------------------------------------------------- actions

def _set_clipboard_text(text):
    import ctypes
    from ctypes import wintypes

    CF_UNICODETEXT = 13
    GMEM_MOVEABLE = 0x0002

    user32 = ctypes.WinDLL("user32", use_last_error=True)
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    # Explicit types: the defaults truncate 64-bit handles and pointers to int.
    user32.OpenClipboard.argtypes = [wintypes.HWND]
    user32.OpenClipboard.restype = wintypes.BOOL
    user32.EmptyClipboard.argtypes = []
    user32.EmptyClipboard.restype = wintypes.BOOL
    user32.SetClipboardData.argtypes = [wintypes.UINT, wintypes.HANDLE]
    user32.SetClipboardData.restype = wintypes.HANDLE
    user32.CloseClipboard.argtypes = []
    user32.CloseClipboard.restype = wintypes.BOOL
    kernel32.GlobalAlloc.argtypes = [wintypes.UINT, ctypes.c_size_t]
    kernel32.GlobalAlloc.restype = wintypes.HGLOBAL
    kernel32.GlobalLock.argtypes = [wintypes.HGLOBAL]
    kernel32.GlobalLock.restype = wintypes.LPVOID
    kernel32.GlobalUnlock.argtypes = [wintypes.HGLOBAL]
    kernel32.GlobalUnlock.restype = wintypes.BOOL
    kernel32.GlobalFree.argtypes = [wintypes.HGLOBAL]
    kernel32.GlobalFree.restype = wintypes.HGLOBAL

    data = text.encode("utf-16-le") + b"\x00\x00"

    # Another app may hold the clipboard for a moment; retry briefly.
    for _ in range(20):
        if user32.OpenClipboard(None):
            break
        time.sleep(0.025)
    else:
        raise OSError("could not open the clipboard")
    try:
        user32.EmptyClipboard()
        handle = kernel32.GlobalAlloc(GMEM_MOVEABLE, len(data))
        if not handle:
            raise ctypes.WinError(ctypes.get_last_error())
        pointer = kernel32.GlobalLock(handle)
        if not pointer:
            kernel32.GlobalFree(handle)
            raise ctypes.WinError(ctypes.get_last_error())
        ctypes.memmove(pointer, data, len(data))
        kernel32.GlobalUnlock(handle)
        # On success the clipboard owns the memory; free it only on failure.
        if not user32.SetClipboardData(CF_UNICODETEXT, handle):
            kernel32.GlobalFree(handle)
            raise ctypes.WinError(ctypes.get_last_error())
    finally:
        user32.CloseClipboard()


def copy_to_clipboard(text):
    _set_clipboard_text(text or "")


def open_sheet_in_zed(path, line=None):
    # Zed's CLI opens "file:line" at that line.
    launch.open_zed(path + (":" + str(line) if line else ""))


METHODS = {
    "query": query,
    "context_menu": context_menu,
    "copy_to_clipboard": copy_to_clipboard,
    "open_sheet_in_zed": open_sheet_in_zed,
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
