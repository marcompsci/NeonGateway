"""Original vehicle designs for Neon Getaway, built from smooth lofted sections.

Every car body is one closed loft along z (tail to nose). Each section is a ring that runs
from the floor out through the wheel well, up the side (with a little bulge and a crease),
over the shoulder and, where there is a cabin, up the glass to the roof. Keyframe tables
give each design its silhouette; the materials (glass, lights, grille, sills) are picked
from where a quad sits on the body. Wheels are separate turned parts: tyre with sidewall
bulge, multi-spoke rim, brake disc and caliper.

Run: python3 vehicles.py OUTDIR [--preview]
"""
import sys, os
import numpy as np
from scipy.interpolate import PchipInterpolator
from mesh import (Mesh, loft, revolve, box, tube, ellipsoid, write_ngv, render,
                  PAINT, GLASS, TRIM, CHROME, HEAD, TAIL, WELL, TYRE, RIM, DISC, CALIPER, CARBON, SEAT,
                  PLATE, INDICATOR)


def curve(keys):
    z = np.array([k[0] for k in keys], float)
    v = np.array([k[1] for k in keys], float)
    return PchipInterpolator(z, v, extrapolate=True)


class Body:
    """Keyframed silhouette. All tables are (z, value)."""

    def __init__(self, length, wheels, tyre_r, tyre_w, floor, width, belt, cabin, roof_w, glass=None,
                 side_glass=None, bulge=0.04, crease=0.6, arch_gap=0.05, lights=None, sill=0.24,
                 cab_glass=None, nose_round=0.6, tail_round=0.5):
        self.L = length
        self.wheels = wheels            # list of (z, front?) wheel centres
        self.r = tyre_r
        self.tw = tyre_w
        self.floor = curve(floor)
        self.width = curve(width)
        self.belt = curve(belt)
        self.cabin = curve(cabin)       # cabin height above the belt (0 where there's no cabin)
        self.roof_w = curve(roof_w)
        self.glass = glass or []        # z ranges where the top (windshield / rear window) is glass
        self.side_glass = side_glass or []
        self.bulge = bulge
        self.crease = crease            # crease line height, fraction between sill and belt
        self.arch_gap = arch_gap
        self.lights = lights or {}
        self.sill = sill
        self.nose_round = nose_round
        self.tail_round = tail_round

    def arch(self, z):
        h = self.sill
        for wz, _ in self.wheels:
            R = self.r + self.arch_gap
            d = z - wz
            if abs(d) < R * 1.08:
                dd = min(abs(d), R)
                h = max(h, self.r + np.sqrt(max(R * R - dd * dd, 0.0)) * 1.0)
        return h


# Ring layout (half; mirrored). Tags pick materials.
#  0 bottom centre, 1 inner floor edge, 2 well top inner, 3 sill bottom outer,
#  4 lower side, 5 bulge, 6 crease, 7 upper side, 8 shoulder, 9 glass base,
#  10 glass mid, 11 roof edge, 12 roof mid, 13 roof centre
TAGS = ["floor", "well_in", "well_top", "sill", "lower", "bulge", "crease", "upper", "shoulder",
        "glass0", "glass1", "roofedge", "roof", "centre"]


def ring(b: Body, z):
    W = float(b.width(z))
    fl = float(b.floor(z))
    belt = float(b.belt(z))
    cab = max(0.0, float(b.cabin(z)))
    rw = min(float(b.roof_w(z)), W * 0.86)
    arch = b.arch(z)
    low = max(fl + 0.04, min(arch, belt - 0.12))
    inner = W - b.tw - 0.06
    side_span = max(belt - low, 0.05)
    cy = low + side_span * b.crease
    sh = belt + 0.02 + 0.015 * (cab > 0.05)
    pts = [
        (0.0, fl),
        (inner, fl),
        (inner, max(fl, low - 0.02)),
        (W - 0.035, low),
        (W - 0.004, low + side_span * 0.22),
        (W + b.bulge * 0.4, low + side_span * 0.45),
        (W + b.bulge * 0.15, cy),
        (W - 0.02, belt - 0.03),
        (W - 0.08, sh),
    ]
    if cab > 0.02:
        gbase = W - 0.13
        pts += [
            (gbase, sh + 0.02),
            (gbase + (rw - gbase) * 0.55, sh + cab * 0.55),
            (rw + 0.02, belt + cab * 0.93),
            (rw * 0.55, belt + cab * 0.995),
            (0.0, belt + cab),
        ]
    else:
        # Hood / deck: a gentle crown towards the middle.
        crown = 0.035 + 0.02 * (1 if z > 0 else 0)
        w2 = W - 0.13
        pts += [
            (w2, sh + 0.008),
            (w2 * 0.72, sh + crown * 0.55),
            (w2 * 0.45, sh + crown * 0.85),
            (w2 * 0.2, sh + crown * 0.97),
            (0.0, sh + crown),
        ]
    return pts


def ends(b: Body, z):
    """0..1 how close to the nose/tail tip, for rounding the plan view."""
    half = b.L / 2
    return z, half


def body_mesh(b: Body, n=120):
    m = Mesh()
    half = b.L / 2
    # Denser near the ends where the shape turns.
    t = np.linspace(-1, 1, n)
    zs = np.sign(t) * (np.abs(t) ** 0.85) * half
    sections, tags = [], []
    for z in zs:
        pts = ring(b, z)
        # Round the plan view at the tips: pull the sides in on a superellipse.
        u = abs(z) / half
        k = b.nose_round if z > 0 else b.tail_round
        e = 1.0
        if u > 1 - 0.18:
            s = (u - (1 - 0.18)) / 0.18
            e = (1 - s ** (2.4)) ** (0.5 * (1 + k))
            e = max(e, 0.04)
        half_ring = [(x * (e if i > 0 else 1) if True else x, y) for i, (x, y) in enumerate(pts)]
        full = [(-x, y) for x, y in reversed(half_ring[1:])] + [(x, y) for x, y in half_ring]
        # Close the ring through the bottom centre (first == mirror of first).
        sections.append(np.array([[x, y, z] for x, y in full]))
    M = len(sections[0])
    H = (M + 1) // 2  # index of bottom centre in full ring is H-1

    def tag_of(j):
        # Segment j joins point j and j+1 of the full ring; map to half index.
        a, c = j, j + 1
        ha = abs(a - (H - 1))
        hc = abs(c - (H - 1))
        return min(ha, hc), max(ha, hc)

    def mat(i, j):
        z = zs[i] * 0.5 + zs[min(i + 1, len(zs) - 1)] * 0.5
        lo, hi = tag_of(j)
        u = z / half
        cab = float(b.cabin(z)) > 0.02
        if lo <= 1:
            return TRIM if lo == 0 else WELL
        if lo == 2:
            return WELL if b.arch(z) > b.sill + 0.02 else TRIM
        if lo == 3:
            return TRIM
        c = (sections[i][j] + sections[i][j + 1] + sections[min(i + 1, len(zs) - 1)][j]) / 3
        ax = abs(c[0]) / max(float(np.abs(sections[i][:, 0]).max()), 0.05)
        dy = c[1] - float(b.belt(z))
        for name, (z0, z1, a0, a1, y0, y1, mt) in b.lights.items():
            if z0 <= c[2] <= z1 and a0 <= ax <= a1 and y0 <= dy <= y1:
                return mt
        if cab and 9 <= lo <= 12:
            if lo >= 11:
                # roof centre strip or windshield/back glass
                for z0, z1 in b.glass:
                    if z0 <= z <= z1:
                        return GLASS
                return PAINT
            if lo == 9 or lo == 10:
                for z0, z1 in b.side_glass:
                    if z0 <= z <= z1:
                        return GLASS
                for z0, z1 in b.glass:
                    if z0 <= z <= z1 and lo == 10:
                        return GLASS
                return PAINT
        return PAINT

    loft(m, sections, mat, close_start=True, close_end=True)
    return m


# --------------------------------------------------------------------------------------------
# Wheels
# --------------------------------------------------------------------------------------------

def wheel(r, w, rim_frac=0.66, spokes=5, spoke_style="split", disc=True, caliper=True, side=1, dish=0.03):
    """A wheel centred at the origin, axle along x; `side` = +1 for the right (outer face +x)."""
    m = Mesh()
    rr = r * rim_frac
    hw = w / 2
    # Tyre: tread, rounded shoulders, sidewall bulge, bead at the rim.
    prof = []
    for a in np.linspace(-np.pi / 2, np.pi / 2, 9):
        prof.append((r - 0.035 + 0.035 * np.cos(a), hw * 0.86 * np.sin(a) * 1.0))
    tyre = [(rr + 0.01, -hw * 0.78), (rr + (r - rr) * 0.45, -hw * 0.98)] + \
           [(p[0], p[1] * 1.0) for p in prof] + [(rr + (r - rr) * 0.45, hw * 0.98), (rr + 0.01, hw * 0.78)]
    revolve(m, tyre, 40, TYRE, axis="x")
    # Rim barrel and lip.
    barrel = [(rr * 0.98, hw * 0.75), (rr, hw * 0.7), (rr * 0.97, -hw * 0.7), (rr * 0.9, -hw * 0.72)]
    revolve(m, barrel, 32, RIM, axis="x")
    face = side * hw * 0.62
    lip = [(rr * 1.0, side * hw * 0.74), (rr * 0.93, side * hw * 0.66)]
    revolve(m, lip, 32, CHROME if spoke_style == "chrome" else RIM, axis="x")
    # Hub.
    revolve(m, [(rr * 0.2, face - side * dish), (rr * 0.17, face + side * 0.01), (0.0, face + side * 0.012)], 16, RIM, axis="x")
    # Spokes: pairs for "split", single wide for "solid", thin many for "mesh".
    n = spokes
    for k in range(n):
        a0 = 2 * np.pi * k / n
        angs = [a0 - 0.07, a0 + 0.07] if spoke_style == "split" else [a0]
        for a in angs:
            d = np.array([0.0, np.cos(a), np.sin(a)])
            hub = np.array([face - side * dish, 0, 0]) + d * rr * 0.18
            tip = np.array([face - side * 0.005, 0, 0]) + d * rr * 0.93
            tube(m, RIM, hub, tip, 0.024 if spoke_style == "split" else 0.034, segments=6, r2=0.016 if spoke_style == "split" else 0.026)
    if disc:
        revolve(m, [(rr * 0.82, -0.012 + side * hw * 0.3), (rr * 0.82, 0.012 + side * hw * 0.3),
                    (rr * 0.3, 0.012 + side * hw * 0.3), (rr * 0.3, -0.012 + side * hw * 0.3)], 28, DISC, axis="x")
    if caliper:
        # Caliper sits behind the spokes at the rear-top of the disc.
        a = np.radians(120)
        c = np.array([side * hw * 0.3, np.cos(a) * rr * 0.72, -abs(np.sin(a)) * rr * 0.72 * 0 + np.sin(a) * rr * 0.72])
        box(m, CALIPER, c, (0.07, rr * 0.38, rr * 0.38))
    return m


SPLIT = False          # export mode: wheels go to their own files instead of into the body
WHEEL_LOG = []         # the wheel parts placed, in rig order


def place(mesh, part, at, mirror=False):
    if SPLIT:
        WHEEL_LOG.append(part)
        return
    src = part.mirrored_x() if mirror else part
    ox, oy, oz = at
    mesh.merge(src, transform=lambda p: np.array([p[0] + ox, p[1] + oy, p[2] + oz]))


def add_wheels(m, b, track, style, rig, rear_wider=0.0, spokes=5, steer_front=True):
    for wz, front in b.wheels:
        w = b.tw + (0 if front else rear_wider)
        for side in (+1, -1):
            x = side * (track / 2)
            wm = wheel(b.r, w, spokes=spokes, spoke_style=style, side=1)
            place(m, wm, (x, b.r, wz), mirror=(side < 0))
            rig.append((0, (x, b.r, wz), b.r, w, (1 if front else 0) | (2 if side < 0 else 0)))


def mirrors(m, x, y, z):
    for s in (1, -1):
        ellipsoid(m, PAINT, (s * x, y, z), (0.09, 0.055, 0.04), rings=6, segments=10)
        tube(m, TRIM, (s * (x - 0.08), y - 0.03, z + 0.02), (s * (x - 0.01), y - 0.02, z), 0.012, 6)
        box(m, GLASS, (s * (x + 0.005), y, z - 0.035), (0.13, 0.07, 0.004))


def plate(m, z, y, front):
    box(m, PLATE, (0, y, z + (0.004 if front else -0.004)), (0.34, 0.09, 0.01))


def interior(m, b, z_seat, belt_y, wheel_side=-1):
    """Seats, dash and a steering wheel seen through the glass."""
    W = 0.38
    for s in (1, -1):
        box(m, SEAT, (s * W, belt_y - 0.38, z_seat), (0.42, 0.12, 0.48))
        box(m, SEAT, (s * W, belt_y - 0.1, z_seat - 0.24), (0.42, 0.58, 0.1))
    box(m, TRIM, (0, belt_y - 0.05, z_seat + 0.75), (1.3, 0.18, 0.3))
    sw = np.array([wheel_side * W, belt_y - 0.02, z_seat + 0.48])
    revolve(m, [(0.17, -0.012), (0.17, 0.012), (0.15, 0.012), (0.15, -0.012)], 20, TRIM, axis="z", center=tuple(sw))
    return [(1, tuple(sw), 0.17, 0.0, 0), (2, (wheel_side * W, belt_y - 0.3, z_seat), 0.0, 0.0, 0)]


# --------------------------------------------------------------------------------------------
# Designs (all original)
# --------------------------------------------------------------------------------------------

def coupe():
    """"Kestrel GT": a front-engined sports coupé. Long hood, fastback, wide rear haunches."""
    L = 4.52
    r = 0.335
    b = Body(L, [(1.40, True), (-1.20, False)], r, 0.26,
             floor=[(-2.26, 0.34), (-2.0, 0.2), (-1.6, 0.13), (1.8, 0.13), (2.15, 0.17), (2.26, 0.3)],
             width=[(-2.26, 0.72), (-2.0, 0.9), (-1.25, 0.97), (-0.3, 0.93), (0.6, 0.92), (1.35, 0.95), (2.0, 0.86), (2.26, 0.62)],
             belt=[(-2.26, 0.74), (-2.05, 0.86), (-1.6, 0.9), (-0.8, 0.89), (0.4, 0.86), (1.2, 0.79), (1.9, 0.72), (2.2, 0.62), (2.26, 0.5)],
             cabin=[(-2.26, 0), (-1.95, 0.0), (-1.75, 0.03), (-1.2, 0.16), (-0.55, 0.31), (-0.1, 0.34), (0.3, 0.29), (0.75, 0.05), (0.9, 0.0), (2.26, 0)],
             roof_w=[(-2.0, 0.55), (-0.6, 0.6), (0.4, 0.6), (0.9, 0.7)],
             glass=[(-1.55, -0.62), (0.3, 0.86)],
             side_glass=[(-1.05, 0.62)],
             bulge=0.05, crease=0.62, sill=0.26,
             lights={"head": (2.0, 2.4, 0.6, 0.97, -0.09, 0.02, HEAD), "tail": (-2.4, -2.12, 0.4, 0.98, -0.12, 0.04, TAIL),
                     "grille": (2.1, 2.4, 0.0, 0.55, -0.42, -0.14, TRIM), "diffuser": (-2.4, -2.1, 0.0, 0.8, -0.7, -0.45, CARBON)})
    m = body_mesh(b)
    rig = []
    add_wheels(m, b, 1.62, "split", rig, spokes=5)
    mirrors(m, 0.98, 0.93, 0.72)
    plate(m, 2.27, 0.38, True); plate(m, -2.27, 0.5, False)
    rig += interior(m, b, -0.35, 0.88)
    for s in (1, -1):
        tube(m, CHROME, (s * 0.35, 0.3, -2.18), (s * 0.35, 0.3, -2.3), 0.045, 12)
    return m, rig


def supercar():
    """"Razor": mid-engined, wedge nose, cab-forward canopy, rear wing."""
    L = 4.6
    r = 0.345
    b = Body(L, [(1.42, True), (-1.32, False)], r, 0.28,
             floor=[(-2.3, 0.3), (-2.0, 0.16), (-1.6, 0.11), (1.9, 0.11), (2.3, 0.14)],
             width=[(-2.3, 0.82), (-1.9, 0.99), (-1.3, 1.02), (-0.4, 0.96), (0.5, 0.94), (1.4, 0.97), (2.05, 0.9), (2.3, 0.72)],
             belt=[(-2.3, 0.8), (-1.8, 0.86), (-1.1, 0.84), (-0.2, 0.78), (0.6, 0.74), (1.3, 0.66), (2.0, 0.52), (2.3, 0.4)],
             cabin=[(-2.3, 0), (-1.5, 0.0), (-1.2, 0.08), (-0.7, 0.3), (-0.25, 0.37), (0.25, 0.33), (0.85, 0.1), (1.12, 0.0), (2.3, 0)],
             roof_w=[(-1.4, 0.5), (-0.4, 0.56), (0.5, 0.6), (1.1, 0.7)],
             glass=[(0.15, 1.1), (-1.05, -0.7)],
             side_glass=[(-0.75, 0.75)],
             bulge=0.06, crease=0.5, sill=0.2,
             lights={"head": (1.9, 2.4, 0.6, 0.96, -0.05, 0.03, HEAD), "tail": (-2.4, -2.15, 0.2, 0.98, -0.12, 0.03, TAIL),
                     "intake": (-0.95, -0.5, 0.9, 1.2, -0.42, -0.08, CARBON), "splitter": (2.1, 2.4, 0.0, 0.95, -0.5, -0.22, CARBON),
                     "diffuser": (-2.4, -2.1, 0.0, 0.85, -0.75, -0.45, CARBON)})
    m = body_mesh(b)
    rig = []
    add_wheels(m, b, 1.7, "split", rig, rear_wider=0.04, spokes=10)
    mirrors(m, 1.0, 0.86, 0.55)
    plate(m, -2.31, 0.5, False)
    # Rear wing on two uprights.
    for s in (1, -1):
        box(m, CARBON, (s * 0.55, 1.0, -2.0), (0.04, 0.22, 0.14))
    box(m, CARBON, (0, 1.12, -2.05), (1.8, 0.035, 0.32))
    for s in (1, -1):
        box(m, CARBON, (s * 0.9, 1.08, -2.05), (0.02, 0.14, 0.36))
    rig += interior(m, b, -0.15, 0.78)
    for s in (1, -1):
        tube(m, CHROME, (s * 0.12, 0.42, -2.2), (s * 0.12, 0.42, -2.36), 0.05, 12)
    return m, rig


def sedan():
    """"Meridian": a four-door executive saloon with a proper boot and six side windows."""
    L = 4.9
    r = 0.33
    b = Body(L, [(1.48, True), (-1.42, False)], r, 0.23,
             floor=[(-2.45, 0.38), (-2.15, 0.2), (-1.8, 0.15), (2.0, 0.15), (2.45, 0.28)],
             width=[(-2.45, 0.74), (-2.15, 0.89), (-1.4, 0.92), (0.0, 0.92), (1.5, 0.91), (2.2, 0.85), (2.45, 0.66)],
             belt=[(-2.45, 0.86), (-2.2, 0.95), (-1.5, 0.98), (0.0, 0.96), (1.0, 0.92), (1.9, 0.86), (2.3, 0.78), (2.45, 0.62)],
             cabin=[(-2.45, 0), (-1.75, 0.0), (-1.6, 0.04), (-1.15, 0.34), (-0.8, 0.43), (0.3, 0.44), (0.85, 0.27), (1.2, 0.03), (1.3, 0.0), (2.45, 0)],
             roof_w=[(-1.6, 0.6), (-0.5, 0.66), (0.6, 0.66), (1.2, 0.74)],
             glass=[(-1.55, -0.9), (0.55, 1.22)],
             side_glass=[(-1.05, -0.12), (-0.06, 0.85)],
             bulge=0.03, crease=0.68, sill=0.27,
             lights={"head": (2.2, 2.6, 0.6, 0.97, -0.12, 0.0, HEAD), "grille": (2.3, 2.6, 0.0, 0.48, -0.36, -0.05, CHROME),
                     "tail": (-2.6, -2.25, 0.45, 0.98, -0.14, 0.03, TAIL)})
    m = body_mesh(b)
    rig = []
    add_wheels(m, b, 1.58, "solid", rig, spokes=6)
    mirrors(m, 0.96, 1.0, 0.85)
    plate(m, 2.46, 0.42, True); plate(m, -2.46, 0.62, False)
    # Chrome window line and door handles.
    for s in (1, -1):
        box(m, CHROME, (s * 0.88, 1.0, -0.1), (0.01, 0.015, 2.0))
        for z in (0.35, -0.6):
            box(m, CHROME, (s * 0.935, 0.86, z), (0.012, 0.025, 0.14))
    rig += interior(m, b, 0.1, 0.94)
    return m, rig


def pickup():
    """"Haulmark": a full-size crew-cab pickup. Tall square nose, big arches, open bed."""
    L = 5.6
    r = 0.4
    b = Body(L, [(1.9, True), (-1.6, False)], r, 0.29,
             floor=[(-2.8, 0.6), (-2.75, 0.5), (2.6, 0.45), (2.8, 0.6)],
             width=[(-2.8, 0.98), (0.0, 1.0), (2.6, 0.99), (2.8, 0.9)],
             belt=[(-2.8, 1.18), (-2.7, 1.2), (-0.62, 1.2), (-0.55, 1.26), (1.0, 1.26), (2.65, 1.22), (2.8, 1.1)],
             cabin=[(-2.8, 0), (-0.6, 0.0), (-0.56, 0.62), (0.5, 0.64), (0.95, 0.5), (1.18, 0.04), (1.25, 0.0), (2.8, 0)],
             roof_w=[(-0.6, 0.78), (0.5, 0.8), (1.2, 0.84)],
             glass=[(-0.6, -0.53), (0.75, 1.2)],
             side_glass=[(-0.5, 0.25), (0.33, 0.95)],
             bulge=0.02, crease=0.7, sill=0.48, arch_gap=0.07, nose_round=0.0, tail_round=0.0,
             lights={"head": (2.6, 2.9, 0.6, 0.97, -0.2, 0.0, HEAD), "grille": (2.6, 2.9, 0.0, 0.58, -0.5, 0.0, CHROME),
                     "tail": (-2.9, -2.7, 0.82, 1.05, -0.4, -0.02, TAIL)})
    m = body_mesh(b, n=140)
    rig = []
    # Open the bed: a dark liner box sunk into the deck behind the cab.
    box(m, WELL, (0, 1.24, -1.66), (1.72, 0.03, 2.05))
    for s in (1, -1):
        box(m, PAINT, (s * 0.9, 1.3, -1.66), (0.14, 0.1, 2.15))   # bed rails
    box(m, PAINT, (0, 1.3, -2.74), (1.94, 0.12, 0.09))           # tailgate top
    add_wheels(m, b, 1.74, "solid", rig, spokes=6)
    mirrors(m, 1.08, 1.4, 0.9)
    plate(m, 2.81, 0.6, True); plate(m, -2.81, 0.75, False)
    # Chrome bumpers and running boards.
    box(m, CHROME, (0, 0.58, 2.8), (1.96, 0.22, 0.12))
    box(m, CHROME, (0, 0.62, -2.8), (1.96, 0.2, 0.12))
    for s in (1, -1):
        box(m, TRIM, (s * 0.98, 0.45, 0.15), (0.18, 0.05, 2.1))
    rig += interior(m, b, 0.35, 1.24)
    return m, rig


def semi():
    """"Atlas": a conventional semi tractor with a long hood, sleeper cab, stacks and tanks."""
    L = 7.4
    r = 0.52
    b = Body(L, [(2.55, True), (-1.5, False), (-2.85, False)], r, 0.32,
             floor=[(-3.7, 1.1), (-3.6, 1.05), (3.6, 0.95), (3.7, 1.0)],
             width=[(-3.7, 1.18), (0.0, 1.22), (1.6, 1.22), (2.4, 1.18), (3.55, 0.98), (3.7, 0.9)],
             belt=[(-3.7, 1.35), (-1.0, 1.38), (-0.9, 1.9), (0.9, 1.92), (1.2, 1.85), (2.2, 1.78), (3.4, 1.62), (3.7, 1.4)],
             cabin=[(-3.7, 0), (-1.0, 0), (-0.92, 1.55), (0.5, 1.62), (0.9, 1.15), (1.05, 0.0), (3.7, 0)],
             roof_w=[(-0.9, 1.0), (0.6, 1.02), (1.0, 1.05)],
             glass=[(0.6, 1.0)],
             side_glass=[(0.1, 0.85)],
             bulge=0.02, crease=0.55, sill=0.95, arch_gap=0.08, nose_round=0.2, tail_round=0.0,
             lights={"head": (3.3, 3.8, 0.65, 0.97, -0.5, -0.25, HEAD), "grille": (3.4, 3.8, 0.0, 0.6, -0.6, 0.0, CHROME)})
    m = body_mesh(b, n=150)
    rig = []
    # Chassis rails and the fifth wheel behind the cab.
    for s in (1, -1):
        box(m, TRIM, (s * 0.45, 0.95, -2.2), (0.12, 0.28, 3.0))
    revolve(m, [(0.55, 0.0), (0.55, 0.06), (0.0, 0.06)], 24, TRIM, axis="y", center=(0, 1.12, -2.2))
    for side in (1, -1):
        # Fuel tank, step, exhaust stack.
        revolve(m, [(0.0, -0.5), (0.3, -0.5), (0.3, 0.5), (0.0, 0.5)], 20, CHROME, axis="z", center=(side * 0.92, 0.85, 0.25))
        tube(m, CHROME, (side * 1.0, 1.3, -0.95), (side * 1.0, 3.75, -0.95), 0.085, 14)
        box(m, TRIM, (side * 1.06, 0.62, 1.05), (0.28, 0.06, 0.5))
    # Front wheels single, rear duals.
    for wz, front in b.wheels:
        for side in (1, -1):
            if front:
                xs = [side * 1.03]
            else:
                xs = [side * 0.95, side * 0.62]
            for x in xs:
                wm = wheel(r, 0.3, rim_frac=0.6, spokes=10, spoke_style="chrome" if front else "solid", side=1, caliper=False)
                place(m, wm, (x, r, wz), mirror=(side < 0))
                rig.append((0, (x, r, wz), r, 0.3, (1 if front else 0) | (2 if side < 0 else 0)))
    box(m, CHROME, (0, 0.95, 3.7), (2.3, 0.3, 0.2))
    for s in (1, -1):
        ellipsoid(m, TRIM, (s * 1.32, 2.5, 1.0), (0.04, 0.22, 0.1), rings=6, segments=8)
    rig += interior(m, b, 0.1, 1.9)
    return m, rig


def sportbike():
    """"Vexa 1000": a supersport motorcycle. Twin-spar frame, full fairing, single-sided swingarm."""
    m = Mesh()
    r = 0.31
    rig = []
    fz, rz = 0.72, -0.68
    # Wheels (narrow front, fat rear).
    for z, w, front in ((fz, 0.12, True), (rz, 0.19, False)):
        wm = wheel(r, w, rim_frac=0.78, spokes=3, spoke_style="split", side=1, caliper=front)
        place(m, wm, (0, r, z))
        rig.append((0, (0, r, z), r, w, 1 if front else 0))
    # Fairing: a loft from the tank to a pointed nose, narrow and low like a race bike.
    secs = []
    zs = np.linspace(0.12, 0.98, 28)
    for z in zs:
        u = (z - 0.12) / 0.86
        w = 0.05 + 0.13 * np.sin(np.pi * min(1.0, 0.25 + u * 0.8)) ** 0.8
        top = 1.04 + 0.07 * np.sin(np.pi * u * 0.9) - 0.16 * u ** 4
        bot = 0.42 + 0.38 * u ** 1.6
        ring = []
        for a in np.linspace(-np.pi / 2, 3 * np.pi / 2, 17):
            x = w * np.cos(a) * (1.0 if np.sin(a) > -0.2 else 0.8)
            y = (top + bot) / 2 + (top - bot) / 2 * np.sin(a)
            ring.append((x, y, z))
        secs.append(np.array(ring))
    loft(m, secs, lambda i, j: HEAD if (zs[i] > 0.86 and 5 <= j <= 11 and j not in (8,)) else PAINT)
    # Windscreen.
    box(m, GLASS, (0, 1.14, 0.7), (0.22, 0.012, 0.22))
    # Tank and tail.
    ellipsoid(m, PAINT, (0, 0.98, -0.02), (0.17, 0.12, 0.28))
    tail = []
    for z in np.linspace(-0.25, -0.95, 14):
        u = (-z - 0.25) / 0.7
        w = 0.15 * (1 - u) + 0.04
        y0 = 0.92 + 0.22 * u
        ring = [(w * np.cos(a), y0 + 0.08 * np.sin(a) * (1 - 0.4 * u), z) for a in np.linspace(-np.pi / 2, 3 * np.pi / 2, 13)]
        tail.append(np.array(ring))
    loft(m, tail, lambda i, j: TAIL if i >= 12 else PAINT)
    box(m, SEAT, (0, 1.0, -0.33), (0.24, 0.05, 0.38))
    # Frame spars, engine block, exhaust.
    for s in (1, -1):
        tube(m, RIM, (s * 0.15, 1.02, 0.5), (s * 0.15, 0.7, -0.2), 0.035, 8)
    box(m, CARBON, (0, 0.55, 0.12), (0.34, 0.36, 0.42))
    tube(m, CHROME, (0.12, 0.35, 0.2), (0.16, 0.5, -0.75), 0.06, 12, r2=0.05)
    # Forks and bars.
    for s in (1, -1):
        tube(m, CHROME, (s * 0.09, r, fz), (s * 0.09, 1.12, 0.48), 0.028, 8)
        tube(m, TRIM, (s * 0.08, 1.12, 0.46), (s * 0.3, 1.1, 0.4), 0.016, 6)
    # Swingarm.
    tube(m, RIM, (0.12, 0.55, -0.1), (0.12, r, rz), 0.045, 8)
    rig.append((3, (0, 1.11, 0.43), 0.3, 0.0, 0))
    rig.append((2, (0, 1.02, -0.3), 0.0, 0.0, 0))
    return m, rig


DESIGNS = {"kestrel": coupe, "razor": supercar, "meridian": sedan, "haulmark": pickup, "atlas": semi, "vexa": sportbike}

PAINTS = {"kestrel": (0.62, 0.06, 0.1), "razor": (0.95, 0.55, 0.05), "meridian": (0.12, 0.16, 0.24),
          "haulmark": (0.85, 0.85, 0.86), "atlas": (0.1, 0.25, 0.5), "vexa": (0.1, 0.3, 0.8)}


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "out"
    os.makedirs(out, exist_ok=True)
    preview = "--preview" in sys.argv
    only = [a for a in sys.argv[2:] if not a.startswith("--")]
    for name, fn in DESIGNS.items():
        if only and name not in only:
            continue
        global SPLIT
        if preview:
            SPLIT = False
            full, _ = fn()
        SPLIT = True
        WHEEL_LOG.clear()
        m, rig = fn()
        # Each wheel rig point names its wheel mesh in flag bits 2-4; identical wheels share one file.
        uniq, keys = [], []
        wheel_rig = [k for k, r in enumerate(rig) if r[0] == 0]
        for part in WHEEL_LOG:
            key = (len(part.v), round(float(sum(abs(p).sum() for p in part.v[:50])), 3))
            if key not in keys:
                keys.append(key); uniq.append(part)
        for n_, k in enumerate(wheel_rig):
            kind, pos, rad, wid, flags = rig[k]
            key = (len(WHEEL_LOG[n_].v), round(float(sum(abs(p).sum() for p in WHEEL_LOG[n_].v[:50])), 3))
            rig[k] = (kind, pos, rad, wid, flags | (keys.index(key) << 2))
        write_ngv(os.path.join(out, name + ".bytes"), m, rig)
        for w, part in enumerate(uniq):
            write_ngv(os.path.join(out, f"{name}_w{w}.bytes"), part, [])
        print(f"   {len(uniq)} wheel meshes")
        if preview:
            m = full
        tris = sum(len(t) for t in m.tris.values())
        print(f"{name}: {len(m.v)} verts, {tris} tris, {len(rig)} rig points")
        if preview:
            span = {"atlas": 2.0, "haulmark": 1.4, "vexa": 0.5}.get(name, 1.0)
            render(m, os.path.join(out, name + "_34.png"), eye=(4.6 * span, 1.7 * span, 5.2 * span),
                   target=(0, 0.6 * max(span, 1), 0), paint=PAINTS[name])
            render(m, os.path.join(out, name + "_side.png"), eye=(8.5 * span, 0.8 * max(span, 1), 0.0),
                   target=(0, 0.6 * max(span, 1), 0), paint=PAINTS[name])


if __name__ == "__main__":
    main()
