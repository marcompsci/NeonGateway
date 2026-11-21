#!/usr/bin/env python3
"""Per-person cost of the built people assets (triangles drawn, vertices skinned) per level of
detail, for a few typical outfits. Reads Assets/Resources/People/*.bytes."""
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import body as B   # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
R = os.path.join(ROOT, "Assets", "Resources", "People")


def read(fn):
    d = open(os.path.join(R, fn), "rb").read()
    n = struct.unpack_from("<i", d, 4)[0]
    p, out = 8, {}
    for _ in range(n):
        t, l = d[p], d[p + 1]
        k = d[p + 2:p + 2 + l].decode()
        p += 2 + l
        s = struct.unpack_from("<i", d, p)[0]
        p += 4
        out[k] = (t, p, s)
        p += s
    return d, out


def info(d, e):
    t, o, s = e
    nv, fl = struct.unpack_from("<ii", d, o)
    q = o + 8 + nv * 32 + (nv * 8 if fl & 1 else 0)
    g = d[q]
    q += 1
    groups = {}
    for _ in range(g):
        gid = d[q]
        c = struct.unpack_from("<i", d, q + 1)[0]
        q += 5 + c * 2
        groups[gid] = c // 3
    return nv, groups


HIDE = {
    "tee": ["chest", "belly", "shoulderL", "shoulderR"],
    "jacket": ["chest", "belly", "shoulderL", "shoulderR", "upperArmL", "upperArmR", "elbowL", "elbowR", "forearmL", "forearmR"],
    "trousers": ["pelvis", "hipL", "hipR", "thighL", "thighR", "kneeL", "kneeR", "shinL", "shinR"],
    "dress": ["belly", "pelvis", "hipL", "hipR", "thighL", "thighR"],
    "shoes": ["feet"],
}

OUTFITS = [
    ("tee + jeans + sneakers, crop, short beard (male)", 0, ["tee", "trousers"], "sneaker", "crop", "short"),
    ("tee + jacket + jeans + sneakers, fade (male)", 0, ["tee", "jacket", "trousers"], "sneaker", "fade", None),
    ("dress + heels, long hair (female)", 1, ["dress"], "heel", "long", None),
]


def main():
    hd, he = read("people_heads.bytes")
    for title, f, clothes, shoe, hair, beard in OUTFITS:
        bd, be = read(f"people_b1_f{f}.bytes")
        print(title)
        for lod in ("hi", "mid", "lo"):
            hidden = set()
            for c in clothes:
                hidden |= {B.PART[p] for p in HIDE[c]}
            if shoe != "heel":
                hidden |= {B.PART[p] for p in HIDE["shoes"]}
            nv, g = info(bd, be["body_" + lod])
            tris = sum(v for k, v in g.items() if k not in hidden)
            verts = nv
            parts = {"body": tris}
            for c in clothes:
                v, gg = info(bd, be[f"cloth_{c}_{lod}"])
                parts[c] = sum(gg.values())
                verts += v
            v, gg = info(bd, be[f"shoe_{shoe}_{lod}"])
            parts["shoes"] = sum(gg.values()); verts += v
            v, gg = info(hd, he[f"head_f{f}_{lod}"])
            parts["head"] = sum(gg.values()); verts += v
            v, gg = info(hd, he[f"hair_{hair}_f{f}_{lod}"])
            parts["hair"] = sum(gg.values())
            if beard:
                v, gg = info(hd, he[f"beard_{beard}_f{f}_{lod}"])
                parts["beard"] = sum(gg.values()); verts += v
            if lod == "hi":
                v, gg = info(hd, he[f"lashes_f{f}_hi"])
                parts["lashes"] = sum(gg.values())
                v, gg = info(hd, he["eye"])
                parts["eyes"] = 2 * sum(gg.values()) + 2 * 240
                parts["hair cards (approx.)"] = 2 * 250 * 2
            total = sum(parts.values())
            print(f"  {lod:3s} {total:6d} tris drawn, {verts:6d} skinned verts  " + ", ".join(f"{k} {v}" for k, v in parts.items()))
    sizes = sum(os.path.getsize(os.path.join(R, x)) for x in os.listdir(R) if x.endswith(".bytes"))
    print(f"people .bytes on disk: {sizes / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
