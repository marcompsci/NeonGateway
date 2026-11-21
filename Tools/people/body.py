"""
Body shapes for the game's 2 frames x 4 builds, from the CC0 MakeHuman base mesh.

Per frame (0 male, 1 female) the builds are composed with the macro targets, mirrored into
Unity's frame, scaled so the top of the head is at 1.774 m with the bare soles 2.5 cm up (shoe
soles fill the gap), re-posed into the game's bind pose and split at the neck: the head mesh is
shared by every build of a frame (people_heads), so build differences fade out up the neck
and every build meets the head on exactly the same seam.
"""
import numpy as np

import compose as C
import meshops as O
import rig

TOP = 1.774
SOLE = 0.025

# (muscle, weight) per build: slim, average, athletic, broad
BUILDS = [(0.45, 0.22), (0.5, 0.5), (0.88, 0.42), (0.62, 0.9)]

PARTS = ["neck", "collar", "chest", "belly", "pelvis", "shoulderL", "shoulderR", "upperArmL", "upperArmR", "elbowL", "elbowR",
         "forearmL", "forearmR", "handL", "handR", "hipL", "hipR", "thighL", "thighR", "kneeL", "kneeR", "shinL", "shinR", "feet"]
PART = {n: i for i, n in enumerate(PARTS)}


def params(frame, build, **kw):
    mus, wt = BUILDS[build]
    p = dict(gender=1.0 if frame == 0 else 0.0, age=26.0, muscle=mus, weight=wt, height=0.62, proportions=0.7,
             cup=0.5, firm=0.55)
    p.update(kw)
    return C.Params(**p)


class Frame:
    """Everything shared by the builds of one frame: scale, seam, topology, weights."""

    def __init__(self, frame):
        self.frame = frame
        self.o = C.base()
        self.sk = rig.MHSkel()
        self.W = rig.mh_weight_matrix(0)
        o = self.o
        self.body_verts = o.group_verts("body")
        self.body_faces = o.group_faces("body")
        V1 = C.shape(params(frame, 1))
        bv = self.body_verts
        self.scale = (TOP - SOLE) / (V1[bv, 1].max() - V1[bv, 1].min())
        self.y0 = V1[bv, 1].min()
        P1 = self.to_unity(V1)
        # feet under the hips: ankles' mid-point at z = 0
        ht = self.sk.heads_tails(P1)
        self.z0 = (ht["foot.L"][0][2] + ht["foot.R"][0][2]) * 0.5
        self.base_pos = {}
        self.T = O.tris_from_faces([o.faces[i] for i in self.body_faces])
        P1r, J1 = self.posed(V1)
        self.P1, self.J1 = P1r, J1
        self.game_w = rig.game_weights(self.W, len(P1r))
        # neck seam: a plane across the middle of the neck, perpendicular to the neck
        n0, h0 = J1["neck01"][0], J1["head"][0]
        axis = (h0 - n0) / np.linalg.norm(h0 - n0)
        self.seam_c = n0 + (h0 - n0) * 0.42
        self.seam_n = axis
        cen = P1r[self.T].mean(1)
        self.head_tri = (cen - self.seam_c) @ axis > 0
        # build fade: 1 below the neck base, 0 from just under the seam up
        s = (P1r - self.seam_c) @ axis
        self.neck_fade = 1 - smooth01(-0.075, -0.012, s)
        self.seam_s = s

    def to_unity(self, V):
        P = (V - [0, self.y0, 0]) * self.scale + [0, SOLE, 0]
        P[:, 0] *= -1
        if hasattr(self, "z0"):
            P[:, 2] -= self.z0
        return P

    def posed(self, V):
        P = self.to_unity(V)
        ht = self.sk.heads_tails(P)
        P2, xf = rig.repose(P, self.sk, self.W)
        return P2, rig.joints_after(ht, xf)

    def build(self, b, **kw):
        """Reposed full-resolution positions (all MakeHuman vertices) and joints of build b,
        with the neck faded onto build 1 so the shared head fits."""
        V = C.shape(params(self.frame, b, **kw))
        P, J = self.posed(V)
        f = self.neck_fade[:, None]
        P = self.P1 + (P - self.P1) * f
        return P, J


def smooth01(a, b, x):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def game_skeleton(fr, J):
    pos = rig.game_skeleton(J)
    base = rig.game_skeleton(fr.J1)
    # the head and neck joints are shared by every build (the head mesh is)
    pos["neck"] = base["neck"]
    pos["head"] = base["head"]
    names = rig.GAME_NAMES
    parents = [names.index(p) if p else -1 for _, p in rig.GAME_BONES]
    P = [pos[n] for n in names]
    # spreads of the bind pose (radians from straight down), as the animator expects
    a = pos["forearmL"] - pos["upperArmL"]
    arm = float(np.arctan2(-a[0], -a[1]))
    l = pos["shinL"] - pos["thighL"]
    leg = float(np.arctan2(-l[0], -l[1]))
    return names, parents, P, arm, leg


# ---------------------------------------------------------------- atlas UVs
# Metric atlas (u * 3.2 m, v * 1.6 m) shared with the runtime cloth/skin painters: torso
# cylinder (front centre at 0.55 m, my = 1.8 - y), arms 1.1..1.82, legs 1.82..3.02 (front at
# +0.3 in each 0.6 m leg strip), feet in the free block under the arms.

ATLAS_W, ATLAS_H = 3.2, 1.6


def island_of(part):
    n = PARTS[part]
    if n in ("neck", "collar", "chest", "belly", "pelvis"):
        return "torso"
    if n == "feet":
        return "feet"
    if n.startswith(("shoulder", "upperArm", "elbow", "forearm", "hand")):
        return "arm" + n[-1]
    return "leg" + n[-1]


def corner_uv(pts, island, g):
    """UVs (metres) for the corners of one face lying on `island` (pts on the body surface)."""
    pts = np.asarray(pts)
    if island == "torso":
        th = np.arctan2(pts[:, 0], pts[:, 2])
        if th.max() - th.min() > np.pi:
            th = np.where(th < 0, th + 2 * np.pi, th)
        u = 0.55 + th / np.pi * 0.55
        my = 1.8 - pts[:, 1]
        return np.stack([u, my], 1)
    if island in ("armL", "armR"):
        s = island[-1]
        sh = g["upperArm" + s]
        ax = g["hand" + s] - sh
        ax /= np.linalg.norm(ax)
        e1 = np.array([0, 0, 1.0]) - ax * ax[2]
        e1 /= np.linalg.norm(e1)
        e2 = np.cross(ax, e1)
        d = pts - sh
        a = d @ ax
        r = d - a[:, None] * ax
        th = np.arctan2(r @ e2, r @ e1)
        if th.max() - th.min() > np.pi:
            th = np.where(th < 0, th + 2 * np.pi, th)
        c = 1.28 if s == "L" else 1.64
        return np.stack([c + th / np.pi * 0.18, 0.03 + a], 1)
    if island in ("legL", "legR"):
        s = island[-1]
        hp = g["thigh" + s]
        ax = g["foot" + s] - hp
        ax /= np.linalg.norm(ax)
        e1 = np.array([0, 0, 1.0]) - ax * ax[2]
        e1 /= np.linalg.norm(e1)
        e2 = np.cross(ax, e1)
        d = pts - hp
        a = d @ ax
        r = d - a[:, None] * ax
        th = np.arctan2(r @ e2, r @ e1)
        if th.max() - th.min() > np.pi:
            th = np.where(th < 0, th + 2 * np.pi, th)
        c = (1.82 if s == "L" else 2.42) + 0.3
        return np.stack([c + th / np.pi * 0.3, 1.13 - pts[:, 1]], 1)
    # feet: top view
    s = "L" if pts[:, 0].mean() < 0 else "R"
    f = g["foot" + s]
    c = 1.27 if s == "L" else 1.63
    return np.stack([c + (pts[:, 0] - f[0]) * 1.4, 1.22 - (pts[:, 2] - f[2]) * 1.2 + pts[:, 1] * 0.3], 1)


def weld_uv(T, corner_uvs, P_count):
    """Per-corner UVs -> (vertex map old index per new vertex, new triangles, uv per new vertex)."""
    key = {}
    src, uvs = [], []
    T2 = np.zeros_like(T)
    for f in range(len(T)):
        for k in range(3):
            v = int(T[f, k])
            uv = corner_uvs[f, k]
            kk = (v, round(float(uv[0]), 5), round(float(uv[1]), 5))
            j = key.get(kk)
            if j is None:
                j = len(src)
                key[kk] = j
                src.append(v)
                uvs.append(uv)
            T2[f, k] = j
    return np.array(src, np.int64), T2, np.array(uvs)


def atlas_uv_for(T, Psurf, face_part, g):
    cu = np.zeros((len(T), 3, 2))
    for f in range(len(T)):
        cu[f] = corner_uv(Psurf[T[f]], island_of(face_part[f]), g)
    # metres -> 0..1 (v up)
    cu[..., 0] /= ATLAS_W
    cu[..., 1] = 1 - cu[..., 1] / ATLAS_H
    return cu
