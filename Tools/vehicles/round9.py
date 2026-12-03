"""Round 9 designs for Neon Getaway: invented exotics, superbikes, aircraft and a flatbed tow truck.

Every design here is original: proportions borrow from the exotic-car genre (low cab-forward wedges, long-bonnet
grand tourers, four-door fast saloons) but no real model's body, light signature or grille is copied, and no real
maker's name or mark appears anywhere.

    python3 Tools/vehicles/round9.py Assets/Resources/Vehicles [--preview] [names...]

Extra part files beside the usual <name>.bytes / <name>_w<i>.bytes:
  <name>_wing.bytes   active rear wing (rig kind 9 = its pivot on the body)
  <name>_r<i>.bytes   propeller / rotor i (rig kind 7: hub; radius = disc radius; width = axis 0 z, 1 y, 2 x;
                      flag bits 2-4 = file index)
  <name>_gear.bytes   retractable landing gear (rig kind 8 = its pivot; hidden when retracted)
  <name>_deck.bytes   the flatbed's tilting deck (rig kind 10 = its pivot at the rear)
Rig kinds 0-6 are as in vehicles.py (wheel, steering wheel, seat, handlebar, eye, speedometer, rev counter).
"""
import sys, os
import numpy as np
import vehicles as V
from vehicles import Body, body_mesh, inner_shell, add_wheels, wheel, place, mirrors, plate, roof_y, cockpit, light_kit, \
    lens, strip, lamp, nose_z, skin_yaw, outer_x, seat, gauge
from mesh import (Mesh, loft, revolve, box, obox, rot, tube, polyline, ellipsoid, write_ngv, render, signed_volume,
                  PAINT, GLASS, TRIM, CHROME, HEAD, TAIL, WELL, TYRE, RIM, DISC, CALIPER, CARBON, SEAT,
                  PLATE, INDICATOR, DASH, GAUGE, STITCH, LIVERY, DRL, REVERSE, IND_R, SIGN, LIVERY2, MIRROR)

PARTS = {}      # name -> {suffix: (mesh, rig)} extra part files for the design being built


def part(name, suffix, mesh):
    PARTS.setdefault(name, {})[suffix] = mesh


def skin_line(m, b, pts, mat, front=True, r=0.007, proud=0.006):
    """A light strip following the nose/tail skin through (x, y) points."""
    out = []
    for x, y in pts:
        z = nose_z(b, x, y, front)
        out.append((x, y, z + (proud if front else -proud)))
    polyline(m, mat, out, r, 6)


def both(fn):
    for s in (1, -1):
        fn(s)


def deck_y(b, z):
    return float(b.belt(z)) + 0.03


def louvres(m, b, z0, z1, n, w, mat=CARBON):
    """Slats over an engine cover between z0 and z1 (on the deck)."""
    for z in np.linspace(z0, z1, n):
        y = deck_y(b, z) + 0.012
        obox(m, mat, (0, y, z), (w, 0.012, 0.045), rx=-18)


def diffuser(m, b, fins=5, width=1.5, z=None, depth=0.45):
    width = min(width, 1.3)
    zt = -b.L / 2 + 0.2 if z is None else z
    obox(m, CARBON, (0, 0.2, zt + depth / 2 - 0.05), (width, 0.03, depth), rx=-14)
    for k in range(fins):
        x = (k - (fins - 1) / 2) * width / (fins - 1) * 0.9
        obox(m, CARBON, (x, 0.24, zt + depth / 2 - 0.08), (0.016, 0.12, depth * 0.9))


def splitter(m, b, width=1.6, y=0.13):
    z = b.L / 2 - 0.3
    obox(m, CARBON, (0, y, z), (min(width, 1.25), 0.022, 0.4))


def side_intake(m, b, z, y, h=0.18, l=0.42, depth=0.06, mat=CARBON):
    """A dark scoop in the flank (both sides), raked back."""
    for s in (1, -1):
        x = outer_x(b, z, y)
        obox(m, mat, (s * (x - depth * 0.4), y, z), (depth, h, l), ry=s * 6)
        obox(m, TRIM, (s * (x - depth * 0.9), y, z - 0.02), (0.01, h * 0.8, l * 0.9), ry=s * 6)


def quad_exhaust(m, y, z, xs, r=0.042, mat=CHROME):
    for x in xs:
        tube(m, mat, (x, y, z + 0.06), (x, y, z - 0.08), r, 12)
        tube(m, TRIM, (x, y, z - 0.081), (x, y, z - 0.082), r * 0.8, 10)


def canards(m, b, y, z):
    for s in (1, -1):
        x = outer_x(b, z, y)
        obox(m, CARBON, (s * (x - 0.05), y, z), (0.18, 0.012, 0.16), rz=s * -12, ry=s * 20)


def wing_part(name, b, span, y, z, chord=0.32, uprights=0.5, swan=False):
    """The active wing as its own part: origin at the pivot on the deck (rig kind 9 sits there)."""
    w = Mesh()
    h = y
    obox(w, CARBON, (0, h, -0.05), (span, 0.035, chord), rx=-6)
    obox(w, PAINT, (0, h + 0.018, -0.05), (span * 0.98, 0.006, chord * 0.5), rx=-6)
    for s in (1, -1):
        obox(w, CARBON, (s * span / 2, h - 0.02, -0.05), (0.02, 0.16, chord + 0.08))
        if swan:
            # Swan-neck uprights: hang the wing from above.
            tube(w, CARBON, (s * uprights, 0.0, 0.05), (s * uprights, h + 0.05, -0.02), 0.02, 8)
        else:
            obox(w, CARBON, (s * uprights, h / 2, 0.0), (0.035, h, 0.12))
    part(name, "wing", w)
    return (9, (0, deck_y(b, z), z), span / 2, chord, 0)


def finish(m, b, rig, track, style="split", spokes=10, rear_wider=0.04):
    add_wheels(m, b, track, style, rig, rear_wider=rear_wider, spokes=spokes)


# ----------------------------------------------------------------------------------------------------------------
# Cars
# ----------------------------------------------------------------------------------------------------------------

def tempesta():
    """Fulmara Tempesta: V12 hypercar. Knife-edge nose, deep side blades, a glass-roofed teardrop cabin, louvred
    engine bay, a hexagonal quad exhaust cluster mounted high, a deep diffuser and an active wing. Scissor doors (game)."""
    L, r = 4.78, 0.35
    b = Body(L, [(1.5, True), (-1.42, False)], r, 0.29,
             floor=[(-2.39, 0.3), (-2.05, 0.15), (-1.7, 0.1), (2.0, 0.1), (2.39, 0.12)],
             width=[(-2.39, 0.84), (-2.0, 1.02), (-1.35, 1.05), (-0.5, 0.97), (0.4, 0.95), (1.45, 0.99), (2.1, 0.9), (2.39, 0.66)],
             belt=[(-2.39, 0.78), (-1.9, 0.84), (-1.2, 0.83), (-0.3, 0.76), (0.6, 0.7), (1.4, 0.6), (2.05, 0.46), (2.39, 0.33)],
             cabin=[(-2.39, 0), (-1.55, 0.0), (-1.25, 0.06), (-0.75, 0.27), (-0.25, 0.35), (0.25, 0.31), (0.85, 0.08), (1.12, 0.0), (2.39, 0)],
             roof_w=[(-1.4, 0.46), (-0.4, 0.55), (0.5, 0.6), (1.1, 0.72)],
             glass=[(0.12, 1.12), (-1.1, -0.72), (-0.45, 0.0)],
             side_glass=[(-0.72, 0.78)],
             bulge=0.08, crease=0.46, sill=0.19, nose_round=0.85, tail_round=0.3, end_frac=0.2,
             lights={"head": (1.95, 2.45, 0.55, 0.9, -0.03, 0.02, HEAD), "tail": (-2.45, -2.2, 0.55, 0.98, -0.08, 0.02, TAIL),
                     "blade": (-1.05, -0.45, 0.88, 1.2, -0.44, -0.1, CARBON), "splitter": (2.15, 2.45, 0.0, 0.95, -0.42, -0.2, CARBON),
                     "grille": (-2.45, -2.2, 0.0, 0.5, -0.5, -0.12, TRIM), "diffuser": (-2.45, -2.1, 0.0, 0.9, -0.75, -0.42, CARBON)})
    m = body_mesh(b, n=140)
    inner_shell(m, b, -0.9, 0.9, 0.22)
    rig = []
    finish(m, b, rig, 1.72, spokes=10)
    mirrors(m, 1.02, 0.84, 0.52)
    louvres(m, b, -1.95, -1.25, 9, 0.9)
    diffuser(m, b, fins=7, width=1.6)
    splitter(m, b, 1.7)
    side_intake(m, b, -0.75, 0.55, h=0.22, l=0.5)
    # Hexagonal quad exhaust, high in the tail.
    for x, y in ((0.09, 0.6), (-0.09, 0.6), (0.09, 0.46), (-0.09, 0.46)):
        tube(m, CHROME, (x, y, -2.25), (x, y, -2.42), 0.045, 6)
    plate(m, -2.42, 0.3, False)
    rig += cockpit(m, b, -0.18, 0.55, 0.76, screen=False, wheel_r=0.16)
    # Light signature: a thin Y-shaped blade at each headlamp, a pair of tail slashes.
    for s in (1, -1):
        skin_line(m, b, [(s * 0.52, 0.5), (s * 0.7, 0.52), (s * 0.86, 0.56)], DRL)
        skin_line(m, b, [(s * 0.7, 0.52), (s * 0.78, 0.47)], DRL)
        skin_line(m, b, [(s * 0.35, 0.73), (s * 0.62, 0.76), (s * 0.92, 0.72)], TAIL, front=False, r=0.012)
        lamp(m, b, s * 0.84, 0.47, (0.1, 0.03, 0.02), INDICATOR if s > 0 else IND_R, True)
        lamp(m, b, s * 0.45, 0.66, (0.08, 0.03, 0.02), REVERSE, False)
    light_kit(m, b, 0.5, [0.66, 0.78], lens_r=0.03)
    rig.append(wing_part("tempesta", b, 1.6, 0.22, -1.95, chord=0.3, uprights=0.5))
    return m, rig


def brezza():
    """Fulmara Brezza: a mid-engined V8 supercar with soft, muscular haunches, twin round tail lamps per side, a
    ducktail and a flying-buttress roof."""
    L, r = 4.55, 0.345
    b = Body(L, [(1.42, True), (-1.3, False)], r, 0.27,
             floor=[(-2.28, 0.3), (-2.0, 0.16), (-1.6, 0.11), (1.9, 0.11), (2.28, 0.14)],
             width=[(-2.28, 0.8), (-1.9, 0.98), (-1.3, 1.02), (-0.4, 0.94), (0.5, 0.92), (1.4, 0.96), (2.05, 0.88), (2.28, 0.68)],
             belt=[(-2.28, 0.86), (-1.9, 0.9), (-1.2, 0.88), (-0.2, 0.8), (0.6, 0.74), (1.3, 0.66), (2.0, 0.54), (2.28, 0.42)],
             cabin=[(-2.28, 0), (-1.45, 0.0), (-1.15, 0.1), (-0.65, 0.3), (-0.2, 0.37), (0.25, 0.34), (0.85, 0.1), (1.1, 0.0), (2.28, 0)],
             roof_w=[(-1.4, 0.55), (-0.4, 0.58), (0.5, 0.62), (1.1, 0.72)],
             glass=[(0.15, 1.1), (-0.95, -0.7)],
             side_glass=[(-0.7, 0.75)],
             bulge=0.09, crease=0.55, sill=0.21, nose_round=0.7, tail_round=0.55,
             lights={"head": (1.9, 2.4, 0.58, 0.95, -0.05, 0.03, HEAD), "intake": (-1.0, -0.55, 0.9, 1.2, -0.4, -0.12, TRIM),
                     "splitter": (2.05, 2.4, 0.0, 0.9, -0.48, -0.22, TRIM), "diffuser": (-2.35, -2.05, 0.0, 0.85, -0.75, -0.45, CARBON)})
    m = body_mesh(b)
    inner_shell(m, b, -0.85, 0.9, 0.25)
    rig = []
    finish(m, b, rig, 1.68, spokes=5)
    mirrors(m, 1.0, 0.88, 0.55)
    # Ducktail lip.
    obox(m, PAINT, (0, deck_y(b, -2.18) + 0.04, -2.18), (1.5, 0.05, 0.18), rx=12)
    louvres(m, b, -1.8, -1.35, 5, 0.7, TRIM)
    diffuser(m, b, fins=5, width=1.4)
    quad_exhaust(m, 0.36, -2.25, [0.32, 0.2, -0.2, -0.32], r=0.04)
    plate(m, -2.3, 0.55, False)
    rig += cockpit(m, b, -0.15, 0.55, 0.8, screen=False)
    light_kit(m, b, 0.56, [0.66, 0.78], lens_r=0.034, drl=(0.58, 0.86, -0.04), ind_front=(0.85, 0.5),
              tail_y=0.8, rev_x=0.12, round_tails=[(0.58, 0.8, 0.055), (0.78, 0.8, 0.055)])
    return m, rig


def kreis():
    """Stahlberg Kreis R: a mid-engined track supercar. Cab-forward canopy with a roof scoop, front canards, a
    swan-neck active wing, a centre-lock look (single big hub), and a full-width slim tail light."""
    L, r = 4.6, 0.35
    b = Body(L, [(1.45, True), (-1.32, False)], r, 0.3,
             floor=[(-2.3, 0.3), (-2.0, 0.14), (-1.6, 0.1), (1.9, 0.1), (2.3, 0.12)],
             width=[(-2.3, 0.88), (-1.9, 1.02), (-1.3, 1.04), (-0.4, 0.95), (0.5, 0.94), (1.45, 1.0), (2.05, 0.92), (2.3, 0.7)],
             belt=[(-2.3, 0.82), (-1.8, 0.85), (-1.1, 0.83), (-0.2, 0.77), (0.6, 0.72), (1.3, 0.64), (2.0, 0.5), (2.3, 0.38)],
             cabin=[(-2.3, 0), (-1.3, 0.0), (-1.05, 0.1), (-0.6, 0.33), (-0.15, 0.38), (0.3, 0.34), (0.95, 0.06), (1.15, 0.0), (2.3, 0)],
             roof_w=[(-1.2, 0.5), (-0.4, 0.56), (0.5, 0.6), (1.15, 0.72)],
             glass=[(0.2, 1.15), (-0.95, -0.65)],
             side_glass=[(-0.6, 0.8)],
             bulge=0.07, crease=0.5, sill=0.2, nose_round=0.6, tail_round=0.15, end_frac=0.16,
             lights={"head": (1.95, 2.4, 0.55, 0.94, -0.04, 0.02, HEAD), "intake": (-0.95, -0.5, 0.9, 1.2, -0.42, -0.1, CARBON),
                     "splitter": (2.1, 2.4, 0.0, 0.95, -0.46, -0.22, CARBON), "diffuser": (-2.4, -2.1, 0.0, 0.9, -0.75, -0.42, CARBON),
                     "vent": (1.35, 1.8, 0.2, 0.6, 0.0, 0.05, CARBON)})
    m = body_mesh(b)
    inner_shell(m, b, -0.85, 0.95, 0.24)
    rig = []
    finish(m, b, rig, 1.72, style="solid", spokes=6, rear_wider=0.05)
    mirrors(m, 1.02, 0.84, 0.6)
    # Roof scoop.
    ry = roof_y(b, -0.35)
    obox(m, CARBON, (0, ry + 0.06, -0.45), (0.3, 0.1, 0.5), rx=-4)
    obox(m, TRIM, (0, ry + 0.07, -0.2), (0.24, 0.07, 0.01))
    canards(m, b, 0.32, 2.05)
    diffuser(m, b, fins=6, width=1.6)
    louvres(m, b, -1.9, -1.2, 8, 0.8)
    tube(m, CHROME, (0, 0.5, -2.25), (0, 0.5, -2.36), 0.06, 14)
    tube(m, CHROME, (0.14, 0.5, -2.25), (0.14, 0.5, -2.36), 0.045, 12)
    tube(m, CHROME, (-0.14, 0.5, -2.25), (-0.14, 0.5, -2.36), 0.045, 12)
    plate(m, -2.32, 0.3, False)
    rig += cockpit(m, b, -0.12, 0.6, 0.78, screen=False)
    light_kit(m, b, 0.5, [0.68], lens_r=0.04, ind_front=(0.84, 0.44), tail_y=0.76, rev_x=0.3,
              tail_bar=(0.86, 0.78))
    for s in (1, -1):
        # Four-point daytime lights inside each lamp.
        for dx, dy in ((-0.05, 0.03), (0.05, 0.03), (-0.05, -0.03), (0.05, -0.03)):
            x, y = s * (0.68 + dx), 0.5 + dy
            obox(m, DRL, (x, y, nose_z(b, x, y) + 0.008), (0.035, 0.012, 0.01))
    rig.append(wing_part("kreis", b, 1.7, 0.3, -1.95, chord=0.34, uprights=0.3, swan=True))
    return m, rig


def vierling():
    """Stahlberg Vierling: a four-door fast saloon - low roof flowing into a short boot, big intakes, quad tailpipes,
    a lip spoiler and a horizontal-blade light signature."""
    L, r = 5.0, 0.345
    b = Body(L, [(1.55, True), (-1.48, False)], r, 0.26,
             floor=[(-2.5, 0.36), (-2.2, 0.17), (-1.8, 0.13), (2.0, 0.13), (2.5, 0.2)],
             width=[(-2.5, 0.78), (-2.2, 0.94), (-1.45, 0.98), (0.0, 0.95), (1.5, 0.96), (2.2, 0.9), (2.5, 0.7)],
             belt=[(-2.5, 0.84), (-2.25, 0.92), (-1.5, 0.95), (0.0, 0.92), (1.0, 0.87), (1.9, 0.8), (2.3, 0.72), (2.5, 0.6)],
             cabin=[(-2.5, 0), (-2.1, 0.0), (-1.95, 0.05), (-1.3, 0.3), (-0.7, 0.43), (0.3, 0.44), (0.85, 0.27), (1.2, 0.03), (1.3, 0.0), (2.5, 0)],
             roof_w=[(-1.8, 0.58), (-0.5, 0.66), (0.6, 0.66), (1.25, 0.76)],
             glass=[(-1.9, -1.0), (0.55, 1.22)],
             side_glass=[(-1.25, -0.12), (-0.06, 0.88)],
             bulge=0.05, crease=0.62, sill=0.25, nose_round=0.55, tail_round=0.3,
             lights={"head": (2.2, 2.6, 0.55, 0.96, -0.08, 0.0, HEAD), "intake": (2.3, 2.6, 0.0, 0.9, -0.48, -0.16, TRIM),
                     "tail": (-2.6, -2.3, 0.5, 0.98, -0.08, 0.03, TAIL), "diffuser": (-2.6, -2.25, 0.0, 0.85, -0.65, -0.45, CARBON)})
    m = body_mesh(b)
    inner_shell(m, b, -1.6, 1.0, 0.3)
    rig = []
    finish(m, b, rig, 1.66, spokes=10, rear_wider=0.03)
    mirrors(m, 1.0, 0.98, 0.86)
    obox(m, CARBON, (0, deck_y(b, -2.35) + 0.035, -2.35), (1.3, 0.025, 0.12), rx=8)
    diffuser(m, b, fins=4, width=1.2)
    quad_exhaust(m, 0.3, -2.42, [0.62, 0.5, -0.5, -0.62])
    plate(m, 2.51, 0.36, True); plate(m, -2.51, 0.6, False)
    for s in (1, -1):
        for z in (0.35, -0.65):
            obox(m, CHROME, (s * 0.965, 0.86, z), (0.008, 0.02, 0.15))
    rig += cockpit(m, b, 0.1, 0.95, 0.93, rear=-0.9)
    light_kit(m, b, 0.68, [0.62, 0.76], lens_r=0.036, ind_front=(0.84, 0.62), tail_y=0.86, rev_x=0.4, ind_rear=(0.82, 0.86),
              chmsl=(-1.95, roof_y(b, -1.95) - 0.03, 0.35))
    for s in (1, -1):
        skin_line(m, b, [(s * 0.55, 0.62), (s * 0.9, 0.63)], DRL)
        skin_line(m, b, [(s * 0.55, 0.74), (s * 0.9, 0.73)], DRL)
    return m, rig


def sovereign():
    """Ashcombe Sovereign: a front-engined V12 grand tourer. A very long bonnet with a power bulge, the cabin set far
    back, a fastback into a sharp Kamm tail, chrome side strakes behind the front wheels, a wide oval grille."""
    L, r = 4.85, 0.35
    b = Body(L, [(1.6, True), (-1.32, False)], r, 0.27,
             floor=[(-2.42, 0.34), (-2.1, 0.18), (-1.7, 0.13), (2.0, 0.13), (2.42, 0.2)],
             width=[(-2.42, 0.78), (-2.05, 0.96), (-1.3, 1.0), (-0.3, 0.95), (0.8, 0.93), (1.6, 0.96), (2.2, 0.86), (2.42, 0.66)],
             belt=[(-2.42, 0.8), (-2.1, 0.87), (-1.5, 0.9), (-0.7, 0.89), (0.4, 0.84), (1.4, 0.77), (2.1, 0.68), (2.42, 0.56)],
             cabin=[(-2.42, 0), (-2.0, 0.0), (-1.8, 0.04), (-1.3, 0.17), (-0.8, 0.33), (-0.35, 0.37), (0.05, 0.33), (0.45, 0.08), (0.58, 0.0), (2.42, 0)],
             roof_w=[(-1.8, 0.56), (-0.6, 0.6), (0.3, 0.62), (0.6, 0.72)],
             glass=[(-1.6, -0.95), (-0.05, 0.6)],
             side_glass=[(-1.15, 0.2)],
             bulge=0.06, crease=0.6, sill=0.25, nose_round=0.65, tail_round=0.25,
             lights={"head": (2.1, 2.5, 0.55, 0.92, -0.08, 0.02, HEAD), "tail": (-2.5, -2.25, 0.45, 0.98, -0.06, 0.03, TAIL),
                     "grille": (2.25, 2.5, 0.0, 0.52, -0.38, -0.12, TRIM), "diffuser": (-2.5, -2.2, 0.0, 0.8, -0.7, -0.48, CARBON)})
    m = body_mesh(b, n=140)
    inner_shell(m, b, -1.35, 0.55, 0.3)
    rig = []
    finish(m, b, rig, 1.66, spokes=10)
    mirrors(m, 1.0, 0.95, 0.4)
    # Bonnet power bulge and twin vents.
    for z in np.linspace(0.7, 1.8, 6):
        obox(m, PAINT, (0, deck_y(b, z) + 0.025, z), (0.7 - 0.25 * (z - 0.7), 0.04, 0.24))
    for s in (1, -1):
        obox(m, TRIM, (s * 0.42, deck_y(b, 1.2) + 0.02, 1.2), (0.12, 0.012, 0.35))
        # Side strakes.
        for k in range(3):
            x = outer_x(b, 1.0, 0.55 + k * 0.06)
            obox(m, CHROME, (s * (x + 0.005), 0.55 + k * 0.06, 1.0 - k * 0.02), (0.01, 0.012, 0.32))
    # The grille's chrome frame and bars.
    gz = nose_z(b, 0.0, 0.38) + 0.01
    for k in range(5):
        obox(m, CHROME, (0, 0.28 + k * 0.045, gz), (0.78 - abs(k - 2) * 0.05, 0.01, 0.015))
    diffuser(m, b, fins=3, width=1.0)
    quad_exhaust(m, 0.32, -2.36, [0.58, 0.46, -0.46, -0.58], r=0.038)
    plate(m, 2.47, 0.34, True); plate(m, -2.45, 0.55, False)
    rig += cockpit(m, b, -0.75, 0.15, 0.88, screen=True)
    light_kit(m, b, 0.62, [0.62, 0.76], lens_r=0.038, ind_front=(0.8, 0.56), tail_y=0.78, rev_x=0.22,
              chmsl=(-1.65, roof_y(b, -1.65) - 0.02, 0.3))
    for s in (1, -1):
        skin_line(m, b, [(s * 0.55, 0.69), (s * 0.7, 0.7), (s * 0.84, 0.66)], DRL)
        skin_line(m, b, [(s * 0.42, 0.79), (s * 0.66, 0.8), (s * 0.9, 0.76), (s * 0.92, 0.7)], TAIL, front=False, r=0.012)
    return m, rig


def regent():
    """Ashcombe Regent: a big, quick luxury saloon. Long and level, a low wide grille with fine vertical slats, a chrome
    coach line along the shoulder, six-light glasshouse, sharp thin lamps front and rear."""
    L, r = 5.35, 0.36
    b = Body(L, [(1.7, True), (-1.58, False)], r, 0.26,
             floor=[(-2.67, 0.4), (-2.35, 0.2), (-1.9, 0.16), (2.1, 0.16), (2.67, 0.26)],
             width=[(-2.67, 0.8), (-2.35, 0.95), (-1.6, 0.98), (0.0, 0.98), (1.7, 0.97), (2.35, 0.9), (2.67, 0.72)],
             belt=[(-2.67, 0.92), (-2.35, 1.0), (-1.6, 1.02), (0.0, 1.01), (1.2, 0.98), (2.1, 0.92), (2.5, 0.84), (2.67, 0.7)],
             cabin=[(-2.67, 0), (-1.95, 0.0), (-1.8, 0.05), (-1.35, 0.36), (-0.9, 0.45), (0.4, 0.46), (0.95, 0.28), (1.3, 0.03), (1.4, 0.0), (2.67, 0)],
             roof_w=[(-1.7, 0.62), (-0.5, 0.7), (0.6, 0.7), (1.35, 0.78)],
             glass=[(-1.75, -1.05), (0.65, 1.32)],
             side_glass=[(-1.55, -1.15), (-1.1, -0.1), (-0.04, 0.95)],
             bulge=0.03, crease=0.7, sill=0.28, nose_round=0.3, tail_round=0.25,
             lights={"head": (2.35, 2.75, 0.62, 0.97, -0.06, 0.0, HEAD), "grille": (2.45, 2.75, 0.0, 0.6, -0.4, -0.12, TRIM),
                     "tail": (-2.75, -2.45, 0.55, 0.98, -0.06, 0.02, TAIL)})
    m = body_mesh(b, n=140)
    inner_shell(m, b, -1.8, 1.05, 0.3)
    rig = []
    finish(m, b, rig, 1.68, style="solid", spokes=7)
    mirrors(m, 1.0, 1.06, 0.98)
    gz = nose_z(b, 0.0, 0.62) + 0.01
    obox(m, CHROME, (0, 0.62, gz), (1.12, 0.3, 0.02))
    obox(m, TRIM, (0, 0.62, gz + 0.004), (1.04, 0.24, 0.02))
    for k in range(17):
        obox(m, CHROME, (-0.5 + k * 1.0 / 16, 0.62, gz + 0.012), (0.012, 0.22, 0.01))
    for s in (1, -1):
        polyline(m, CHROME, [(s * (float(b.width(z)) - 0.075), float(b.belt(z)) + 0.02, z) for z in np.linspace(-2.2, 2.2, 12)], 0.009, 6)
        box(m, CHROME, (s * 0.93, 1.06, -0.3), (0.01, 0.015, 2.5))
        for z in (0.45, -0.75):
            box(m, CHROME, (s * 0.985, 0.9, z), (0.012, 0.025, 0.15))
    quad_exhaust(m, 0.34, -2.62, [0.55, -0.55], r=0.045)
    plate(m, 2.72, 0.4, True); plate(m, -2.7, 0.68, False)
    rig += cockpit(m, b, 0.15, 1.0, 1.0, rear=-0.95)
    light_kit(m, b, 0.86, [0.66, 0.8], lens_r=0.035, ind_front=(0.84, 0.8), tail_y=0.96, rev_x=0.55, ind_rear=(0.85, 0.9),
              chmsl=(-1.8, roof_y(b, -1.8) - 0.02, 0.4))
    for s in (1, -1):
        skin_line(m, b, [(s * 0.55, 0.92), (s * 0.95, 0.92)], DRL, r=0.006)
        skin_line(m, b, [(s * 0.45, 1.0), (s * 0.95, 0.99)], TAIL, front=False, r=0.01)
    return m, rig


def raijin():
    """Akatora Raijin: a hybrid supercar. Layered, faceted flanks (a floating outer blade over a dark core), boomerang
    lamps, a fixed carbon wing on tall pillars, butterfly doors (game), and blue hybrid accents (LIVERY2)."""
    L, r = 4.62, 0.35
    b = Body(L, [(1.44, True), (-1.34, False)], r, 0.29,
             floor=[(-2.31, 0.3), (-2.0, 0.15), (-1.6, 0.1), (1.9, 0.1), (2.31, 0.13)],
             width=[(-2.31, 0.84), (-1.9, 1.0), (-1.3, 1.03), (-0.45, 0.92), (0.45, 0.93), (1.4, 0.98), (2.05, 0.9), (2.31, 0.7)],
             belt=[(-2.31, 0.84), (-1.85, 0.86), (-1.1, 0.84), (-0.2, 0.78), (0.6, 0.73), (1.3, 0.64), (2.0, 0.5), (2.31, 0.38)],
             cabin=[(-2.31, 0), (-1.45, 0.0), (-1.15, 0.08), (-0.7, 0.31), (-0.2, 0.37), (0.25, 0.33), (0.9, 0.08), (1.12, 0.0), (2.31, 0)],
             roof_w=[(-1.4, 0.5), (-0.4, 0.56), (0.5, 0.6), (1.1, 0.7)],
             glass=[(0.15, 1.12), (-1.05, -0.72)],
             side_glass=[(-0.72, 0.78)],
             bulge=0.05, crease=0.42, sill=0.2, nose_round=0.4, tail_round=0.1, end_frac=0.16,
             lights={"head": (1.95, 2.4, 0.6, 0.95, -0.03, 0.02, HEAD), "core": (-1.0, 0.4, 0.95, 1.2, -0.36, -0.2, TRIM),
                     "intake": (-1.15, -0.6, 0.85, 1.2, -0.3, -0.05, CARBON), "splitter": (2.1, 2.4, 0.0, 0.95, -0.44, -0.22, CARBON),
                     "diffuser": (-2.4, -2.1, 0.0, 0.9, -0.75, -0.42, CARBON)})
    m = body_mesh(b)
    inner_shell(m, b, -0.9, 0.95, 0.24)
    rig = []
    finish(m, b, rig, 1.7, spokes=10, rear_wider=0.05)
    mirrors(m, 1.0, 0.84, 0.55)
    # The floating outer blade along each flank (in the hybrid accent colour).
    for s in (1, -1):
        pts = []
        for z in np.linspace(-0.95, 0.9, 10):
            x = outer_x(b, z, 0.4) + 0.012
            pts.append((s * x, 0.4 + 0.08 * np.sin((z + 0.95) / 1.85 * np.pi), z))
        polyline(m, LIVERY2, pts, 0.018, 6)
    for s in (1, -1):
        for y in (0.9, 1.1):
            pass
        obox(m, CARBON, (s * 0.55, 1.0, -1.95), (0.05, 0.3, 0.16), rx=-10)
    obox(m, CARBON, (0, 1.17, -2.05), (1.75, 0.035, 0.32), rx=-5)
    for s in (1, -1):
        obox(m, CARBON, (s * 0.87, 1.12, -2.05), (0.02, 0.16, 0.38))
    diffuser(m, b, fins=6, width=1.6)
    tube(m, CHROME, (0.1, 0.62, -2.22), (0.1, 0.62, -2.36), 0.05, 6)
    tube(m, CHROME, (-0.1, 0.62, -2.22), (-0.1, 0.62, -2.36), 0.05, 6)
    plate(m, -2.33, 0.36, False)
    rig += cockpit(m, b, -0.15, 0.55, 0.79, screen=False)
    light_kit(m, b, 0.56, [0.7], lens_r=0.032, ind_front=(0.86, 0.5), tail_y=0.78, rev_x=0.32)
    for s in (1, -1):
        # Boomerang lamps: a ">" front and back.
        skin_line(m, b, [(s * 0.5, 0.58), (s * 0.82, 0.6), (s * 0.66, 0.5)], DRL)
        skin_line(m, b, [(s * 0.4, 0.82), (s * 0.86, 0.84), (s * 0.7, 0.7)], TAIL, front=False, r=0.012)
    return m, rig


def kaiten():
    """Akatora Kaiten R: a light front-engined GT coupe built to drift - low bonnet, short tail with a ducktail,
    wide bolted-on-look arch flares, slim slit lamps and a big rear diffuser."""
    L, r = 4.4, 0.33
    b = Body(L, [(1.35, True), (-1.2, False)], r, 0.27,
             floor=[(-2.2, 0.34), (-1.95, 0.18), (-1.55, 0.12), (1.75, 0.12), (2.2, 0.16)],
             width=[(-2.2, 0.76), (-1.95, 0.98), (-1.2, 1.0), (-0.3, 0.9), (0.6, 0.9), (1.35, 1.0), (2.0, 0.88), (2.2, 0.66)],
             belt=[(-2.2, 0.78), (-2.0, 0.84), (-1.5, 0.86), (-0.8, 0.85), (0.4, 0.8), (1.2, 0.72), (1.9, 0.64), (2.2, 0.5)],
             cabin=[(-2.2, 0), (-1.9, 0.0), (-1.7, 0.04), (-1.2, 0.2), (-0.6, 0.34), (-0.15, 0.36), (0.3, 0.31), (0.75, 0.05), (0.9, 0.0), (2.2, 0)],
             roof_w=[(-1.9, 0.55), (-0.6, 0.6), (0.4, 0.6), (0.9, 0.7)],
             glass=[(-1.55, -0.65), (0.3, 0.9)],
             side_glass=[(-1.05, 0.62)],
             bulge=0.11, crease=0.5, sill=0.23, nose_round=0.5, tail_round=0.2,
             lights={"head": (1.9, 2.3, 0.6, 0.95, -0.02, 0.02, HEAD), "tail": (-2.3, -2.05, 0.4, 0.98, -0.07, 0.02, TAIL),
                     "grille": (2.0, 2.3, 0.0, 0.62, -0.42, -0.12, TRIM), "diffuser": (-2.3, -2.0, 0.0, 0.9, -0.7, -0.42, CARBON)})
    m = body_mesh(b)
    inner_shell(m, b, -1.25, 0.75, 0.28)
    rig = []
    finish(m, b, rig, 1.66, style="split", spokes=6, rear_wider=0.04)
    mirrors(m, 1.0, 0.92, 0.7)
    obox(m, PAINT, (0, deck_y(b, -2.08) + 0.05, -2.08), (1.45, 0.06, 0.16), rx=16)
    # Arch flares (rivets in chrome).
    for wz, front in b.wheels:
        for s in (1, -1):
            for a in np.linspace(0.25, np.pi - 0.25, 7):
                p = (s * (outer_x(b, wz, 0.5) + 0.01), r + (r + 0.1) * np.sin(a), wz + (r + 0.1) * np.cos(a))
                ellipsoid(m, CHROME, p, (0.012, 0.012, 0.012), rings=3, segments=5)
    splitter(m, b, 1.5)
    diffuser(m, b, fins=5, width=1.5)
    tube(m, CHROME, (-0.55, 0.3, -2.15), (-0.55, 0.3, -2.28), 0.06, 14)
    plate(m, 2.21, 0.34, True); plate(m, -2.22, 0.55, False)
    rig += cockpit(m, b, -0.35, 0.45, 0.85, screen=False)
    light_kit(m, b, 0.62, [0.7], lens_r=0.03, ind_front=(0.84, 0.56), tail_y=0.76, rev_x=0.2, ind_rear=(0.86, 0.72))
    for s in (1, -1):
        skin_line(m, b, [(s * 0.55, 0.63), (s * 0.9, 0.62)], DRL, r=0.005)
        for x in (0.5, 0.66, 0.82):
            lens(m, (s * x, 0.78, nose_z(b, x, 0.78, False) + 0.004), 180 + skin_yaw(b, s * x, 0.78, False) * 0.7, 0.04, mat=TAIL, back=TRIM)
    return m, rig


def thunderline():
    """Vantor Thunderline: an American mid-engined V8 supercar. Broad and squared-off, a vented hood, big side scoops,
    twin bar tail lamps, central stacked exhausts and an active wing."""
    L, r = 4.7, 0.355
    b = Body(L, [(1.48, True), (-1.38, False)], r, 0.3,
             floor=[(-2.35, 0.32), (-2.05, 0.16), (-1.6, 0.11), (1.9, 0.11), (2.35, 0.14)],
             width=[(-2.35, 0.9), (-1.95, 1.04), (-1.3, 1.06), (-0.45, 0.98), (0.5, 0.96), (1.45, 1.0), (2.1, 0.94), (2.35, 0.76)],
             belt=[(-2.35, 0.86), (-1.9, 0.88), (-1.1, 0.86), (-0.2, 0.8), (0.6, 0.75), (1.4, 0.67), (2.05, 0.56), (2.35, 0.44)],
             cabin=[(-2.35, 0), (-1.5, 0.0), (-1.2, 0.08), (-0.7, 0.3), (-0.2, 0.37), (0.3, 0.33), (0.95, 0.09), (1.15, 0.0), (2.35, 0)],
             roof_w=[(-1.4, 0.54), (-0.4, 0.58), (0.5, 0.62), (1.15, 0.74)],
             glass=[(0.18, 1.15), (-1.05, -0.7)],
             side_glass=[(-0.7, 0.8)],
             bulge=0.06, crease=0.48, sill=0.2, nose_round=0.25, tail_round=0.05, end_frac=0.12,
             lights={"head": (1.95, 2.45, 0.6, 0.95, -0.04, 0.02, HEAD), "intake": (-1.05, -0.5, 0.88, 1.2, -0.44, -0.08, TRIM),
                     "grille": (2.1, 2.45, 0.0, 0.85, -0.42, -0.16, TRIM), "tail": (-2.45, -2.25, 0.3, 0.98, -0.06, 0.03, TAIL),
                     "diffuser": (-2.45, -2.15, 0.0, 0.9, -0.75, -0.42, CARBON)})
    m = body_mesh(b)
    inner_shell(m, b, -0.9, 0.95, 0.24)
    rig = []
    finish(m, b, rig, 1.76, style="solid", spokes=5, rear_wider=0.05)
    mirrors(m, 1.04, 0.88, 0.58)
    for s in (1, -1):
        obox(m, TRIM, (s * 0.35, deck_y(b, 1.55) + 0.015, 1.55), (0.3, 0.012, 0.32), rx=-6)
        for k in range(4):
            obox(m, PAINT, (s * 0.35, deck_y(b, 1.55) + 0.028, 1.45 + k * 0.07), (0.28, 0.01, 0.02))
    louvres(m, b, -1.9, -1.3, 6, 0.85, TRIM)
    diffuser(m, b, fins=5, width=1.6)
    for y in (0.48, 0.6):
        tube(m, CHROME, (0.0, y, -2.25), (0.0, y, -2.42), 0.05, 12)
    plate(m, -2.36, 0.32, False)
    rig += cockpit(m, b, -0.18, 0.55, 0.81, screen=False)
    light_kit(m, b, 0.56, [0.74], lens_r=0.036, ind_front=(0.86, 0.5), tail_y=0.8, rev_x=0.22)
    for s in (1, -1):
        skin_line(m, b, [(s * 0.58, 0.6), (s * 0.92, 0.6)], DRL)
        skin_line(m, b, [(s * 0.35, 0.86), (s * 0.95, 0.86)], TAIL, front=False, r=0.013)
        skin_line(m, b, [(s * 0.35, 0.79), (s * 0.95, 0.79)], TAIL, front=False, r=0.013)
    rig.append(wing_part("thunderline", b, 1.75, 0.24, -2.0, chord=0.3, uprights=0.55))
    return m, rig


def overdrive():
    """Vantor Overdrive: a supercharged muscle saloon. Upright and square-shouldered, a power-dome hood with a scoop,
    a full-width blacked-out grille with a light bar, quad round tail lamps and twin big pipes."""
    L, r = 5.05, 0.36
    b = Body(L, [(1.58, True), (-1.48, False)], r, 0.27,
             floor=[(-2.52, 0.38), (-2.25, 0.2), (-1.8, 0.15), (2.0, 0.15), (2.52, 0.24)],
             width=[(-2.52, 0.84), (-2.25, 0.96), (-1.45, 0.99), (0.0, 0.97), (1.55, 0.98), (2.3, 0.94), (2.52, 0.82)],
             belt=[(-2.52, 0.96), (-2.3, 1.0), (-1.5, 1.0), (0.0, 0.98), (1.3, 0.95), (2.3, 0.9), (2.52, 0.82)],
             cabin=[(-2.52, 0), (-1.75, 0.0), (-1.6, 0.04), (-1.15, 0.36), (-0.8, 0.43), (0.3, 0.44), (0.85, 0.26), (1.15, 0.02), (1.25, 0.0), (2.52, 0)],
             roof_w=[(-1.6, 0.64), (-0.5, 0.68), (0.6, 0.68), (1.2, 0.76)],
             glass=[(-1.6, -0.9), (0.55, 1.2)],
             side_glass=[(-1.05, -0.12), (-0.06, 0.88)],
             bulge=0.05, crease=0.7, sill=0.27, nose_round=0.1, tail_round=0.05, end_frac=0.08,
             lights={"head": (2.3, 2.6, 0.6, 0.97, -0.1, 0.0, HEAD), "grille": (2.35, 2.6, 0.0, 0.62, -0.42, 0.0, TRIM),
                     "tail": (-2.6, -2.4, 0.0, 0.98, -0.12, -0.02, TRIM)})
    m = body_mesh(b, n=130)
    inner_shell(m, b, -1.6, 1.0, 0.32)
    rig = []
    finish(m, b, rig, 1.7, style="solid", spokes=5)
    mirrors(m, 1.02, 1.04, 0.86)
    for z in np.linspace(1.1, 2.1, 6):
        obox(m, PAINT, (0, deck_y(b, z) + 0.035, z), (0.62, 0.06, 0.22))
    obox(m, TRIM, (0, deck_y(b, 1.9) + 0.09, 1.9), (0.42, 0.08, 0.1))
    obox(m, CARBON, (0, deck_y(b, -2.38) + 0.03, -2.38), (1.6, 0.03, 0.14), rx=10)
    quad_exhaust(m, 0.3, -2.5, [0.62, -0.62], r=0.06)
    plate(m, 2.53, 0.42, True); plate(m, -2.53, 0.7, False)
    for s in (1, -1):
        for z in (0.35, -0.6):
            box(m, CHROME, (s * 0.975, 0.88, z), (0.012, 0.025, 0.15))
    rig += cockpit(m, b, 0.1, 0.95, 0.97, rear=-0.88)
    light_kit(m, b, 0.82, [0.66, 0.82], lens_r=0.05, ind_front=(0.9, 0.7), tail_y=0.9, rev_x=0.2,
              round_tails=[(0.55, 0.9, 0.06), (0.8, 0.9, 0.06)], chmsl=(-1.65, roof_y(b, -1.65) - 0.02, 0.35))
    skin_line(m, b, [(x, 0.92) for x in np.linspace(-0.55, 0.55, 9)], DRL, r=0.006)
    return m, rig


def ion():
    """Voltara Ion: an electric hypercar. A teardrop glass canopy, smooth closed flanks with a single crisp crease,
    a full-width light bar front and back, aero wheels, butterfly doors (game), an active wing."""
    L, r = 4.7, 0.35
    b = Body(L, [(1.45, True), (-1.38, False)], r, 0.29,
             floor=[(-2.35, 0.3), (-2.05, 0.14), (-1.6, 0.1), (1.9, 0.1), (2.35, 0.13)],
             width=[(-2.35, 0.8), (-1.95, 1.0), (-1.3, 1.03), (-0.4, 0.95), (0.5, 0.94), (1.45, 0.99), (2.1, 0.9), (2.35, 0.64)],
             belt=[(-2.35, 0.8), (-1.9, 0.83), (-1.1, 0.81), (-0.2, 0.75), (0.6, 0.7), (1.4, 0.6), (2.05, 0.46), (2.35, 0.34)],
             cabin=[(-2.35, 0), (-1.75, 0.0), (-1.4, 0.06), (-0.85, 0.25), (-0.25, 0.36), (0.3, 0.32), (0.95, 0.07), (1.15, 0.0), (2.35, 0)],
             roof_w=[(-1.6, 0.42), (-0.4, 0.56), (0.5, 0.6), (1.1, 0.72)],
             glass=[(0.2, 1.15), (-1.35, -0.85)],
             side_glass=[(-0.95, 0.85)],
             bulge=0.04, crease=0.52, sill=0.2, nose_round=0.95, tail_round=0.6, end_frac=0.22,
             lights={"splitter": (2.1, 2.45, 0.0, 0.95, -0.44, -0.22, CARBON), "diffuser": (-2.45, -2.1, 0.0, 0.9, -0.72, -0.42, CARBON),
                     "duct": (-1.1, -0.55, 0.92, 1.2, -0.3, -0.12, TRIM)})
    m = body_mesh(b, n=140)
    inner_shell(m, b, -0.95, 0.95, 0.22)
    rig = []
    add_wheels(m, b, 1.72, "aero", rig, rear_wider=0.04)
    for s in (1, -1):
        tube(m, PAINT, (s * 0.88, 0.78, 0.55), (s * 1.02, 0.76, 0.5), 0.012, 6)
        obox(m, TRIM, (s * 1.04, 0.76, 0.5), (0.07, 0.04, 0.12))       # camera mirrors
    diffuser(m, b, fins=8, width=1.6)
    plate(m, -2.36, 0.3, False)
    rig += cockpit(m, b, -0.2, 0.55, 0.74, screen=True, wheel_r=0.15)
    W = float(b.width(2.0))
    skin_line(m, b, [(x, 0.47) for x in np.linspace(-W * 0.86, W * 0.86, 15)], DRL, r=0.008)
    for s in (1, -1):
        skin_line(m, b, [(s * 0.6, 0.45), (s * 0.8, 0.45)], HEAD, r=0.018)
        lamp(m, b, s * 0.88, 0.42, (0.09, 0.02, 0.02), INDICATOR if s > 0 else IND_R, True)
        lamp(m, b, s * 0.2, 0.62, (0.08, 0.025, 0.02), REVERSE, False)
    Wt = float(b.width(-2.1))
    skin_line(m, b, [(x, 0.74) for x in np.linspace(-Wt * 0.82, Wt * 0.82, 15)], TAIL, front=False, r=0.012)
    rig.append(wing_part("ion", b, 1.6, 0.2, -1.9, chord=0.28, uprights=0.5))
    return m, rig


def lumen():
    """Voltara Lumen: an electric grand-touring saloon. A long, smooth fastback with four doors, flush handles, a
    closed nose with a light bar that wraps into the wings, a full-width tail bar and aero wheels."""
    L, r = 5.02, 0.35
    b = Body(L, [(1.55, True), (-1.5, False)], r, 0.25,
             floor=[(-2.51, 0.36), (-2.2, 0.18), (-1.85, 0.13), (2.05, 0.13), (2.51, 0.2)],
             width=[(-2.51, 0.74), (-2.2, 0.93), (-1.45, 0.97), (0.0, 0.96), (1.45, 0.96), (2.15, 0.9), (2.51, 0.68)],
             belt=[(-2.51, 0.84), (-2.3, 0.92), (-1.55, 0.94), (0.0, 0.9), (1.0, 0.84), (1.95, 0.76), (2.35, 0.66), (2.51, 0.55)],
             cabin=[(-2.51, 0), (-2.3, 0.0), (-2.12, 0.05), (-1.45, 0.29), (-0.7, 0.43), (0.1, 0.44), (0.6, 0.34), (1.12, 0.05), (1.25, 0.0), (2.51, 0)],
             roof_w=[(-1.9, 0.56), (-0.5, 0.66), (0.5, 0.66), (1.22, 0.76)],
             glass=[(-2.12, -1.3), (0.6, 1.22)],
             side_glass=[(-1.4, -0.12), (-0.02, 0.95)],
             bulge=0.035, crease=0.62, sill=0.25, nose_round=0.85, tail_round=0.4,
             lights={"intake": (2.25, 2.6, 0.0, 0.75, -0.48, -0.32, TRIM), "diffuser": (-2.6, -2.3, 0.0, 0.85, -0.6, -0.45, TRIM)})
    m = body_mesh(b)
    inner_shell(m, b, -1.6, 1.05, 0.3)
    rig = []
    add_wheels(m, b, 1.64, "aero", rig)
    mirrors(m, 0.98, 0.96, 0.9)
    plate(m, 2.52, 0.36, True); plate(m, -2.52, 0.55, False)
    for s in (1, -1):
        for z in (0.35, -0.65):
            box(m, TRIM, (s * 0.955, 0.82, z), (0.006, 0.018, 0.17))
    rig += cockpit(m, b, 0.05, 0.92, 0.9, rear=-0.95, wheel_r=0.16)
    W = float(b.width(2.2))
    skin_line(m, b, [(x, 0.62) for x in np.linspace(-W * 0.92, W * 0.92, 17)], DRL, r=0.007)
    for s in (1, -1):
        skin_line(m, b, [(s * 0.65, 0.58), (s * 0.85, 0.58)], HEAD, r=0.016)
        lamp(m, b, s * 0.86, 0.54, (0.1, 0.02, 0.02), INDICATOR if s > 0 else IND_R, True)
        lamp(m, b, s * 0.3, 0.72, (0.08, 0.025, 0.02), REVERSE, False)
    Wt = float(b.width(-2.3))
    skin_line(m, b, [(x, 0.86) for x in np.linspace(-Wt * 0.85, Wt * 0.85, 17)], TAIL, front=False, r=0.011)
    obox(m, TAIL, (0, roof_y(b, -2.1) - 0.03, -2.1), (0.42, 0.025, 0.03))
    return m, rig


# ----------------------------------------------------------------------------------------------------------------
# Bikes
# ----------------------------------------------------------------------------------------------------------------

def bike_wheel(r, w, style="split", spokes=3, front=True):
    return wheel(r, w, rim_frac=0.78, spokes=spokes, spoke_style=style, side=1, caliper=front)


def wire_wheel(r, w, rim_frac=0.82, knobby=False, n=32):
    """A laced wire wheel (thin spokes from a narrow hub to the rim), optionally with knobbly tread."""
    m = Mesh()
    rr = r * rim_frac
    hw = w / 2
    prof = [(r - 0.03 + 0.03 * np.cos(a), hw * 0.86 * np.sin(a)) for a in np.linspace(-np.pi / 2, np.pi / 2, 7)]
    revolve(m, [(rr + 0.01, -hw * 0.75)] + prof + [(rr + 0.01, hw * 0.75)], 36, TYRE, axis="x")
    revolve(m, [(rr * 0.98, hw * 0.5), (rr, hw * 0.45), (rr, -hw * 0.45), (rr * 0.98, -hw * 0.5)], 28, CHROME, axis="x")
    revolve(m, [(0.05, -0.06), (0.05, 0.06), (0.0, 0.06)], 12, CHROME, axis="x")
    for k in range(n):
        a = 2 * np.pi * k / n
        side = 1 if k % 2 else -1
        tube(m, CHROME, (side * 0.05, 0.045 * np.cos(a), 0.045 * np.sin(a)), (side * 0.01, rr * np.cos(a + 0.2), rr * np.sin(a + 0.2)), 0.004, 4)
    revolve(m, [(rr * 0.6, -0.01), (rr * 0.6, 0.01), (0.07, 0.01), (0.07, -0.01)], 20, DISC, axis="x", center=(hw * 0.35, 0, 0))
    if knobby:
        for k in range(28):
            a = 2 * np.pi * k / 28
            for xo in ((-hw * 0.4, hw * 0.4) if k % 2 else (0.0,)):
                obox(m, TYRE, (xo, (r + 0.008) * np.cos(a), (r + 0.008) * np.sin(a)), (0.035, 0.03, 0.04), rx=-np.degrees(a))
    return m


def fairing(m, z0, z1, top0, bot0, width, nose_drop=0.16, head=True):
    """The front fairing: a loft from the tank to a pointed nose; a HEAD band near the tip."""
    secs = []
    zs = np.linspace(z0, z1, 26)
    for z in zs:
        u = (z - z0) / (z1 - z0)
        w = 0.05 + width * np.sin(np.pi * min(1.0, 0.25 + u * 0.8)) ** 0.8
        top = top0 + 0.07 * np.sin(np.pi * u * 0.9) - nose_drop * u ** 4
        bot = bot0 + 0.38 * u ** 1.6
        ring = []
        for a in np.linspace(-np.pi / 2, 3 * np.pi / 2, 17):
            x = w * np.cos(a) * (1.0 if np.sin(a) > -0.2 else 0.8)
            y = (top + bot) / 2 + (top - bot) / 2 * np.sin(a)
            ring.append((x, y, z))
        secs.append(np.array(ring))
    loft(m, secs, lambda i, j: HEAD if (head and zs[i] > z1 - 0.12 and 5 <= j <= 11 and j != 8) else PAINT)


def tail_unit(m, z0, z1, y0, rise, w0, mat_tail=TAIL):
    tail = []
    zs = np.linspace(z0, z1, 14)
    for z in zs:
        u = (z0 - z) / (z0 - z1)
        w = w0 * (1 - u) + 0.035
        y = y0 + rise * u
        tail.append(np.array([(w * np.cos(a), y + 0.08 * np.sin(a) * (1 - 0.4 * u), z) for a in np.linspace(-np.pi / 2, 3 * np.pi / 2, 13)]))
    loft(m, tail, lambda i, j: mat_tail if i >= 12 else PAINT)


def facet_loft(m, keys, mat_fn, n=40):
    """Round 11: a crisp sport-bike shell. `keys` are (z, half width, top, bottom) stations (interpolated smoothly);
    each section is a hexagon-like outline - a rounded spine panel on top, flat upper and lower flanks, a belly - and
    every panel gets its own vertices, so the shell has hard creases (shoulder, waist, chine) instead of one smooth
    blob of shared normals. `mat_fn(u, panel)` picks a material (u = 0 at the rear key, 1 at the front)."""
    K = np.array(keys, float)
    zs = np.linspace(K[0, 0], K[-1, 0], n)
    # Linear between the keys, then smoothed along the length (a smoothstep per span left ripples at every key).
    cols = []
    for col in (1, 2, 3):
        y = np.interp(zs, K[:, 0], K[:, col])
        for _ in range(3):
            y = np.concatenate([[y[0]], (y[:-2] + 2 * y[1:-1] + y[2:]) / 4, [y[-1]]])
        cols.append(y)
    def at(z, col):
        return float(np.interp(z, zs, cols[col - 1]))
    # Corner fractions (x of the half width, y from the bottom 0 to the top 1), going round from the top centre to
    # +x first; the quads are wound for the generator's outward (negative volume) convention.
    spine = [(0.0, 1.0), (0.42, 0.97), (0.7, 0.86)]
    flank = [(0.7, 0.86), (1.0, 0.55)]
    chine = [(1.0, 0.55), (0.78, 0.12)]
    belly = [(0.78, 0.12), (0.35, 0.0), (0.0, -0.02)]
    halves = [spine, flank, chine, belly]
    secs = []
    for z in zs:
        hw, top, bot = at(z, 1), at(z, 2), at(z, 3)
        secs.append((z, hw, top, bot))
    for side in (1, -1):
        for pi, panel in enumerate(halves):
            rings = []
            for z, hw, top, bot in secs:
                pts = panel if side > 0 else panel[::-1]
                rings.append(np.array([(side * fx * hw, bot + fy * (top - bot), z) for fx, fy in pts]))
            u_of = lambda i: (secs[i][0] - zs[0]) / (zs[-1] - zs[0])
            idx = []
            for i, ring in enumerate(rings):
                idx.append([m.add_vertex(p_) for p_ in ring])
            for i in range(len(rings) - 1):
                mat = mat_fn(u_of(i), pi)
                for j in range(len(rings[0]) - 1):
                    a, b, c, d = idx[i][j], idx[i + 1][j], idx[i + 1][j + 1], idx[i][j + 1]
                    m.quad(mat, a, d, c, b)   # mirrored and reversed: the same winding on both sides
    # End caps (the stations there are small): a fan to the section centre.
    for (z, hw, top, bot), mat_end, flip in ((secs[0], mat_fn(0.0, -1), False), (secs[-1], mat_fn(1.0, -1), True)):
        ring = []
        for side in (1, -1):
            for panel in (halves if side > 0 else halves[::-1]):
                pts = panel if side > 0 else panel[::-1]
                for fx, fy in pts:
                    ring.append((side * fx * hw, bot + fy * (top - bot), z))
        c = m.add_vertex((0.0, (top + bot) / 2, z))
        ids = [m.add_vertex(p_) for p_ in ring]
        for k in range(len(ids)):
            a, b = ids[k], ids[(k + 1) % len(ids)]
            if flip:
                m.tri(mat_end, c, a, b)
            else:
                m.tri(mat_end, c, b, a)


def faired_body(m, r, wb, tank_h, fz, wings, lamps):
    """Round 11: one faceted shell from the tail tip to the nose - tail, seat hump, tank, fairing - with the front kept
    clear of the wheel, a raked screen, twin slit lamps in the nose and side vents; replaces the round-9 blobs."""
    th = tank_h
    nose = fz + 0.3
    keys = [(-1.0, 0.035, th + 0.21, th + 0.12),
            (-0.82, 0.08, th + 0.16, th + 0.0),
            (-0.55, 0.12, th + 0.06, th - 0.15),
            (-0.28, 0.14, th + 0.04, 0.66),
            (-0.02, 0.165, th + 0.14, 0.6),
            (0.22, 0.19, th + 0.17, 0.5),
            (0.42, 0.205, th + 0.13, 0.52),
            (0.6, 0.185, th + 0.09, 0.64),
            (fz + 0.1, 0.13, th + 0.0, 0.67),
            (fz + 0.22, 0.075, th - 0.08, 0.72),
            (nose, 0.03, th - 0.13, 0.76)]
    def mat(u, panel):
        z = keys[0][0] + u * (nose - keys[0][0])
        if panel == -1:
            return TAIL if u < 0.5 else TRIM
        if z < -0.9 and panel in (1, 2):
            return TAIL
        if fz + 0.15 < z < fz + 0.25 and panel == 2:
            return HEAD                       # the slit lamps along the nose's lower flank
        if z > fz + 0.25 and panel in (2, 3):
            return TRIM
        if z > nose - 0.05 and panel == 3:
            return TRIM                       # ram-air intake under the nose
        return PAINT
    facet_loft(m, keys, mat)
    # Screen: a raked smoked bubble rising off the nose's spine.
    obox(m, GLASS, (0, th + 0.06, fz + 0.03), (0.2, 0.01, 0.27), rx=33)
    obox(m, TRIM, (0, th + 0.0, fz + 0.115), (0.22, 0.016, 0.03), rx=33)
    # Side vents (three slats each side) and a belly pan under the engine.
    for sd in (1, -1):
        for k in range(3):
            obox(m, TRIM, (sd * 0.2, 0.74 - k * 0.055, 0.44 - k * 0.03), (0.012, 0.018, 0.16), ry=sd * 4)
        obox(m, PAINT, (sd * 0.15, 0.42, 0.12), (0.014, 0.22, 0.5), rz=sd * 12)
    obox(m, PAINT, (0, 0.3, 0.1), (0.26, 0.04, 0.46))
    # Seat pad and the pillion cowl line.
    obox(m, SEAT, (0, th + 0.075, -0.4), (0.22, 0.04, 0.36), rx=-4)
    obox(m, STITCH, (0, th + 0.097, -0.4), (0.006, 0.004, 0.32), rx=-4)
    # Tail tidy: a hugger bracket with the plate and indicators on it.
    tube(m, TRIM, (0, th - 0.05, -0.8), (0, th - 0.2, -0.98), 0.018, 6)
    obox(m, PLATE, (0, th - 0.26, -1.0), (0.16, 0.09, 0.008), rx=-25)
    obox(m, INDICATOR, (0.09, th - 0.18, -0.97), (0.035, 0.02, 0.03))
    obox(m, IND_R, (-0.09, th - 0.18, -0.97), (0.035, 0.02, 0.03))
    if wings:
        for sd in (1, -1):
            obox(m, CARBON, (sd * 0.215, th - 0.12, fz - 0.02), (0.1, 0.01, 0.1), rz=sd * -8)
            obox(m, CARBON, (sd * 0.205, th - 0.06, fz - 0.06), (0.09, 0.01, 0.09), rz=sd * -8)


def superbike(name, r=0.31, wb=1.42, tank_h=0.98, wings=False, exhaust="under", lamps="twin", naked=False, supercharger=False):
    """A superbike: twin-spar frame, fairing (or none), single-sided swingarm, a rider's seat and handlebars."""
    m = Mesh()
    rig = []
    fz, rz = wb * 0.51, -wb * 0.49
    for z, w, front in ((fz, 0.12, True), (rz, 0.2, False)):
        wm = bike_wheel(r, w, "split", 3 if front else 5, front)
        place(m, wm, (0, r, z))
        rig.append((0, (0, r, z), r, w, 1 if front else 0))
    if not naked:
        faired_body(m, r, wb, tank_h, fz, wings, lamps)
    else:
        # Naked: a round headlamp in a nacelle, radiator shrouds.
        ellipsoid(m, PAINT, (0, 1.0, fz - 0.05), (0.11, 0.1, 0.1), rings=8, segments=12)
        lens(m, (0, 1.0, fz + 0.04), 0, 0.075)
        for s in (1, -1):
            obox(m, PAINT, (s * 0.17, 0.78, 0.38), (0.06, 0.24, 0.3), ry=s * 15)
    if naked:
        ellipsoid(m, PAINT, (0, tank_h, -0.02), (0.18, 0.12, 0.3))
        tail_unit(m, -0.25, -0.98, tank_h - 0.06, 0.24, 0.15)
        obox(m, SEAT, (0, tank_h + 0.02, -0.35), (0.25, 0.05, 0.4))
        obox(m, STITCH, (0, tank_h + 0.047, -0.35), (0.006, 0.004, 0.36))
    # Frame spars (inside the faired shell; on show on the naked bike), engine, swingarm.
    for s in (1, -1):
        if naked:
            tube(m, RIM, (s * 0.15, tank_h + 0.04, 0.5), (s * 0.15, 0.68, -0.2), 0.035, 8)
        if naked:
            tube(m, CALIPER, (s * 0.16, tank_h, 0.45), (s * 0.16, 0.55, 0.05), 0.016, 6)
            tube(m, CALIPER, (s * 0.16, 0.55, 0.05), (s * 0.16, 0.95, -0.25), 0.016, 6)
    obox(m, CARBON, (0, 0.55, 0.12), (0.34, 0.36, 0.44))
    for k in range(4):
        tube(m, CHROME, (0.18 - k * 0.12, 0.72, 0.36), (0.18 - k * 0.12, 0.36, 0.42), 0.022, 6)
    if supercharger:
        revolve(m, [(0.0, -0.08), (0.1, -0.08), (0.1, 0.08), (0.0, 0.08)], 18, CHROME, axis="x", center=(0.12, 0.78, 0.0))
    if exhaust == "under":
        obox(m, CHROME, (0, 0.3, -0.25), (0.22, 0.12, 0.34))
        tube(m, TRIM, (0, 0.3, -0.42), (0, 0.3, -0.45), 0.045, 10)
    elif exhaust == "stack":
        tube(m, CHROME, (0.1, 0.4, -0.1), (0.1, tank_h + 0.05, -0.82), 0.04, 10)
        tube(m, CHROME, (-0.1, 0.4, -0.1), (-0.1, tank_h + 0.05, -0.82), 0.04, 10)
    else:
        tube(m, CHROME, (0.12, 0.35, 0.2), (0.17, 0.52, -0.78), 0.065, 12, r2=0.055)
    for s in (1, -1):
        tube(m, CHROME, (s * 0.09, r, fz), (s * 0.09, tank_h + 0.14, fz - 0.24), 0.03, 8)
        tube(m, TRIM, (s * 0.08, tank_h + 0.14, fz - 0.26), (s * 0.3, tank_h + 0.12, fz - 0.32), 0.016, 6)
        obox(m, MIRROR, (s * 0.3, tank_h + 0.24, fz - 0.15), (0.09, 0.05, 0.012))
        tube(m, TRIM, (s * 0.2, tank_h + 0.15, fz - 0.18), (s * 0.29, tank_h + 0.23, fz - 0.15), 0.008, 5)
    tube(m, RIM, (0.12, 0.55, -0.1), (0.12, r, rz), 0.045, 8)
    if naked:
        obox(m, PLATE, (0, 0.62, -1.0), (0.16, 0.09, 0.008), rx=-30)
        obox(m, INDICATOR, (0.12, 0.72, -0.95), (0.04, 0.025, 0.03))
        obox(m, IND_R, (-0.12, 0.72, -0.95), (0.04, 0.025, 0.03))
    obox(m, GAUGE, (0, tank_h + 0.1, fz - 0.12), (0.14, 0.008, 0.08), rx=-30)
    rig.append((3, (0, tank_h + 0.13, fz - 0.27), 0.3, 0.0, 0))
    rig.append((2, (0, tank_h + (0.04 if naked else 0.085), -0.32), 0.0, 0.0, 0))   # round 11: on the new seat pad
    return m, rig


def furia():
    """Fulmara Furia 1200: a V4 superbike - slim twin-lamp nose, small winglets, under-tail exhausts."""
    return superbike("furia", wings=True, exhaust="stack")


def kiba():
    """Akatora Kiba RR: an inline-four superbike - sharp, tall tail, side canister."""
    return superbike("kiba", r=0.305, wb=1.4, tank_h=1.0, exhaust="side")


def pfeil():
    """Stahlberg Pfeil S: winglets, under-engine exhaust, a squat clean shape."""
    return superbike("pfeil", wb=1.45, tank_h=0.96, wings=True, exhaust="under")


def afterburn():
    """Vantor Afterburn: a supercharged naked bike - round lamp, trellis frame, side exhaust."""
    return superbike("afterburn", r=0.31, wb=1.46, tank_h=0.98, naked=True, exhaust="side", supercharger=True)


def doro():
    """Akatora Doro 450: a dirt bike. Tall, slim, long-travel forks, wire wheels with knobbly tyres, a high front
    fender, number boards, an upswept exhaust and a flat bench seat."""
    m = Mesh()
    rig = []
    fz, rz = 0.76, -0.72
    rf, rr_ = 0.36, 0.34
    for z, r, w, front in ((fz, rf, 0.09, True), (rz, rr_, 0.12, False)):
        place(m, wire_wheel(r, w, knobby=True), (0, r, z))
        rig.append((0, (0, r, z), r, w, 1 if front else 0))
    # Frame (single cradle), engine, swingarm.
    tube(m, RIM, (0, 1.12, 0.48), (0, 0.4, 0.15), 0.03, 8)
    tube(m, RIM, (0, 1.12, 0.48), (0, 1.0, -0.3), 0.028, 8)
    obox(m, TRIM, (0, 0.55, 0.05), (0.24, 0.32, 0.34))
    tube(m, CHROME, (0, 0.72, 0.15), (0, 0.85, 0.25), 0.04, 8)
    for s in (1, -1):
        tube(m, RIM, (s * 0.08, 0.55, -0.12), (s * 0.08, rr_, rz), 0.03, 8)
    # Forks, high fender, number board with the lamp.
    for s in (1, -1):
        tube(m, CHROME, (s * 0.08, rf, fz), (s * 0.08, 1.2, 0.48), 0.028, 8)
        tube(m, TRIM, (s * 0.08, 1.24, 0.46), (s * 0.38, 1.27, 0.4), 0.014, 6)
    obox(m, PAINT, (0, 1.02, 0.78), (0.14, 0.012, 0.5), rx=8)
    obox(m, PAINT, (0, 1.12, 0.62), (0.26, 0.24, 0.02), rx=-20)
    lens(m, (0, 1.12, 0.64), 0, 0.045)
    # Shrouds, slim tank, flat seat, rear fender and side plates.
    for s in (1, -1):
        obox(m, PAINT, (s * 0.15, 0.98, 0.25), (0.05, 0.22, 0.38), ry=s * 12)
        obox(m, LIVERY, (s * 0.15, 0.82, -0.6), (0.02, 0.16, 0.24))
    ellipsoid(m, PAINT, (0, 1.06, 0.12), (0.13, 0.09, 0.22))
    obox(m, SEAT, (0, 1.1, -0.3), (0.2, 0.06, 0.72), rx=4)
    obox(m, PAINT, (0, 1.03, -0.82), (0.16, 0.012, 0.42), rx=-12)
    obox(m, TAIL, (0, 0.98, -1.02), (0.08, 0.03, 0.02))
    tube(m, CHROME, (0.12, 0.45, 0.1), (0.14, 0.9, -0.55), 0.035, 10, r2=0.045)
    obox(m, GAUGE, (0, 1.24, 0.42), (0.08, 0.008, 0.05), rx=-30)
    rig.append((3, (0, 1.26, 0.43), 0.38, 0.0, 0))
    rig.append((2, (0, 1.12, -0.2), 0.0, 0.0, 0))
    return m, rig


def drifter():
    """Vantor Drifter 1800: a long, low V-twin cruiser. Teardrop tank, chrome cylinders in a V, pull-back bars,
    forward pegs, a deep rear fender, a fat rear tyre on solid wheels and a big round headlamp."""
    m = Mesh()
    rig = []
    fz, rz = 0.86, -0.82
    r = 0.33
    for z, w, front in ((fz, 0.13, True), (rz, 0.24, False)):
        place(m, wheel(r, w, rim_frac=0.7, spokes=0, spoke_style="aero", side=1, caliper=front), (0, r, z))
        rig.append((0, (0, r, z), r, w, 1 if front else 0))
    # Frame, V-twin, primary cover.
    tube(m, TRIM, (0, 0.95, 0.6), (0, 0.32, 0.25), 0.04, 8)
    tube(m, TRIM, (0, 0.32, 0.25), (0, 0.32, -0.45), 0.035, 8)
    tube(m, TRIM, (0, 0.85, -0.3), (0, 0.32, -0.45), 0.035, 8)
    for a in (-35, 35):
        c = np.array([0, 0.55, 0.0]) + np.array([0, np.cos(np.radians(a)), np.sin(np.radians(a))]) * 0.2
        R = rot(-a, 0, 0)
        for k in range(6):
            p = c + R @ np.array([0, -0.05 + k * 0.025, 0])
            revolve(m, [(0.0, -0.005), (0.085 - (k % 2) * 0.01, -0.005), (0.085 - (k % 2) * 0.01, 0.005), (0.0, 0.005)], 14, CHROME, axis="y", center=tuple(p))
    revolve(m, [(0.0, -0.06), (0.14, -0.06), (0.14, 0.06), (0.0, 0.06)], 20, CHROME, axis="x", center=(-0.13, 0.42, 0.0))
    # Tank, seat, fenders.
    ellipsoid(m, PAINT, (0, 0.92, 0.25), (0.17, 0.11, 0.32))
    obox(m, CHROME, (0, 1.02, 0.25), (0.02, 0.01, 0.4))
    ellipsoid(m, SEAT, (0, 0.78, -0.28), (0.2, 0.06, 0.3), rings=8, segments=12)
    obox(m, STITCH, (0, 0.83, -0.28), (0.006, 0.01, 0.45))
    pts = [(0, r + (r + 0.07) * np.sin(a), rz + (r + 0.07) * np.cos(a)) for a in np.linspace(0.3, 2.6, 11)]
    for p0, p1 in zip(pts[:-1], pts[1:]):
        obox(m, PAINT, tuple((np.array(p0) + p1) / 2), (0.3, 0.014, float(np.linalg.norm(np.subtract(p1, p0))) + 0.01),
             rx=-np.degrees(np.arctan2(p1[1] - p0[1], p1[2] - p0[2])))
    pts = [(0, r + (r + 0.05) * np.sin(a), fz + (r + 0.05) * np.cos(a)) for a in np.linspace(0.6, 2.3, 8)]
    for p0, p1 in zip(pts[:-1], pts[1:]):
        obox(m, PAINT, tuple((np.array(p0) + p1) / 2), (0.18, 0.012, float(np.linalg.norm(np.subtract(p1, p0))) + 0.01),
             rx=-np.degrees(np.arctan2(p1[1] - p0[1], p1[2] - p0[2])))
    # Raked forks, lamp, pull-back bars, forward pegs, twin pipes.
    for s in (1, -1):
        tube(m, CHROME, (s * 0.1, r, fz), (s * 0.1, 1.05, 0.58), 0.032, 10)
        tube(m, CHROME, (s * 0.06, 1.07, 0.56), (s * 0.3, 1.18, 0.44), 0.014, 6)
        tube(m, CHROME, (s * 0.3, 1.18, 0.44), (s * 0.36, 1.12, 0.3), 0.014, 6)
        tube(m, CHROME, (s * 0.12, 0.28, 0.48), (s * 0.32, 0.28, 0.5), 0.014, 6)
        tube(m, CHROME, (s * 0.12 if s > 0 else -0.12, 0.38 - (0.05 if s < 0 else 0), 0.05), (s * 0.15, 0.32 - (0.05 if s < 0 else 0), -1.05), 0.04, 10)
    ellipsoid(m, CHROME, (0, 0.98, 0.72), (0.12, 0.12, 0.09), rings=8, segments=14)
    lens(m, (0, 0.98, 0.8), 0, 0.09)
    for s in (1, -1):
        lens(m, (s * 0.18, 0.92, 0.72), 0, 0.03, mat=INDICATOR if s > 0 else IND_R)
    obox(m, TAIL, (0, 0.72, -1.13), (0.12, 0.04, 0.03))
    obox(m, PLATE, (0, 0.55, -1.12), (0.18, 0.1, 0.008))
    obox(m, GAUGE, (0, 1.05, 0.3), (0.09, 0.006, 0.09))
    rig.append((3, (0, 1.16, 0.36), 0.38, 0.0, 0))
    rig.append((2, (0, 0.8, -0.24), 0.0, 0.0, 0))
    return m, rig


# ----------------------------------------------------------------------------------------------------------------
# Aircraft (nose +z; ground at y = 0 on the gear; all civilian)
# ----------------------------------------------------------------------------------------------------------------

def fuselage(m, z0, z1, keys_w, keys_top, keys_bot, glass=None, livery=None, n=40, seg=20):
    """A lofted fuselage: width / top / bottom tables (z, value); `glass(z, angle)` picks windows."""
    wf, tf, bf = V.curve(keys_w), V.curve(keys_top), V.curve(keys_bot)
    zs = np.linspace(z0, z1, n)
    secs = []
    for z in zs:
        w, t, b_ = max(float(wf(z)), 0.02), float(tf(z)), float(bf(z))
        cy, hy = (t + b_) / 2, max((t - b_) / 2, 0.02)
        ring = []
        for a in np.linspace(-np.pi / 2, 3 * np.pi / 2, seg + 1):
            ring.append((w * np.cos(a), cy + hy * np.sin(a), z))
        secs.append(np.array(ring))

    def mat(i, j):
        z = (zs[i] + zs[min(i + 1, len(zs) - 1)]) / 2
        a = -np.pi / 2 + 2 * np.pi * (j + 0.5) / seg
        if glass and glass(z, a):
            return GLASS
        if livery and livery(z, a):
            return LIVERY
        return PAINT
    loft(m, secs, mat)


def wing(m, root_z, y, span, root_c, tip_c, sweep, dihedral=3.0, thick=0.12, mat=PAINT, both_sides=True, x0=0.0):
    """A tapered wing panel per side: root chord at x0, tip at span; sweep in metres the tip trails; dihedral degrees."""
    for s in ((1, -1) if both_sides else (1,)):
        secs = []
        for u in np.linspace(0, 1, 6):
            x = s * (x0 + span * u)
            c = root_c + (tip_c - root_c) * u
            zl = root_z - sweep * u
            yy = y + span * u * np.tan(np.radians(dihedral))
            t = thick * (1 - 0.5 * u)
            pts = []
            for k in range(13):
                a = 2 * np.pi * k / 12
                pts.append((x, yy + t / 2 * np.sin(a) * (1 if np.sin(a) > 0 else 0.5), zl + c / 2 * np.cos(a) - c * 0.1))
            secs.append(np.array(pts))
        if s > 0:
            secs = secs[::-1]
        loft(m, secs, lambda i, j: mat)


def gear_leg(m, at, length, r=0.18, w=0.12):
    x, y, z = at
    tube(m, CHROME, (x, y, z), (x, y - length + r, z), 0.035, 8)
    revolve(m, [(r * 0.55, -w / 2), (r, -w / 2), (r, w / 2), (r * 0.55, w / 2)], 18, TYRE, axis="x", center=(x, y - length + r, z))
    revolve(m, [(0.0, -w * 0.52), (r * 0.55, -w * 0.52), (r * 0.55, w * 0.52), (0.0, w * 0.52)], 12, RIM, axis="x", center=(x, y - length + r, z))


def blades(n, radius, chord, axis="z", twist=12, hub_r=0.12, spinner=True):
    """A propeller / rotor centred at the origin, spinning about `axis`."""
    m = Mesh()
    for k in range(n):
        a = 2 * np.pi * k / n
        tmp = Mesh()
        obox(tmp, TRIM, (0, radius * 0.55, 0), (chord, radius * 0.9, chord * 0.12), ry=twist)
        obox(tmp, LIVERY, (0, radius * 0.97, 0), (chord * 1.01, radius * 0.06, chord * 0.13), ry=twist)
        R = rot(0, 0, np.degrees(a)) if axis == "z" else rot(0, np.degrees(a), 0) @ rot(90, 0, 0) if axis == "y" else rot(np.degrees(a), 0, 0) @ rot(0, 0, 90)
        m.merge(tmp, transform=lambda p, R=R: R @ p)
    if spinner:
        if axis == "z":
            revolve(m, [(0.0, -0.06), (hub_r, -0.06), (hub_r, -0.02), (hub_r * 0.6, 0.12), (0.0, 0.25)], 16, CHROME, axis="z")
        elif axis == "y":
            revolve(m, [(0.0, 0.1), (hub_r, 0.05), (hub_r, -0.05), (0.0, -0.05)], 14, TRIM, axis="y")
        else:
            revolve(m, [(0.0, 0.04), (hub_r, 0.03), (hub_r, -0.03), (0.0, -0.04)], 10, TRIM, axis="x")
    return m


def pilot_seat(m, x, y, z, rig_list, front=True):
    seat(m, x, y, z, w=0.5, back_h=0.6, stitch=True)
    if front:
        rig_list.append((2, (x, y + 0.06, z), 0.0, 0.0, 0))


def wren():
    """Skywright Wren 180: a four-seat high-wing touring plane. Strut-braced wing, fixed tricycle gear with spats,
    a cowled engine with a two-blade propeller, big cabin windows."""
    m = Mesh()
    rig = []
    gear_h = 1.15
    fuselage(m, -4.3, 2.0,
             keys_w=[(-4.3, 0.06), (-3.0, 0.22), (-1.0, 0.5), (0.4, 0.58), (1.4, 0.52), (2.0, 0.36)],
             keys_top=[(-4.3, 1.75), (-3.0, 1.82), (-0.9, 2.1), (0.2, 2.35), (0.9, 2.3), (1.4, 1.95), (2.0, 1.55)],
             keys_bot=[(-4.3, 1.62), (-3.0, 1.35), (-1.0, 0.95), (0.6, 0.82), (1.6, 0.92), (2.0, 1.2)],
             glass=lambda z, a: (-1.0 < z < 1.0 and 0.05 < abs(np.sin(a)) and np.sin(a) > 0.15 and abs(np.cos(a)) > 0.45) or (0.75 < z < 1.2 and np.sin(a) > 0.2))
    wing(m, 0.55, 2.38, 5.4, 1.5, 1.2, 0.05, dihedral=1.5, thick=0.16, x0=0.4)
    obox(m, PAINT, (0, 2.38, 0.5), (0.9, 0.12, 1.5))
    for s in (1, -1):
        tube(m, TRIM, (s * 0.5, 1.0, 0.3), (s * 2.6, 2.3, 0.5), 0.035, 6)
        obox(m, TAIL, (s * 5.8, 2.52, 0.4), (0.06, 0.06, 0.1)) if s < 0 else obox(m, SIGN, (s * 5.8, 2.52, 0.4), (0.06, 0.06, 0.1))
    # Tail: fin and stabiliser.
    secs = []
    for y, c, zt in ((1.75, 1.4, -3.6), (3.0, 0.75, -4.2)):
        secs.append(np.array([(0.06 * np.sin(2 * np.pi * k / 12), y, zt + c / 2 * np.cos(2 * np.pi * k / 12)) for k in range(13)]))
    loft(m, secs, lambda i, j: PAINT)
    wing(m, -3.9, 1.75, 1.6, 0.9, 0.55, 0.25, dihedral=0, thick=0.07)
    # Gear with spats.
    for x, z, l in ((0.0, 1.55, 0.6), (1.05, -0.3, 0.75), (-1.05, -0.3, 0.75)):
        tube(m, TRIM, (np.sign(x) * 0.45, 0.95, z), (x, 0.3, z), 0.03, 6)
        gear_leg(m, (x, 0.35, z), 0.35, r=0.2, w=0.13)
        ellipsoid(m, PAINT, (x, 0.24, z), (0.12, 0.17, 0.36), rings=6, segments=10)
    # Cowl and exhaust; interior.
    revolve(m, [(0.0, 2.2), (0.12, 2.18), (0.33, 2.05), (0.4, 1.9)], 18, TRIM, axis="z", center=(0, 1.55, 0))
    tube(m, CHROME, (0.3, 1.0, 1.6), (0.35, 0.9, 1.2), 0.03, 6)
    obox(m, DASH, (0, 1.65, 1.1), (0.95, 0.25, 0.25))
    obox(m, GAUGE, (0, 1.68, 0.97), (0.7, 0.14, 0.01), rx=-10)
    pilot_seat(m, 0.26, 1.0, 0.2, rig)
    seat(m, -0.26, 1.0, 0.2, w=0.46)
    seat(m, 0, 1.0, -0.7, w=0.9, bench=True)
    part("wren", "r0", blades(2, 0.95, 0.15, axis="z", hub_r=0.14))
    rig.append((7, (0, 1.55, 2.22), 0.95, 0, 0 << 2))
    rig.append((4, (0.26, 1.85, 0.05), 0.0, 0.0, 0))
    return m, rig


def altair():
    """Skywright Altair 7: a twin-engined business jet. A long slim fuselage with a row of oval windows, low swept
    wings with raked winglets, two engine pods on the rear fuselage, a T-tail and retractable gear."""
    m = Mesh()
    rig = []
    fuselage(m, -7.6, 7.2,
             keys_w=[(-7.6, 0.08), (-6.3, 0.45), (-4.0, 0.88), (-1.0, 0.95), (3.5, 0.95), (5.6, 0.8), (6.7, 0.45), (7.2, 0.05)],
             keys_top=[(-7.6, 2.5), (-6.3, 2.55), (-4.0, 2.75), (-1.0, 2.85), (3.5, 2.85), (5.4, 2.7), (6.4, 2.25), (7.2, 1.7)],
             keys_bot=[(-7.6, 2.3), (-6.3, 1.9), (-4.0, 1.25), (-1.0, 1.0), (3.5, 1.0), (5.6, 1.12), (6.7, 1.35), (7.2, 1.6)],
             glass=lambda z, a: (5.45 < z < 6.3 and np.sin(a) > 0.25) or (-3.5 < z < 4.2 and 0.0 < np.sin(a) < 0.45 and (int((z + 3.5) / 0.9) % 1 == 0) and ((z + 3.5) % 0.9) < 0.45),
             livery=lambda z, a: -0.25 < np.sin(a) < -0.1, n=70, seg=24)
    wing(m, 0.9, 1.25, 7.0, 3.2, 1.1, 2.6, dihedral=4.5, thick=0.3, x0=0.6)
    for s in (1, -1):
        obox(m, PAINT, (s * 7.65, 2.05, -1.95), (0.06, 1.1, 0.9), rz=s * 15, rx=-20)   # winglets
        obox(m, SIGN if s > 0 else TAIL, (s * 7.65, 1.75, -1.6), (0.07, 0.07, 0.1))
        # Rear-mounted engine pods.
        revolve(m, [(0.0, -1.45), (0.32, -1.35), (0.5, -0.9), (0.55, 0.3), (0.5, 0.8), (0.42, 0.95)], 20, PAINT, axis="z", center=(s * 1.55, 2.6, -4.6))
        revolve(m, [(0.42, 0.95), (0.38, 0.9), (0.0, 0.8)], 20, TRIM, axis="z", center=(s * 1.55, 2.6, -4.6))
        revolve(m, [(0.44, 0.97), (0.47, 0.95), (0.45, 0.9)], 20, CHROME, axis="z", center=(s * 1.55, 2.6, -4.6))
        obox(m, PAINT, (s * 1.0, 2.6, -4.6), (0.9, 0.18, 1.0))
    # T-tail.
    secs = []
    for y, c, zt in ((2.6, 2.6, -6.3), (5.0, 1.3, -7.5)):
        secs.append(np.array([(0.09 * np.sin(2 * np.pi * k / 12), y, zt + c / 2 * np.cos(2 * np.pi * k / 12)) for k in range(13)]))
    loft(m, secs, lambda i, j: PAINT)
    wing(m, -7.5, 5.0, 2.7, 1.3, 0.7, 0.8, dihedral=-2, thick=0.1)
    obox(m, DASH, (0, 1.75, 5.3), (1.3, 0.3, 0.35))
    obox(m, GAUGE, (0, 1.82, 5.13), (1.1, 0.18, 0.01), rx=-10)
    pilot_seat(m, 0.38, 1.2, 4.5, rig)
    seat(m, -0.38, 1.2, 4.5, w=0.5)
    for z in (2.5, 0.8, -0.9):
        for s in (1, -1):
            seat(m, s * 0.45, 1.1, z, w=0.55)
    # Gear (separate part, retracts).
    g = Mesh()
    for x, z, l in ((0.0, 5.6, 1.0), (1.4, 0.2, 1.25), (-1.4, 0.2, 1.25)):
        gear_leg(g, (x, 1.25, z), 1.25, r=0.3 if x else 0.36, w=0.2)
    part("altair", "gear", g)
    rig.append((8, (0, 0, 0), 0.0, 0.0, 0))
    rig.append((4, (0.38, 2.15, 4.4), 0.0, 0.0, 0))
    rig.append((11, (1.55, 2.6, -6.1), 0.45, 0.0, 0))   # exhaust points (heat shimmer / sound)
    return m, rig


def starling():
    """Skywright Starling: a two-seat aerobatic air-show jet (civilian, unarmed). Tandem bubble canopy, mid wings with
    smoke pods at the tips, side intakes, a single swept fin, and a bold stripe livery."""
    m = Mesh()
    rig = []
    fuselage(m, -5.4, 5.6,
             keys_w=[(-5.4, 0.32), (-4.0, 0.52), (-1.5, 0.66), (1.0, 0.6), (3.0, 0.45), (4.8, 0.25), (5.6, 0.03)],
             keys_top=[(-5.4, 1.85), (-4.0, 1.95), (-1.5, 2.05), (1.0, 2.1), (3.0, 2.0), (4.8, 1.75), (5.6, 1.55)],
             keys_bot=[(-5.4, 1.45), (-4.0, 1.2), (-1.5, 1.05), (1.0, 1.0), (3.0, 1.1), (4.8, 1.3), (5.6, 1.5)],
             livery=lambda z, a: (abs(np.cos(a)) > 0.7 and -0.15 < np.sin(a) < 0.15) or (z > 4.4 and np.sin(a) > -0.2),
             n=50, seg=22)
    # Tandem bubble canopy.
    ellipsoid(m, GLASS, (0, 2.1, 1.7), (0.5, 0.48, 1.9), rings=10, segments=18, cut=lambda p: p[1] < 2.08)
    obox(m, TRIM, (0, 2.45, 1.4), (0.06, 0.06, 0.06))
    for z in (2.4, 1.0):
        seat(m, 0, 1.35, z, w=0.5, back_h=0.65)
        obox(m, DASH, (0, 1.85, z + 0.75), (0.6, 0.18, 0.2))
        obox(m, GAUGE, (0, 1.9, z + 0.64), (0.45, 0.13, 0.01), rx=-10)
        tube(m, TRIM, (0, 1.3, z + 0.5), (0, 1.62, z + 0.42), 0.02, 6)
    rig.append((2, (0, 1.42, 2.4), 0.0, 0.0, 0))
    rig.append((4, (0, 2.08, 2.3), 0.0, 0.0, 0))
    wing(m, 0.0, 1.45, 4.0, 2.6, 1.0, 1.4, dihedral=-1.5, thick=0.18, x0=0.5)
    for s in (1, -1):
        revolve(m, [(0.0, -0.9), (0.12, -0.8), (0.12, 0.6), (0.0, 0.9)], 12, LIVERY2, axis="z", center=(s * 4.55, 1.35, -1.0))
        obox(m, SIGN if s > 0 else TAIL, (s * 4.55, 1.35, -0.1), (0.05, 0.05, 0.05))
        # Intakes.
        revolve(m, [(0.0, -0.2), (0.32, -0.15), (0.35, 0.6), (0.3, 0.7)], 14, PAINT, axis="z", center=(s * 0.75, 1.6, 0.0))
        revolve(m, [(0.3, 0.7), (0.26, 0.62), (0.0, 0.5)], 14, TRIM, axis="z", center=(s * 0.75, 1.6, 0.0))
    # Fin and tailplanes.
    secs = []
    for y, c, zt in ((1.95, 2.4, -4.2), (3.9, 1.0, -5.2)):
        secs.append(np.array([(0.07 * np.sin(2 * np.pi * k / 12), y, zt + c / 2 * np.cos(2 * np.pi * k / 12)) for k in range(13)]))
    loft(m, secs, lambda i, j: LIVERY if i == 1 else PAINT)
    wing(m, -4.6, 1.6, 2.1, 1.4, 0.6, 0.9, dihedral=-4, thick=0.08)
    revolve(m, [(0.42, -5.6), (0.38, -5.4), (0.0, -5.35)], 14, TRIM, axis="z", center=(0, 1.65, 0))
    g = Mesh()
    for x, z, l in ((0.0, 3.6, 1.0), (1.3, -0.6, 1.0), (-1.3, -0.6, 1.0)):
        gear_leg(g, (x, 1.1, z), 1.1, r=0.26, w=0.15)
    part("starling", "gear", g)
    rig.append((8, (0, 0, 0), 0.0, 0.0, 0))
    rig.append((11, (0, 1.65, -5.4), 0.4, 0.0, 0))
    return m, rig


def heli_body(m, L0, L1, w, top, bot, glass_z, boom_end, boom_y):
    fuselage(m, L0, L1,
             keys_w=[(L0, w * 0.55), (L0 + 0.6, w * 0.95), ((L0 + L1) / 2, w), (L1 - 0.8, w * 0.85), (L1, w * 0.2)],
             keys_top=[(L0, top - 0.2), (L0 + 0.6, top), (L1 - 0.9, top), (L1 - 0.3, top - 0.45), (L1, (top + bot) / 2)],
             keys_bot=[(L0, bot + 0.3), (L0 + 0.6, bot), (L1 - 0.6, bot), (L1, (top + bot) / 2 - 0.05)],
             glass=lambda z, a: z > glass_z and (np.sin(a) > -0.6 or z > L1 - 0.5), n=40, seg=22)
    tube(m, PAINT, (0, boom_y, L0 + 0.3), (0, boom_y + 0.15, boom_end), 0.22, 14, r2=0.1)


def firefly():
    """Skywright Firefly: a light two-seat helicopter. A bubble cabin, skids, a slim tail boom with a two-blade tail
    rotor and a two-blade main rotor on a short mast."""
    m = Mesh()
    rig = []
    fuselage(m, -0.9, 1.4,
             keys_w=[(-0.9, 0.45), (-0.3, 0.68), (0.5, 0.72), (1.1, 0.6), (1.4, 0.2)],
             keys_top=[(-0.9, 1.95), (-0.3, 2.15), (0.5, 2.2), (1.1, 1.95), (1.4, 1.5)],
             keys_bot=[(-0.9, 0.8), (-0.3, 0.6), (0.5, 0.58), (1.1, 0.7), (1.4, 1.1)],
             glass=lambda z, a: z > -0.1 and (np.sin(a) > -0.55 or z > 1.0), n=30, seg=22)
    tube(m, PAINT, (0, 1.2, -0.85), (0, 1.45, -5.2), 0.2, 12, r2=0.07)
    obox(m, PAINT, (0, 1.85, -4.95), (0.05, 0.85, 0.42), rx=-20)
    obox(m, PAINT, (0, 1.42, -4.6), (1.2, 0.04, 0.32))
    obox(m, PAINT, (0, 2.3, -0.3), (0.7, 0.35, 1.1))
    tube(m, TRIM, (0, 2.45, -0.15), (0, 2.75, -0.15), 0.06, 10)
    for s in (1, -1):
        tube(m, CHROME, (s * 0.85, 0.08, -1.0), (s * 0.85, 0.08, 1.3), 0.04, 8)
        tube(m, CHROME, (s * 0.85, 0.08, 1.3), (s * 0.85, 0.2, 1.55), 0.04, 8)
        for z in (-0.4, 0.8):
            tube(m, CHROME, (s * 0.85, 0.08, z), (s * 0.45, 0.62, z), 0.03, 6)
        obox(m, SIGN if s > 0 else TAIL, (s * 0.65, 1.3, 0.0), (0.04, 0.04, 0.04))
    obox(m, DASH, (0, 1.05, 0.95), (0.9, 0.3, 0.3))
    obox(m, GAUGE, (0, 1.12, 0.8), (0.7, 0.18, 0.01), rx=-15)
    pilot_seat(m, 0.3, 0.8, 0.1, rig)
    seat(m, -0.3, 0.8, 0.1, w=0.46)
    tube(m, TRIM, (0.3, 0.6, 0.45), (0.3, 0.95, 0.55), 0.018, 6)
    part("firefly", "r0", blades(2, 4.2, 0.25, axis="y", twist=6, hub_r=0.18))
    part("firefly", "r1", blades(2, 0.6, 0.1, axis="x", twist=8, hub_r=0.06))
    rig.append((7, (0, 2.8, -0.15), 4.2, 1, 0 << 2))
    rig.append((7, (0.1, 1.85, -5.0), 0.6, 2, 1 << 2))
    rig.append((4, (0.3, 1.6, 0.1), 0.0, 0.0, 0))
    return m, rig


def aurelia():
    """Skywright Aurelia 9: a big luxury twin-turbine helicopter. A long cabin with a sliding door line and big
    windows, a sculpted nose, twin exhausts, a tail fin with a shrouded tail rotor, wheels, a five-blade rotor."""
    m = Mesh()
    rig = []
    fuselage(m, -2.6, 3.0,
             keys_w=[(-2.6, 0.55), (-1.8, 0.95), (0.5, 1.02), (2.0, 0.92), (2.7, 0.55), (3.0, 0.15)],
             keys_top=[(-2.6, 2.4), (-1.8, 2.6), (0.5, 2.65), (1.9, 2.55), (2.6, 2.0), (3.0, 1.45)],
             keys_bot=[(-2.6, 1.3), (-1.8, 0.75), (0.5, 0.65), (2.0, 0.7), (2.7, 0.95), (3.0, 1.25)],
             glass=lambda z, a: (z > 2.0 and np.sin(a) > -0.4) or (-1.6 < z < 1.6 and 0.1 < np.sin(a) < 0.55 and ((z + 1.6) % 0.8) < 0.6),
             livery=lambda z, a: -0.35 < np.sin(a) < -0.2, n=50, seg=24)
    tube(m, PAINT, (0, 1.9, -2.4), (0, 2.1, -8.0), 0.45, 14, r2=0.2)
    revolve(m, [(0.0, -0.18), (0.7, -0.18), (0.75, 0.0), (0.7, 0.18), (0.0, 0.18)], 22, PAINT, axis="x", center=(0, 2.4, -8.2))
    obox(m, PAINT, (0, 3.1, -8.4), (0.1, 1.4, 0.8), rx=-18)
    obox(m, PAINT, (0, 2.1, -7.2), (2.2, 0.06, 0.55))
    obox(m, PAINT, (0, 2.95, -0.3), (1.3, 0.45, 2.6))
    for s in (1, -1):
        tube(m, TRIM, (s * 0.45, 3.0, -1.6), (s * 0.55, 3.1, -2.1), 0.14, 10)
        tube(m, CHROME, (s * 0.45, 3.0, -1.6), (s * 0.46, 3.01, -1.65), 0.15, 10)
        obox(m, CHROME, (s * 1.0, 1.75, -0.4), (0.01, 0.012, 2.6))      # sliding door rail
        obox(m, SIGN if s > 0 else TAIL, (s * 1.1, 2.2, -7.2), (0.05, 0.05, 0.05))
        gear_leg(m, (s * 0.9, 0.7, -1.4), 0.7, r=0.3, w=0.18)
    gear_leg(m, (0, 0.75, 2.2), 0.75, r=0.24, w=0.14)
    tube(m, TRIM, (0, 3.15, -0.2), (0, 3.45, -0.2), 0.1, 12)
    obox(m, DASH, (0, 1.3, 2.3), (1.6, 0.35, 0.35))
    obox(m, GAUGE, (0, 1.38, 2.12), (1.3, 0.2, 0.01), rx=-12)
    pilot_seat(m, 0.42, 0.95, 1.5, rig)
    seat(m, -0.42, 0.95, 1.5, w=0.5)
    for z in (0.1, -1.2):
        seat(m, 0, 0.9, z, w=1.6, bench=True)
    part("aurelia", "r0", blades(5, 6.0, 0.36, axis="y", twist=6, hub_r=0.32))
    part("aurelia", "r1", blades(8, 0.62, 0.08, axis="x", twist=10, hub_r=0.1, spinner=True))
    rig.append((7, (0, 3.5, -0.2), 6.0, 1, 0 << 2))
    rig.append((7, (0, 2.4, -8.2), 0.62, 2, 1 << 2))
    rig.append((4, (0.42, 1.85, 1.45), 0.0, 0.0, 0))
    return m, rig


# ----------------------------------------------------------------------------------------------------------------
# The flatbed tow truck
# ----------------------------------------------------------------------------------------------------------------

def deckhand():
    """Deckhand: a flatbed (rollback) tow truck. Conventional cab, a long steel deck that tilts back to the ground
    (its own part), a winch, side rails, an amber beacon bar and work lights."""
    L, r = 7.0, 0.42
    b = Body(L, [(2.35, True), (-1.75, False)], r, 0.28,
             floor=[(-3.5, 0.78), (-3.4, 0.72), (3.15, 0.56), (3.5, 0.7)],
             width=[(-3.5, 1.0), (0.0, 1.04), (3.15, 1.0), (3.5, 0.92)],
             belt=[(-3.5, 1.0), (0.05, 1.0), (0.1, 1.36), (1.3, 1.36), (3.15, 1.27), (3.5, 1.12)],
             cabin=[(-3.5, 0), (0.05, 0.0), (0.09, 0.74), (0.9, 0.76), (1.25, 0.56), (1.52, 0.04), (1.6, 0.0), (3.5, 0)],
             roof_w=[(0.1, 0.84), (0.9, 0.86), (1.55, 0.9)],
             glass=[(0.1, 0.18), (1.1, 1.56)],
             side_glass=[(0.25, 0.55), (0.62, 1.3)],
             bulge=0.02, crease=0.68, sill=0.55, arch_gap=0.07, nose_round=0.0, tail_round=0.0, end_frac=0.05,
             lights={"head": (3.15, 3.6, 0.62, 0.97, -0.22, -0.02, HEAD), "grille": (3.15, 3.6, 0.0, 0.6, -0.55, 0.0, CHROME)})
    m = body_mesh(b, n=150)
    inner_shell(m, b, 0.1, 1.5, 0.6)
    rig = []
    for wz, front in b.wheels:
        for side in (1, -1):
            xs = [side * 0.88] if front else [side * 0.86, side * 0.58]
            for x in xs:
                wm = wheel(r, 0.28, rim_frac=0.62, spoke_style="steel", side=1, caliper=False, disc=False)
                place(m, wm, (x, r, wz), mirror=(side < 0))
                rig.append((0, (x, r, wz), r, 0.28, (1 if front else 0) | (2 if side < 0 else 0)))
    # Chassis rails under the deck, the headboard and winch.
    for s_ in (1, -1):
        obox(m, TRIM, (s_ * 0.45, 0.85, -1.6), (0.14, 0.22, 3.6))
        obox(m, CHROME, (s_ * 0.9, 0.85, -0.7), (0.3, 0.5, 1.0))
        obox(m, TAIL, (s_ * 0.85, 0.82, -3.52), (0.22, 0.08, 0.03))
        obox(m, INDICATOR if s_ > 0 else IND_R, (s_ * 0.98, 0.95, -3.52), (0.08, 0.06, 0.03))
        obox(m, REVERSE, (s_ * 0.6, 0.82, -3.52), (0.1, 0.06, 0.03))
    obox(m, LIVERY, (0, 1.75, -0.1), (2.0, 1.0, 0.1))
    revolve(m, [(0.0, -0.35), (0.16, -0.35), (0.16, 0.35), (0.0, 0.35)], 14, LIVERY2, axis="x", center=(0, 1.42, -0.3))
    obox(m, CHROME, (0, 0.62, 3.5), (2.06, 0.24, 0.14))
    ry = roof_y(b, 0.6)
    obox(m, TRIM, (0, ry + 0.03, 0.6), (1.3, 0.05, 0.25))
    for s_ in (1, -1):
        obox(m, SIGN, (s_ * 0.35, ry + 0.11, 0.6), (0.5, 0.11, 0.2))
        lens(m, (s_ * 0.85, 2.15, -0.16), 180, 0.05, mat=HEAD)
    mirrors(m, 1.12, 1.5, 1.15)
    plate(m, 3.57, 0.62, True); plate(m, -3.53, 0.62, False)
    rig += cockpit(m, b, 0.55, 1.35, 1.36, rear=None, wheel_r=0.19, screen=False)
    light_kit(m, b, 1.12, [0.62, 0.78], lens_r=0.05, ind_front=(0.88, 0.95))
    # The tilting deck (own part; pivot at its rear end).
    d = Mesh()
    obox(d, LIVERY2, (0, 0.06, 2.0), (2.2, 0.1, 4.2))
    obox(d, CARBON, (0, 0.12, 2.0), (2.1, 0.02, 4.1))
    for s_ in (1, -1):
        obox(d, LIVERY, (s_ * 1.08, 0.16, 2.0), (0.06, 0.12, 4.2))
        for z in np.linspace(0.3, 3.7, 6):
            obox(d, CHROME, (s_ * 0.9, 0.13, z), (0.08, 0.02, 0.05))
    obox(d, LIVERY2, (0, 0.03, -0.12), (2.1, 0.05, 0.3), rx=20)
    part("deckhand", "deck", d)
    rig.append((10, (0, 1.12, -3.6), 0.0, 0.0, 0))
    return m, rig


DESIGNS = {"tempesta": tempesta, "brezza": brezza, "kreis": kreis, "vierling": vierling, "sovereign": sovereign,
           "regent": regent, "raijin": raijin, "kaiten": kaiten, "thunderline": thunderline, "overdrive": overdrive,
           "ion": ion, "lumen": lumen, "furia": furia, "kiba": kiba, "pfeil": pfeil, "afterburn": afterburn,
           "doro": doro, "drifter": drifter, "wren": wren, "altair": altair, "starling": starling, "firefly": firefly,
           "aurelia": aurelia, "deckhand": deckhand}

PAINTS = {"tempesta": (0.78, 0.06, 0.1), "brezza": (0.95, 0.72, 0.02), "kreis": (0.56, 0.64, 0.66), "vierling": (0.1, 0.16, 0.29),
          "sovereign": (0.12, 0.3, 0.23), "regent": (0.17, 0.17, 0.19), "raijin": (0.93, 0.94, 0.95), "kaiten": (1.0, 0.35, 0.12),
          "thunderline": (0.04, 0.37, 0.84), "overdrive": (0.07, 0.07, 0.08), "ion": (0.08, 0.88, 0.82), "lumen": (0.85, 0.87, 0.89),
          "furia": (0.72, 0.0, 0.12), "kiba": (0.13, 0.69, 0.3), "pfeil": (0.91, 0.93, 0.94), "afterburn": (0.23, 0.25, 0.28),
          "doro": (1.0, 0.55, 0.0), "drifter": (0.35, 0.12, 0.06), "wren": (0.95, 0.94, 0.92), "altair": (0.96, 0.96, 0.97),
          "starling": (0.11, 0.24, 0.56), "firefly": (0.91, 0.27, 0.18), "aurelia": (0.09, 0.1, 0.13), "deckhand": (0.95, 0.95, 0.95)}

LIVERIES = {"starling": ((0.95, 0.95, 0.96), (0.9, 0.1, 0.12)), "deckhand": ((0.1, 0.12, 0.16), (0.55, 0.57, 0.6)),
            "raijin": ((0.95, 0.68, 0.08), (0.1, 0.45, 0.95)), "doro": ((0.97, 0.97, 0.95), (0.1, 0.1, 0.1)),
            "wren": ((0.85, 0.1, 0.12), (0.1, 0.2, 0.5)), "altair": ((0.75, 0.6, 0.3), (0.1, 0.1, 0.1)),
            "firefly": ((0.97, 0.97, 0.95), (0.1, 0.1, 0.1)), "aurelia": ((0.78, 0.62, 0.32), (0.1, 0.1, 0.1))}

SPANS = {"wren": 2.4, "altair": 3.6, "starling": 2.6, "firefly": 2.0, "aurelia": 2.8, "deckhand": 1.6,
         "furia": 0.5, "kiba": 0.5, "pfeil": 0.5, "afterburn": 0.5, "doro": 0.5, "drifter": 0.55}


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "out"
    os.makedirs(out, exist_ok=True)
    preview = "--preview" in sys.argv
    only = [a for a in sys.argv[2:] if not a.startswith("--")]
    for name, fn in DESIGNS.items():
        if only and name not in only:
            continue
        if preview:
            V.SPLIT = False
            PARTS.clear()
            full, _ = fn()
            for suffix, pm in PARTS.get(name, {}).items():
                pass
        V.SPLIT = True
        V.WHEEL_LOG.clear()
        PARTS.clear()
        m, rig = fn()
        uniq, keys = [], []
        wheel_rig = [k for k, r in enumerate(rig) if r[0] == 0]
        for part_ in V.WHEEL_LOG:
            key = (len(part_.v), round(float(sum(abs(p).sum() for p in part_.v[:50])), 3))
            if key not in keys:
                keys.append(key); uniq.append(part_)
        for n_, k in enumerate(wheel_rig):
            kind, pos, rad, wid, flags = rig[k]
            key = (len(V.WHEEL_LOG[n_].v), round(float(sum(abs(p).sum() for p in V.WHEEL_LOG[n_].v[:50])), 3))
            rig[k] = (kind, pos, rad, wid, flags | (keys.index(key) << 2))
        write_ngv(os.path.join(out, name + ".bytes"), m, rig)
        for w, part_ in enumerate(uniq):
            write_ngv(os.path.join(out, f"{name}_w{w}.bytes"), part_, [])
        for suffix, pm in PARTS.get(name, {}).items():
            write_ngv(os.path.join(out, f"{name}_{suffix}.bytes"), pm, [])
        tris = sum(len(t) for t in m.tris.values())
        wt = sum(sum(len(t) for t in u.tris.values()) for u in uniq)
        print(f"{name}: {len(m.v)} verts, {tris} tris (+{wt} wheel tris, {len(uniq)} wheel meshes), parts {sorted(PARTS.get(name, {}))}, {len(rig)} rig points, vol {signed_volume(m):.2f}")
        if preview:
            span = SPANS.get(name, 1.0)
            paint = PAINTS[name]
            lv = LIVERIES.get(name)
            cols = {LIVERY: lv[0], LIVERY2: lv[1]} if lv else None
            # Put the separate parts back on for the picture.
            pv = full
            for kind, pos, rad, wid, flags in rig:
                if kind in (7, 8, 9, 10):
                    suffix = {9: "wing", 8: "gear", 10: "deck"}.get(kind, f"r{(flags >> 2) & 7}")
                    pm = PARTS.get(name, {}).get(suffix)
                    if pm is not None:
                        pv.merge(pm, transform=lambda p, o=np.array(pos, float): p + o)
            render(pv, os.path.join(out, name + "_34.png"), eye=(4.6 * span, 1.7 * span, 5.2 * span),
                   target=(0, 0.6 * max(span, 1), 0), paint=paint, cull=True, colors=cols)
            render(pv, os.path.join(out, name + "_side.png"), eye=(8.5 * span, 0.8 * max(span, 1), 0.0),
                   target=(0, 0.6 * max(span, 1), 0), paint=paint, cull=True, colors=cols)
            render(pv, os.path.join(out, name + "_rear.png"), eye=(-3.2 * span, 1.5 * span, -5.6 * span),
                   target=(0, 0.6 * max(span, 1), 0), paint=paint, cull=True, colors=cols)


if __name__ == "__main__":
    main()
