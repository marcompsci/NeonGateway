#!/usr/bin/env python3
"""
Generates the Port Aurora region map (Neon Getaway, round 4) as C# source:
  Assets/NeonCore/Content/PortAuroraRegion.Map.cs

The region is 120 x 64 tiles of 10 m. The original Port Aurora Docks map (40 x 48) is embedded unchanged at
columns 0-35 / rows 16-63, so every docks tile keeps its world position (rows are counted from the north and
the 16 new rows sit above the docks map; the world origin is the south-west corner). The rest is laid out like
a Californian bay city:

  rows  0-15   the north hills: Lantern Heights (Victorian rows), Ember Hill (Edwardian flats),
               Paloma Hills (Spanish-revival bungalows and courtyard apartments)
  rows 17-42   east of the docks grid: Ember Hill's lower slopes, Aurora Center (towers, Art Deco, a plaza)
               and Brisa Boulevard (a four-lane palm boulevard with strip malls, a diner, motels, a gas station
               and a car wash)
  rows 43-49   the Harborline Expressway: two carriageways, a planted median, sound walls, two at-grade
               signalled crossings and four right-in/right-out ramps
  rows 51-52   Tide Road along the waterfront
  rows 53-63   Ironside Terminal (container yard, cranes), Brightwater Wharf (fish market, piers)
  cols 98-119  Tidewater Drive, Gull Point (bluff with a lookout) and Sundial Beach (boardwalk, sand,
               the Sundial Pier with its wheel, lifeguard towers)

Every name is invented for the game. Run:  python3 Tools/world/gen_region.py
It checks connectivity (every drivable tile reachable) and prints an ASCII preview.
"""
import os
import re
import sys
from collections import deque

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DOCKS_CS = os.path.join(ROOT, "Assets/NeonCore/Content/PortAuroraDocks.cs")
OUT_CS = os.path.join(ROOT, "Assets/NeonCore/Content/PortAuroraRegion.Map.cs")

W, H = 120, 64
OFF = 16  # docks row r is region row r + OFF

SOLID = set("BC#~frL")
ROAD = set(".h=")

g = [["B"] * W for _ in range(H)]
lu = [["."] * W for _ in range(H)]


def put(c, r, ch, use=None):
    g[r][c] = ch
    if use is not None:
        lu[r][c] = use


def fill(c0, c1, r0, r1, ch, use=None):
    for r in range(r0, r1 + 1):
        for c in range(c0, c1 + 1):
            put(c, r, ch, use)


def uses(c0, c1, r0, r1, use):
    for r in range(r0, r1 + 1):
        for c in range(c0, c1 + 1):
            lu[r][c] = use


# ---------------------------------------------------------------- the docks map, embedded
src = open(DOCKS_CS).read()
docks = re.findall(r'^\s*"([^"]{40})",\s*//\s*\d+', src, re.M)
assert len(docks) == 48, len(docks)
for r, row in enumerate(docks):
    for c in range(36):
        g[r + OFF][c] = row[c]

# ---------------------------------------------------------------- road grids
VCOLS_WEST = [2, 3, 10, 11, 18, 19, 26, 27, 34, 35]
VCOLS_EAST = [42, 43, 50, 51, 58, 59, 66, 67, 74, 75, 82, 83, 90, 91]
VCOLS = VCOLS_WEST + VCOLS_EAST


def is_road(c, r):
    return 0 <= c < W and 0 <= r < H and g[r][c] in ROAD


def sidewalks(c0, c1, r0, r1):
    """Non-road tiles in the area next to a road (8-way) become sidewalk, the rest building."""
    for r in range(r0, r1 + 1):
        for c in range(c0, c1 + 1):
            if g[r][c] in ROAD:
                continue
            near = any(is_road(c + dc, r + dr) for dc in (-1, 0, 1) for dr in (-1, 0, 1))
            g[r][c] = "," if near else "B"


# North band, rows 0-16, cols 0-97.
fill(0, W - 1, 0, 0, "r")
for r in range(1, 17):
    for c in range(1, 98):
        g[r][c] = "." if (r in (1, 2, 9, 10) or c in VCOLS) else "B"
# Docks row 0 (region 16) was the wall above Ridge Road: open it to the new hills.
for c in range(1, 36):
    g[16][c] = "." if c in VCOLS else "B"
for r in range(1, 17):
    g[r][0] = "B"

# East of the docks grid, rows 17-42, cols 36-97.
for r in range(17, 43):
    for c in range(36, 98):
        road = r in (17, 18, 25, 26) or c in VCOLS_EAST or c in (34, 35)
        if c <= 65 and r in (36, 37):
            road = True      # Harbor Avenue
        if c >= 66 and r in (35, 36, 37, 38):
            road = True      # Brisa Boulevard, four lanes
        if c in VCOLS_EAST and r > 42:
            road = False
        g[r][c] = "." if road else "B"
# The coast road, Tidewater Drive.
for r in range(1, 53):
    g[r][98] = g[r][99] = "."

sidewalks(1, 97, 1, 16)
sidewalks(36, 97, 16, 42)
for r in range(1, 17):
    g[r][0] = "B"

# ---------------------------------------------------------------- the Harborline Expressway
for c in range(36, 98):
    g[43][c] = "#" if c >= 42 else ","
    g[44][c] = g[45][c] = "h"
    g[46][c] = "#" if 42 <= c <= 95 else "h"
    g[47][c] = g[48][c] = "h"
    g[49][c] = "#" if c >= 42 else ","
    g[50][c] = ","
    g[51][c] = g[52][c] = "."
    g[53][c] = ","
for c in range(98, 100):
    for r in range(43, 53):
        g[r][c] = "."
# At-grade signalled crossings (median gaps): Zenith Avenue and Ocaso Avenue.
for c in (58, 59, 82, 83):
    for r in range(43, 51):
        g[r][c] = "h" if 43 <= r <= 49 else "."
# Right-in/right-out ramps: north side onto the westbound carriageway, south side off the eastbound one.
for c in (50, 51, 74, 75):
    g[43][c] = "h"
for c in (66, 67, 90, 91):
    g[49][c] = "h"
    g[50][c] = "."
# The seam with the docks grid: Signal Street becomes the expressway.
for c in range(36, 42):
    for r in (44, 45, 46, 47, 48):
        g[r][c] = "h"
uses(42, 97, 43, 43, "s")   # sound wall / landscaped verge
uses(42, 95, 46, 46, "m")   # median
uses(42, 97, 49, 49, "s")

# ---------------------------------------------------------------- the waterfront
# Ironside Terminal, cols 36-69.
fill(36, 69, 54, 59, "d")
for g0 in (37, 43, 49):
    fill(g0, g0 + 3, 55, 56, "C")
    fill(g0, g0 + 3, 58, 58, "C")
fill(55, 58, 55, 58, "C")
fill(62, 65, 55, 57, "B", "Q")      # terminal office
uses(36, 69, 59, 59, "q")           # quay apron
for c in (40, 47, 54, 61):
    lu[59][c] = "x"                 # container cranes stand here
fill(36, 69, 60, 63, "~")
# Brightwater Wharf, cols 70-97.
fill(70, 97, 54, 59, "d")
for a in (70, 75, 80, 85, 90):
    fill(a, a + 3, 54, 56, "B", "F")
for a in (74, 79, 84, 89, 94):
    fill(a, a, 54, 56, "a")
fill(94, 97, 54, 56, "a", "P")
fill(70, 97, 60, 63, "~")
fill(75, 77, 60, 62, "d", "R")
fill(87, 89, 60, 62, "d", "R")

# ---------------------------------------------------------------- the coast
fill(100, 119, 0, 63, "~")
fill(98, 99, 58, 63, "~")
fill(98, 119, 0, 0, "r")
fill(100, 100, 1, 52, ",")
# Gull Point: a grassy bluff with a lookout car park, cliffs to the sea.
fill(101, 109, 1, 26, "g", "H")
fill(110, 111, 1, 26, "r")
fill(101, 104, 12, 14, "a", "P")
# Round 7: Paloma Canyon Road, a two-lane serpentine climbing off the end of Crest Road and winding down through
# the Gull Point headland to Tidewater Drive at Overlook Street. Rock (landuse c) is cut back between the bends;
# the overlook car park (landuse u) sits on the cliff edge. Road tiles carry landuse j so the renderer draws them
# itself (raised on the hill: Assets/Game/World/CityRound7.cs). Keep CANYON in step with
# Assets/NeonCore/Content/PortAuroraRound7.cs (Canyon.Segments).
CANYON = [(100, 107, 1, 2), (106, 107, 1, 10), (102, 107, 9, 10), (102, 103, 9, 18),
          (102, 107, 17, 18), (106, 107, 17, 26), (100, 107, 25, 26)]
fill(101, 109, 1, 26, "r", "c")
for (c0, c1, r0, r1) in CANYON:
    fill(c0, c1, r0, r1, ".", "j")
fill(104, 109, 12, 14, "a", "u")    # the overlook car park
# Sundial Beach.
fill(101, 101, 27, 59, "p", "K")
fill(102, 102, 27, 59, "p", "K")
fill(101, 101, 28, 33, "B", "b")
fill(101, 101, 41, 50, "B", "b")
fill(103, 110, 27, 59, "s", "Y")
fill(98, 101, 53, 57, "a", "P")
fill(98, 102, 58, 59, "s", "Y")
fill(103, 110, 60, 61, "s", "Y")
# The Sundial Pier, straight out from Brisa Boulevard, with the wheel on its platform.
fill(101, 118, 37, 38, "d", "R")
fill(112, 118, 34, 41, "d", "R")
fill(115, 116, 34, 35, "L", "w")
fill(100, 100, 37, 38, ",")

# ---------------------------------------------------------------- parks and plazas
fill(21, 24, 4, 7, "p", "H")        # Lantern Heights Park, on the crest
fill(45, 48, 28, 34, "p", "Z")      # Aurora Plaza
fill(61, 64, 4, 7, "p", "H")        # Ember Hill reservoir park

# ---------------------------------------------------------------- Brisa Boulevard frontage
# North side (rows 28-33): commercial lots on the boulevard, bungalows behind.
for c0 in (69, 77, 85, 93):
    uses(c0, c0 + 3, 28, 29, "m")
# Strip mall with its car park.
uses(69, 72, 30, 31, "S"); fill(69, 72, 32, 33, "a", "P")
# The Starlight Motel: rooms round a car park.
uses(77, 80, 30, 31, "O"); fill(77, 79, 32, 33, "a", "P"); put(80, 32, "B", "O"); put(80, 33, "B", "O")
# The diner, its car park in front.
fill(85, 88, 30, 31, "a", "P"); uses(85, 86, 32, 33, "N"); fill(87, 88, 32, 33, "a", "P")
# The gas station: forecourt under the canopy, kiosk at the back.
fill(93, 96, 31, 33, "a", "G"); uses(93, 96, 30, 30, "G")
# South side (rows 40-42), backing onto the expressway's sound wall.
fill(69, 72, 40, 41, "a", "W"); uses(69, 72, 42, 42, "W")          # car wash
fill(77, 80, 40, 40, "a", "P"); uses(77, 80, 41, 42, "S")          # strip mall
fill(85, 88, 40, 40, "a", "P"); uses(85, 88, 41, 42, "S")          # taqueria, donuts, laundromat
fill(93, 96, 40, 40, "a", "P"); uses(93, 96, 41, 42, "O")          # Sand Dollar Motor Inn

# ---------------------------------------------------------------- architectural style per block
def hashf(a, b):
    h = (a * 73856093 ^ b * 19349663) & 0xFFFFFFFF
    h ^= h >> 13
    h = (h * 0x5BD1E995) & 0xFFFFFFFF
    h ^= h >> 15
    return (h & 0xFFFF) / 65535.0


def blocks():
    """Connected components of building tiles."""
    seen = [[False] * W for _ in range(H)]
    out = []
    for r in range(H):
        for c in range(W):
            if seen[r][c] or g[r][c] != "B":
                continue
            comp = []
            q = deque([(c, r)])
            seen[r][c] = True
            while q:
                cc, rr = q.popleft()
                comp.append((cc, rr))
                for dc, dr in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    nc, nr = cc + dc, rr + dr
                    if 0 <= nc < W and 0 <= nr < H and not seen[nr][nc] and g[nr][nc] == "B":
                        seen[nr][nc] = True
                        q.append((nc, nr))
            out.append(comp)
    return out


def style_for(c, r, comp):
    """Default style by neighbourhood (anything set explicitly above wins)."""
    minc = min(t[0] for t in comp); minr = min(t[1] for t in comp)
    h = hashf(minc, minr)
    edge = minc == 0 or minr <= 1
    if r <= 15:                                   # the north hills
        if c <= 41:
            return "v" if h < 0.8 else "e"         # Lantern Heights
        if c <= 73:
            return "e" if h < 0.6 else "v"         # Ember Hill
        return "m" if h < 0.6 else "k"             # Paloma Hills
    if c >= 36:
        if r <= 26:
            if c <= 73 and not (c >= 66 and r >= 16):
                return "e" if h < 0.65 else "v"    # Ember Hill, lower slopes
            return "m" if h < 0.55 else "k"        # Paloma Hills, lower slopes
        if r <= 42 and c <= 65:                     # Aurora Center
            return "T" if h < 0.6 else "D"
        if r <= 42:
            return "m"
        return "I"
    # The docks map.
    if edge:
        return "e"
    if r <= 32:
        return "e" if h < 0.55 else ("v" if h < 0.8 else "n")   # Hillside
    if r >= 54:
        return "I"
    if c <= 9 and 33 <= r <= 43:
        return "n"                                  # the Alleys
    if c <= 23:
        return "D" if h < 0.35 else "o"             # old downtown: Deco and brick lofts
    return "n"                                      # East Harbor


for comp in blocks():
    for (c, r) in comp:
        if lu[r][c] == ".":
            lu[r][c] = style_for(c, r, comp)

# Aurora Center: a tower or deco block per block, fixed for the skyline.
for (c0, r0, r1, st) in ((37, 28, 34, "D"), (53, 28, 34, "T"), (61, 28, 34, "T"),
                         (37, 39, 42, "T"), (45, 39, 42, "D"), (53, 39, 42, "T"), (61, 39, 42, "D")):
    for r in range(r0, r1 + 1):
        for c in range(c0, c0 + 4):
            if g[r][c] == "B":
                lu[r][c] = st
# Paloma courtyard apartments next to the courtyard zone.
uses(77, 80, 4, 7, "k")

# Ground uses that follow the tile kind.
for r in range(H):
    for c in range(W):
        if lu[r][c] == "." and g[r][c] == "s":
            lu[r][c] = "Y"
        if lu[r][c] == "." and g[r][c] == "g":
            lu[r][c] = "H"

# ---------------------------------------------------------------- checks
def reachable(start):
    seen = {start}
    q = deque([start])
    while q:
        c, r = q.popleft()
        for dc, dr in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            n = (c + dc, r + dr)
            if 0 <= n[0] < W and 0 <= n[1] < H and n not in seen and g[n[1]][n[0]] not in SOLID:
                seen.add(n)
                q.append(n)
    return seen


safe = (19, 34)
assert g[safe[1]][safe[0]] in ROAD, g[safe[1]][safe[0]]
reach = reachable(safe)
lost = [(c, r) for r in range(H) for c in range(W) if g[r][c] not in SOLID and (c, r) not in reach]
if lost:
    print("UNREACHABLE:", lost[:40], len(lost))
    # Isolated pockets become building / water so the map stays one network.
    for (c, r) in lost:
        g[r][c] = "~" if r >= 60 else "B"
for r in range(H):
    for c in range(36):
        if r >= OFF and docks[r - OFF][c] != g[r][c] and r != OFF:
            print("docks tile changed", c, r, docks[r - OFF][c], g[r][c])

# ---------------------------------------------------------------- write
rows = ["".join(r) for r in g]
lus = ["".join(r) for r in lu]
with open(OUT_CS, "w") as f:
    f.write("// Generated by Tools/world/gen_region.py. Do not edit by hand.\n")
    f.write("namespace NeonCore\n{\n    public sealed partial class District\n    {\n")
    f.write("        /// <summary>The Port Aurora region map, 120 x 64 tiles (see PortAuroraRegion.cs).</summary>\n")
    f.write("        static readonly string[] RegionMap =\n        {\n")
    for i, row in enumerate(rows):
        f.write(f'            "{row}", // {i:2}\n')
    f.write("        };\n\n")
    f.write("        /// <summary>What stands on each tile (architecture and ground use), for the renderer and the map.\n")
    f.write("        /// v Victorian rows, e Edwardian flats, m Spanish bungalows, k courtyard apartments, T glass tower,\n")
    f.write("        /// D Art Deco, o brick lofts, n neon mid-rise, S strip mall, G gas station, N diner, O motel, W car wash,\n")
    f.write("        /// P car park, I warehouse, Q terminal office, F wharf sheds, b beach shops, H hill park, Z plaza,\n")
    f.write("        /// Y sand, K boardwalk, R pier, w the wheel, x crane, q quay apron, s sound wall, m median.</summary>\n")
    f.write("        static readonly string[] RegionLanduse =\n        {\n")
    for i, row in enumerate(lus):
        f.write(f'            "{row}", // {i:2}\n')
    f.write("        };\n    }\n}\n")

if "-q" not in sys.argv:
    for i, row in enumerate(rows):
        print(f"{i:2} {row}")
print(f"wrote {OUT_CS}: {W}x{H}, drivable {len(reach)}, roads {sum(ch in ROAD for row in rows for ch in row)}")
