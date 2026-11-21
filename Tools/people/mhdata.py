"""
Readers for the CC0 MakeHuman data files (base mesh, targets, skeleton, weights).

Only data files are read here; no MakeHuman program code is used. Every file read
by these functions carries a CC0 notice (checked by `license_ok`), see THIRD_PARTY.md.

Units: MakeHuman stores decimetres, y up, +z forward (the face looks down +z), and
the character's left side is +x. Everything returned here is still in MakeHuman's
frame; conversion to Unity's frame happens in build.py.
"""
import gzip
import json
import os
import re

import numpy as np

MH_ROOT = os.environ.get("MH_SRC", "/home/claude/mh-src/makehuman/makehuman/data")


def path(*parts):
    return os.path.join(MH_ROOT, *parts)


def license_ok(fn):
    """True when a MakeHuman data file declares CC0 (text header or json 'license' field)."""
    with open(fn, "rb") as f:
        head = f.read(4096)
    if fn.endswith(".gz"):
        with gzip.open(fn, "rb") as f:
            head = f.read(4096)
    txt = head.decode("utf-8", "ignore")
    if "CC0" in txt:
        return True
    if fn.endswith((".mhskel", ".mhw", ".json")):
        with open(fn) as f:
            return "CC0" in str(json.load(f).get("license", ""))
    m = re.search(r'"license"\s*:\s*"([^"]*)"', txt)
    return bool(m and "CC0" in m.group(1))


USED = {}   # file -> licence string, filled as files are read (for THIRD_PARTY.md)


def _use(fn):
    if not license_ok(fn):
        raise RuntimeError("refusing non-CC0 asset " + fn)
    USED[os.path.relpath(fn, os.path.dirname(MH_ROOT))] = "CC0 1.0"


class Obj:
    """A Wavefront OBJ with per-corner texture indices and named groups."""

    def __init__(self, fn):
        _use(fn)
        V, VT, faces, ftex, fgroup, groups = [], [], [], [], [], []
        g = -1
        with open(fn) as f:
            for line in f:
                if line.startswith("v "):
                    V.append([float(x) for x in line.split()[1:4]])
                elif line.startswith("vt "):
                    VT.append([float(x) for x in line.split()[1:3]])
                elif line.startswith("g "):
                    groups.append(line.split()[1])
                    g = len(groups) - 1
                elif line.startswith("f "):
                    vi, ti = [], []
                    for tok in line.split()[1:]:
                        p = tok.split("/")
                        vi.append(int(p[0]) - 1)
                        ti.append(int(p[1]) - 1 if len(p) > 1 and p[1] else -1)
                    faces.append(vi)
                    ftex.append(ti)
                    fgroup.append(g)
        self.V = np.array(V, np.float64)
        self.VT = np.array(VT, np.float64) if VT else np.zeros((0, 2))
        self.faces = faces
        self.ftex = ftex
        self.fgroup = np.array(fgroup)
        self.groups = groups

    def group_faces(self, name_or_pred):
        if callable(name_or_pred):
            ids = [i for i, n in enumerate(self.groups) if name_or_pred(n)]
        else:
            ids = [self.groups.index(name_or_pred)]
        return [i for i in range(len(self.faces)) if self.fgroup[i] in ids]

    def group_verts(self, name):
        s = set()
        for fi in self.group_faces(name):
            s.update(self.faces[fi])
        return np.array(sorted(s))


_target_cache = {}


def target(rel):
    """A .target file as (indices, deltas[n,3]) in MakeHuman units."""
    fn = rel if os.path.isabs(rel) else path("targets", rel)
    if fn in _target_cache:
        return _target_cache[fn]
    _use(fn)
    idx, d = [], []
    with open(fn) as f:
        for line in f:
            if not line.strip() or line[0] == "#":
                continue
            p = line.split()
            idx.append(int(p[0]))
            d.append([float(p[1]), float(p[2]), float(p[3])])
    r = (np.array(idx, np.int64), np.array(d, np.float64).reshape(-1, 3))
    _target_cache[fn] = r
    return r


def dense(rel, nverts, w=1.0):
    """A target as a dense delta array (zeros where it does not move)."""
    out = np.zeros((nverts, 3))
    if w == 0:
        return out
    i, d = target(rel)
    out[i] += d * w
    return out


def skeleton():
    """The CC0 default skeleton: bones {name: (head_joint, tail_joint, parent)} and joint vertex lists."""
    fn = path("rigs", "default.mhskel")
    _use(fn)
    with open(fn) as f:
        s = json.load(f)
    return s


def weights():
    """The CC0 default skin weights: {bone: [(vertex, weight), ...]}."""
    fn = path("rigs", "default_weights.mhw")
    _use(fn)
    with open(fn) as f:
        w = json.load(f)
    return w["weights"]
