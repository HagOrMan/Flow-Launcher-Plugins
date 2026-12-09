"""Draw the 128x128 RGBA app.png icons for the plugins listed in ICONS.

Usage (from anywhere):  python _tools/make_icons.py
Overwrites <plugin>/Images/app.png. Standard library only (zlib, struct, math).

Shapes are signed distance functions (negative inside, in pixels); a pixel's
coverage is clamp(0.5 - distance), which anti-aliases every edge.
"""

import math
import os
import struct
import zlib

SIZE = 128
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


# ------------------------------------------------------------------ shapes

def rounded_rect(cx, cy, hx, hy, r):
    def sdf(x, y):
        qx = abs(x - cx) - hx + r
        qy = abs(y - cy) - hy + r
        outside = math.hypot(max(qx, 0.0), max(qy, 0.0))
        inside = min(max(qx, qy), 0.0)
        return outside + inside - r
    return sdf


def circle(cx, cy, r):
    def sdf(x, y):
        return math.hypot(x - cx, y - cy) - r
    return sdf


def ring(cx, cy, r, width):
    def sdf(x, y):
        return abs(math.hypot(x - cx, y - cy) - r) - width / 2.0
    return sdf


def ellipse_ring(cx, cy, rx, ry, width):
    # Distance to an ellipse outline, approximated by scaling the circle
    # distance with the gradient length. Accurate enough at icon sizes.
    def sdf(x, y):
        dx, dy = (x - cx) / rx, (y - cy) / ry
        k = math.hypot(dx, dy)
        if k == 0:
            return min(rx, ry) - width / 2.0
        grad = math.hypot(dx / rx, dy / ry)
        return abs((k - 1) * k / grad) - width / 2.0
    return sdf


def _segment_distance(x, y, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    length_sq = dx * dx + dy * dy
    t = 0.0 if length_sq == 0 else max(0.0, min(1.0, ((x - ax) * dx + (y - ay) * dy) / length_sq))
    return math.hypot(x - (ax + t * dx), y - (ay + t * dy))


def polyline(points, width):
    """Round-capped stroke through points."""
    segments = list(zip(points, points[1:]))
    half = width / 2.0

    def sdf(x, y):
        return min(_segment_distance(x, y, a[0], a[1], b[0], b[1]) for a, b in segments) - half
    return sdf


def cubic(p0, p1, p2, p3, steps=32):
    points = []
    for i in range(steps + 1):
        t = i / steps
        u = 1 - t
        points.append((
            u ** 3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t ** 3 * p3[0],
            u ** 3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t ** 3 * p3[1],
        ))
    return points


# ------------------------------------------------------------------ render

def hex_rgba(value, alpha=1.0):
    value = value.lstrip("#")
    return (int(value[0:2], 16), int(value[2:4], 16), int(value[4:6], 16), alpha)


def vertical_gradient(top, bottom):
    """Color callable for a top-to-bottom gradient between two hex colors."""
    t_rgb = hex_rgba(top)
    b_rgb = hex_rgba(bottom)

    def color(x, y):
        t = min(1.0, max(0.0, (y - 8) / (SIZE - 16)))
        return tuple(t_rgb[i] + (b_rgb[i] - t_rgb[i]) * t for i in range(3)) + (1.0,)
    return color


def render(layers):
    """layers: [(sdf, color)], bottom first; color is (r, g, b, a) or a callable(x, y)."""
    rows = []
    for py in range(SIZE):
        row = bytearray()
        for px in range(SIZE):
            x, y = px + 0.5, py + 0.5
            r = g = b = a = 0.0
            for sdf, color in layers:
                coverage = 0.5 - sdf(x, y)
                if coverage <= 0:
                    continue
                sr, sg, sb, sa = color(x, y) if callable(color) else color
                src_a = min(1.0, coverage) * sa
                out_a = src_a + a * (1 - src_a)
                if out_a > 0:
                    r = (sr * src_a + r * a * (1 - src_a)) / out_a
                    g = (sg * src_a + g * a * (1 - src_a)) / out_a
                    b = (sb * src_a + b * a * (1 - src_a)) / out_a
                a = out_a
            row += bytes((int(round(r)), int(round(g)), int(round(b)), int(round(a * 255))))
        rows.append(row)
    return rows


def png_bytes(rows):
    # Each scanline is prefixed with filter type 0 (None).
    raw = b"".join(b"\x00" + bytes(row) for row in rows)

    def chunk(tag, data):
        return (struct.pack(">I", len(data)) + tag + data
                + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF))

    # width, height, bit depth 8, color type 6 (RGBA), compression, filter, interlace
    ihdr = struct.pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr)
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


# ------------------------------------------------------------------- icons

BACKGROUND = rounded_rect(64, 64, 56, 56, 24)
WHITE = (255, 255, 255, 1.0)


def repo_dashboard():
    """Git-branch glyph on orange."""
    branch_curve = cubic((84, 56), (84, 76), (46, 68), (46, 90))
    return [
        (BACKGROUND, vertical_gradient("#F4693F", "#D9402A")),
        (polyline([(46, 34), (46, 94)], 9), WHITE),
        (polyline(branch_curve, 9), WHITE),
        (circle(46, 34, 11), WHITE),
        (circle(46, 94, 11), WHITE),
        (circle(84, 46, 11), WHITE),
        (circle(84, 46, 5), hex_rgba("#D9402A")),
    ]


def dev_cheat_sheet():
    """A page with a shell prompt and text lines, on teal."""
    ink = hex_rgba("#17735E")
    faint = hex_rgba("#17735E", 0.45)
    return [
        (BACKGROUND, vertical_gradient("#2AA383", "#17735E")),
        (rounded_rect(64, 64, 32, 40, 7), WHITE),
        (polyline([(44, 38), (55, 47), (44, 56)], 7), ink),
        (polyline([(61, 56), (78, 56)], 7), ink),
        (polyline([(44, 72), (84, 72)], 6), faint),
        (polyline([(44, 84), (80, 84)], 6), faint),
        (polyline([(44, 96), (68, 96)], 6), faint),
    ]


def vscode_opener():
    """</> on blue."""
    return [
        (BACKGROUND, vertical_gradient("#1F8AD8", "#0B5FA5")),
        (polyline([(46, 42), (26, 64), (46, 86)], 10), WHITE),
        (polyline([(82, 42), (102, 64), (82, 86)], 10), WHITE),
        (polyline([(72, 34), (56, 94)], 9), WHITE),
    ]


def worktree_creator():
    """A trunk splitting into two parallel branches, with a plus, on purple."""
    fork = cubic((44, 60), (44, 74), (78, 66), (78, 84))
    return [
        (BACKGROUND, vertical_gradient("#8E5BE8", "#6136C2")),
        (polyline([(44, 30), (44, 98)], 9), WHITE),
        (polyline(fork, 9), WHITE),
        (polyline([(78, 84), (78, 98)], 9), WHITE),
        (circle(44, 30, 9), WHITE),
        (circle(44, 98, 9), WHITE),
        (circle(78, 98, 9), WHITE),
        (polyline([(86, 30), (86, 52)], 7), WHITE),
        (polyline([(75, 41), (97, 41)], 7), WHITE),
    ]


def site_launcher():
    """A globe on green."""
    stroke = 6
    return [
        (BACKGROUND, vertical_gradient("#2EB872", "#1B8A52")),
        (ring(64, 64, 34, stroke), WHITE),
        (ellipse_ring(64, 64, 15, 34, stroke), WHITE),
        (polyline([(30, 64), (98, 64)], stroke), WHITE),
        (polyline([(37, 47), (91, 47)], stroke), WHITE),
        (polyline([(37, 81), (91, 81)], stroke), WHITE),
    ]


ICONS = {
    "RepoDashboard": repo_dashboard,
    "DevCheatSheet": dev_cheat_sheet,
    "VSCodeOpener": vscode_opener,
    "WorktreeCreator": worktree_creator,
    "SiteLauncher": site_launcher,
}


def main():
    for plugin, layers in ICONS.items():
        out_dir = os.path.join(REPO_ROOT, plugin, "Images")
        os.makedirs(out_dir, exist_ok=True)
        path = os.path.join(out_dir, "app.png")
        with open(path, "wb") as f:
            f.write(png_bytes(render(layers())))
        print("wrote", path)


if __name__ == "__main__":
    main()
