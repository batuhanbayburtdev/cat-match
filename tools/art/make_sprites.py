"""Procedural art for the cat match-3 game. Everything is drawn in code (original art, no licences).

    python art/make_sprites.py            # writes art/out/*.png and art/out/preview.png
"""
import math
import os

import cairocffi as cairo

S = 256
OUT = os.path.join(os.path.dirname(__file__), "out")


# ---------- helpers ----------
def rgb(h, a=1.0):
    h = h.lstrip("#")
    return (int(h[0:2], 16) / 255, int(h[2:4], 16) / 255, int(h[4:6], 16) / 255, a)


def mix(c1, c2, t):
    return tuple(c1[i] * (1 - t) + c2[i] * t for i in range(4))


def lighten(c, t):
    return mix(c, (1, 1, 1, c[3]), t)


def darken(c, t):
    return mix(c, (0, 0, 0, c[3]), t)


def new_surface():
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, S, S)
    return surf, cairo.Context(surf)


def rrect(ctx, x, y, w, h, r):
    ctx.new_sub_path()
    ctx.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    ctx.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    ctx.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    ctx.arc(x + r, y + r, r, math.pi, 3 * math.pi / 2)
    ctx.close_path()


def ellipse(ctx, cx, cy, rx, ry):
    ctx.save()
    ctx.translate(cx, cy)
    ctx.scale(rx, ry)
    ctx.new_sub_path()
    ctx.arc(0, 0, 1, 0, 2 * math.pi)
    ctx.restore()


def poly(ctx, pts):
    ctx.new_path()
    ctx.move_to(*pts[0])
    for p in pts[1:]:
        ctx.line_to(*p)
    ctx.close_path()


def radial(cx, cy, r, c_in, c_out, ox=0.0, oy=0.0):
    g = cairo.RadialGradient(cx + ox, cy + oy, r * 0.05, cx, cy, r)
    g.add_color_stop_rgba(0, *c_in)
    g.add_color_stop_rgba(1, *c_out)
    return g


def stroke_line(ctx, pts, width, col, cap=cairo.LINE_CAP_ROUND):
    ctx.set_line_cap(cap)
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.set_line_width(width)
    ctx.set_source_rgba(*col)
    ctx.move_to(*pts[0])
    for p in pts[1:]:
        ctx.line_to(*p)
    ctx.stroke()


# ---------- cat breeds ----------
BREEDS = [
    dict(name="tabby",   fur="#f2a03d", ear_in="#f7b7a3", iris="#6fbf4a", tile="#ffe3a8", pattern="tabby",   muzzle="#fff1d6"),
    dict(name="black",   fur="#34343f", ear_in="#d98a9a", iris="#f5d33b", tile="#cdb8ff", pattern="plain",   muzzle="#55556a"),
    dict(name="grey",    fur="#8d9bb0", ear_in="#e8a8b4", iris="#4fb86b", tile="#b9dcff", pattern="plain",   muzzle="#d6deea"),
    dict(name="siamese", fur="#f1e0c4", ear_in="#c9a38f", iris="#4a9be0", tile="#ffc9d9", pattern="siamese", muzzle="#fff6e8"),
    dict(name="calico",  fur="#fbf6ee", ear_in="#f0b0b8", iris="#b9772f", tile="#c6f0c2", pattern="calico",  muzzle="#ffffff"),
    dict(name="brown",   fur="#8a5a3b", ear_in="#d99aa0", iris="#e6a23a", tile="#ffd0a0", pattern="plain",   muzzle="#cfa27c"),
]

OUTLINE = rgb("#2d2430")


def draw_cat(ctx, b, cx=128, cy=146, scale=1.0):
    fur = rgb(b["fur"])
    ear_in = rgb(b["ear_in"])
    ear_fill = fur
    if b["pattern"] == "siamese":
        ear_fill = rgb("#6b4a3a")
    if b["pattern"] == "calico":
        ear_fill = None  # drawn per-side below

    ctx.save()
    ctx.translate(cx, cy)
    ctx.scale(scale, scale)
    ctx.translate(-128, -146)

    # ears
    def ear(pts, inner, col):
        poly(ctx, pts)
        ctx.set_source_rgba(*col)
        ctx.fill_preserve()
        ctx.set_line_join(cairo.LINE_JOIN_ROUND)
        ctx.set_line_width(7)
        ctx.set_source_rgba(*OUTLINE)
        ctx.stroke()
        poly(ctx, inner)
        ctx.set_source_rgba(*ear_in)
        ctx.fill()

    left = [(40, 118), (50, 24), (112, 66)]
    right = [(216, 118), (206, 24), (144, 66)]
    left_in = [(60, 100), (62, 50), (92, 72)]
    right_in = [(196, 100), (194, 50), (164, 72)]
    if b["pattern"] == "calico":
        ear(left, left_in, rgb("#f2a03d"))
        ear(right, right_in, rgb("#34343f"))
    else:
        ear(left, left_in, ear_fill)
        ear(right, right_in, ear_fill)

    # head
    ellipse(ctx, 128, 146, 100, 86)
    ctx.set_source(radial(128, 146, 110, lighten(fur, 0.35), darken(fur, 0.12), -30, -40))
    ctx.fill_preserve()
    ctx.set_line_width(7)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()

    # patterns, clipped to head
    ctx.save()
    ellipse(ctx, 128, 146, 98, 84)
    ctx.clip()
    p = b["pattern"]
    if p == "tabby":
        dark = darken(fur, 0.35)
        for pts in ([(128, 62), (128, 96)], [(104, 66), (110, 92)], [(152, 66), (146, 92)]):
            stroke_line(ctx, pts, 9, dark)
        stroke_line(ctx, [(36, 150), (62, 156)], 8, dark)
        stroke_line(ctx, [(36, 172), (60, 172)], 8, dark)
        stroke_line(ctx, [(220, 150), (194, 156)], 8, dark)
        stroke_line(ctx, [(220, 172), (196, 172)], 8, dark)
    elif p == "siamese":
        g = radial(128, 168, 70, rgb("#6b4a3a", 0.95), rgb("#6b4a3a", 0.0))
        ctx.set_source(g)
        ellipse(ctx, 128, 166, 62, 52)
        ctx.fill()
        ctx.set_source(radial(128, 100, 60, rgb("#6b4a3a", 0.0), rgb("#6b4a3a", 0.0)))
    elif p == "calico":
        ctx.set_source_rgba(*rgb("#f2a03d"))
        ellipse(ctx, 70, 90, 56, 46)
        ctx.fill()
        ellipse(ctx, 196, 190, 30, 24)
        ctx.fill()
        ctx.set_source_rgba(*rgb("#34343f"))
        ellipse(ctx, 196, 92, 52, 44)
        ctx.fill()
        ellipse(ctx, 60, 200, 26, 20)
        ctx.fill()
    # muzzle
    ctx.set_source_rgba(*lighten(rgb(b["muzzle"]), 0.0)[:3], 0.9 if p != "siamese" else 0.0)
    ellipse(ctx, 128, 178, 40, 30)
    ctx.fill()
    ctx.restore()

    # eyes
    iris = rgb(b["iris"])
    for ex in (90, 166):
        ellipse(ctx, ex, 140, 19, 23)
        ctx.set_source_rgba(1, 1, 1, 1)
        ctx.fill()
        ellipse(ctx, ex, 142, 16, 20)
        ctx.set_source(radial(ex, 142, 20, lighten(iris, 0.25), darken(iris, 0.2)))
        ctx.fill()
        ellipse(ctx, ex, 143, 8, 14)
        ctx.set_source_rgba(*rgb("#15121a"))
        ctx.fill()
        ctx.arc(ex - 5, 134, 5.5, 0, 2 * math.pi)
        ctx.set_source_rgba(1, 1, 1, 1)
        ctx.fill()
        ctx.arc(ex + 5, 150, 2.6, 0, 2 * math.pi)
        ctx.fill()

    # nose + mouth
    poly(ctx, [(117, 168), (139, 168), (128, 181)])
    ctx.set_source_rgba(*rgb("#f08a9e"))
    ctx.fill_preserve()
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.set_line_width(4)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.set_line_width(4)
    ctx.set_source_rgba(*OUTLINE)
    ctx.move_to(128, 181)
    ctx.line_to(128, 188)
    ctx.stroke()
    ctx.arc(116, 188, 12, 0, math.pi * 0.85)
    ctx.stroke()
    ctx.new_path()
    ctx.arc(140, 188, 12, math.pi * 0.15, math.pi)
    ctx.stroke()

    # blush + whiskers
    for bx in (62, 194):
        ctx.arc(bx, 176, 15, 0, 2 * math.pi)
        ctx.set_source_rgba(*rgb("#ff8fa3", 0.40))
        ctx.fill()
    wcol = rgb("#ffffff", 0.9) if b["name"] in ("black", "brown", "grey") else rgb("#7a6670", 0.8)
    for dy, ey in ((0, -8), (10, 4), (20, 16)):
        stroke_line(ctx, [(70, 182 + dy), (22, 180 + ey)], 3.2, wcol)
        stroke_line(ctx, [(186, 182 + dy), (234, 180 + ey)], 3.2, wcol)
    ctx.restore()


def tile_bg(ctx, tint, inset=6):
    t = rgb(tint)
    rrect(ctx, inset, inset, S - 2 * inset, S - 2 * inset, 46)
    ctx.set_source(radial(128, 128, 190, lighten(t, 0.45), t, -30, -50))
    ctx.fill_preserve()
    ctx.set_line_width(5)
    ctx.set_source_rgba(*darken(t, 0.25))
    ctx.stroke()


def save(surf, name):
    os.makedirs(OUT, exist_ok=True)
    surf.write_to_png(os.path.join(OUT, name + ".png"))


# ---------- specials / blockers ----------
def draw_yarn(ctx, cx=128, cy=128, r=84):
    base = rgb("#ff5fa2")
    ctx.arc(cx, cy, r, 0, 2 * math.pi)
    ctx.set_source(radial(cx, cy, r * 1.1, lighten(base, 0.45), darken(base, 0.1), -25, -30))
    ctx.fill_preserve()
    ctx.set_line_width(6)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()
    ctx.save()
    ctx.arc(cx, cy, r - 3, 0, 2 * math.pi)
    ctx.clip()
    cols = ["#ffd23f", "#3ec1ff", "#ffffff", "#8be36f", "#b58cff"]
    for i, c in enumerate(cols):
        ctx.set_source_rgba(*rgb(c, 0.9))
        ctx.set_line_width(9)
        ctx.set_line_cap(cairo.LINE_CAP_ROUND)
        off = -60 + i * 34
        ctx.move_to(cx - r, cy + off)
        ctx.curve_to(cx - r * 0.3, cy + off - 60, cx + r * 0.3, cy + off + 60, cx + r, cy + off)
        ctx.stroke()
    ctx.restore()
    # loose thread
    ctx.set_source_rgba(*rgb("#ff5fa2"))
    ctx.set_line_width(8)
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.move_to(cx + r * 0.65, cy + r * 0.7)
    ctx.curve_to(cx + r * 1.0, cy + r * 1.0, cx + r * 0.2, cy + r * 1.25, cx + r * 0.55, cy + r * 1.1)
    ctx.stroke()


def draw_fish(ctx, cx=128, cy=128, s=1.0, body="#4fd0e0"):
    ctx.save()
    ctx.translate(cx, cy)
    ctx.scale(s, s)
    col = rgb(body)
    # tail
    poly(ctx, [(52, 0), (100, -38), (100, 38)])
    ctx.set_source_rgba(*darken(col, 0.1))
    ctx.fill_preserve()
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.set_line_width(6)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()
    # body
    ellipse(ctx, -8, 0, 64, 44)
    ctx.set_source(radial(-8, 0, 70, lighten(col, 0.5), col, -15, -20))
    ctx.fill_preserve()
    ctx.set_line_width(6)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()
    # stripes
    ctx.save()
    ellipse(ctx, -8, 0, 62, 42)
    ctx.clip()
    for x in (-6, 16, 38):
        stroke_line(ctx, [(x, -44), (x - 8, 44)], 7, rgb("#ffffff", 0.55))
    ctx.restore()
    # eye
    ctx.arc(-44, -8, 9, 0, 2 * math.pi)
    ctx.set_source_rgba(1, 1, 1, 1)
    ctx.fill()
    ctx.arc(-42, -8, 5, 0, 2 * math.pi)
    ctx.set_source_rgba(*OUTLINE)
    ctx.fill()
    # fin
    poly(ctx, [(-14, -40), (10, -64), (22, -36)])
    ctx.set_source_rgba(*darken(col, 0.1))
    ctx.fill_preserve()
    ctx.set_line_width(5)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()
    ctx.restore()


def draw_box(ctx):
    base = rgb("#c98f55")
    rrect(ctx, 14, 14, S - 28, S - 28, 22)
    ctx.set_source(radial(128, 128, 190, lighten(base, 0.3), darken(base, 0.1), -30, -40))
    ctx.fill_preserve()
    ctx.set_line_width(7)
    ctx.set_source_rgba(*rgb("#6e4624"))
    ctx.stroke()
    # flap lines
    stroke_line(ctx, [(128, 26), (128, 230)], 5, rgb("#6e4624", 0.8))
    stroke_line(ctx, [(26, 128), (230, 128)], 3.5, rgb("#6e4624", 0.35))
    # tape
    rrect(ctx, 108, 24, 40, 208, 6)
    ctx.set_source_rgba(*rgb("#ead7a8", 0.85))
    ctx.fill()
    # paw print
    ctx.set_source_rgba(*rgb("#6e4624", 0.55))
    ellipse(ctx, 128, 164, 24, 20)
    ctx.fill()
    for (px, py) in ((88, 128), (112, 104), (144, 104), (168, 128)):
        ellipse(ctx, px, py, 10, 13)
        ctx.fill()


def draw_ice(ctx):
    rrect(ctx, 6, 6, S - 12, S - 12, 46)
    g = cairo.LinearGradient(0, 0, S, S)
    g.add_color_stop_rgba(0, 0.85, 0.95, 1.0, 0.75)
    g.add_color_stop_rgba(0.5, 0.60, 0.82, 1.0, 0.55)
    g.add_color_stop_rgba(1, 0.80, 0.93, 1.0, 0.72)
    ctx.set_source(g)
    ctx.fill_preserve()
    ctx.set_line_width(6)
    ctx.set_source_rgba(1, 1, 1, 0.9)
    ctx.stroke()
    for pts in ([(40, 60), (90, 40)], [(30, 100), (60, 88)], [(200, 190), (220, 160)]):
        stroke_line(ctx, pts, 9, (1, 1, 1, 0.8))
    stroke_line(ctx, [(150, 30), (170, 90), (150, 130), (180, 190)], 3, (1, 1, 1, 0.55))


def draw_line_overlay(ctx, vertical=False):
    """Claw scratches across the tile (3 slashes). Horizontal = row clear, vertical = column clear."""
    if vertical:
        ctx.translate(S, 0)
        ctx.rotate(math.pi / 2)
    for y in (92, 128, 164):
        x0, x1, h = 10, S - 10, 11
        for (col, w, grow) in ((OUTLINE, 5, 0), (None, 0, 0)):
            ctx.new_path()
            ctx.move_to(x0, y)
            ctx.curve_to(x0 + 70, y - h * 1.35, x1 - 70, y - h * 1.35, x1, y)
            ctx.curve_to(x1 - 70, y + h * 1.35, x0 + 70, y + h * 1.35, x0, y)
            ctx.close_path()
            if col is not None:
                ctx.set_source_rgba(1, 1, 1, 0.92)
                ctx.fill_preserve()
                ctx.set_line_join(cairo.LINE_JOIN_ROUND)
                ctx.set_line_width(w)
                ctx.set_source_rgba(*col)
                ctx.stroke()
    # tiny sparkles at the ends
    for x in (24, S - 24):
        sparkle(ctx, x, 128, 11, (1, 1, 1, 1))


def sparkle(ctx, cx, cy, r, col=(1, 1, 1, 0.95)):
    ctx.new_path()
    pts = []
    for i in range(8):
        a = i * math.pi / 4
        rr = r if i % 2 == 0 else r * 0.28
        pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr))
    poly(ctx, pts)
    ctx.set_source_rgba(*col)
    ctx.fill()


def draw_laser(ctx):
    """Colour bomb: laser-pointer dot with a rainbow halo (cats chase it)."""
    cx, cy = 128, 134
    glow = cairo.RadialGradient(cx, cy, 4, cx, cy, 112)
    glow.add_color_stop_rgba(0, 1.0, 0.25, 0.25, 0.95)
    glow.add_color_stop_rgba(0.5, 1.0, 0.25, 0.35, 0.35)
    glow.add_color_stop_rgba(1, 1.0, 0.25, 0.35, 0.0)
    ctx.set_source(glow)
    ctx.arc(cx, cy, 112, 0, 2 * math.pi)
    ctx.fill()
    cols = ["#ff4d4d", "#ff9f40", "#ffe14d", "#5ee06f", "#4db8ff", "#a97dff"]
    for i, c in enumerate(cols):
        ctx.set_source_rgba(*rgb(c, 0.95))
        ctx.set_line_width(9)
        ctx.arc(cx, cy, 78 - i * 9, 0, 2 * math.pi)
        ctx.stroke()
    ctx.arc(cx, cy, 22, 0, 2 * math.pi)
    ctx.set_source(radial(cx, cy, 24, (1, 1, 1, 1), rgb("#ff5a6e"), -6, -6))
    ctx.fill()
    sparkle(ctx, 190, 70, 22)
    sparkle(ctx, 66, 196, 14)


def draw_catbomb(ctx, b=None):
    """Area bomb: round bomb with cat ears, slit eyes and a lit fuse."""
    cx, cy, r = 128, 152, 70
    fur = rgb("#3a3552") if b is None else rgb(b["fur"])
    name = b["name"] if b else ""
    ear = fur
    if name == "calico":
        fur, ear = rgb("#f4ede2"), rgb("#e8903a")
    elif name == "siamese":
        fur, ear = rgb("#ecdcc0"), rgb("#6b4a3a")
    iris = rgb("#ffd23f") if b is None else rgb(b["iris"])
    for pts, inner in (([(66, 120), (66, 66), (110, 100)], [(76, 108), (76, 82), (98, 100)]),
                       ([(190, 120), (190, 66), (146, 100)], [(180, 108), (180, 82), (158, 100)])):
        poly(ctx, pts)
        ctx.set_source_rgba(*darken(ear, 0.1))
        ctx.fill_preserve()
        ctx.set_line_join(cairo.LINE_JOIN_ROUND)
        ctx.set_line_width(6)
        ctx.set_source_rgba(*OUTLINE)
        ctx.stroke()
        poly(ctx, inner)
        ctx.set_source_rgba(*rgb("#f08aa0"))
        ctx.fill()
    ctx.arc(cx, cy, r, 0, 2 * math.pi)
    ctx.set_source(radial(cx, cy, r * 1.15, lighten(fur, 0.25), darken(fur, 0.45), -22, -28))
    ctx.fill_preserve()
    if name == "calico":
        ctx.save(); ctx.clip(); ctx.new_path()
        ellipse(ctx, 92, 128, 30, 26); ctx.set_source_rgba(*rgb("#e8903a")); ctx.fill(); ctx.new_path()
        ellipse(ctx, 172, 186, 26, 22); ctx.set_source_rgba(*rgb("#4a4048")); ctx.fill()
        ctx.restore()
        ctx.arc(cx, cy, r, 0, 2 * math.pi)
    elif name == "siamese":
        ctx.save(); ctx.clip(); ctx.new_path()
        ellipse(ctx, cx, 170, 46, 36); ctx.set_source_rgba(*rgb("#7a5846")); ctx.fill()
        ctx.restore()
        ctx.arc(cx, cy, r, 0, 2 * math.pi)
    ctx.set_line_width(6)
    ctx.set_source_rgba(*OUTLINE)
    ctx.stroke()
    # fuse
    ctx.set_line_cap(cairo.LINE_CAP_ROUND)
    ctx.set_source_rgba(*rgb("#d9b77a"))
    ctx.set_line_width(7)
    ctx.move_to(128, 84)
    ctx.curve_to(128, 56, 150, 52, 160, 34)
    ctx.stroke()
    sparkle(ctx, 164, 28, 20, rgb("#ffd23f"))
    sparkle(ctx, 164, 28, 9, (1, 1, 1, 1))
    # face
    for ex in (100, 156):
        ellipse(ctx, ex, 152, 15, 18)
        ctx.set_source_rgba(*iris)
        ctx.fill()
        ellipse(ctx, ex, 153, 4.5, 14)
        ctx.set_source_rgba(*rgb("#15121a"))
        ctx.fill()
        ctx.arc(ex - 4, 146, 3.5, 0, 2 * math.pi)
        ctx.set_source_rgba(1, 1, 1, 1)
        ctx.fill()
    poly(ctx, [(120, 176), (136, 176), (128, 186)])
    ctx.set_source_rgba(*rgb("#f08a9e"))
    ctx.fill()
    ctx.set_source_rgba(1, 1, 1, 0.85)
    ctx.set_line_width(3)
    ctx.arc(120, 192, 9, 0, math.pi * 0.85)
    ctx.stroke()
    ctx.new_path()
    ctx.arc(136, 192, 9, math.pi * 0.15, math.pi)
    ctx.stroke()


def draw_paw(ctx, cx, cy, s, col):
    ctx.set_source_rgba(*col)
    ellipse(ctx, cx, cy + 14 * s, 26 * s, 21 * s)
    ctx.fill()
    for (dx, dy) in ((-34, -14), (-12, -36), (12, -36), (34, -14)):
        ellipse(ctx, cx + dx * s, cy + dy * s, 11 * s, 14 * s)
        ctx.fill()


def draw_mega(ctx):
    """Destroy-all power-up: golden sun-orb with a paw print."""
    cx, cy = 128, 128
    ctx.save()
    ctx.translate(cx, cy)
    for i in range(12):
        a = i * math.pi / 6
        poly(ctx, [(math.cos(a - 0.14) * 54, math.sin(a - 0.14) * 54),
                   (math.cos(a) * 118, math.sin(a) * 118),
                   (math.cos(a + 0.14) * 54, math.sin(a + 0.14) * 54)])
        ctx.set_source_rgba(*rgb("#ffd966", 0.75))
        ctx.fill()
    ctx.restore()
    ctx.arc(cx, cy, 66, 0, 2 * math.pi)
    ctx.set_source(radial(cx, cy, 72, rgb("#fff6b0"), rgb("#f0a020"), -20, -24))
    ctx.fill_preserve()
    ctx.set_line_width(7)
    ctx.set_source_rgba(*rgb("#7a4a10"))
    ctx.stroke()
    draw_paw(ctx, cx, cy + 2, 1.0, rgb("#8a4f12", 0.9))
    sparkle(ctx, 200, 56, 20)
    sparkle(ctx, 56, 70, 14)
    sparkle(ctx, 206, 200, 12)


def draw_treat(ctx):
    """Collectible cat treat: heart biscuit with a paw stamp."""
    ctx.move_to(128, 214)
    ctx.curve_to(36, 152, 20, 90, 68, 60)
    ctx.curve_to(100, 42, 124, 58, 128, 84)
    ctx.curve_to(132, 58, 156, 42, 188, 60)
    ctx.curve_to(236, 90, 220, 152, 128, 214)
    ctx.close_path()
    base = rgb("#e6b06c")
    ctx.set_source(radial(128, 130, 120, lighten(base, 0.35), darken(base, 0.08), -25, -35))
    ctx.fill_preserve()
    ctx.set_line_join(cairo.LINE_JOIN_ROUND)
    ctx.set_line_width(7)
    ctx.set_source_rgba(*rgb("#7a4a22"))
    ctx.stroke()
    draw_paw(ctx, 128, 124, 0.95, rgb("#b97a3a", 0.85))
    for (x, y) in ((70, 96), (188, 100), (112, 176), (150, 182), (92, 140)):
        ctx.arc(x, y, 4, 0, 2 * math.pi)
        ctx.set_source_rgba(*rgb("#a8672e", 0.8))
        ctx.fill()


def draw_scratches(ctx, b, vertical=False):
    """Line-clear special: claw scratches across the tile, tinted by breed, no face."""
    fur = rgb(b["fur"])
    if b["name"] in ("calico", "siamese"):
        fur = rgb("#e8903a") if b["name"] == "calico" else rgb("#8a5a45")
    tile_bg(ctx, b["tile"])
    ctx.save()
    if vertical:
        ctx.translate(S, 0)
        ctx.rotate(math.pi / 2)
    for k, dy in enumerate((-46, 0, 46)):
        x0, x1 = 24, 232
        y0 = 128 + dy - 8
        y1 = 128 + dy + 8
        w = 17
        ctx.move_to(x0, y0)
        ctx.curve_to(x0 + 70, y0 - w, x1 - 70, y1 - w, x1, y1)
        ctx.curve_to(x1 - 70, y1 + w, x0 + 70, y0 + w, x0, y0)
        ctx.close_path()
        g = cairo.LinearGradient(x0, 0, x1, 0)
        g.add_color_stop_rgba(0, *darken(fur, 0.25))
        g.add_color_stop_rgba(0.5, *lighten(fur, 0.15))
        g.add_color_stop_rgba(1, *darken(fur, 0.25))
        ctx.set_source(g)
        ctx.fill_preserve()
        ctx.set_line_join(cairo.LINE_JOIN_ROUND)
        ctx.set_line_width(5)
        ctx.set_source_rgba(*OUTLINE)
        ctx.stroke()
        # glossy highlight along the slash
        ctx.set_line_cap(cairo.LINE_CAP_ROUND)
        ctx.set_line_width(3.5)
        ctx.set_source_rgba(1, 1, 1, 0.55)
        ctx.move_to(x0 + 50, y0 - 3 + (y1 - y0) * 0.2)
        ctx.curve_to(x0 + 90, y0 - 9, x1 - 90, y1 - 9, x1 - 50, y1 - 3 - (y1 - y0) * 0.2)
        ctx.stroke()
    ctx.restore()

def draw_special_tile(ctx, tint, kind):
    tile_bg(ctx, tint)
    if kind == "yarn":
        draw_yarn(ctx)
    elif kind == "fish":
        draw_fish(ctx, 128, 132, 0.95)


def main():
    sprites = []  # (key, label, surface)

    def add(key, label, fn, tile=None, name=None):
        surf, ctx = new_surface()
        if tile:
            tile_bg(ctx, tile)
        fn(ctx)
        save(surf, name or key)
        sprites.append((key, label, surf))

    for i, b in enumerate(BREEDS):
        surf, ctx = new_surface()
        tile_bg(ctx, b["tile"])
        draw_cat(ctx, b, 128, 140, 0.9)
        save(surf, f"cat_{i}_{b['name']}")
        sprites.append((f"cat_{i}", b["name"], surf))

    add("laser", "colour bomb (laser)", draw_laser, "#2a2440", "special_colorbomb_laser")
    add("mega", "destroy all (mega)", draw_mega, "#5b3d12", "special_destroyall_mega")
    add("box", "crate", draw_box, None, "blocker_box")
    add("ice", "ice", draw_ice, None, "blocker_ice")
    add("item_fish", "collect: fish", lambda c: draw_fish(c, 128, 128, 1.0), None, "item_fish")
    add("item_yarn", "collect: yarn", draw_yarn, None, "item_yarn")
    add("item_treat", "collect: cat treat", draw_treat, None, "item_treat")
    for i, b in enumerate(BREEDS):
        add(f"bomb_{i}", f"area bomb: {b['name']}", lambda c, b=b: draw_catbomb(c, b), b["tile"], f"special_areabomb_{i}_{b['name']}")
    for i, b in enumerate(BREEDS):
        add(f"lineh_{i}", f"row clear: {b['name']}", lambda c, b=b: draw_scratches(c, b, False), None, f"special_rowclear_{i}_{b['name']}")
    for i, b in enumerate(BREEDS):
        add(f"linev_{i}", f"column clear: {b['name']}", lambda c, b=b: draw_scratches(c, b, True), None, f"special_colclear_{i}_{b['name']}")

    make_preview(sprites)


def make_preview(sprites):
    from PIL import Image, ImageDraw

    def to_pil(surf):
        return Image.frombuffer("RGBA", (S, S), bytes(surf.get_data()), "raw", "BGRA", 0, 1)

    by = {k: (l, s_) for k, l, s_ in sprites}
    cell = 200
    cols = 6
    order = [k for k, _, _ in sprites]
    rows = (len(order) + cols - 1) // cols
    img = Image.new("RGBA", (cell * cols + 40, cell * rows + 60), (28, 26, 40, 255))
    d = ImageDraw.Draw(img)

    def place(i, im, label):
        x, y = 20 + (i % cols) * cell, 10 + (i // cols) * cell
        img.alpha_composite(im.resize((cell - 10, cell - 10), Image.LANCZOS), (x, y))
        d.text((x + 4, y + cell - 12), label, fill=(220, 220, 230, 255))

    for i, k in enumerate(order):
        place(i, to_pil(by[k][1]), by[k][0])
    img.convert("RGB").save(os.path.join(OUT, "preview.png"))
    print("wrote", OUT)


if __name__ == "__main__":
    main()
