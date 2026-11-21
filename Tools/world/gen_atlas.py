#!/usr/bin/env python3
"""
Texture atlases for the Port Aurora city (Neon Getaway, round 4). Everything is drawn procedurally here (no photos,
no third-party art) and saved as PNGs that Unity imports from Assets/Resources/World:

  facade_albedo.png / facade_detail.png   16 tileable wall modules (Victorian clapboard, stucco, Mission arches,
                                           glass curtain wall, Art Deco, brick loft, concrete, shopfront, garage,
                                           motel door, corrugated metal, roll-up door, board and batten)
  ground_albedo.png / ground_detail.png   16 tileable ground and roof surfaces (asphalt, patched asphalt, sidewalk,
                                           pavers, sand, dry grass, lawn, ice plant, planks, quay concrete, roof
                                           membrane, clay tile, shingles, car-park asphalt, mulch, sound-wall block)

Layout: 4 x 4 cells of 512 px in a 2048 atlas; each cell is a 480 px tileable image with a 16 px wrapped gutter, so
the shader can tile inside a cell (frac) without seams. The C# side (Assets/Game/Render/CityAtlas.cs) holds the cell
sizes in metres; keep them in step with the comments below.

Albedo alpha = paint mask (1 = multiplied by the building's vertex colour). Detail map: R = glass (interior-mapped
windows), G = smoothness (stored sRGB-encoded so it decodes linear), B = shop window (lit at night),
A = 1 for walls / puddle mask for the ground (where water collects when it rains).
"""
import os
import numpy as np
from scipy import ndimage
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets/Resources/World")
N = 480          # cell content
GUT = 16         # gutter
CELL = N + 2 * GUT
SIZE = 4 * CELL
rng_master = np.random.default_rng(4242)


# ---------------------------------------------------------------- helpers
def noise(scale, seed, n=N, aniso=(1.0, 1.0)):
    """Periodic smooth noise in 0..1 (gaussian-filtered white noise, wrapped)."""
    r = np.random.default_rng(seed).random((n, n))
    s = ndimage.gaussian_filter(r, (scale * aniso[0], scale * aniso[1]), mode="wrap")
    s -= s.min()
    s /= max(1e-6, s.max())
    return s


def fbm(seed, scales=(64, 24, 8, 3), weights=(0.5, 0.25, 0.15, 0.1), aniso=(1.0, 1.0)):
    out = np.zeros((N, N))
    for i, (sc, w) in enumerate(zip(scales, weights)):
        out += w * noise(sc, seed * 31 + i, aniso=aniso)
    out -= out.min()
    return out / max(1e-6, out.max())


class Cell:
    def __init__(self):
        self.rgb = np.zeros((N, N, 3))
        self.paint = np.zeros((N, N))
        self.glass = np.zeros((N, N))
        self.smooth = np.full((N, N), 0.2)
        self.shop = np.zeros((N, N))
        self.extra = np.ones((N, N))

    def fill(self, colour, paint=0.0, smooth=0.2, mask=None):
        m = np.ones((N, N), bool) if mask is None else mask
        self.rgb[m] = colour
        self.paint[m] = paint
        self.smooth[m] = smooth
        self.glass[m] = 0

    def shade(self, factor, mask=None):
        if mask is None:
            self.rgb *= factor[..., None] if np.ndim(factor) == 2 else factor
        else:
            f = factor[mask] if np.ndim(factor) == 2 else factor
            self.rgb[mask] *= f[..., None] if np.ndim(f) == 1 else f


def box(y0, y1, x0, x1):
    m = np.zeros((N, N), bool)
    m[max(0, int(y0)):max(0, int(y1)), max(0, int(x0)):max(0, int(x1))] = True
    return m


YY, XX = np.mgrid[0:N, 0:N]


def px(m_per_cell, metres):
    return metres / m_per_cell * N


def glass_pane(c, m, tint=(0.11, 0.14, 0.17), shop=False, reflect_seed=1):
    """Glass: dark with a faint sky gradient (the shader adds reflections and the room behind)."""
    g = 0.85 + 0.25 * (1 - YY / N)
    col = np.array(tint)[None, None, :] * g[..., None]
    c.rgb[m] = col[m]
    c.glass[m] = 1
    c.smooth[m] = 0.92
    c.paint[m] = 0
    if shop:
        c.shop[m] = 1


def frame(c, y0, y1, x0, x1, w, colour, smooth=0.4, paint=0.0):
    """A rectangular frame `w` px wide."""
    for m in (box(y0, y0 + w, x0, x1), box(y1 - w, y1, x0, x1), box(y0, y1, x0, x0 + w), box(y0, y1, x1 - w, x1)):
        c.fill(colour, paint, smooth, m)


def bevel(c, y0, y1, x0, x1, light=1.12, dark=0.78, w=3):
    """Light top/left edge, dark bottom/right: a raised moulding look."""
    c.rgb[box(y0, y0 + w, x0, x1)] *= light
    c.rgb[box(y0, y1, x0, x0 + w)] *= light
    c.rgb[box(y1 - w, y1, x0, x1)] *= dark
    c.rgb[box(y0, y1, x1 - w, x1)] *= dark


def grime(c, seed, amount=0.12):
    n = fbm(seed, (40, 12, 4), (0.6, 0.3, 0.1))
    c.rgb *= (1 - amount + amount * n)[..., None]


def stucco(c, seed, base=0.88, paint=1.0):
    n = fbm(seed, (30, 8, 2.5, 1.2), (0.35, 0.3, 0.2, 0.15))
    v = base * (0.9 + 0.12 * n)
    c.rgb[:] = v[..., None]
    c.paint[:] = paint
    c.smooth[:] = 0.12


# ---------------------------------------------------------------- facade cells
def f_clapboard(window, seed):
    """Victorian siding, 2.4 m x 3.4 m; 24 boards. With a tall double-hung window in white trim."""
    c = Cell()
    board = N // 24
    grain = fbm(seed, (60, 6, 2), (0.4, 0.4, 0.2), aniso=(0.15, 3))
    t = (YY % board) / board
    v = 0.86 * (0.93 + 0.07 * grain) * (0.86 + 0.18 * t)
    v[(YY % board) < 2] *= 0.55          # shadow under each board's lip
    c.rgb[:] = v[..., None]
    c.paint[:] = 1
    c.smooth[:] = 0.22
    if window:
        W, H = 2.4, 3.4
        x0, x1 = N / 2 - px(W, 0.48), N / 2 + px(W, 0.48)
        y0, y1 = px(H, 0.55), px(H, 2.55)
        tw, th = px(W, 0.12), px(H, 0.1)
        white = np.array([0.93, 0.92, 0.88])
        # Hood (an Italianate cap), surround, sill.
        c.fill(white * 0.97, 0, 0.3, box(y0 - th * 2.2, y0 - th * 0.6, x0 - tw * 1.6, x1 + tw * 1.6))
        bevel(c, y0 - th * 2.2, y0 - th * 0.6, x0 - tw * 1.6, x1 + tw * 1.6)
        c.rgb[box(y0 - th * 0.6, y0 - th * 0.35, x0 - tw * 1.2, x1 + tw * 1.2)] *= 0.6
        c.fill(white, 0, 0.3, box(y0 - th * 0.6, y1 + th, x0 - tw, x1 + tw))
        bevel(c, y0 - th * 0.6, y1 + th, x0 - tw, x1 + tw, 1.05, 0.82)
        c.fill(white * 0.95, 0, 0.3, box(y1 + th * 0.6, y1 + th * 1.5, x0 - tw * 1.5, x1 + tw * 1.5))
        c.rgb[box(y1 + th * 1.5, y1 + th * 2.2, x0 - tw * 1.3, x1 + tw * 1.3)] *= 0.55
        # Two sashes.
        glass_pane(c, box(y0, y1, x0, x1))
        sash = np.array([0.9, 0.9, 0.86])
        frame(c, y0, y1, x0, x1, 9, sash, 0.35)
        c.fill(sash, 0, 0.35, box((y0 + y1) / 2 - 6, (y0 + y1) / 2 + 6, x0, x1))
        # The inside of the reveal: a shadow on the top and left.
        c.rgb[box(y0 + 9, y0 + 20, x0 + 9, x1 - 9)] *= 0.55
    grime(c, seed + 7, 0.08)
    return c


def f_stucco_window(seed, arched=False):
    c = Cell()
    stucco(c, seed)
    W, H = (3.6, 3.2) if not arched else (3.6, 3.4)
    if not arched:
        x0, x1 = N / 2 - px(W, 0.8), N / 2 + px(W, 0.8)
        y0, y1 = px(H, 0.8), px(H, 2.3)
        # Recess shadow, then the window in a dark bronze frame.
        c.rgb[box(y0 - 6, y1 + 4, x0 - 6, x1 + 6)] *= 0.72
        glass_pane(c, box(y0, y1, x0, x1))
        bronze = np.array([0.16, 0.13, 0.1])
        frame(c, y0, y1, x0, x1, 7, bronze, 0.5)
        c.fill(bronze, 0, 0.5, box(y0, y1, N / 2 - 4, N / 2 + 4))
        c.fill(bronze, 0, 0.5, box(y0 + (y1 - y0) * 0.62 - 3, y0 + (y1 - y0) * 0.62 + 3, x0, x1))
        c.fill(np.array([0.78, 0.76, 0.72]), 0, 0.2, box(y1, y1 + 12, x0 - 14, x1 + 14))
        c.rgb[box(y1 + 12, y1 + 20, x0 - 10, x1 + 10)] *= 0.6
    else:
        cx = N / 2
        r = px(W, 0.62)
        x0, x1 = cx - r, cx + r
        y_spring = px(H, 1.05)
        y1 = px(H, 2.75)
        arch = ((XX - cx) ** 2 + ((YY - y_spring) * (W / H)) ** 2 < r * r) & (YY < y_spring)
        m = arch | box(y_spring, y1, x0, x1)
        outer = ((XX - cx) ** 2 + ((YY - y_spring) * (W / H)) ** 2 < (r + 12) ** 2) & (YY < y_spring) | box(y_spring, y1 + 6, x0 - 12, x1 + 12)
        c.rgb[outer & ~m] *= 0.7     # the deep reveal
        glass_pane(c, m, (0.1, 0.11, 0.12))
        wood = np.array([0.24, 0.15, 0.09])
        c.fill(wood, 0, 0.35, m & ~box(0, N, x0 + 8, x1 - 8))
        c.fill(wood, 0, 0.35, box(y1 - 8, y1, x0, x1))
        c.fill(wood, 0, 0.35, m & box(0, N, cx - 4, cx + 4))
        c.fill(wood, 0, 0.35, m & box(y_spring - 3, y_spring + 3, x0, x1))
        # A wrought-iron balconette at the foot of the window.
        iron = np.array([0.06, 0.06, 0.06])
        yb0, yb1 = y1 - px(H, 0.55), y1
        c.fill(iron, 0, 0.4, box(yb0, yb0 + 5, x0 - 20, x1 + 20))
        c.fill(iron, 0, 0.4, box(yb1 - 4, yb1, x0 - 20, x1 + 20))
        for bx in np.arange(x0 - 16, x1 + 20, 14):
            c.fill(iron, 0, 0.4, box(yb0, yb1, bx, bx + 3))
    grime(c, seed + 3, 0.07)
    return c


def f_stucco_plain(seed):
    c = Cell()
    stucco(c, seed)
    grime(c, seed + 1, 0.06)
    return c


def f_arcade(seed):
    """A loggia arch, 3.2 x 3.4 m: stucco piers, a shaded arched opening."""
    c = Cell()
    stucco(c, seed)
    W, H = 3.2, 3.4
    cx, r = N / 2, px(W, 1.15)
    ys = px(H, 1.35)
    m = (((XX - cx) ** 2 + ((YY - ys) * (W / H)) ** 2 < r * r) & (YY < ys)) | box(ys, N, cx - r, cx + r)
    shade = 0.12 + 0.1 * (YY / N)
    c.rgb[m] = (np.array([0.5, 0.42, 0.36])[None, :] * shade[m][:, None])
    c.paint[m] = 0
    c.smooth[m] = 0.1
    # A tiled step band and a thin keystone line.
    edge = (((XX - cx) ** 2 + ((YY - ys) * (W / H)) ** 2 < (r + 10) ** 2) & (YY < ys)) & ~m
    c.rgb[edge] *= 0.85
    grime(c, seed + 4, 0.06)
    return c


def f_curtain(seed):
    """Glass curtain wall, 1.5 x 3.8 m: a full-height pane, a spandrel band at the slab, slim mullions."""
    c = Cell()
    W, H = 1.5, 3.8
    glass_pane(c, np.ones((N, N), bool), (0.13, 0.17, 0.2))
    c.paint[:] = 1          # the building's vertex colour tints the glass (blue, green, bronze, silver)
    sp0 = N - px(H, 1.0)
    spandrel = box(sp0, N, 0, N)
    c.rgb[spandrel] = np.array([0.2, 0.22, 0.24])
    c.glass[spandrel] = 0
    c.smooth[spandrel] = 0.85
    c.paint[spandrel] = 0.6
    mull = np.array([0.55, 0.57, 0.6])
    c.fill(mull, 0, 0.7, box(0, N, 0, 7))
    c.fill(mull, 0, 0.7, box(0, N, N - 7, N))
    c.fill(mull, 0, 0.7, box(sp0 - 5, sp0 + 3, 0, N))
    c.fill(mull * 0.9, 0, 0.7, box(N - 6, N, 0, N))
    return c


def f_deco(seed):
    """Art Deco limestone, 2.0 x 3.6 m: fluted piers, a recessed window and an ornamental spandrel."""
    c = Cell()
    W, H = 2.0, 3.6
    stone = fbm(seed, (40, 10, 3), (0.4, 0.35, 0.25))
    c.rgb[:] = (np.array([0.86, 0.81, 0.72])[None, None, :] * (0.92 + 0.1 * stone)[..., None])
    c.paint[:] = 0.35
    c.smooth[:] = 0.18
    pier = px(W, 0.28)
    # Fluting on the piers.
    for x in (np.arange(0, pier, 12)):
        c.rgb[box(0, N, x, x + 3)] *= 0.82
        c.rgb[box(0, N, N - x - 3, N - x)] *= 0.82
    x0, x1 = pier + 8, N - pier - 8
    c.rgb[box(0, N, x0 - 8, x0)] *= 0.6
    y0, y1 = px(H, 0.35), px(H, 2.55)
    glass_pane(c, box(y0, y1, x0, x1), (0.1, 0.12, 0.13))
    metal = np.array([0.2, 0.18, 0.14])
    frame(c, y0, y1, x0, x1, 6, metal, 0.5)
    for k in (1, 2):
        xk = x0 + (x1 - x0) * k / 3
        c.fill(metal, 0, 0.5, box(y0, y1, xk - 3, xk + 3))
    # Spandrel: a chevron panel in dark bronze.
    s0, s1 = y1 + 6, N - 4
    bronze = np.array([0.33, 0.25, 0.15])
    sp = box(s0, s1, x0, x1)
    c.fill(bronze, 0, 0.55, sp)
    zig = (np.abs(((XX - x0) % 40) - 20) + (YY - s0)) % 28 < 6
    c.rgb[sp & zig] *= 1.5
    c.paint[sp] = 0
    return c


def f_brick(seed):
    """Brick loft, 3.0 x 3.8 m: running bond, a tall steel multipane window under a soldier-course arch."""
    c = Cell()
    W, H = 3.0, 3.8
    bh, bw = 12, 40
    row = YY // bh
    off = (row % 2) * (bw // 2)
    bid = (row * 97 + (XX + off) // bw * 13) % 101
    tone = 0.85 + 0.25 * ((bid * 37) % 100) / 100
    base = np.array([0.52, 0.24, 0.17])
    c.rgb[:] = base[None, None, :] * tone[..., None]
    mortar = ((YY % bh) < 2) | (((XX + off) % bw) < 2)
    c.rgb[mortar] = np.array([0.62, 0.58, 0.52])
    c.paint[:] = 0.25
    c.smooth[:] = 0.1
    grime(c, seed, 0.18)
    x0, x1 = N / 2 - px(W, 0.9), N / 2 + px(W, 0.9)
    y0, y1 = px(H, 0.75), px(H, 3.2)
    # Segmental arch of soldier bricks.
    arch = box(y0 - 26, y0, x0 - 6, x1 + 6)
    c.rgb[arch] = base * 0.9
    for xb in np.arange(x0 - 6, x1 + 6, 14):
        c.rgb[box(y0 - 26, y0, xb, xb + 2)] = np.array([0.6, 0.56, 0.5])
    glass_pane(c, box(y0, y1, x0, x1), (0.11, 0.13, 0.14))
    steel = np.array([0.12, 0.12, 0.12])
    frame(c, y0, y1, x0, x1, 6, steel, 0.4)
    for k in range(1, 4):
        xx = x0 + (x1 - x0) * k / 4
        c.fill(steel, 0, 0.4, box(y0, y1, xx - 2, xx + 2))
    for k in range(1, 5):
        yy = y0 + (y1 - y0) * k / 5
        c.fill(steel, 0, 0.4, box(yy - 2, yy + 2, x0, x1))
    c.fill(np.array([0.7, 0.67, 0.6]), 0, 0.2, box(y1, y1 + 12, x0 - 10, x1 + 10))
    return c


def f_concrete(seed):
    """Precast concrete with a ribbon window, 3.0 x 3.2 m."""
    c = Cell()
    W, H = 3.0, 3.2
    n = fbm(seed, (50, 12, 3), (0.4, 0.35, 0.25))
    c.rgb[:] = (np.array([0.66, 0.65, 0.62])[None, None, :] * (0.9 + 0.12 * n)[..., None])
    c.paint[:] = 0.3
    c.smooth[:] = 0.12
    c.rgb[box(0, N, 0, 3)] *= 0.7
    y0, y1 = px(H, 0.9), px(H, 2.35)
    glass_pane(c, box(y0, y1, 0, N), (0.1, 0.12, 0.14))
    alu = np.array([0.5, 0.52, 0.54])
    c.fill(alu, 0, 0.6, box(y0, y0 + 6, 0, N))
    c.fill(alu, 0, 0.6, box(y1 - 6, y1, 0, N))
    c.fill(alu, 0, 0.6, box(y0, y1, 0, 5))
    c.fill(alu, 0, 0.6, box(y0, y1, N / 2 - 3, N / 2 + 3))
    c.rgb[box(y1, y1 + 14, 0, N)] *= 0.8
    grime(c, seed + 9, 0.12)
    return c


def f_shopfront(seed):
    """Storefront, 5 x 4.5 m: bulkhead, big lit glass with a door, transom, a dark fascia for the sign."""
    c = Cell()
    W, H = 5.0, 4.5
    c.fill(np.array([0.14, 0.14, 0.15]), 0.5, 0.35)
    gy0, gy1 = px(H, 0.95), px(H, 4.0)
    glass_pane(c, box(gy0, gy1, 0, N), (0.12, 0.13, 0.14), shop=True)
    alu = np.array([0.62, 0.63, 0.64])
    c.fill(alu, 0, 0.7, box(gy0, gy1, 0, 6))
    c.fill(alu, 0, 0.7, box(gy0, gy0 + 7, 0, N))
    c.fill(alu, 0, 0.7, box(gy1 - 7, gy1, 0, N))
    tr = px(H, 1.4)
    c.fill(alu, 0, 0.7, box(tr - 4, tr + 4, 0, N))
    # Door on the right third.
    dx0, dx1 = N * 0.66, N * 0.66 + px(W, 1.0)
    c.fill(alu, 0, 0.7, box(tr, gy1, dx0, dx0 + 8))
    c.fill(alu, 0, 0.7, box(tr, gy1, dx1 - 8, dx1))
    c.fill(alu * 1.1, 0, 0.8, box((tr + gy1) / 2, (tr + gy1) / 2 + 6, dx0 + 8, dx1 - 8))
    c.fill(alu, 0, 0.7, box(tr, gy1, N * 0.33 - 3, N * 0.33 + 3))
    # Bulkhead tile.
    bulk = box(gy1, N, 0, N)
    c.fill(np.array([0.3, 0.28, 0.26]), 0.6, 0.4, bulk)
    c.rgb[bulk & ((XX % 24) < 2)] *= 0.7
    return c


def f_garage(seed):
    """Edwardian street level, 6 x 3 m: a panelled garage door and the front door, in painted siding."""
    c = Cell()
    stucco(c, seed, 0.86)
    W, H = 6.0, 3.0
    gx0, gx1 = px(W, 0.4), px(W, 3.0)
    gy0 = px(H, 0.65)
    door = np.array([0.9, 0.89, 0.85])
    c.fill(door, 0, 0.3, box(gy0, N, gx0, gx1))
    for k in range(1, 4):
        y = gy0 + (N - gy0) * k / 4
        c.rgb[box(y - 2, y + 2, gx0, gx1)] *= 0.7
    for k in range(1, 4):
        x = gx0 + (gx1 - gx0) * k / 4
        c.rgb[box(gy0, N, x - 1, x + 1)] *= 0.85
    c.rgb[box(gy0, gy0 + 6, gx0, gx1)] *= 0.6
    # Front door: dark wood with a glass light, white casing.
    fx0, fx1 = px(W, 4.1), px(W, 5.1)
    fy0 = px(H, 0.45)
    c.fill(np.array([0.92, 0.91, 0.87]), 0, 0.3, box(fy0 - 10, N, fx0 - 10, fx1 + 10))
    c.fill(np.array([0.2, 0.12, 0.08]), 0, 0.4, box(fy0, N, fx0, fx1))
    glass_pane(c, box(fy0 + 12, fy0 + (N - fy0) * 0.45, fx0 + 12, fx1 - 12), (0.14, 0.13, 0.11))
    c.shop[box(fy0 + 12, fy0 + (N - fy0) * 0.45, fx0 + 12, fx1 - 12)] = 1   # a porch light glow behind it
    return c


def f_motel(seed):
    """Motel room, 4 x 3 m: stucco, a turquoise door with a number plate, a curtained window, an AC unit."""
    c = Cell()
    stucco(c, seed, 0.9)
    W, H = 4.0, 3.0
    dx0, dx1 = px(W, 0.4), px(W, 1.35)
    dy0 = px(H, 0.75)
    c.fill(np.array([0.92, 0.9, 0.86]), 0, 0.3, box(dy0 - 8, N, dx0 - 8, dx1 + 8))
    c.fill(np.array([0.1, 0.55, 0.55]), 0, 0.45, box(dy0, N, dx0, dx1))
    c.fill(np.array([0.85, 0.7, 0.3]), 0, 0.7, box(dy0 + 40, dy0 + 58, (dx0 + dx1) / 2 - 18, (dx0 + dx1) / 2 + 18))
    wx0, wx1 = px(W, 1.9), px(W, 3.6)
    wy0, wy1 = px(H, 0.8), px(H, 1.85)
    glass_pane(c, box(wy0, wy1, wx0, wx1), (0.16, 0.13, 0.1))
    # Curtains half drawn (they glow warm at night like a lit room).
    curt = box(wy0 + 6, wy1 - 6, wx0 + 6, wx0 + (wx1 - wx0) * 0.35) | box(wy0 + 6, wy1 - 6, wx1 - (wx1 - wx0) * 0.3, wx1 - 6)
    c.rgb[curt] = np.array([0.55, 0.38, 0.22]) * (0.85 + 0.15 * np.sin(XX[curt] * 0.6))[:, None]
    frame(c, wy0, wy1, wx0, wx1, 6, np.array([0.8, 0.8, 0.78]), 0.4)
    ay0 = wy1 + 18
    c.fill(np.array([0.72, 0.72, 0.7]), 0, 0.3, box(ay0, ay0 + px(H, 0.45), wx0 + 30, wx0 + 30 + px(W, 0.7)))
    for y in range(int(ay0 + 6), int(ay0 + px(H, 0.45) - 4), 6):
        c.rgb[box(y, y + 2, wx0 + 36, wx0 + 24 + px(W, 0.7))] *= 0.55
    grime(c, seed + 2, 0.08)
    return c


def f_corrugated(seed):
    c = Cell()
    s = 0.82 + 0.18 * np.sin(XX / N * 2 * np.pi * 24)
    rust = fbm(seed, (30, 8), (0.7, 0.3), aniso=(3, 0.4))
    c.rgb[:] = (s * 0.82)[..., None]
    c.paint[:] = 1
    c.smooth[:] = 0.35
    streak = rust > 0.62
    c.rgb[streak] = c.rgb[streak] * np.array([0.75, 0.55, 0.4])
    c.paint[streak] = 0.4
    return c


def f_rollup(seed):
    c = Cell()
    W, H = 4.0, 4.0
    n = fbm(seed, (40, 10), (0.6, 0.4))
    c.rgb[:] = (np.array([0.62, 0.6, 0.57])[None, None, :] * (0.9 + 0.12 * n)[..., None])
    c.paint[:] = 0.2
    c.smooth[:] = 0.12
    x0, x1 = px(W, 0.45), px(W, 3.55)
    y0 = px(H, 0.6)
    d = box(y0, N, x0, x1)
    slat = 0.8 + 0.2 * ((YY % 14) > 3)
    c.rgb[d] = (np.array([0.7, 0.71, 0.72])[None, :] * slat[d][:, None])
    c.paint[d] = 0.6
    c.smooth[d] = 0.4
    c.rgb[box(y0 - 18, y0, x0 - 10, x1 + 10)] = np.array([0.35, 0.36, 0.37])
    c.rgb[box(y0, N, x0 - 10, x0)] *= 0.6
    c.rgb[box(y0, N, x1, x1 + 10)] *= 0.6
    return c


def f_board(seed):
    c = Cell()
    W = 3.0
    grain = fbm(seed, (50, 6, 2), (0.4, 0.4, 0.2), aniso=(3, 0.15))
    c.rgb[:] = (0.8 * (0.85 + 0.2 * grain))[..., None]
    plank = N // 10
    c.rgb[(XX % plank) < 3] *= 0.6
    batt = (XX % plank) > plank - 10
    c.rgb[batt] *= 1.08
    c.rgb[batt & ((XX % plank) > plank - 3)] *= 0.7
    c.paint[:] = 0.8
    c.smooth[:] = 0.1
    grime(c, seed, 0.15)
    return c


# ---------------------------------------------------------------- ground cells
def g_asphalt(seed, patched=False, lot=False):
    c = Cell()
    agg = noise(0.7, seed) * 0.5 + noise(1.6, seed + 1) * 0.5
    big = fbm(seed + 2, (90, 30), (0.6, 0.4))
    base = 0.2 if not lot else 0.27
    v = base * (0.82 + 0.28 * agg) * (0.9 + 0.18 * big)
    speck = np.random.default_rng(seed + 3).random((N, N)) > 0.992
    v[speck] += 0.12
    c.rgb[:] = np.stack([v, v, v * 1.03], -1)
    c.smooth[:] = 0.22
    puddle = fbm(seed + 4, (70, 25), (0.7, 0.3))
    c.extra[:] = np.clip((puddle - 0.62) * 6, 0, 1)
    if patched or lot:
        r = np.random.default_rng(seed + 5)
        for _ in range(3 if patched else 1):
            # Patches: soft-edged rectangles of newer (darker) or older (greyer) asphalt.
            y, x = r.integers(0, N, 2)
            h, w = r.integers(70, 170, 2)
            dy = np.minimum((YY - y) % N, (y + h - YY) % N)
            dx = np.minimum((XX - x) % N, (x + w - XX) % N)
            inside = (((YY - y) % N) < h) & (((XX - x) % N) < w)
            edge = np.clip(np.minimum(dy, dx) / 6.0, 0, 1) * inside
            f = 0.8 if r.random() < 0.6 else 1.15
            c.rgb *= (1 + (f - 1) * edge)[..., None]
        # Crack sealer: thin wandering lines ("tar snakes"), a little glossy.
        for _ in range(4 if patched else 1):
            y, x = r.integers(0, N, 2)
            ang = r.random() * 2 * np.pi
            for t in range(420):
                ang += r.normal(0, 0.1)
                y = (y + np.sin(ang) * 1.3) % N
                x = (x + np.cos(ang) * 1.3) % N
                yi, xi = int(y), int(x)
                c.rgb[yi:yi + 2, xi:xi + 2] *= 0.55
                c.smooth[yi:yi + 2, xi:xi + 2] = 0.45
        # Oil drips: soft dark blots, a touch shinier.
        for _ in range(5 if lot else 2):
            y, x = r.integers(40, N - 40, 2)
            rr = r.integers(14, 32)
            d2 = ((YY - y) ** 2 + ((XX - x) * 0.7) ** 2) / (rr * rr)
            blot = np.clip(1 - d2, 0, 1) * (0.6 + 0.4 * noise(4, seed + 9 + int(x)))
            c.rgb *= (1 - 0.35 * blot)[..., None]
            c.smooth = np.maximum(c.smooth, 0.22 + 0.3 * blot)
    return c


def g_sidewalk(seed):
    """Concrete sidewalk, 3 m: scored 1.5 m squares, a broom finish, faint stains."""
    c = Cell()
    n = fbm(seed, (60, 14, 2), (0.5, 0.3, 0.2))
    broom = noise(1.0, seed + 1, aniso=(0.3, 8))
    v = 0.62 * (0.9 + 0.12 * n) * (0.96 + 0.05 * broom)
    c.rgb[:] = np.stack([v, v * 0.98, v * 0.94], -1)
    joint = ((YY % (N // 2)) < 3) | ((XX % (N // 2)) < 3)
    c.rgb[joint] *= 0.55
    stain = fbm(seed + 3, (25, 6), (0.7, 0.3)) > 0.78
    c.rgb[stain] *= 0.85
    c.smooth[:] = 0.15
    c.extra[:] = 0.15
    return c


def g_pavers(seed):
    c = Cell()
    s = 24
    u = (XX + YY) // s
    w = (XX - YY) // s
    k = (u + w) % 2
    tone = 0.85 + 0.2 * ((u * 31 + w * 17) % 7) / 7
    base = np.array([0.66, 0.42, 0.3])
    c.rgb[:] = base[None, None, :] * tone[..., None]
    joint = (((XX + YY) % s) < 2) | (((XX - YY) % s) < 2)
    c.rgb[joint] = np.array([0.5, 0.47, 0.43])
    grime(c, seed, 0.1)
    c.smooth[:] = 0.2
    c.extra[:] = 0.2
    return c


def g_sand(seed):
    c = Cell()
    ripple = np.sin(2 * np.pi * (13 * XX / N + 4 * YY / N) + 3.0 * noise(30, seed))
    n = fbm(seed + 1, (50, 10, 1.5), (0.4, 0.3, 0.3))
    v = 0.92 + 0.05 * ripple + 0.1 * (n - 0.5)
    c.rgb[:] = np.stack([0.86 * v, 0.76 * v, 0.6 * v], -1)
    grit = np.random.default_rng(seed).random((N, N)) > 0.97
    c.rgb[grit] *= 0.8
    c.smooth[:] = 0.05
    c.extra[:] = 0
    return c


def g_drygrass(seed):
    c = Cell()
    blades = noise(0.8, seed, aniso=(3, 0.6))
    clumps = fbm(seed + 1, (40, 12), (0.6, 0.4))
    v = 0.75 + 0.35 * blades * clumps
    gold = np.array([0.78, 0.62, 0.34])
    c.rgb[:] = gold[None, None, :] * v[..., None]
    green = np.clip((fbm(seed + 2, (40, 12), (0.7, 0.3)) - 0.55) * 2.5, 0, 1)
    c.rgb *= (1 - green[..., None] * (1 - np.array([0.8, 0.9, 0.7])[None, None, :]))
    c.smooth[:] = 0.05
    c.extra[:] = 0
    return c


def g_lawn(seed):
    c = Cell()
    blades = noise(0.7, seed, aniso=(2, 0.6))
    clumps = fbm(seed + 1, (50, 10), (0.6, 0.4))
    stripes = 0.96 + 0.06 * (((XX // (N // 4)) % 2) * 2 - 1)
    v = (0.7 + 0.4 * blades * clumps) * stripes
    c.rgb[:] = np.array([0.24, 0.42, 0.14])[None, None, :] * v[..., None]
    c.smooth[:] = 0.12
    c.extra[:] = 0.1
    return c


def g_iceplant(seed):
    c = Cell()
    leaves = noise(1.6, seed)
    clumps = fbm(seed + 1, (16, 5), (0.6, 0.4))
    v = 0.6 + 0.5 * leaves
    c.rgb[:] = np.array([0.28, 0.44, 0.22])[None, None, :] * v[..., None]
    red = clumps < 0.3
    c.rgb[red] = c.rgb[red] * np.array([1.5, 0.75, 0.6])
    flowers = (noise(1.2, seed + 3) > 0.83) & (clumps > 0.45)
    c.rgb[flowers] = np.array([0.85, 0.22, 0.55])
    c.smooth[:] = 0.3
    c.extra[:] = 0
    return c


def g_planks(seed):
    """Boardwalk / pier deck, 3 m: planks along u with gaps and nails."""
    c = Cell()
    plank = N // 12
    grain = fbm(seed, (60, 5, 1.5), (0.4, 0.4, 0.2), aniso=(0.12, 4))
    pid = YY // plank
    tone = 0.82 + 0.3 * ((pid * 53) % 11) / 11
    v = (0.85 + 0.2 * grain) * tone
    c.rgb[:] = np.array([0.52, 0.42, 0.32])[None, None, :] * v[..., None]
    gap = (YY % plank) < 3
    c.rgb[gap] = 0.06
    ends = ((XX + pid * 97) % (N // 2)) < 3
    c.rgb[ends] *= 0.4
    weather = fbm(seed + 2, (30,), (1,)) > 0.6
    c.rgb[weather] = c.rgb[weather] * 0.8 + 0.08
    c.smooth[:] = 0.12
    c.extra[:] = 0.05
    return c


def g_quay(seed):
    c = Cell()
    n = fbm(seed, (60, 15, 3), (0.5, 0.3, 0.2))
    v = 0.48 * (0.88 + 0.2 * n)
    c.rgb[:] = np.stack([v, v, v * 0.98], -1)
    joint = ((YY % (N // 2)) < 3) | ((XX % (N // 3)) < 3)
    c.rgb[joint] *= 0.6
    rust = fbm(seed + 3, (40, 8), (0.7, 0.3)) > 0.72
    c.rgb[rust] = c.rgb[rust] * np.array([1.05, 0.85, 0.7])
    c.smooth[:] = 0.15
    c.extra[:] = np.clip((fbm(seed + 4, (60,), (1,)) - 0.6) * 5, 0, 1)
    return c


def g_roof_membrane(seed):
    c = Cell()
    n = fbm(seed, (50, 10, 1.2), (0.4, 0.3, 0.3))
    v = 0.55 * (0.85 + 0.25 * n)
    c.rgb[:] = np.stack([v, v * 0.99, v * 0.96], -1)
    seam = (XX % (N // 4)) < 3
    c.rgb[seam] *= 0.8
    c.paint[:] = 0.3
    c.smooth[:] = 0.2
    c.extra[:] = 0.3
    return c


def g_clay(seed):
    """Barrel clay tiles, 2 m: rows of half-round terracotta with shadowed overlaps."""
    c = Cell()
    cols, rows = 8, 6
    cw, rh = N // cols, N // rows
    off = ((YY // rh) % 2) * (cw // 2)
    u = ((XX + off) % cw) / cw
    v = (YY % rh) / rh
    bulge = np.sin(u * np.pi)
    shade = 0.55 + 0.5 * bulge * (0.75 + 0.25 * v)
    shade[v < 0.12] *= 0.55
    tid = ((XX + off) // cw * 13 + (YY // rh) * 7) % 9
    tone = 0.85 + 0.25 * tid / 9
    base = np.array([0.72, 0.33, 0.2])
    c.rgb[:] = base[None, None, :] * (shade * tone)[..., None]
    c.paint[:] = 0.35
    c.smooth[:] = 0.3
    grime(c, seed, 0.12)
    c.extra[:] = 0
    return c


def g_shingle(seed):
    c = Cell()
    rows, rh = 12, N // 12
    off = ((YY // rh) * 37) % 60
    tab = ((XX + off) % 60) < 2
    v = 0.4 + 0.1 * noise(0.8, seed) + 0.05 * ((YY // rh) % 2)
    v = np.where((YY % rh) < 3, v * 0.5, v)
    v = np.where(tab, v * 0.6, v)
    c.rgb[:] = np.stack([v, v * 0.97, v * 0.95], -1)
    c.paint[:] = 0.5
    c.smooth[:] = 0.15
    c.extra[:] = 0
    return c


def g_mulch(seed):
    c = Cell()
    n = noise(1.4, seed)
    v = 0.6 + 0.6 * n
    c.rgb[:] = np.array([0.3, 0.2, 0.13])[None, None, :] * v[..., None]
    leaf = noise(2.0, seed + 1) > 0.78
    c.rgb[leaf] = np.array([0.35, 0.38, 0.2])
    c.smooth[:] = 0.08
    c.extra[:] = 0.3
    return c


def g_block(seed):
    """Split-face concrete block (sound walls, retaining walls), 4 m."""
    c = Cell()
    bh, bw = N // 10, N // 5
    off = ((YY // bh) % 2) * (bw // 2)
    n = noise(1.2, seed) * 0.6 + fbm(seed + 1, (20,), (1,)) * 0.4
    v = 0.6 * (0.85 + 0.25 * n)
    c.rgb[:] = np.stack([v, v * 0.97, v * 0.92], -1)
    joint = ((YY % bh) < 3) | (((XX + off) % bw) < 3)
    c.rgb[joint] *= 0.65
    c.paint[:] = 0.3
    c.smooth[:] = 0.08
    return c


# ---------------------------------------------------------------- assemble
def save_atlas(cells, name):
    alb = np.zeros((SIZE, SIZE, 4))
    det = np.zeros((SIZE, SIZE, 4))
    for i, c in enumerate(cells):
        cx, cy = i % 4, i // 4
        a = np.concatenate([np.clip(c.rgb, 0, 1), c.paint[..., None]], -1)
        d = np.stack([c.glass, np.clip(c.smooth, 0, 1) ** (1 / 2.2), c.shop, c.extra], -1)
        # Wrap the tileable image into the gutter.
        a = np.pad(a, ((GUT, GUT), (GUT, GUT), (0, 0)), mode="wrap")
        d = np.pad(d, ((GUT, GUT), (GUT, GUT), (0, 0)), mode="wrap")
        y0, x0 = cy * CELL, cx * CELL
        alb[y0:y0 + CELL, x0:x0 + CELL] = a
        det[y0:y0 + CELL, x0:x0 + CELL] = d
    os.makedirs(OUT, exist_ok=True)
    Image.fromarray((alb * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, f"{name}_albedo.png"), optimize=True)
    Image.fromarray((det * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, f"{name}_detail.png"), optimize=True)
    # A flat preview (albedo × a mid paint) for review.
    prev = alb[..., :3] * (1 - alb[..., 3:] * 0.35)
    Image.fromarray((prev * 255).astype(np.uint8), "RGB").resize((1024, 1024)).save(os.path.join(ROOT, f"Tools/world/{name}_preview.png"))


facade = [
    f_clapboard(True, 1), f_clapboard(False, 2), f_stucco_window(3), f_stucco_window(4, arched=True),
    f_stucco_plain(5), f_arcade(6), f_curtain(7), f_deco(8),
    f_brick(9), f_concrete(10), f_shopfront(11), f_garage(12),
    f_motel(13), f_corrugated(14), f_rollup(15), f_board(16),
]
ground = [
    g_asphalt(21), g_asphalt(22, patched=True), g_sidewalk(23), g_pavers(24),
    g_sand(25), g_drygrass(26), g_lawn(27), g_iceplant(28),
    g_planks(29), g_quay(30), g_roof_membrane(31), g_clay(32),
    g_shingle(33), g_asphalt(34, lot=True), g_mulch(35), g_block(36),
]
save_atlas(facade, "facade")
save_atlas(ground, "ground")
print("atlases written to", OUT)
