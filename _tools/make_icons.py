"""Draw the 128x128 RGBA app.png icons for the plugins listed in ICONS.

Usage (from anywhere):  python _tools/make_icons.py [Plugin ...]
Overwrites <plugin>/Images/app.png, plus the result icons in ICON_SETS
(<folder>/Images/*.png). Name plugins to draw only those.
Standard library only (zlib, struct, math).

Shapes are signed distance functions (negative inside, in pixels); a pixel's
coverage is clamp(0.5 - distance), which anti-aliases every edge.
"""

import math
import os
import struct
import sys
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


def polygon(points):
    """Filled simple polygon (exact signed distance, either winding)."""
    n = len(points)

    def sdf(x, y):
        d = (x - points[0][0]) ** 2 + (y - points[0][1]) ** 2
        s = 1.0
        j = n - 1
        for i in range(n):
            vix, viy = points[i]
            vjx, vjy = points[j]
            ex, ey = vjx - vix, vjy - viy
            wx, wy = x - vix, y - viy
            length_sq = ex * ex + ey * ey
            t = 0.0 if length_sq == 0 else max(0.0, min(1.0, (wx * ex + wy * ey) / length_sq))
            bx, by = wx - ex * t, wy - ey * t
            d = min(d, bx * bx + by * by)
            above = y >= viy
            below = y < vjy
            left = ex * wy > ey * wx
            if (above and below and left) or (not above and not below and not left):
                s = -s
            j = i
        return s * math.sqrt(d)
    return sdf


def rounded(sdf, r):
    """Grows a shape by r with rounded corners."""
    return lambda x, y: sdf(x, y) - r


def outline(sdf, width):
    """The edge of a shape as a stroke of the given width."""
    return lambda x, y: abs(sdf(x, y)) - width / 2.0


def arc(cx, cy, r, start_deg, end_deg, steps=48):
    """Points along a circle; degrees, 0 = right, increasing clockwise (y points down)."""
    points = []
    for i in range(steps + 1):
        a = math.radians(start_deg + (end_deg - start_deg) * i / steps)
        points.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return points


def arrowhead(x, y, dx, dy, size):
    """Filled triangle with its tip at (x, y) pointing along (dx, dy)."""
    length = math.hypot(dx, dy)
    ux, uy = dx / length, dy / length
    bx, by = x - ux * size, y - uy * size
    nx, ny = -uy * size * 0.75, ux * size * 0.75
    return polygon([(x, y), (bx + nx, by + ny), (bx - nx, by - ny)])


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


def read_png(path):
    """Rows of RGBA bytes. Only reads 128x128, 8-bit RGBA, non-interlaced files."""
    with open(path, "rb") as f:
        data = f.read()
    header, packed = None, b""
    at = 8
    while at < len(data):
        length, tag = struct.unpack(">I4s", data[at:at + 8])
        body = data[at + 8:at + 8 + length]
        if tag == b"IHDR":
            header = struct.unpack(">IIBBBBB", body)
        elif tag == b"IDAT":
            packed += body
        at += length + 12
    if header != (SIZE, SIZE, 8, 6, 0, 0, 0):
        raise ValueError(path + " is not a 128x128 8-bit RGBA PNG")

    raw = zlib.decompress(packed)
    stride = SIZE * 4
    rows = []
    above = bytearray(stride)
    for y in range(SIZE):
        start = y * (stride + 1)
        kind = raw[start]
        row = bytearray(raw[start + 1:start + 1 + stride])
        for i in range(stride):
            a = row[i - 4] if i >= 4 else 0
            b = above[i]
            c = above[i - 4] if i >= 4 else 0
            if kind == 1:
                predicted = a
            elif kind == 2:
                predicted = b
            elif kind == 3:
                predicted = (a + b) // 2
            elif kind == 4:
                p = a + b - c
                # min keeps the first of equals, which is the order PNG prescribes.
                predicted = min((a, b, c), key=lambda v: abs(p - v))
            else:
                predicted = 0
            row[i] = (row[i] + predicted) & 0xFF
        rows.append(row)
        above = row
    return rows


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


def _glow(tile, gap=0):
    """Bright ring around a tile that fades outwards. A gap sets it off from a tile of a similar green."""
    red, green, blue, _ = hex_rgba("#3DDC84")
    reach = 16
    solid = gap + 5

    def color(x, y):
        distance = tile(x, y)
        fade = max(0.0, min(1.0, 1 - (distance - solid) / (reach - solid)))
        if gap:
            fade *= max(0.0, min(1.0, distance - gap + 0.5))
        return (red, green, blue, fade)
    return (rounded(tile, reach), color)


def glowing(draw, gap=0):
    """The icon a little smaller, with a glow: Enter will do something."""
    k = 0.82

    def shrink(sdf):
        return lambda x, y: sdf(64 + (x - 64) / k, 64 + (y - 64) / k) * k

    def layers():
        return [_glow(shrink(BACKGROUND), gap)] + [(shrink(sdf), color) for sdf, color in draw()]
    return layers


def glowing_image(path):
    """Like glowing, for an icon this script doesn't draw: a 128x128 tile with 4px margins, relative to the repo."""
    k = 46 / 60  # gives the tile the same size as in glowing

    def layers():
        rows = read_png(os.path.join(REPO_ROOT, *path.split("/")))

        def pixel(x, y):
            if not (0 <= x < SIZE and 0 <= y < SIZE):
                return (0, 0, 0, 0)
            return rows[y][x * 4:x * 4 + 4]

        def color(x, y):
            # Bilinear, weighted by alpha so transparent pixels don't darken the edge.
            sx, sy = 64 + (x - 64) / k - 0.5, 64 + (y - 64) / k - 0.5
            left, top = math.floor(sx), math.floor(sy)
            fx, fy = sx - left, sy - top
            total = [0.0, 0.0, 0.0, 0.0]
            for px, py, weight in ((left, top, (1 - fx) * (1 - fy)), (left + 1, top, fx * (1 - fy)),
                                   (left, top + 1, (1 - fx) * fy), (left + 1, top + 1, fx * fy)):
                r, g, b, a = pixel(px, py)
                a = a / 255 * weight
                total = [total[0] + r * a, total[1] + g * a, total[2] + b * a, total[3] + a]
            alpha = total[3]
            if alpha == 0:
                return (0, 0, 0, 0.0)
            return (total[0] / alpha, total[1] / alpha, total[2] / alpha, alpha)

        tile = rounded_rect(64, 64, 60 * k, 60 * k, 28 * k)
        return [_glow(tile), (lambda x, y: -1.0, color)]
    return layers


ICONS = {
    "DevCheatSheet": dev_cheat_sheet,
}


# ------------------------------------------------- SpotifyPlayer result icons
# One glyph per command, white on a green tile (grey when the setting is off).

SPOTIFY_GREEN = ("#1ED760", "#14A347")
SPOTIFY_OFF = ("#8A8F98", "#5F646C")
SPOTIFY_WARN = ("#F5A524", "#D97706")


def _tile(colors=SPOTIFY_GREEN):
    return (BACKGROUND, vertical_gradient(*colors))


def sp_app():
    """Two beamed eighth notes."""
    return [
        _tile(),
        (polyline([(57, 86), (57, 42)], 8), WHITE),
        (polyline([(93, 78), (93, 34)], 8), WHITE),
        (polyline([(57, 42), (93, 34)], 11), WHITE),
        (circle(48, 86, 11), WHITE),
        (circle(84, 78, 11), WHITE),
    ]


def sp_play():
    return [_tile(), (rounded(polygon([(52, 42), (52, 86), (86, 64)]), 4), WHITE)]


def sp_pause():
    return [_tile(), (rounded_rect(51, 64, 8, 24, 3), WHITE), (rounded_rect(77, 64, 8, 24, 3), WHITE)]


def sp_next():
    return [_tile(), (rounded(polygon([(42, 44), (42, 84), (72, 64)]), 3), WHITE), (rounded_rect(83, 64, 5, 22, 2.5), WHITE)]


def sp_previous():
    return [_tile(), (rounded(polygon([(86, 44), (86, 84), (56, 64)]), 3), WHITE), (rounded_rect(45, 64, 5, 22, 2.5), WHITE)]


def _shuffle_glyph():
    return [
        (polyline(cubic((32, 44), (60, 44), (64, 84), (86, 84)), 7), WHITE),
        (polyline(cubic((32, 84), (60, 84), (64, 44), (86, 44)), 7), WHITE),
        (arrowhead(98, 44, 1, 0, 14), WHITE),
        (arrowhead(98, 84, 1, 0, 14), WHITE),
    ]


def sp_shuffle():
    return [_tile()] + _shuffle_glyph()


def sp_shuffle_off():
    return [_tile(SPOTIFY_OFF)] + _shuffle_glyph()


def _repeat_glyph():
    top = [(36, 72)] + cubic((36, 58), (36, 50), (40, 48), (50, 48)) + [(80, 48)]
    bottom = [(92, 56)] + cubic((92, 70), (92, 78), (88, 80), (78, 80)) + [(48, 80)]
    return [
        (polyline(top, 7), WHITE),
        (polyline(bottom, 7), WHITE),
        (arrowhead(94, 48, 1, 0, 14), WHITE),
        (arrowhead(34, 80, -1, 0, 14), WHITE),
    ]


def sp_repeat():
    return [_tile()] + _repeat_glyph()


def sp_repeat_off():
    return [_tile(SPOTIFY_OFF)] + _repeat_glyph()


def sp_repeat_one():
    return [_tile()] + _repeat_glyph() + [(polyline([(58, 61), (64, 57), (64, 71)], 6), WHITE)]


def sp_queue():
    return [
        _tile(),
        (polyline([(34, 42), (94, 42)], 7), WHITE),
        (polyline([(34, 60), (94, 60)], 7), WHITE),
        (polyline([(34, 78), (62, 78)], 7), WHITE),
        (rounded(polygon([(74, 72), (74, 92), (92, 82)]), 2), WHITE),
    ]


def sp_playlist():
    return [
        _tile(),
        (polyline([(32, 42), (80, 42)], 7), WHITE),
        (polyline([(32, 60), (80, 60)], 7), WHITE),
        (polyline([(32, 78), (60, 78)], 7), WHITE),
        (polyline([(87, 88), (87, 56), (98, 62)], 6), WHITE),
        (circle(79, 89, 9), WHITE),
    ]


def sp_album():
    return [_tile(), (ring(64, 64, 30, 8), WHITE), (circle(64, 64, 7), WHITE)]


def sp_liked():
    points = []
    for i in range(96):
        t = 2 * math.pi * i / 96
        x = 16 * math.sin(t) ** 3
        y = -(13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t))
        points.append((64 + 2.3 * x, 58 + 2.3 * y))
    return [_tile(), (polygon(points), WHITE)]


def sp_device():
    return [
        _tile(),
        (outline(rounded_rect(64, 54, 34, 22, 5), 7), WHITE),
        (polyline([(64, 76), (64, 90)], 7), WHITE),
        (polyline([(48, 92), (80, 92)], 7), WHITE),
    ]


def sp_volume():
    return [
        _tile(),
        (rounded(polygon([(32, 54), (44, 54), (60, 40), (60, 88), (44, 74), (32, 74)]), 2), WHITE),
        (polyline(arc(60, 64, 14, -45, 45), 7), WHITE),
        (polyline(arc(60, 64, 27, -50, 50), 7), WHITE),
    ]


def sp_login():
    """A key."""
    return [
        _tile(),
        (ring(46, 64, 14, 8), WHITE),
        (polyline([(60, 64), (96, 64)], 8), WHITE),
        (polyline([(90, 64), (90, 78)], 8), WHITE),
        (polyline([(77, 64), (77, 74)], 8), WHITE),
    ]


def sp_refresh():
    start, end, r = 20, 300, 28
    tip = math.radians(end)
    ex, ey = 64 + r * math.cos(tip), 64 + r * math.sin(tip)
    # Clockwise tangent at the end of the arc.
    dx, dy = -math.sin(tip), math.cos(tip)
    return [
        _tile(),
        (polyline(arc(64, 64, r, start, end), 8), WHITE),
        (arrowhead(ex + dx * 10, ey + dy * 10, dx, dy, 16), WHITE),
    ]


def sp_settings():
    """A gear."""
    teeth = []
    for k in range(8):
        a = math.radians(k * 45)
        teeth.append((polyline([(64 + 24 * math.cos(a), 64 + 24 * math.sin(a)),
                                (64 + 33 * math.cos(a), 64 + 33 * math.sin(a))], 11), WHITE))
    return [_tile(), (ring(64, 64, 20, 11), WHITE)] + teeth


def sp_warning():
    return [_tile(SPOTIFY_WARN), (polyline([(64, 36), (64, 72)], 11), WHITE), (circle(64, 90, 7), WHITE)]


def sp_pending():
    """Right arrow: the song handed to Spotify, playing next."""
    return [_tile(), (polyline([(34, 64), (84, 64)], 8), WHITE), (arrowhead(96, 64, 1, 0, 22), WHITE)]


SPOTIFY_ICONS = {
    "app": sp_app,
    "play": sp_play,
    "pause": sp_pause,
    "next": sp_next,
    "previous": sp_previous,
    "shuffle": sp_shuffle,
    "shuffle-off": sp_shuffle_off,
    "repeat": sp_repeat,
    "repeat-one": sp_repeat_one,
    "repeat-off": sp_repeat_off,
    "queue": sp_queue,
    "playlist": sp_playlist,
    "album": sp_album,
    "liked": sp_liked,
    "device": sp_device,
    "volume": sp_volume,
    "login": sp_login,
    "refresh": sp_refresh,
    "settings": sp_settings,
    "warning": sp_warning,
    "pending": sp_pending,
}

# Plugin -> {file name: layers}. app.png icons from ICONS are added in main(). A "-ready" icon is the
# glowing version, for results where Enter does something.
ICON_SETS = {
    "SpotifyPlayer/src/SpotifyPlayer": {
        **SPOTIFY_ICONS,
        **{name + "-ready": glowing(draw, gap=5) for name, draw in SPOTIFY_ICONS.items()},
    },
    "ProjectLauncher/src/ProjectLauncher": {
        "vscode": vscode_opener,
        "vscode-ready": glowing(vscode_opener),
        "repo": repo_dashboard,
        "repo-ready": glowing(repo_dashboard),
        "worktree": worktree_creator,
        "worktree-ready": glowing(worktree_creator),
        "site": site_launcher,
        "site-ready": glowing(site_launcher, gap=5),
        **{name + "-ready": glowing_image("ProjectLauncher/src/ProjectLauncher/Images/" + name + ".png")
           for name in ("git-bash", "git-bash-zed", "zed")},
    },
    "DevCheatSheet": {"app-ready": glowing(dev_cheat_sheet, gap=5)},
    "TeamClaudeServer": {"app-ready": glowing_image("TeamClaudeServer/Images/app.png")},
}


def write_png(path, layers):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(png_bytes(render(layers())))
    print("wrote", path)


def main():
    """Draws everything, or only the plugins named on the command line (e.g. SpotifyPlayer)."""
    only = set(sys.argv[1:])

    def wanted(name):
        return not only or name.split("/")[0] in only

    for plugin, layers in ICONS.items():
        if wanted(plugin):
            write_png(os.path.join(REPO_ROOT, plugin, "Images", "app.png"), layers)
    for folder, icons in ICON_SETS.items():
        if wanted(folder):
            for name, layers in icons.items():
                write_png(os.path.join(REPO_ROOT, *folder.split("/"), "Images", name + ".png"), layers)


if __name__ == "__main__":
    main()
