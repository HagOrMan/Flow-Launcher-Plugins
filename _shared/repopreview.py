"""Git status for Flow Launcher's preview pane (F1), shared by the repo plugins.

Two renderings of the same data:
- text: Preview.Description, which Flow shows as wrapped, proportional 12px
  text under the title, clipped rather than scrolled;
- image: an SVG card in the pane's image slot above the title, which is the
  only place a JSON-RPC plugin can put colour. Flow caps that image at 320px
  high and scales it down to the pane's width.

Standard library only.
"""

import hashlib
import os
import tempfile
import time
from xml.sax.saxutils import escape

import repoinfo

# The pane clips rather than scrolls, so listing more files than fit is wasted work.
MAX_PREVIEW_FILES = 20

CARD_DIR = os.path.join(tempfile.gettempdir(), "flow-repo-preview")
CARD_MAX_AGE = 86400  # seconds before an unused card file is deleted


def plural(n, word):
    return str(n) + " " + word + ("" if n == 1 else "s")


def ago(seconds):
    seconds = max(0, int(seconds))
    for unit, size in (("day", 86400), ("hour", 3600), ("minute", 60)):
        if seconds >= size:
            return plural(seconds // size, unit) + " ago"
    return "just now"


def _branch_label(st):
    if st["head"] == "(detached)":
        return "detached @ " + (st["oid"] or "?")[:7]
    return st["head"] or "?"


def _counts(files):
    """Return (staged, modified, untracked, conflicted) file counts.

    A file with both staged and unstaged edits counts toward both.
    """
    staged = modified = untracked = conflicted = 0
    for kind, xy, _ in files:
        if kind == "?":
            untracked += 1
        elif kind == "u":
            conflicted += 1
        else:
            if xy[0] != ".":
                staged += 1
            if xy[1] != ".":
                modified += 1
    return staged, modified, untracked, conflicted


def subtitle_status(st):
    """Return "<branch> ↑a ↓b • <n uncommitted changes | clean>" for a repoinfo.status() result."""
    branch = _branch_label(st)
    if st["ab"]:
        ahead, behind = st["ab"]
        if ahead:
            branch += " ↑" + str(ahead)
        if behind:
            branch += " ↓" + str(behind)
    changes = len(st["files"])
    state = "clean" if changes == 0 else plural(changes, "uncommitted change")
    return branch + " • " + state


def collect(path, st, detailed):
    """Gather everything a preview shows for a repoinfo.status() result.

    detailed adds line counts and the last commit, which cost two more git
    processes; everything else comes from st or small file reads.
    """
    files = st["files"]
    staged, modified, untracked, conflicted = _counts(files)

    stats = {}
    totals = None
    if detailed and (staged or modified or conflicted):
        stats = repoinfo.numstat(path) or {}
        counted = [n for n in stats.values() if n[0] is not None]
        if counted:
            totals = (sum(n[0] for n in counted), sum(n[1] for n in counted), len(stats))

    # Conflicts first, untracked last; within each group the biggest diffs lead.
    order = {"u": 0, "1": 1, "2": 1, "?": 2}

    def churn(entry):
        n = stats.get(entry[2])
        return -((n[0] or 0) + (n[1] or 0)) if n else 0

    return {
        "branch": _branch_label(st),
        "upstream": st["upstream"],
        "ab": st["ab"],
        "staged": staged,
        "modified": modified,
        "untracked": untracked,
        "conflicted": conflicted,
        "files": sorted(files, key=lambda f: (order.get(f[0], 1), churn(f), f[2].lower())),
        "stats": stats,
        "totals": totals,
        "detailed": detailed,
        "commit": repoinfo.last_commit(path) if detailed else None,
        "fetched": repoinfo.last_fetch_time(path),
        "stashes": repoinfo.stash_count(path),
    }


def _sync_label(info):
    if info["upstream"] is None:
        return "no upstream"
    if info["ab"] is None:
        return "upstream gone"
    ahead, behind = info["ab"]
    return "↑" + str(ahead) + " ↓" + str(behind) if ahead or behind else "in sync"


def _line_delta(added, deleted):
    if added is None:
        return "binary"
    parts = []
    if added:
        parts.append("+" + str(added))
    if deleted:
        parts.append("−" + str(deleted))
    return " ".join(parts)


def _meta_parts(info):
    parts = []
    if info["commit"]:
        parts.append("committed " + info["commit"][2])
    parts.append("fetched " + ago(time.time() - info["fetched"]) if info["fetched"] else "never fetched")
    if info["stashes"]:
        parts.append(plural(info["stashes"], "stash"))
    return parts


# ------------------------------------------------------------------------ text

def preview_text(info):
    lines = []
    if info["upstream"]:
        lines.append(info["branch"] + " → " + info["upstream"] + " • " + _sync_label(info))
    else:
        lines.append(info["branch"] + " • " + _sync_label(info))

    if not info["files"]:
        lines.append("Working tree clean")
    else:
        parts = [str(info[k]) + " " + k for k in ("conflicted", "staged", "modified", "untracked") if info[k]]
        lines.append(" • ".join(parts))

    if info["totals"]:
        added, deleted, n = info["totals"]
        lines.append("+" + str(added) + " −" + str(deleted) + " lines in " + plural(n, "file"))

    if info["commit"]:
        lines.append("Last commit " + info["commit"][0] + ": " + info["commit"][1])
    elif info["detailed"]:
        lines.append("No commits yet")

    meta = _meta_parts(info)
    lines.append(meta[0][0].upper() + " • ".join(meta)[1:])
    if not info["detailed"]:
        lines.append("Type a search to add line counts and the last commit")

    files = info["files"]
    if files:
        lines.append("")
        for kind, xy, name in files[:MAX_PREVIEW_FILES]:
            line = xy + "  " + name
            if name in info["stats"]:
                delta = _line_delta(*info["stats"][name])
                if delta:
                    line += "  " + delta
            lines.append(line)
        if len(files) > MAX_PREVIEW_FILES:
            lines.append("… and " + str(len(files) - MAX_PREVIEW_FILES) + " more")
    return "\n".join(lines)


# ----------------------------------------------------------------------- image

# GitHub's dark palette: the card brings its own background, so it reads the
# same on light and dark Flow themes.
BG = "#161b22"
BORDER = "#30363d"
FG = "#e6edf3"
MUTED = "#8b949e"
DIM = "#484f58"
GREEN = "#3fb950"
RED = "#f85149"
YELLOW = "#d29922"
ORANGE = "#db6d28"
BLUE = "#58a6ff"

W = 340
MAX_H = 320  # Flow's MaxHeight for the preview image; taller cards get scaled down
PAD = 14
FONT = "Consolas, Cascadia Mono, monospace"
SIZE = 12
ROW = 18
# Consolas advances 0.55em per character; truncation budgets use this, so
# text that still overflows is a sign the font fell back to something wider.
CHAR_W = SIZE * 0.55
COLS = int((W - 2 * PAD) / CHAR_W)


def _clip(text, width):
    return text if len(text) <= width else text[:max(0, width - 1)] + "…"


def _clip_left(text, width):
    return text if len(text) <= width else "…" + text[-max(0, width - 1):]


def _span(text, color, bold=False):
    weight = ' font-weight="bold"' if bold else ""
    return '<tspan fill="' + color + '"' + weight + ">" + escape(text) + "</tspan>"


def _text(x, y, spans, anchor="start", size=SIZE):
    return ('<text x="' + str(x) + '" y="' + str(y) + '" font-size="' + str(size) + '" text-anchor="' + anchor
            + '">' + "".join(spans) + "</text>")


def _right(y, parts):
    """Right-align [(text, color, bold)] at the card's right edge.

    Each part is its own <text>, placed by estimated width: Flow's SVG renderer
    puts every <tspan> of an end-anchored <text> at the anchor, so differently
    coloured runs in one <text> overlap. Don't merge these back into tspans.
    """
    out = []
    x = W - PAD
    for text, color, bold in reversed(parts):
        out.append(_text("%.1f" % x, y, [_span(text, color, bold)], anchor="end"))
        x -= len(text) * CHAR_W
    return out


def _xy_spans(kind, xy):
    if kind == "u":
        return [_span(xy, RED, True)]
    if kind == "?":
        return [_span("??", MUTED)]
    return [_span(xy[0], GREEN if xy[0] != "." else DIM), _span(xy[1], RED if xy[1] != "." else DIM)]


def preview_svg(info):
    body = []
    y = PAD + SIZE

    # Branch → upstream, sync state on the right.
    sync = _sync_label(info)
    if info["ab"] and sync != "in sync":
        ahead, behind = info["ab"]
        right = [("↑" + str(ahead), GREEN if ahead else DIM, True),
                 (" ↓" + str(behind), ORANGE if behind else DIM, True)]
    else:
        right = [(sync, MUTED if sync == "in sync" else YELLOW, False)]
    room = COLS - len(sync) - 2
    branch = _clip(info["branch"], room)
    left = [_span(branch, FG, True)]
    if info["upstream"] and len(branch) + 3 < room:
        left.append(_span(" → " + _clip(info["upstream"], room - len(branch) - 3), MUTED))
    body.append(_text(PAD, y, left))
    body.extend(_right(y, right))

    # Count tiles. Conflicted files get no tile; they lead the file list in red.
    y += 10
    tiles = (("staged", GREEN), ("modified", YELLOW), ("untracked", BLUE))
    tile_w = (W - 2 * PAD - (len(tiles) - 1) * 6) / len(tiles)
    for i, (key, color) in enumerate(tiles):
        x = PAD + i * (tile_w + 6)
        n = info[key]
        body.append('<rect x="%.1f" y="%d" width="%.1f" height="42" rx="6" fill="#0d1117" stroke="%s"/>'
                    % (x, y, tile_w, color if n else BORDER))
        body.append(_text("%.1f" % (x + tile_w / 2), y + 22, [_span(str(n), color if n else DIM, True)],
                          anchor="middle", size=18))
        body.append(_text("%.1f" % (x + tile_w / 2), y + 36, [_span(key, MUTED)], anchor="middle", size=10))
    y += 42 + 8

    # Line totals with a proportional add/delete bar.
    if info["totals"]:
        added, deleted, n = info["totals"]
        y += SIZE
        body.append(_text(PAD, y, [_span("+" + str(added), GREEN, True), _span(" −" + str(deleted), RED, True),
                                   _span(" in " + plural(n, "file"), MUTED)]))
        y += 6
        if added + deleted:
            bar = W - 2 * PAD
            green = bar * added / (added + deleted)
            body.append('<rect x="%d" y="%d" width="%d" height="5" rx="2.5" fill="%s"/>' % (PAD, y, bar, RED))
            if green:
                body.append('<rect x="%d" y="%d" width="%.1f" height="5" rx="2.5" fill="%s"/>'
                            % (PAD, y, green, GREEN))
        y += 5 + 4
    elif not info["files"]:
        y += SIZE
        body.append(_text(PAD, y, [_span("Working tree clean", GREEN)]))
        y += 4

    # Last commit, then commit age, fetch age and stashes.
    y += ROW
    if info["commit"]:
        short, subject, _ = info["commit"]
        body.append(_text(PAD, y, [_span(short, YELLOW), _span(" " + _clip(subject, COLS - len(short) - 1), FG)]))
        y += ROW
    elif not info["detailed"]:
        body.append(_text(PAD, y, [_span("type a search for line counts + last commit", DIM)]))
        y += ROW
    body.append(_text(PAD, y, [_span(_clip(" • ".join(_meta_parts(info)), COLS), MUTED)]))

    # Changed files, as many as fit under MAX_H.
    files = info["files"]
    if files:
        y += 8
        body.append('<line x1="%d" y1="%d" x2="%d" y2="%d" stroke="%s"/>' % (PAD, y, W - PAD, y, BORDER))
        fit = max(1, int((MAX_H - PAD - y) // ROW))
        shown = files if len(files) <= fit else files[:fit - 1]
        for kind, xy, name in shown:
            y += ROW
            delta = _line_delta(*info["stats"][name]) if name in info["stats"] else ""
            body.append(_text(PAD, y, _xy_spans(kind, xy) + [_span(" " + _clip_left(name, COLS - 4 - len(delta)),
                                                                   FG)]))
            if delta == "binary":
                body.extend(_right(y, [(delta, MUTED, False)]))
            elif delta:
                added, deleted = info["stats"][name]
                parts = []
                if added:
                    parts.append(("+" + str(added), GREEN, False))
                if deleted:
                    parts.append(((" " if added else "") + "−" + str(deleted), RED, False))
                body.extend(_right(y, parts))
        if len(shown) < len(files):
            y += ROW
            body.append(_text(PAD, y, [_span("… and " + str(len(files) - len(shown)) + " more", MUTED)]))

    h = min(MAX_H, y + PAD)
    return ('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %d %d" font-family="%s">'
            '<rect x="0.5" y="0.5" width="%d" height="%d" rx="10" fill="%s" stroke="%s"/>%s</svg>'
            % (W, h, W, h, FONT, W - 1, h - 1, BG, BORDER, "".join(body)))


def write_card(svg):
    """Write svg to the card folder and return its path.

    The file name is the content's hash: Flow caches images by path, so a
    changed card must get a new path or Flow keeps showing the old one.
    """
    name = hashlib.sha1(svg.encode("utf-8")).hexdigest()[:16] + ".svg"
    path = os.path.join(CARD_DIR, name)
    if os.path.exists(path):
        # Mark it as used, or prune_cards() could delete a card that is still being shown.
        os.utime(path)
    else:
        os.makedirs(CARD_DIR, exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(svg)
    return path


def prune_cards():
    """Delete card files untouched for CARD_MAX_AGE; errors are ignored (a card may be in use)."""
    cutoff = time.time() - CARD_MAX_AGE
    try:
        entries = list(os.scandir(CARD_DIR))
    except OSError:
        return
    for entry in entries:
        try:
            if entry.name.endswith(".svg") and entry.stat().st_mtime < cutoff:
                os.remove(entry.path)
        except OSError:
            pass


# ----------------------------------------------------------------------- entry

def repo_view(path, detailed, style="text"):
    """Return (subtitle_status, preview) for the repo at path; runs `git status`.

    preview is a result's "Preview" object: an SVG card when style is "image"
    (with an empty description so the pane gives the card the room), else text.
    """
    st = repoinfo.status(path)
    if st is None:
        return "git status failed", {"Description": "git status failed for " + path}
    info = collect(path, st, detailed)
    if style == "image":
        try:
            card = write_card(preview_svg(info))
        except OSError:
            return subtitle_status(st), {"Description": preview_text(info)}
        return subtitle_status(st), {"PreviewImagePath": card, "IsMedia": True, "Description": ""}
    return subtitle_status(st), {"Description": preview_text(info)}
