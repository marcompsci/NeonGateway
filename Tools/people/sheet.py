#!/usr/bin/env python3
"""
Contact sheet of real Unity renders of the people (the check script's preview shots).

    python3 Tools/people/sheet.py <shots folder> [out.png]

Reads the people_* and play_walk shots (made by Assets/Game/Core/Shots.cs in the Unity
check) and tiles them, labelled, into Tools/people/round3_sheet.png.
"""
import os
import sys

from PIL import Image, ImageDraw

SHOTS = [
    ("people_hair.png", "Round 5: the 12 hair styles (strand cards over shells / real braid geometry)"),
    ("people_hair_cards.png", "Round 5: hair cards alone (no shells)"),
    ("people_beards.png", "Round 5: card beards, stubble shading, card brows, eyes"),
    ("people_portrait.png", "Portrait: player + passer-by (close-up level of detail)"),
    ("people_faces.png", "Faces, afternoon"),
    ("people_faces2.png", "Faces, morning"),
    ("people.png", "Street line-up, walking"),
    ("people_idle.png", "Idles: phone, folded arms, pockets, talking, hip-shot"),
    ("people_shoes.png", "Clothes and shoes"),
    ("people_dusk.png", "Dusk"),
    ("people_night.png", "Night, street light"),
    ("play_walk.png", "In game: player walking"),
]

# Round 7: the wrist fix (hands on the wheel), the long-hair crown, the loading screen and a UI audit sheet.
R7_SHOTS = [
    ("r6_hands.png", "Round 7: hands on the wheel (all / body only / all but body / no top) - wrist cut fixed"),
    ("r6_cockpit.png", "Round 7: cockpit view, hands and wrists on the wheel"),
    ("play_cockpit.png", "Round 7: in game cockpit view"),
    ("r6_driver.png", "Round 7: the seated driver from outside"),
    ("people_hair_fix.png", "Round 7: hair fixes, front (long brown hair 5th)"),
    ("people_hair_top.png", "Round 7: hair from above - no pale crown patch on long hair"),
    ("people_clothes.png", "Clothes (sleeve cuffs over the moved wrist cut)"),
    ("people.png", "Street line-up, walking"),
    ("ui_2556x1179_1.png", "Round 7: UI audit sheet 1 at 2556x1179 (safe area simulated)"),
    ("ui_1334x750_1.png", "Round 7: UI audit sheet 1 at 1334x750"),
]


def main():
    src = sys.argv[1] if len(sys.argv) > 1 else "."
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "round5_sheet.png")
    title = sys.argv[3] if len(sys.argv) > 3 else "Neon Getaway - people round 5 (hair cards, beards, brows, eyes, shoes, clothes, crowd) - real Unity renders"
    shots = R7_SHOTS if os.path.basename(out).startswith("round7") else SHOTS
    tiles = []
    for name, label in shots:
        p = os.path.join(src, name)
        if not os.path.exists(p):
            continue
        im = Image.open(p).convert("RGB")
        w = 800
        im = im.resize((w, int(im.height * w / im.width)), Image.LANCZOS)
        d = ImageDraw.Draw(im)
        d.rectangle([0, 0, w, 26], fill=(0, 0, 0))
        d.text((8, 7), label + "  (" + name + ")", fill=(255, 255, 255))
        tiles.append(im)
    if not tiles:
        sys.exit("no shots found in " + src)
    cols = 2
    rows = (len(tiles) + cols - 1) // cols
    tw, th = tiles[0].width, max(t.height for t in tiles)
    sheet = Image.new("RGB", (cols * tw + (cols + 1) * 8, rows * th + (rows + 1) * 8 + 40), (24, 24, 28))
    d = ImageDraw.Draw(sheet)
    d.text((10, 12), title, fill=(230, 230, 230))
    for i, t in enumerate(tiles):
        r, c = divmod(i, cols)
        sheet.paste(t, (8 + c * (tw + 8), 48 + r * (th + 8)))
    sheet.save(out, optimize=True)
    print("wrote", out)


if __name__ == "__main__":
    main()
