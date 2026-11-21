#!/usr/bin/env python3
"""Plan view of the generated Port Aurora region (tiles coloured by kind/landuse, neighbourhood names).
Run after gen_region.py:  python3 Tools/world/plan_preview.py  ->  Tools/world/round4_region_plan.png"""
import os, re
from PIL import Image, ImageDraw
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
src = open(os.path.join(ROOT, "Assets/NeonCore/Content/PortAuroraRegion.Map.cs")).read()
rows = re.findall(r'"([^"]{120})", //', src)
g, lu = rows[:64], rows[64:128]
K = {'.': (70, 70, 78), 'h': (95, 92, 100), ',': (170, 168, 160), 'a': (90, 90, 100), 'd': (120, 118, 112), 'p': (110, 150, 80),
     'S': (60, 60, 60), 'B': (150, 120, 110), 'C': (170, 70, 60), '#': (80, 120, 70), '~': (40, 90, 140), 'g': (190, 170, 100),
     's': (225, 205, 150), 'r': (140, 120, 90), 'L': (230, 90, 170)}
L = {'v': (215, 150, 170), 'e': (200, 190, 170), 'm': (240, 220, 190), 'k': (210, 150, 110), 'T': (90, 120, 160), 'D': (210, 200, 170),
     'o': (160, 80, 60), 'n': (130, 100, 140), 'S': (230, 160, 90), 'G': (240, 110, 50), 'N': (90, 200, 190), 'O': (250, 190, 120),
     'W': (120, 190, 230), 'I': (140, 140, 150), 'Q': (170, 170, 170), 'F': (160, 90, 70), 'b': (90, 210, 210), 'K': (160, 120, 80), 'R': (160, 120, 80)}
S = 8
im = Image.new("RGB", (120 * S, 64 * S))
dr = ImageDraw.Draw(im)
for r in range(64):
    for c in range(120):
        col = K.get(g[r][c], (0, 0, 0))
        if g[r][c] == 'B' and lu[r][c] in L: col = L[lu[r][c]]
        if lu[r][c] in ('K', 'R'): col = L[lu[r][c]]
        dr.rectangle([c * S, r * S, c * S + S - 1, r * S + S - 1], fill=col)
for name, c, r in [("LANTERN HEIGHTS", 6, 6), ("EMBER HILL", 48, 6), ("PALOMA HILLS", 78, 9), ("HILLSIDE", 8, 22), ("DOWNTOWN", 8, 46),
                   ("EAST HARBOR", 24, 40), ("AURORA CENTER", 40, 31), ("BRISA BLVD", 76, 36), ("HARBORLINE EXPWY", 56, 45),
                   ("THE DOCKS", 6, 57), ("IRONSIDE TERMINAL", 40, 60), ("BRIGHTWATER WHARF", 72, 61), ("GULL POINT", 101, 6), ("SUNDIAL BEACH", 101, 48)]:
    dr.text((c * S + 1, r * S + 1), name, fill=(0, 0, 0)); dr.text((c * S, r * S), name, fill=(255, 255, 255))
im.save(os.path.join(ROOT, "Tools/world/round4_region_plan.png"))
print("ok")
