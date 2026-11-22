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
from mesh import (Mesh, loft, revolve, box, obox, rot, tube, polyline, ellipsoid, write_ngv, render, signed_volume,
                  PAINT, GLASS, TRIM, CHROME, HEAD, TAIL, WELL, TYRE, RIM, DISC, CALIPER, CARBON, SEAT,
                  PLATE, INDICATOR, DASH, GAUGE, STITCH, LIVERY, DRL, REVERSE, IND_R, SIGN, LIVERY2, MIRROR)


def curve(keys):
    z = np.array([k[0] for k in keys], float)
    v = np.array([k[1] for k in keys], float)
    return PchipInterpolator(z, v, extrapolate=True)


class Body:
    """Keyframed silhouette. All tables are (z, value)."""

    def __init__(self, length, wheels, tyre_r, tyre_w, floor, width, belt, cabin, roof_w, glass=None,
                 side_glass=None, bulge=0.04, crease=0.6, arch_gap=0.05, lights=None, sill=0.24,
                 cab_glass=None, nose_round=0.6, tail_round=0.5, roof_cap=0.86, glass_inset=0.13, end_frac=0.18,
                 paint_slot=PAINT, tub=None, tub_depth=0.45):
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
        self.roof_cap = roof_cap          # the roof is at most this fraction of the body's half width
        self.glass_inset = glass_inset    # how far the side glass sits in from the body side (tumblehome)
        self.end_frac = end_frac          # how much of each half length rounds off in plan view
        self.paint_slot = paint_slot      # PAINT, or LIVERY for fixed-colour fleet vehicles (taxi, bus)
        self.tub = tub                    # (z0, z1): an open cockpit (convertibles) instead of a deck there
        self.tub_depth = tub_depth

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
    rw = min(float(b.roof_w(z)), W * b.roof_cap)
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
    in_tub = b.tub is not None and b.tub[0] <= z <= b.tub[1]
    if in_tub and cab <= 0.02:
        # Open cockpit: over the padded rim and down inside to the floor of the tub.
        d = b.tub_depth
        pts += [
            (W - 0.13, sh + 0.004),
            (W - 0.16, sh - 0.03),
            (W - 0.18, sh - d),
            ((W - 0.18) * 0.5, sh - d - 0.01),
            (0.0, sh - d - 0.01),
        ]
    elif cab > 0.02:
        gbase = W - b.glass_inset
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


def plan_scale(b: Body, z):
    """How much the plan view pulls the sides in near the nose and tail tips."""
    half = b.L / 2
    u = abs(z) / half
    k = b.nose_round if z > 0 else b.tail_round
    f = b.end_frac
    if u > 1 - f:
        s = (u - (1 - f)) / f
        return max((1 - min(s, 1.0) ** 2.4) ** (0.5 * (1 + k)), 0.04)
    return 1.0


def half_section(b: Body, z):
    e = plan_scale(b, z)
    return [(x * (e if i > 0 else 1), y) for i, (x, y) in enumerate(ring(b, z))]


def outer_x(b: Body, z, y):
    """The body's outer half width at height y in the section at z (sill up to the shoulder)."""
    pts = half_section(b, z)[3:9]
    ys = np.array([p[1] for p in pts]); xs = np.array([p[0] for p in pts])
    o = np.argsort(ys)
    return float(np.interp(y, ys[o], xs[o]))


def nose_z(b: Body, x, y, front=True):
    """Where the body's skin is at (|x|, y) on the nose (front) or the tail: searched in from the tip."""
    half = b.L / 2
    zs = np.linspace(half, half - 1.6, 400) if front else np.linspace(-half, -half + 1.6, 400)
    for z in zs:
        if outer_x(b, z, y) >= abs(x):
            return float(z)
    return float(zs[-1])


def skin_yaw(b: Body, x, y, front=True):
    """Plan-view angle (degrees about y) of the outward normal of the nose/tail skin at (x, y)."""
    d = 0.03
    za, zc = nose_z(b, abs(x) - d, y, front), nose_z(b, abs(x) + d, y, front)
    dzdx = (zc - za) / (2 * d)
    n = np.array([-dzdx if front else dzdx, 1.0 if front else -1.0])
    ang = np.degrees(np.arctan2(n[0], n[1]))
    return ang if x >= 0 else -ang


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
        e = plan_scale(b, z)
        half_ring = [(x * (e if i > 0 else 1), y) for i, (x, y) in enumerate(pts)]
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
        m_ = mat0(i, j)
        return b.paint_slot if m_ == PAINT else m_

    def mat0(i, j):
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
        if b.tub is not None and b.tub[0] <= z <= b.tub[1] and not cab and lo >= 9:
            return TRIM if lo == 9 else DASH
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

def wheel(r, w, rim_frac=0.66, spokes=5, spoke_style="split", disc=True, caliper=True, side=1, dish=0.03, whitewall=False):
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
    if whitewall:
        # A white band on the outer sidewall (the classic cruiser).
        ww = [(rr + (r - rr) * 0.28, side * hw * 0.9), (rr + (r - rr) * 0.75, side * hw * 0.97),
              (rr + (r - rr) * 0.75, side * hw * 0.99), (rr + (r - rr) * 0.28, side * hw * 0.92)]
        revolve(m, ww if side > 0 else list(reversed(ww)), 40, PLATE, axis="x")
    if spoke_style == "aero":
        # Flat aero cover over the face with five shallow vents (the EV).
        revolve(m, [(0.0, face - side * 0.004), (rr * 0.95, face - side * 0.012), (rr * 0.95, face + side * 0.002), (0.0, face + side * 0.008)][::(1 if side > 0 else -1)], 32, RIM, axis="x")
        for k in range(5):
            a = 2 * np.pi * k / 5
            d = np.array([0.0, np.cos(a), np.sin(a)])
            obox(m, TRIM, np.array([face + side * 0.004, 0, 0]) + d * rr * 0.62, (0.006, rr * 0.16, rr * 0.34), rx=-np.degrees(a))
        spokes = 0
    if spoke_style == "steel":
        # A pressed steel disc with hand holes and a chrome hub (bus, tow truck).
        revolve(m, [(0.0, face - side * 0.05), (rr * 0.96, face - side * 0.02), (rr * 0.96, face), (0.0, face - side * 0.03)][::(1 if side > 0 else -1)], 32, RIM, axis="x")
        for k in range(8):
            a = 2 * np.pi * (k + 0.5) / 8
            d = np.array([0.0, np.cos(a), np.sin(a)])
            tube(m, WELL, np.array([face - side * 0.02, 0, 0]) + d * rr * 0.6, np.array([face + side * 0.004, 0, 0]) + d * rr * 0.6, rr * 0.11, 8)
        revolve(m, [(0.0, face - side * 0.01), (rr * 0.32, face - side * 0.01), (rr * 0.25, face + side * 0.05), (0.0, face + side * 0.06)][::(1 if side > 0 else -1)], 16, CHROME, axis="x")
        spokes = 0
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


def roof_y(b, z):
    return float(b.belt(z)) + max(0.0, float(b.cabin(z)))


def seat(m, x, cush_y, z, w=0.48, back_h=0.62, stitch=True, bench=False, recline=-12, top=None):
    """A bucket seat (cushion, bolsters, backrest, headrest) or a bench, with contrast stitching.
    `top` caps the height (under a low roof the backrest shortens and the headrest merges into it)."""
    R = rot(recline, 0, 0)
    head = not bench
    if top is not None:
        avail = top - cush_y - 0.04
        if avail - 0.17 >= 0.42:
            back_h = min(back_h, avail - 0.17)
        else:
            back_h = min(back_h, avail)
            head = False
    obox(m, SEAT, (x, cush_y, z), (w, 0.11, 0.5), rx=-5)
    back = np.array([x, cush_y + back_h * 0.5 + 0.02, z - 0.27])
    obox(m, SEAT, back, (w, back_h, 0.11), rx=recline)
    if not bench:
        for s in (-1, 1):
            obox(m, SEAT, (x + s * (w * 0.5 - 0.03), cush_y + 0.05, z), (0.07, 0.15, 0.48), rx=-5)
            obox(m, SEAT, back + R @ np.array([s * (w * 0.5 - 0.03), -0.02, 0.05]), (0.07, back_h * 0.85, 0.16), rx=recline)
        if head:
            obox(m, SEAT, back + R @ np.array([0, back_h * 0.5 + 0.11, -0.02]), (0.26, 0.17, 0.1), rx=recline)
    if stitch:
        # Two seams down the centre panel of the cushion and the backrest.
        for s in (-1, 1):
            obox(m, STITCH, (x + s * w * 0.2, cush_y + 0.058, z), (0.008, 0.004, 0.44), rx=-5)
            obox(m, STITCH, back + R @ np.array([s * w * 0.2, 0.0, 0.058]), (0.008, back_h * 0.86, 0.004), rx=recline)
        obox(m, STITCH, (x, cush_y + 0.058, z + 0.08), (w * 0.4, 0.004, 0.008), rx=-5)


def gauge(m, c, r):
    """A round dial facing the driver (-z): an emissive face and a chrome bezel."""
    revolve(m, [(0.0, -0.004), (r, -0.004), (r, 0.0), (0.0, 0.0)], 24, GAUGE, axis="z", center=tuple(c))
    revolve(m, [(r, -0.007), (r * 1.13, -0.007), (r * 1.13, 0.003), (r, 0.003), (r, -0.007)], 24, CHROME, axis="z", center=tuple(c))


def steering_wheel(m, sw, R=0.17, spokes=3):
    """Rim (a torus), hub and spokes, in the x-y plane facing the driver; all TRIM so the game can cut it out and turn it."""
    k = 0.017
    prof = [(R + k * np.cos(t), k * np.sin(t)) for t in np.linspace(0, 2 * np.pi, 11)]
    revolve(m, prof, 28, TRIM, axis="z", center=tuple(sw))
    revolve(m, [(0.0, -0.03), (0.055, -0.03), (0.05, 0.012), (0.0, 0.016)], 14, TRIM, axis="z", center=tuple(sw))
    angs = [0.0, np.pi, 1.5 * np.pi] if spokes == 3 else [0.0, np.pi]
    for a in angs:
        d = np.array([np.cos(a), np.sin(a), 0.0])
        tube(m, TRIM, np.asarray(sw) + d * 0.045, np.asarray(sw) + d * (R - 0.008) + np.array([0, 0, 0.004]), 0.011, 6)


def cockpit(m, b, z_seat, z_dash, belt_y, rear=None, wheel_x=0.38, wheel_r=0.17, stitch=True, dash_slot=DASH,
            seat_x=0.38, bench=False, screen=True, console=True):
    """The interior (round 5): dashboard with an instrument cluster (speedometer and rev counter, emissive faces;
    the game adds the needles), centre screen and console, bucket seats with stitching (and a rear bench), a
    rear-view mirror and a carpet. Left-hand drive: the generator's +x is the car's left once mirrored.
    Returns the rig: steering wheel, seat, eye (for the cockpit camera), speedometer and rev counter."""
    cw = outer_x(b, z_seat, belt_y - 0.05) - 0.1
    floor = float(b.floor(z_seat))
    sw = np.array([wheel_x, belt_y - 0.02, z_seat + 0.48])
    # Carpet over the floor pan.
    z_back = (rear if rear is not None else z_seat) - 0.55
    box(m, DASH, (0, floor + 0.07, (z_back + z_dash) / 2), (2 * cw, 0.04, z_dash - z_back))
    # Dashboard: the main body under the windshield, a sloped lower fascia, a padded top.
    dz = z_dash
    obox(m, dash_slot, (0, belt_y - 0.02, dz), (2 * cw, 0.17, 0.42))
    obox(m, dash_slot, (0, belt_y - 0.22, dz - 0.14), (2 * cw - 0.04, 0.26, 0.12), rx=22)
    obox(m, dash_slot, (0, belt_y + 0.07, dz + 0.02), (2 * cw - 0.06, 0.03, 0.36), rx=-6)
    # Instrument cluster set into the dash face straight ahead of the driver, under its hood.
    zc = dz - 0.21
    obox(m, DASH, (wheel_x, belt_y + 0.04, zc + 0.03), (0.4, 0.16, 0.06))
    obox(m, dash_slot, (wheel_x, belt_y + 0.13, zc + 0.03), (0.42, 0.035, 0.17), rx=-8)
    gr = 0.05
    speedo = np.array([wheel_x - 0.088, belt_y + 0.045, zc - 0.003])
    tacho = np.array([wheel_x + 0.088, belt_y + 0.045, zc - 0.003])
    gauge(m, speedo, gr)
    gauge(m, tacho, gr)
    # Air vents (chrome slats) at both ends and in the middle.
    for x in (cw - 0.12, -(cw - 0.12), 0.09, -0.09):
        for k in range(3):
            obox(m, CHROME, (x, belt_y - 0.04 + k * 0.022, dz - 0.215), (0.12, 0.006, 0.01))
    if screen:
        obox(m, GAUGE, (0, belt_y + 0.02, dz - 0.2), (0.26, 0.15, 0.012), rx=-14)
        obox(m, TRIM, (0, belt_y + 0.02, dz - 0.194), (0.28, 0.17, 0.008), rx=-14)
    if console:
        obox(m, DASH, (0, floor + 0.22, z_seat + 0.15), (0.24, 0.26, 1.0))
        obox(m, DASH, (0, floor + 0.38, z_seat - 0.12), (0.22, 0.06, 0.34))     # armrest
        ellipsoid(m, CHROME, (0, floor + 0.4, z_seat + 0.35), (0.025, 0.04, 0.03), rings=6, segments=8)
        obox(m, TRIM, (0, floor + 0.36, z_seat + 0.35), (0.09, 0.01, 0.14))
    # Seats.
    cush = belt_y - 0.38
    def top_at(z):
        t = roof_y(b, z)
        return t if t > belt_y + 0.2 else None
    if bench:
        seat(m, 0, cush, z_seat, w=2 * cw - 0.1, back_h=0.5, stitch=stitch, bench=True, recline=-10, top=top_at(z_seat - 0.4))
    else:
        for sx in (seat_x, -seat_x):
            seat(m, sx, cush, z_seat, stitch=stitch, top=top_at(z_seat - 0.4))
    if rear is not None:
        seat(m, 0, cush + 0.02, rear, w=2 * cw - 0.12, back_h=0.56, stitch=stitch, bench=True, recline=-14, top=top_at(rear - 0.4))
    steering_wheel(m, sw, R=wheel_r)
    # Steering column from the hub into the dash (outside the wheel's cut radius at its far end).
    tube(m, DASH, sw + np.array([0, -0.01, 0.03]), sw + np.array([0, -0.06, 0.3]), 0.035, 8)
    # Rear-view mirror at the top of the windshield.
    zm = dz - 0.05
    ytop = roof_y(b, zm)
    if ytop > belt_y + 0.2:
        tube(m, TRIM, (0, ytop - 0.01, zm + 0.02), (0, ytop - 0.07, zm - 0.02), 0.008, 6)
        obox(m, TRIM, (0, ytop - 0.1, zm - 0.03), (0.25, 0.065, 0.025))
        obox(m, MIRROR, (0, ytop - 0.1, zm - 0.044), (0.23, 0.05, 0.004))
    eye_z = z_seat - 0.12
    eye_y = min(belt_y - 0.3 + 0.66, (roof_y(b, eye_z) - 0.1) if roof_y(b, eye_z) > belt_y + 0.2 else 9.0)
    return [(1, tuple(sw), wheel_r, 0.0, 0), (2, (seat_x if wheel_x > 0 else -seat_x, belt_y - 0.3, z_seat), 0.0, 0.0, 0),
            (4, (wheel_x, eye_y, eye_z), 0.0, 0.0, 0), (5, tuple(speedo), gr, 0.0, 0), (6, tuple(tacho), gr, 0.0, 0)]


def inner_shell(m, b, z0, z1, y0=0.0, thick=0.015):
    """Copies the body's skin inside the cabin (z0..z1, above y0) facing inward in DASH: door cards, pillars,
    headliner and floor seen from the seats and through the glass (the body is single-sided). Call it before
    anything else is added to the mesh."""
    P = m.arrays()
    N = m.normals()           # the generator's raw normals point into the body
    out = Mesh()
    remap = {}
    skip = {GLASS, HEAD, TAIL, DRL, REVERSE, INDICATOR, IND_R, SIGN}
    for mt, ts in list(m.tris.items()):
        if mt in skip:
            continue
        for a, bb, c in ts:
            cen = (P[a] + P[bb] + P[c]) / 3
            if not (z0 <= cen[2] <= z1 and cen[1] > y0):
                continue
            ids = []
            for v in (a, bb, c):
                if v not in remap:
                    remap[v] = out.add_vertex(P[v] + N[v] * thick)
                ids.append(remap[v])
            out.tri(DASH, ids[0], ids[2], ids[1])
    m.merge(out)


def lens(m, at, yaw, r, mat=HEAD, back=CHROME, depth=0.035):
    """A projector lamp: a chrome reflector cup and a domed lens, facing along +z turned by `yaw` degrees."""
    tmp = Mesh()
    revolve(tmp, [(0.0, -depth), (r * 1.35, -depth), (r * 1.35, 0.0), (r * 1.08, 0.004), (0.0, 0.004)], 20, back, axis="z")
    revolve(tmp, [(0.0, 0.003), (r, 0.003), (r * 0.85, 0.012), (0.0, 0.016)], 20, mat, axis="z")
    R = rot(0, yaw, 0)
    c = np.asarray(at, float)
    m.merge(tmp, transform=lambda p: R @ p + c)


def strip(m, b, xs, y, mat, front=True, r=0.0065, proud=0.005):
    """A thin light strip following the nose (or tail) skin at height y across xs."""
    pts = []
    for x in xs:
        z = nose_z(b, x, y, front)
        pts.append((x, y, z + (proud if front else -proud)))
    polyline(m, mat, pts, r, 6)


def lamp(m, b, x, y, size, mat, front=True, proud=0.008):
    """A small rectangular lamp on the skin (indicator, reverse light, fog lamp)."""
    z = nose_z(b, x, y, front)
    obox(m, mat, (x, y, z + (proud if front else -proud)), size, ry=skin_yaw(b, x, y, front) * 0.6)


def light_kit(m, b, head_y, head_xs, lens_r=0.042, drl=None, ind_front=None, tail_y=None, rev_x=None, ind_rear=None,
              chmsl=None, tail_bar=None, round_tails=None):
    """Round 5 lights: projector headlamps, LED daytime strips, indicators (left in INDICATOR, right in IND_R),
    reverse lamps, a centre high brake light; mirrored to both sides."""
    for s in (1, -1):
        for x in head_xs:
            z = nose_z(b, x, head_y, True)
            lens(m, (s * x, head_y, z - 0.004), skin_yaw(b, s * x, head_y, True) * 0.7, lens_r)
        if drl == "bar":
            pass
        elif drl is not None:
            x0, x1, dy = drl
            strip(m, b, [s * x for x in np.linspace(x0, x1, 7)], head_y + dy, DRL)
        if ind_front is not None:
            x, y = ind_front
            lamp(m, b, s * x, y, (0.14, 0.045, 0.02), INDICATOR if s > 0 else IND_R, True)
        if tail_y is not None:
            if rev_x is not None:
                lamp(m, b, s * rev_x, tail_y, (0.09, 0.035, 0.02), REVERSE, False)
            if ind_rear is not None:
                x, y = ind_rear
                lamp(m, b, s * x, y, (0.14, 0.045, 0.02), INDICATOR if s > 0 else IND_R, False)
        if round_tails is not None:
            for x, y, r in round_tails:
                z = nose_z(b, x, y, False)
                lens(m, (s * x, y, z + 0.004), 180 + skin_yaw(b, s * x, y, False) * 0.7, r, mat=TAIL, back=CHROME)
    if drl == "bar":
        W = float(b.width(b.L / 2 - 0.25))
        strip(m, b, list(np.linspace(-W * 0.82, W * 0.82, 15)), head_y + 0.05, DRL, r=0.008)
    if tail_bar is not None:
        x1, y = tail_bar
        strip(m, b, list(np.linspace(-x1, x1, 15)), y, TAIL, front=False, r=0.012)
    if chmsl is not None:
        z, y, w = chmsl
        obox(m, TAIL, (0, y, z), (w, 0.03, 0.03))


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
    inner_shell(m, b, -1.25, 0.75, 0.3)
    rig = []
    add_wheels(m, b, 1.62, "split", rig, spokes=5)
    mirrors(m, 0.98, 0.93, 0.72)
    plate(m, 2.27, 0.38, True); plate(m, -2.27, 0.5, False)
    rig += cockpit(m, b, -0.35, 0.42, 0.88, rear=None)
    light_kit(m, b, 0.6, [0.58, 0.72], lens_r=0.036, ind_front=(0.8, 0.55),
              tail_y=0.74, rev_x=0.5, ind_rear=(0.74, 0.69), chmsl=(-0.62, roof_y(b, -0.62) - 0.03, 0.3))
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
    inner_shell(m, b, -0.9, 0.9, 0.25)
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
    rig += cockpit(m, b, -0.15, 0.55, 0.78, screen=False)
    light_kit(m, b, 0.5, [0.62, 0.74], lens_r=0.032, drl=(0.6, 0.8, -0.035), ind_front=(0.84, 0.44),
              tail_y=0.78, rev_x=0.35, ind_rear=(0.8, 0.74))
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
    inner_shell(m, b, -1.6, 1.0, 0.3)
    rig = []
    add_wheels(m, b, 1.58, "solid", rig, spokes=6)
    mirrors(m, 0.96, 1.0, 0.85)
    plate(m, 2.46, 0.42, True); plate(m, -2.46, 0.62, False)
    # Chrome window line and door handles.
    for s in (1, -1):
        box(m, CHROME, (s * 0.88, 1.0, -0.1), (0.01, 0.015, 2.0))
        for z in (0.35, -0.6):
            box(m, CHROME, (s * 0.935, 0.86, z), (0.012, 0.025, 0.14))
    rig += cockpit(m, b, 0.1, 0.92, 0.94, rear=-0.85)
    light_kit(m, b, 0.82, [0.6, 0.74], lens_r=0.04, ind_front=(0.82, 0.72),
              tail_y=0.86, rev_x=0.52, ind_rear=(0.8, 0.8), chmsl=(-1.5, roof_y(b, -1.5) + 0.02, 0.34))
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
    inner_shell(m, b, -0.58, 1.2, 0.55)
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
    rig += cockpit(m, b, 0.35, 1.1, 1.24, rear=-0.25)
    light_kit(m, b, 1.08, [0.62, 0.78], lens_r=0.05, ind_front=(0.86, 0.92),
              tail_y=1.0, rev_x=0.88, ind_rear=(0.93, 1.12), chmsl=(-0.62, 1.9, 0.4))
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
    inner_shell(m, b, -0.95, 1.0, 1.1)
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
    rig += cockpit(m, b, 0.1, 0.85, 1.9, wheel_r=0.22)
    light_kit(m, b, 1.33, [0.75, 0.92], lens_r=0.06, ind_front=(1.0, 1.15))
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


# --------------------------------------------------------------------------------------------
# Round 5 designs (all original, unbranded)
# --------------------------------------------------------------------------------------------

def hatchback():
    """"Pipit": a compact city hatchback. Short nose, tall glasshouse, near-vertical tailgate."""
    L = 4.05
    r = 0.31
    b = Body(L, [(1.3, True), (-1.22, False)], r, 0.21,
             floor=[(-2.025, 0.36), (-1.8, 0.2), (-1.5, 0.15), (1.6, 0.15), (1.9, 0.22), (2.025, 0.34)],
             width=[(-2.025, 0.76), (-1.78, 0.86), (-1.2, 0.88), (0.0, 0.87), (1.2, 0.87), (1.75, 0.82), (2.025, 0.66)],
             belt=[(-2.025, 0.84), (-1.85, 0.94), (-1.2, 0.96), (0.0, 0.93), (0.9, 0.88), (1.6, 0.8), (1.95, 0.7), (2.025, 0.58)],
             cabin=[(-2.025, 0), (-1.99, 0.0), (-1.93, 0.36), (-1.78, 0.52), (-1.3, 0.57), (0.0, 0.58), (0.4, 0.53), (0.95, 0.12), (1.1, 0.0), (2.025, 0)],
             roof_w=[(-1.9, 0.62), (-0.5, 0.66), (0.5, 0.66), (1.1, 0.74)],
             glass=[(-1.95, -1.45), (0.45, 1.08)],
             side_glass=[(-1.62, -0.2), (-0.08, 0.86)],
             bulge=0.035, crease=0.62, sill=0.25, nose_round=0.5, tail_round=0.12, end_frac=0.14,
             lights={"head": (1.72, 2.1, 0.55, 0.97, -0.1, 0.02, HEAD), "tail": (-2.1, -1.88, 0.6, 0.99, -0.05, 0.26, TAIL),
                     "grille": (1.86, 2.1, 0.0, 0.5, -0.42, -0.14, TRIM), "bumper": (-2.1, -1.9, 0.0, 0.99, -0.62, -0.42, TRIM)})
    m = body_mesh(b)
    inner_shell(m, b, -1.75, 0.95, 0.3)
    rig = []
    add_wheels(m, b, 1.5, "solid", rig, spokes=5)
    mirrors(m, 0.9, 1.0, 0.82)
    plate(m, 2.03, 0.36, True); plate(m, -2.03, 0.62, False)
    rig += cockpit(m, b, -0.05, 0.82, 0.93, rear=-0.95, wheel_x=0.36, seat_x=0.36)
    light_kit(m, b, 0.74, [0.62], lens_r=0.045, drl=(0.52, 0.8, -0.05), ind_front=(0.78, 0.56),
              tail_y=0.98, rev_x=0.74, ind_rear=(0.78, 1.08), chmsl=(-1.96, roof_y(b, -1.96) - 0.04, 0.3))
    # Roof spoiler over the tailgate.
    obox(m, b.paint_slot, (0, roof_y(b, -1.9) - 0.01, -1.94), (1.1, 0.03, 0.14), rx=8)
    return m, rig


def suv():
    """"Bastion": a full-size three-row SUV. Upright and square, tall glasshouse, roof rails, skid plates."""
    L = 5.15
    r = 0.40
    b = Body(L, [(1.63, True), (-1.5, False)], r, 0.28,
             floor=[(-2.575, 0.56), (-2.3, 0.38), (-1.9, 0.3), (2.0, 0.3), (2.35, 0.42), (2.575, 0.56)],
             width=[(-2.575, 0.9), (-2.3, 0.99), (-1.5, 1.0), (0.0, 0.99), (1.5, 1.0), (2.3, 0.97), (2.575, 0.86)],
             belt=[(-2.575, 1.12), (-2.4, 1.2), (-1.5, 1.22), (0.0, 1.2), (1.0, 1.16), (2.0, 1.08), (2.45, 1.02), (2.575, 0.9)],
             cabin=[(-2.575, 0), (-2.52, 0.0), (-2.45, 0.56), (-2.2, 0.66), (0.0, 0.68), (0.6, 0.62), (1.15, 0.08), (1.25, 0.0), (2.575, 0)],
             roof_w=[(-2.4, 0.84), (0.0, 0.86), (1.2, 0.9)],
             glass=[(-2.5, -2.25), (0.65, 1.22)],
             side_glass=[(-2.22, -1.5), (-1.4, -0.32), (-0.22, 0.95)],
             bulge=0.03, crease=0.6, sill=0.46, arch_gap=0.06, nose_round=0.25, tail_round=0.08, end_frac=0.1, roof_cap=0.9,
             glass_inset=0.11,
             lights={"head": (2.25, 2.7, 0.55, 0.97, -0.13, 0.0, HEAD), "tail": (-2.7, -2.45, 0.72, 1.02, -0.12, 0.3, TAIL),
                     "grille": (2.35, 2.7, 0.0, 0.55, -0.46, -0.06, TRIM), "skid": (2.3, 2.7, 0.0, 0.7, -0.86, -0.6, CHROME),
                     "cladding": (-2.7, 2.7, 0.9, 1.2, -1.2, -0.55, TRIM), "bumper": (-2.7, -2.5, 0.0, 0.99, -0.85, -0.55, TRIM)})
    m = body_mesh(b, n=130)
    inner_shell(m, b, -2.35, 1.2, 0.5)
    rig = []
    add_wheels(m, b, 1.7, "split", rig, spokes=6)
    mirrors(m, 1.04, 1.3, 0.95)
    plate(m, 2.58, 0.6, True); plate(m, -2.58, 0.95, False)
    rig += cockpit(m, b, 0.15, 1.02, 1.2, rear=-0.85, wheel_r=0.18)
    seat(m, 0, 1.2 - 0.36, -1.85, w=1.5, back_h=0.5, bench=True, recline=-12, top=roof_y(b, -2.2))   # third row
    light_kit(m, b, 0.97, [0.6, 0.76], lens_r=0.045, drl=(0.52, 0.9, 0.05), ind_front=(0.88, 0.9),
              tail_y=1.3, rev_x=0.82, ind_rear=(0.9, 1.22), chmsl=(-2.48, roof_y(b, -2.48) - 0.02, 0.4))
    # Roof rails on four legs.
    for s_ in (1, -1):
        x = s_ * 0.7
        pts = [(x, roof_y(b, z) + 0.07, z) for z in np.linspace(-2.15, 0.35, 8)]
        polyline(m, TRIM, pts, 0.018, 8)
        for z in (-2.1, -0.9, 0.3):
            tube(m, TRIM, (x, roof_y(b, z) - 0.01, z), (x, roof_y(b, z) + 0.07, z), 0.02, 6)
    # Side steps.
    for s_ in (1, -1):
        obox(m, CHROME, (s_ * 0.98, 0.42, 0.05), (0.16, 0.04, 2.0))
    # Spare-wheel-free tailgate handle bar.
    obox(m, CHROME, (0, 1.25, -2.585), (0.6, 0.04, 0.02))
    return m, rig


def taxi():
    """"Metrocab": the Port Aurora city taxi. A four-door saloon in marigold livery with a teal stripe, a lit
    roof sign and a partition-free cabin."""
    k = 4.8 / 4.9
    def Z(t): return [(z * k, v) for z, v in t]
    r = 0.33
    b = Body(4.8, [(1.45, True), (-1.4, False)], r, 0.23,
             floor=Z([(-2.45, 0.38), (-2.15, 0.2), (-1.8, 0.15), (2.0, 0.15), (2.45, 0.28)]),
             width=Z([(-2.45, 0.74), (-2.15, 0.89), (-1.4, 0.92), (0.0, 0.92), (1.5, 0.91), (2.2, 0.85), (2.45, 0.66)]),
             belt=Z([(-2.45, 0.86), (-2.2, 0.95), (-1.5, 0.98), (0.0, 0.96), (1.0, 0.92), (1.9, 0.86), (2.3, 0.78), (2.45, 0.62)]),
             cabin=Z([(-2.45, 0), (-1.75, 0.0), (-1.6, 0.04), (-1.15, 0.36), (-0.8, 0.46), (0.3, 0.47), (0.85, 0.29), (1.2, 0.03), (1.3, 0.0), (2.45, 0)]),
             roof_w=Z([(-1.6, 0.62), (-0.5, 0.68), (0.6, 0.68), (1.2, 0.76)]),
             glass=Z([(-1.55, -0.9), (0.55, 1.22)]),
             side_glass=Z([(-1.05, -0.12), (-0.06, 0.85)]),
             bulge=0.03, crease=0.66, sill=0.27, paint_slot=LIVERY,
             lights={"head": (2.15, 2.6, 0.6, 0.97, -0.12, 0.0, HEAD), "grille": (2.25, 2.6, 0.0, 0.48, -0.36, -0.05, TRIM),
                     "tail": (-2.6, -2.2, 0.45, 0.98, -0.14, 0.03, TAIL),
                     "stripe": (-2.25, 2.25, 0.9, 1.2, -0.3, -0.22, LIVERY2),
                     "rocker": (-2.6, 2.6, 0.9, 1.2, -0.62, -0.5, TRIM)})
    m = body_mesh(b)
    inner_shell(m, b, -1.55, 0.98, 0.3)
    rig = []
    add_wheels(m, b, 1.58, "steel", rig)
    mirrors(m, 0.96, 1.0, 0.83)
    plate(m, 2.41, 0.42, True); plate(m, -2.41, 0.62, False)
    for s_ in (1, -1):
        box(m, CHROME, (s_ * 0.88, 1.0, -0.1), (0.01, 0.015, 1.95))
        for z in (0.35, -0.6):
            box(m, CHROME, (s_ * 0.935, 0.86, z), (0.012, 0.025, 0.14))
    rig += cockpit(m, b, 0.1, 0.9, 0.94, rear=-0.85)
    light_kit(m, b, 0.82, [0.6, 0.74], lens_r=0.04, ind_front=(0.82, 0.72),
              tail_y=0.86, rev_x=0.52, ind_rear=(0.8, 0.8))
    # Roof sign on a black base, and the fare meter on the dash.
    ry = roof_y(b, -0.25)
    obox(m, TRIM, (0, ry + 0.02, -0.25), (0.72, 0.04, 0.3))
    obox(m, SIGN, (0, ry + 0.12, -0.25), (0.64, 0.16, 0.2))
    obox(m, LIVERY2, (0, ry + 0.205, -0.25), (0.66, 0.015, 0.22))
    obox(m, GAUGE, (-0.05, 0.99, 0.62), (0.16, 0.05, 0.08), rx=-20)
    return m, rig


def bus():
    """"Tidebus": a 12 m low-floor city bus. Rigid, three axles' worth of length on two (rear duals), a front
    door in the overhang and a centre door on the kerb side, a full-length window band and a destination board."""
    L = 12.0
    r = 0.5
    b = Body(L, [(3.35, True), (-2.6, False)], r, 0.3,
             floor=[(-6.0, 0.46), (-5.9, 0.34), (5.9, 0.34), (6.0, 0.46)],
             width=[(-6.0, 1.22), (-5.8, 1.27), (5.8, 1.27), (6.0, 1.22)],
             belt=[(-6.0, 1.2), (5.5, 1.15), (6.0, 1.1)],
             cabin=[(-6.0, 1.7), (-5.9, 1.75), (5.7, 1.75), (5.95, 1.72), (6.0, 1.62)],
             roof_w=[(-6.0, 1.2), (6.0, 1.2)],
             glass=[], side_glass=[(-5.45, 5.62)],
             bulge=0.01, crease=0.5, sill=0.42, arch_gap=0.06, nose_round=0.0, tail_round=0.0, end_frac=0.03,
             roof_cap=0.96, glass_inset=0.035, paint_slot=LIVERY,
             lights={"band": (-6.1, 6.1, 0.9, 1.1, -0.55, -0.35, LIVERY2), "skirt": (-6.1, 6.1, 0.85, 1.1, -1.2, -0.72, TRIM)})
    m = body_mesh(b, n=170)
    inner_shell(m, b, -5.85, 5.85, 0.3)
    rig = []
    # Front singles, rear duals.
    for wz, front in b.wheels:
        for side in (1, -1):
            xs = [side * 1.03] if front else [side * 1.0, side * 0.7]
            for x in xs:
                wm = wheel(r, 0.3, rim_frac=0.6, spoke_style="steel", side=1, caliper=False, disc=False)
                place(m, wm, (x, r, wz), mirror=(side < 0))
                rig.append((0, (x, r, wz), r, 0.3, (1 if front else 0) | (2 if side < 0 else 0)))
    # Window pillars over the glass band.
    for z in np.arange(-5.2, 5.4, 1.32):
        for s_ in (1, -1):
            obox(m, TRIM, (s_ * 1.247, 2.05, z), (0.03, 1.55, 0.1))
    # Doors on the kerb side (the car's right is generator -x): two glazed leaves in a black frame.
    for z0, z1 in ((4.05, 5.25), (-0.6, 0.6)):
        zc, w = (z0 + z1) / 2, z1 - z0
        obox(m, TRIM, (-1.278, 1.55, zc), (0.02, 2.42, w + 0.08))
        for k_ in (-1, 1):
            obox(m, GLASS, (-1.29, 1.58, zc + k_ * w * 0.25), (0.012, 2.2, w * 0.46))
            obox(m, TRIM, (-1.295, 1.58, zc + k_ * w * 0.25), (0.012, 0.05, w * 0.46))
        obox(m, CHROME, (-1.3, 1.3, zc), (0.012, 0.6, 0.02))
    # Front: a big flat windshield, destination board above it, lamps and a bumper; rear: engine grille, lamps.
    obox(m, GLASS, (0, 1.75, 5.985), (2.25, 1.5, 0.05))
    obox(m, TRIM, (0, 2.6, 5.98), (2.3, 0.3, 0.05))
    obox(m, SIGN, (0, 2.62, 6.005), (1.7, 0.2, 0.02))
    obox(m, TRIM, (0, 0.55, 6.02), (2.4, 0.3, 0.12))
    obox(m, TRIM, (0, 0.55, -6.02), (2.4, 0.3, 0.12))
    obox(m, TRIM, (0, 1.4, -6.0), (1.6, 0.7, 0.04))
    obox(m, GLASS, (0, 2.3, -5.99), (1.8, 0.6, 0.04))
    for s_ in (1, -1):
        obox(m, HEAD, (s_ * 0.92, 0.88, 6.0), (0.32, 0.14, 0.04))
        polyline(m, DRL, [(s_ * 0.76, 0.98, 6.02), (s_ * 1.08, 0.98, 6.02)], 0.008)
        obox(m, INDICATOR if s_ > 0 else IND_R, (s_ * 1.14, 0.88, 6.0), (0.08, 0.14, 0.04))
        obox(m, TAIL, (s_ * 1.12, 1.25, -6.0), (0.14, 0.5, 0.04))
        obox(m, INDICATOR if s_ > 0 else IND_R, (s_ * 1.12, 0.92, -6.0), (0.14, 0.12, 0.04))
        obox(m, REVERSE, (s_ * 1.12, 1.56, -6.0), (0.14, 0.1, 0.04))
    obox(m, TAIL, (0, 2.68, -5.99), (0.5, 0.05, 0.04))
    plate(m, 6.04, 0.5, True); plate(m, -6.04, 0.92, False)
    # Roof air-conditioning pod and mirrors on arms.
    obox(m, LIVERY, (0, 3.0, -0.8), (1.7, 0.24, 3.2))
    for s_ in (1, -1):
        tube(m, TRIM, (s_ * 1.2, 2.5, 5.95), (s_ * 1.45, 2.4, 6.15), 0.02, 6)
        obox(m, TRIM, (s_ * 1.48, 2.15, 6.15), (0.06, 0.4, 0.2))
        obox(m, MIRROR, (s_ * 1.48, 2.15, 6.04), (0.05, 0.36, 0.01))
    # Inside: the driver's cockpit at the front left, rows of seats and grab poles.
    rig += cockpit(m, b, 4.9, 5.55, 1.15, wheel_x=0.75, seat_x=0.75, wheel_r=0.24, screen=False, console=False)
    for z in np.arange(3.4, -5.4, -0.82):
        if -0.9 < z < 0.9:
            continue
        for s_ in (1, -1):
            if s_ < 0 and 3.6 < z:
                continue
            seat(m, s_ * 0.75, 0.82, z, w=0.86, back_h=0.5, bench=True, recline=-6, stitch=False)
    for z in np.arange(4.0, -5.0, -1.64):
        for s_ in (1, -1):
            tube(m, CHROME, (s_ * 0.3, 0.36, z), (s_ * 0.3, 2.85, z), 0.018, 6)
    for s_ in (1, -1):
        tube(m, CHROME, (s_ * 0.3, 2.6, -5.4), (s_ * 0.3, 2.6, 4.5), 0.016, 6)
    return m, rig


def tow():
    """"Hookline": a medium-duty tow truck. Conventional cab, steel deck with tool boxes, a boom with a cable and
    hook, and an under-lift arm; amber beacon bar on the roof."""
    L = 6.6
    r = 0.42
    b = Body(L, [(2.15, True), (-1.75, False)], r, 0.28,
             floor=[(-3.3, 0.78), (-3.2, 0.72), (2.95, 0.56), (3.3, 0.7)],
             width=[(-3.3, 1.02), (0.0, 1.04), (2.95, 1.0), (3.3, 0.92)],
             belt=[(-3.3, 1.12), (-0.32, 1.12), (-0.27, 1.34), (1.1, 1.34), (2.95, 1.26), (3.3, 1.12)],
             cabin=[(-3.3, 0), (-0.32, 0.0), (-0.28, 0.74), (0.7, 0.76), (1.05, 0.56), (1.32, 0.04), (1.4, 0.0), (3.3, 0)],
             roof_w=[(-0.3, 0.84), (0.7, 0.86), (1.35, 0.9)],
             glass=[(-0.3, -0.22), (0.9, 1.36)],
             side_glass=[(-0.15, 0.35), (0.42, 1.1)],
             bulge=0.02, crease=0.68, sill=0.55, arch_gap=0.07, nose_round=0.0, tail_round=0.0, end_frac=0.05,
             lights={"head": (2.95, 3.4, 0.62, 0.97, -0.22, -0.02, HEAD), "grille": (2.95, 3.4, 0.0, 0.6, -0.55, 0.0, CHROME)})
    m = body_mesh(b, n=150)
    inner_shell(m, b, -0.3, 1.3, 0.6)
    rig = []
    for wz, front in b.wheels:
        for side in (1, -1):
            xs = [side * 0.88] if front else [side * 0.86, side * 0.58]
            for x in xs:
                wm = wheel(r, 0.28, rim_frac=0.62, spoke_style="steel", side=1, caliper=False, disc=False)
                place(m, wm, (x, r, wz), mirror=(side < 0))
                rig.append((0, (x, r, wz), r, 0.28, (1 if front else 0) | (2 if side < 0 else 0)))
    # Deck, tool boxes, headboard.
    obox(m, CARBON, (0, 1.16, -1.82), (2.04, 0.06, 2.9))
    obox(m, TRIM, (0, 1.6, -0.42), (1.9, 0.9, 0.08))
    for s_ in (1, -1):
        obox(m, CHROME, (s_ * 0.88, 0.85, -1.0), (0.28, 0.5, 1.1))
        obox(m, TRIM, (s_ * 1.03, 0.85, -1.0), (0.005, 0.02, 1.0))
        polyline(m, TAIL, [(s_ * 0.98, 0.86, -3.31), (s_ * 0.72, 0.86, -3.31)], 0.035, 8)
        obox(m, REVERSE, (s_ * 0.6, 0.86, -3.31), (0.1, 0.06, 0.03))
        obox(m, INDICATOR if s_ > 0 else IND_R, (s_ * 1.0, 1.0, -3.31), (0.08, 0.06, 0.03))
    # Boom: a turret, a two-stage arm reaching back and up, cable and hook.
    obox(m, LIVERY, (0, 1.42, -1.35), (0.7, 0.45, 0.7))
    tube(m, LIVERY, (0, 1.55, -1.35), (0, 2.55, -3.45), 0.13, 10)
    tube(m, LIVERY2, (0, 2.45, -3.25), (0, 2.75, -3.85), 0.085, 10)
    tube(m, LIVERY, (0, 1.32, -1.6), (0, 1.95, -2.35), 0.07, 8)      # lift ram
    tube(m, TRIM, (0, 2.72, -3.86), (0, 1.55, -3.86), 0.008, 5)
    revolve(m, [(0.05 + 0.012 * np.cos(t), 0.012 * np.sin(t)) for t in np.linspace(0, 2 * np.pi, 9)], 14, CHROME, axis="x", center=(0, 1.5, -3.86))
    # Under-lift arm and its cross bar.
    obox(m, LIVERY, (0, 0.5, -3.55), (0.22, 0.14, 0.9))
    obox(m, LIVERY, (0, 0.5, -4.0), (1.5, 0.1, 0.14))
    for s_ in (1, -1):
        obox(m, TRIM, (s_ * 0.68, 0.58, -4.0), (0.1, 0.1, 0.22))
    obox(m, CHROME, (0, 0.62, 3.3), (2.06, 0.24, 0.14))
    # Roof beacons.
    ry = roof_y(b, 0.2)
    obox(m, TRIM, (0, ry + 0.03, 0.2), (1.3, 0.05, 0.25))
    for s_ in (1, -1):
        obox(m, SIGN, (s_ * 0.35, ry + 0.11, 0.2), (0.5, 0.11, 0.2))
    mirrors(m, 1.12, 1.5, 0.95)
    plate(m, 3.37, 0.62, True); plate(m, -4.08, 0.5, False)
    rig += cockpit(m, b, 0.35, 1.15, 1.34, rear=None, wheel_r=0.19, screen=False)
    light_kit(m, b, 1.12, [0.62, 0.78], lens_r=0.05, ind_front=(0.88, 0.95))
    return m, rig


def scooter():
    """"Zipp": a delivery scooter. Step-through frame, leg shield, small wheels, a delivery box on the rack."""
    m = Mesh()
    r = 0.235
    rig = []
    fz, rz = 0.62, -0.64
    for z, w, front in ((fz, 0.1, True), (rz, 0.12, False)):
        wm = wheel(r, w, rim_frac=0.6, spokes=5, spoke_style="solid", side=1, caliper=front)
        place(m, wm, (0, r, z))
        rig.append((0, (0, r, z), r, w, 1 if front else 0))
    # Leg shield: a curved panel from the floorboard up to the steering head (wide at the knees), and the apron.
    secs = []
    for y in np.linspace(0.3, 1.0, 12):
        u = (y - 0.3) / 0.7
        w = 0.22 + 0.04 * np.sin(np.pi * min(u * 1.3, 1.0)) - 0.12 * u ** 3
        zf = 0.5 + 0.05 * u
        ring_ = [(w * np.sin(a), y, zf - 0.16 * (1 - np.cos(a)) * (0.8 - 0.3 * u)) for a in np.linspace(-np.pi / 2, np.pi / 2, 11)]
        ring_ += [(w * 0.92 * np.sin(a), y, zf - 0.035 - 0.16 * (1 - np.cos(a)) * (0.8 - 0.3 * u)) for a in np.linspace(np.pi / 2, -np.pi / 2, 11)]
        ring_.append(ring_[0])
        secs.append(np.array(ring_))
    loft(m, secs, lambda i, j: PAINT)
    # Floorboard and the rear body over the engine.
    obox(m, TRIM, (0, 0.33, 0.05), (0.3, 0.05, 0.62))
    obox(m, PAINT, (0, 0.27, 0.05), (0.32, 0.08, 0.64))
    tail = []
    for z in np.linspace(-0.22, -0.92, 14):
        u = (-z - 0.22) / 0.7
        w = 0.15 + 0.03 * np.sin(np.pi * min(u * 1.4, 1)) - 0.08 * u ** 3
        y0 = 0.58 + 0.08 * u
        h = 0.22 * (1 - 0.6 * u ** 2)
        tail.append(np.array([(w * np.cos(a), y0 + h * np.sin(a), z) for a in np.linspace(-np.pi / 2, 3 * np.pi / 2, 15)]))
    loft(m, tail, lambda i, j: TAIL if (i >= 12 and 3 <= j <= 11 and j not in (6, 7, 8)) else PAINT)
    tube(m, PAINT, (0, 0.33, -0.22), (0, 0.55, -0.3), 0.12, 10)
    ellipsoid(m, SEAT, (0, 0.82, -0.42), (0.15, 0.06, 0.34), rings=8, segments=12)
    obox(m, STITCH, (0, 0.86, -0.42), (0.006, 0.02, 0.5))
    # Steering column, fork, bars with the headlamp and indicators, mirrors.
    tube(m, TRIM, (0, r, fz), (0, 0.98, 0.45), 0.03, 8)
    fender = [(0.06 * np.cos(t) + 0.0, 0.0) for t in [0]]
    pts = [(0, r + (r + 0.05) * np.sin(a), fz + (r + 0.05) * np.cos(a)) for a in np.linspace(0.2, 2.2, 9)]
    for p0, p1 in zip(pts[:-1], pts[1:]):
        obox(m, PAINT, ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2, (p0[2] + p1[2]) / 2), (0.13, 0.012, float(np.linalg.norm(np.subtract(p1, p0))) + 0.01),
             rx=-np.degrees(np.arctan2(p1[1] - p0[1], p1[2] - p0[2])))
    tube(m, TRIM, (-0.33, 1.03, 0.4), (0.33, 1.03, 0.4), 0.014, 6)
    ellipsoid(m, PAINT, (0, 1.0, 0.44), (0.12, 0.07, 0.09), rings=8, segments=12)
    lens(m, (0, 1.0, 0.525), 0, 0.045)
    obox(m, INDICATOR, (0.12, 0.99, 0.5), (0.05, 0.03, 0.03))
    obox(m, IND_R, (-0.12, 0.99, 0.5), (0.05, 0.03, 0.03))
    obox(m, GAUGE, (0, 1.06, 0.4), (0.13, 0.008, 0.07), rx=-25)
    for s_ in (1, -1):
        tube(m, TRIM, (s_ * 0.24, 1.03, 0.4), (s_ * 0.27, 1.22, 0.38), 0.008, 5)
        obox(m, MIRROR, (s_ * 0.27, 1.24, 0.38), (0.08, 0.05, 0.012))
        obox(m, TRIM, (s_ * 0.3, 1.03, 0.4), (0.07, 0.035, 0.035))
    # Rack, delivery box (livery colours), tail lamp, plate, exhaust.
    obox(m, TRIM, (0, 0.82, -0.78), (0.3, 0.025, 0.32))
    obox(m, LIVERY, (0, 1.06, -0.78), (0.44, 0.44, 0.42))
    obox(m, LIVERY2, (0, 1.06, -0.78), (0.446, 0.07, 0.426))
    obox(m, TAIL, (0, 0.66, -0.93), (0.12, 0.04, 0.02))
    obox(m, INDICATOR, (0.13, 0.66, -0.9), (0.04, 0.03, 0.03))
    obox(m, IND_R, (-0.13, 0.66, -0.9), (0.04, 0.03, 0.03))
    obox(m, PLATE, (0, 0.52, -0.92), (0.16, 0.09, 0.008))
    tube(m, CHROME, (-0.12, 0.25, -0.35), (-0.14, 0.32, -0.82), 0.035, 8)
    rig.append((3, (0, 1.03, 0.4), 0.33, 0.0, 0))
    rig.append((2, (0, 0.86, -0.36), 0.0, 0.0, 0))
    rig.append((4, (0, 1.55, -0.38), 0.0, 0.0, 0))
    return m, rig


def convertible():
    """"Seabreeze": a late-50s style convertible cruiser. Long and low, wrap-around windshield, tail fins with
    rocket lamps, chrome bumpers and side spears, whitewall tyres, bench seats in an open cockpit."""
    L = 5.35
    r = 0.36
    b = Body(L, [(1.6, True), (-1.55, False)], r, 0.22,
             floor=[(-2.675, 0.42), (-2.4, 0.27), (-2.0, 0.2), (2.1, 0.2), (2.5, 0.28), (2.675, 0.4)],
             width=[(-2.675, 0.88), (-2.4, 0.97), (-1.5, 0.99), (0.0, 0.98), (1.5, 0.98), (2.3, 0.95), (2.675, 0.88)],
             belt=[(-2.675, 0.9), (-2.4, 0.96), (-1.6, 0.94), (-0.5, 0.9), (0.6, 0.9), (1.6, 0.92), (2.4, 0.88), (2.675, 0.76)],
             cabin=[(-2.675, 0.0), (2.675, 0.0)],
             roof_w=[(-2.0, 0.6), (2.0, 0.6)],
             bulge=0.04, crease=0.55, sill=0.28, nose_round=0.15, tail_round=0.05, end_frac=0.1,
             tub=(-1.35, 0.62), tub_depth=0.5,
             lights={"grille": (2.45, 2.8, 0.0, 0.72, -0.4, -0.1, CHROME), "tail": (-2.8, -2.6, 0.75, 1.0, -0.2, -0.05, TAIL)})
    m = body_mesh(b, n=140)
    rig = []
    for wz, front in b.wheels:
        for side in (+1, -1):
            x = side * 0.8
            wm = wheel(r, 0.22, rim_frac=0.55, spokes=10, spoke_style="chrome", side=1, whitewall=True)
            place(m, wm, (x, r, wz), mirror=(side < 0))
            rig.append((0, (x, r, wz), r, 0.22, (1 if front else 0) | (2 if side < 0 else 0)))
    # Tail fins over the rear quarters, rocket lamps at their tips.
    for s_ in (1, -1):
        secs = []
        for z in np.linspace(-0.9, -2.66, 14):
            u = (-0.9 - z) / 1.76
            base = float(b.belt(z)) + 0.02
            h = 0.02 + 0.17 * u ** 1.3
            xw = s_ * (outer_x(b, z, base - 0.05) - 0.05)
            w = 0.05 - 0.02 * u
            secs.append(np.array([(xw - w, base - 0.03, z), (xw - w * 0.4, base + h, z), (xw + w * 0.4, base + h, z), (xw + w, base - 0.03, z), (xw - w, base - 0.03, z)][::s_]))
        loft(m, secs, lambda i, j: PAINT)
        x_t = outer_x(b, -2.6, 0.95) - 0.05
        tube(m, CHROME, (s_ * x_t, 1.02, -2.5), (s_ * x_t, 1.02, -2.7), 0.05, 12)
        tube(m, TAIL, (s_ * x_t, 1.02, -2.69), (s_ * x_t, 1.02, -2.71), 0.042, 12)
        # Side spear along the flank.
        pts = [(s_ * (outer_x(b, z, 0.66) + 0.008), 0.66 + 0.06 * max(0, -z - 0.5) / 2.0, z) for z in np.linspace(2.3, -2.4, 12)]
        polyline(m, CHROME, pts, 0.012, 6)
    # Bumpers wrapping the ends, overriders, a big oval grille with bars.
    for zc, y in ((2.69, 0.42), (-2.69, 0.48)):
        obox(m, CHROME, (0, y, zc), (1.86, 0.15, 0.12))
        for s_ in (1, -1):
            obox(m, CHROME, (s_ * 0.9, y, zc - np.sign(zc) * 0.12), (0.1, 0.15, 0.3), ry=s_ * np.sign(zc) * 25)
            obox(m, CHROME, (s_ * 0.38, y + 0.12, zc + np.sign(zc) * 0.03), (0.08, 0.18, 0.08))
    for k_ in range(5):
        obox(m, CHROME, (0, 0.52 + k_ * 0.05, 2.7), (1.2, 0.012, 0.02))
    # Twin round headlamps with chrome bezels.
    for s_ in (1, -1):
        for x in (0.58, 0.78):
            z = nose_z(b, x, 0.72, True)
            lens(m, (s_ * x, 0.72, z - 0.01), skin_yaw(b, s_ * x, 0.72, True) * 0.6, 0.065)
        lamp(m, b, s_ * 0.7, 0.5, (0.12, 0.04, 0.03), INDICATOR if s_ > 0 else IND_R, True)
        lamp(m, b, s_ * 0.45, 0.62, (0.08, 0.05, 0.03), REVERSE, False)
    # Wrap-around windshield in a chrome frame, with quarter vents.
    yb = float(b.belt(0.62)) + 0.03
    ws = [(x, yb, 0.62 + 0.25 * (abs(x) / 0.85) ** 2) for x in np.linspace(-0.85, 0.85, 9)]
    for (x0, y0, z0), (x1, y1, z1) in zip(ws[:-1], ws[1:]):
        h = 0.4
        q = np.array([[x0, y0, z0], [x1, y1, z1], [x1, y1 + h, z1 - 0.22], [x0, y0 + h, z0 - 0.22]])
        i0 = [m.add_vertex(p_) for p_ in q]
        m.quad(GLASS, i0[0], i0[3], i0[2], i0[1])
        i1 = [m.add_vertex(p_) for p_ in q]
        m.quad(GLASS, i1[0], i1[1], i1[2], i1[3])
    polyline(m, CHROME, [(x, y + 0.4, z - 0.22) for x, y, z in ws], 0.014, 6)
    for s_ in (1, -1):
        tube(m, CHROME, (s_ * 0.85, yb, 0.87), (s_ * 0.85, yb + 0.4, 0.65), 0.016, 6)
    polyline(m, CHROME, ws, 0.01, 6)
    # Padded rim chrome trim and the folded top behind the rear seat.
    for s_ in (1, -1):
        polyline(m, CHROME, [(s_ * (float(b.width(z)) - 0.13), float(b.belt(z)) + 0.035, z) for z in np.linspace(-1.3, 0.6, 9)], 0.01, 6)
    obox(m, TRIM, (0, float(b.belt(-1.45)) + 0.1, -1.45), (1.6, 0.16, 0.36))
    plate(m, 2.73, 0.6, True); plate(m, -2.73, 0.66, False)
    mirrors(m, 0.9, 1.02, 0.75)
    rig += cockpit(m, b, -0.15, 0.48, 0.92, rear=-0.95, wheel_r=0.2, bench=True, screen=False, console=False, dash_slot=PAINT)
    return m, rig


def ev():
    """"Aerin": a modern electric saloon. Smooth fastback, closed nose with a full-width light bar, flush
    glasshouse with a panoramic roof, full-width tail light, aero wheels."""
    L = 4.85
    r = 0.345
    b = Body(L, [(1.5, True), (-1.45, False)], r, 0.24,
             floor=[(-2.425, 0.36), (-2.15, 0.19), (-1.8, 0.14), (2.0, 0.14), (2.3, 0.2), (2.425, 0.3)],
             width=[(-2.425, 0.72), (-2.15, 0.9), (-1.4, 0.95), (0.0, 0.94), (1.4, 0.94), (2.1, 0.88), (2.425, 0.66)],
             belt=[(-2.425, 0.88), (-2.25, 0.96), (-1.5, 0.97), (0.0, 0.93), (1.0, 0.86), (1.9, 0.78), (2.3, 0.69), (2.425, 0.57)],
             cabin=[(-2.425, 0), (-2.22, 0.0), (-2.05, 0.06), (-1.4, 0.3), (-0.65, 0.46), (0.1, 0.47), (0.6, 0.36), (1.1, 0.06), (1.22, 0.0), (2.425, 0)],
             roof_w=[(-1.8, 0.58), (-0.5, 0.68), (0.5, 0.68), (1.2, 0.76)],
             glass=[(-2.05, 1.2)],
             side_glass=[(-1.35, -0.12), (-0.02, 0.92)],
             bulge=0.03, crease=0.64, sill=0.26, nose_round=0.75, tail_round=0.35,
             lights={"head": (1.98, 2.5, 0.6, 0.97, -0.07, -0.01, HEAD), "tail": (-2.5, -2.3, 0.0, 0.99, -0.07, -0.01, TAIL),
                     "intake": (2.2, 2.5, 0.0, 0.72, -0.5, -0.33, TRIM), "diffuser": (-2.5, -2.25, 0.0, 0.85, -0.62, -0.45, TRIM)})
    m = body_mesh(b)
    inner_shell(m, b, -1.55, 1.0, 0.3)
    rig = []
    add_wheels(m, b, 1.62, "aero", rig)
    mirrors(m, 0.97, 0.98, 0.86)
    plate(m, 2.43, 0.38, True); plate(m, -2.43, 0.55, False)
    for s_ in (1, -1):
        for z in (0.35, -0.6):
            box(m, TRIM, (s_ * 0.945, 0.84, z), (0.006, 0.02, 0.16))
    rig += cockpit(m, b, 0.05, 0.9, 0.93, rear=-0.9, wheel_r=0.16)
    light_kit(m, b, 0.65, [], drl="bar", ind_front=(0.82, 0.6), tail_y=0.86, rev_x=0.3, ind_rear=(0.84, 0.86),
              tail_bar=(0.82, 0.92), chmsl=(-2.06, roof_y(b, -2.06) - 0.03, 0.4))
    return m, rig


DESIGNS = {"kestrel": coupe, "razor": supercar, "meridian": sedan, "haulmark": pickup, "atlas": semi, "vexa": sportbike,
           "pipit": hatchback, "bastion": suv, "metrocab": taxi, "tidebus": bus, "hookline": tow, "zipp": scooter,
           "seabreeze": convertible, "aerin": ev}

# Fleet liveries (the game's VehicleLibrary.Liveries uses the same colours).
LIVERIES = {"metrocab": ((0.95, 0.68, 0.08), (0.04, 0.42, 0.45)), "tidebus": ((0.93, 0.94, 0.95), (0.05, 0.36, 0.55)),
            "hookline": ((0.98, 0.55, 0.05), (0.15, 0.15, 0.16)), "zipp": ((0.85, 0.15, 0.12), (0.97, 0.97, 0.95))}

SPANS = {"atlas": 2.0, "haulmark": 1.4, "vexa": 0.5, "zipp": 0.45, "tidebus": 2.4, "hookline": 1.5, "bastion": 1.2}

PAINTS = {"kestrel": (0.62, 0.06, 0.1), "razor": (0.95, 0.55, 0.05), "meridian": (0.12, 0.16, 0.24),
          "haulmark": (0.85, 0.85, 0.86), "atlas": (0.1, 0.25, 0.5), "vexa": (0.1, 0.3, 0.8),
          "pipit": (0.2, 0.55, 0.45), "bastion": (0.22, 0.24, 0.22), "metrocab": (0.95, 0.72, 0.1), "tidebus": (0.92, 0.93, 0.94),
          "hookline": (0.1, 0.12, 0.16), "zipp": (0.85, 0.2, 0.15), "seabreeze": (0.55, 0.82, 0.8), "aerin": (0.88, 0.89, 0.9)}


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
            span = SPANS.get(name, 1.0)
            paint = PAINTS[name]
            lv = LIVERIES.get(name)
            cols = {LIVERY: lv[0], LIVERY2: lv[1]} if lv else None
            render(m, os.path.join(out, name + "_34.png"), eye=(4.6 * span, 1.7 * span, 5.2 * span),
                   target=(0, 0.6 * max(span, 1), 0), paint=paint, cull=True, colors=cols)
            render(m, os.path.join(out, name + "_side.png"), eye=(8.5 * span, 0.8 * max(span, 1), 0.0),
                   target=(0, 0.6 * max(span, 1), 0), paint=paint, cull=True, colors=cols)
            render(m, os.path.join(out, name + "_rear.png"), eye=(-3.2 * span, 1.5 * span, -5.6 * span),
                   target=(0, 0.6 * max(span, 1), 0), paint=paint, cull=True, colors=cols)
            eye = [r for r in rig if r[0] == 4]
            if eye:
                e = np.array(eye[0][1]) + np.array([0, 0, 0.08])
                render(m, os.path.join(out, name + "_cabin.png"), eye=tuple(e), target=tuple(e + np.array([-0.05, -0.12, 1.0])),
                       paint=paint, cull=True, hide=(GLASS,), fov=70, near=0.02, colors=cols)
                render(m, os.path.join(out, name + "_window.png"), eye=(2.6 * span, 1.45 * max(span, 1), 0.2 * span),
                       target=(0, 0.75 * max(span, 1), 0.1), paint=paint, cull=True, hide=(GLASS,), fov=40, colors=cols)


if __name__ == "__main__":
    main()
