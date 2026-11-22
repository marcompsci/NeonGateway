"""
Heads: the shared head mesh of each frame (face, scalp, ears, inner mouth, teeth, tongue and
- for the mid/crowd levels - simple eyeballs), its UVs, face feature masks for the runtime face
painter, expression blend shapes and the identity shapes that make every face different.

All shapes come from CC0 MakeHuman targets:
  expressions  expression/units/caucasian/* (eye closure, mouth open, corner puller, ...)
  identity     ancestry (macrodetails/{african,asian,caucasian}-*), age, build and a family of
               feature axes (nose, jaw, chin, lips, eyes, cheeks, brows, ears)
Identity shapes are named "id_*"; the runtime bakes them into a per-person mesh and keeps the
expression shapes as blend shapes.
"""
import numpy as np

import body as B
import compose as C
import meshops as O
import raster as RS

EXPRESSIONS = {
    "blinkL": [("expression/units/caucasian/eye-left-closure.target", 1.0)],
    "blinkR": [("expression/units/caucasian/eye-right-closure.target", 1.0)],
    "smile": [("expression/units/caucasian/mouth-corner-puller.target", 0.9), ("expression/units/caucasian/mouth-elevation.target", 0.15)],
    "frown": [("expression/units/caucasian/mouth-depression.target", 0.85)],
    "browUp": [("expression/units/caucasian/eyebrows-left-up.target", 1.2), ("expression/units/caucasian/eyebrows-right-up.target", 1.2),
               ("expression/units/caucasian/eyebrows-left-inner-up.target", 0.4), ("expression/units/caucasian/eyebrows-right-inner-up.target", 0.4)],
    "browDown": [("expression/units/caucasian/eyebrows-left-down.target", 1.1), ("expression/units/caucasian/eyebrows-right-down.target", 1.1)],
    "jawOpen": [("expression/units/caucasian/mouth-open.target", 0.75)],
    "pucker": [("expression/units/caucasian/mouth-pursing.target", 0.9)],
    "wide": [("expression/units/caucasian/eye-left-opened-up.target", 1.0), ("expression/units/caucasian/eye-right-opened-up.target", 1.0)],
    "squint": [("expression/units/caucasian/eye-left-slit.target", 0.8), ("expression/units/caucasian/eye-right-slit.target", 0.8)],
}
EXPR_ORDER = ["blinkL", "blinkR", "smile", "frown", "browUp", "browDown", "jawOpen", "pucker", "wide", "squint"]


def both(t, w):
    return [(t.replace("{s}", "l"), w), (t.replace("{s}", "r"), w)]


# Feature axes (positive weights only; the runtime picks a few per person).
FEATURES = {
    "id_noseWide": [("nose/nose-scale-horiz-incr.target", 0.55), ("nose/nose-flaring-incr.target", 0.5), ("nose/nose-point-width-incr.target", 0.35)],
    "id_noseNarrow": [("nose/nose-scale-horiz-decr.target", 0.5), ("nose/nose-flaring-decr.target", 0.35), ("nose/nose-point-width-decr.target", 0.45), ("nose/nose-greek-incr.target", 0.3)],
    "id_noseLong": [("nose/nose-scale-vert-incr.target", 0.45), ("nose/nose-hump-incr.target", 0.55), ("nose/nose-point-down.target", 0.3)],
    "id_noseSmall": [("nose/nose-volume-decr.target", 0.45), ("nose/nose-point-up.target", 0.45), ("nose/nose-scale-depth-decr.target", 0.3)],
    "id_jawWide": [("head/head-square.target", 0.5), ("chin/chin-width-incr.target", 0.45), ("chin/chin-bones-incr.target", 0.3)],
    "id_jawNarrow": [("head/head-oval.target", 0.45), ("chin/chin-width-decr.target", 0.4), ("head/head-invertedtriangular.target", 0.3)],
    "id_chinStrong": [("chin/chin-prominent-incr.target", 0.55), ("chin/chin-height-incr.target", 0.35), ("chin/chin-prognathism-incr.target", 0.25)],
    "id_chinSoft": [("chin/chin-prominent-decr.target", 0.5), ("chin/chin-height-decr.target", 0.3)],
    "id_lipsFull": [("mouth/mouth-upperlip-volume-incr.target", 0.6), ("mouth/mouth-lowerlip-volume-incr.target", 0.6), ("mouth/mouth-cupidsbow-incr.target", 0.3)],
    "id_lipsThin": [("mouth/mouth-upperlip-volume-decr.target", 0.55), ("mouth/mouth-lowerlip-volume-decr.target", 0.5)],
    "id_mouthWide": [("mouth/mouth-scale-horiz-incr.target", 0.5), ("mouth/mouth-angles-up.target", 0.2)],
    "id_eyesHooded": both("eyes/{s}-eye-eyefold-down.target", 0.6) + both("eyes/{s}-eye-bag-incr.target", 0.25),
    "id_eyesAlmond": both("eyes/{s}-eye-corner1-up.target", 0.45) + both("eyes/{s}-eye-epicanthus-in.target", 0.4),
    "id_eyesOpen": both("eyes/{s}-eye-height2-incr.target", 0.4) + both("eyes/{s}-eye-eyefold-up.target", 0.3),
    "id_cheekHigh": both("cheek/{s}-cheek-bones-incr.target", 0.6) + both("cheek/{s}-cheek-inner-decr.target", 0.3),
    "id_cheekFull": both("cheek/{s}-cheek-volume-incr.target", 0.5) + both("cheek/{s}-cheek-inner-incr.target", 0.25),
    "id_browHeavy": [("forehead/forehead-nubian-incr.target", 0.5), ("eyebrows/eyebrows-trans-down.target", 0.35)],
    "id_browHigh": [("eyebrows/eyebrows-trans-up.target", 0.45), ("eyebrows/eyebrows-angle-up.target", 0.35)],
    "id_earsOut": both("ears/{s}-ear-wing-incr.target", 0.55) + both("ears/{s}-ear-scale-incr.target", 0.25),
    "id_earsSmall": both("ears/{s}-ear-scale-decr.target", 0.45) + both("ears/{s}-ear-lobe-decr.target", 0.3),
}


def unity_delta(fr, targets):
    d = C.deltas(targets) * fr.scale
    d[:, 0] *= -1
    return d


# ---------------------------------------------------------------- landmarks

class Landmarks:
    def __init__(self, fr):
        o = fr.o
        P = fr.P1
        self.eye = {}
        self.eye_front = {}
        for s, g in (("L", "helper-l-eye"), ("R", "helper-r-eye")):
            vi = o.group_verts(g)
            c = P[vi].mean(0)
            self.eye[s] = c
            self.eye_front[s] = P[vi][np.argmax(P[vi][:, 2])]
        e = (self.eye["L"] + self.eye["R"]) / 2
        self.eye_mid = e
        self.eye_r = float(np.mean([np.linalg.norm(P[o.group_verts(g)] - self.eye[s], axis=1).mean() for s, g in (("L", "helper-l-eye"), ("R", "helper-r-eye"))]))
        hv = np.unique(fr.T[fr.head_tri])
        self.head_verts = hv
        H = P[hv]
        self.uv_y0 = H[:, 1].min() - 0.005
        self.top = H[np.argmax(H[:, 1])]
        self.nose_tip = H[np.argmax(H[:, 2])]
        # lips: vertices moved by the lip volume targets
        lip = np.linalg.norm(unity_delta(fr, [("mouth/mouth-upperlip-volume-incr.target", 1), ("mouth/mouth-lowerlip-volume-incr.target", 1)]), axis=1)
        self.lip_raw = lip
        lv = hv[lip[hv] > lip[hv].max() * 0.3]
        self.mouth = P[lv].mean(0)
        self.mouth_w = np.abs(P[lv][:, 0]).max()
        self.mouth_front = P[lv][:, 2].max()
        # skull centre (for the cylindrical UVs): behind the eyes
        self.zc = e[2] - 0.085
        self.yc = e[1]
        # crown: top of the head slightly behind
        self.crown = np.array([0.0, self.top[1], self.zc - 0.02])
        # ears: vertices moved by the ear flap/wing/lobe targets; lobes from the lobe target
        ear = np.zeros(len(P))
        for t in ("flap-incr", "wing-incr", "lobe-incr"):
            for s in "lr":
                d = np.linalg.norm(unity_delta(fr, [(f"ears/{s}-ear-{t}.target", 1)]), axis=1)
                ear = np.maximum(ear, d / max(d.max(), 1e-9))
        self.ear_raw = ear
        self.lobe = {}
        for s, sx, ms in (("L", -1, "l"), ("R", 1, "r")):
            d = np.linalg.norm(unity_delta(fr, [(f"ears/{ms}-ear-lobe-incr.target", 1)]), axis=1)
            lv = hv[(d[hv] > d[hv].max() * 0.3)]
            q = P[lv]
            self.lobe[s] = q[np.argmin(q[:, 1])] if len(q) else np.array([sx * 0.075, e[1] - 0.04, e[2] - 0.08])
        self.chin = H[np.argmin(H[:, 1] - H[:, 2] * 0.8)]


# ---------------------------------------------------------------- UVs

STRIP_V = (0.006, 0.05)
# per-vertex UV kinds: 0 skin (cylindrical), 1 upper teeth, 2 lower teeth, 3 tongue,
# 4 mouth interior, 5 eye socket (behind the eyeball) - kinds 1..5 go into the strip at the bottom
# 6 and 7 are the simple eyeballs of the crowd heads (left, right)
STRIP_U = {6: (0.01, 0.13), 1: (0.15, 0.25), 2: (0.26, 0.36), 3: (0.37, 0.47), 4: (0.52, 0.66), 5: (0.67, 0.86), 7: (0.87, 0.99)}


def head_uv(P, lm, kind):
    x, y, z = P[:, 0], P[:, 1], P[:, 2] - lm.zc
    th = np.arctan2(x, z)
    a = np.abs(th)
    th0 = np.radians(95)
    slope = 0.234
    u_abs = np.where(a <= th0, a * slope, th0 * slope + (a - th0) / (np.pi - th0) * (0.5 - th0 * slope))
    u = 0.5 + np.sign(th) * u_abs
    v = 0.06 + (y - lm.uv_y0) * 2.6
    uv = np.stack([u, v], 1)
    for k, (u0, u1) in STRIP_U.items():
        t = kind == k
        if not t.any():
            continue
        q = P[t]
        cu = (u0 + u1) / 2
        hw = (u1 - u0) / 2
        if k == 3:      # tongue: top view
            uu = cu + np.clip(q[:, 0] / 0.03, -1, 1) * hw
            vv = (q[:, 2] - q[:, 2].min()) / max(np.ptp(q[:, 2]), 1e-6)
        elif k == 5:
            uu = cu + np.clip(q[:, 0] / 0.06, -1, 1) * hw
            vv = (q[:, 1] - q[:, 1].min()) / max(np.ptp(q[:, 1]), 1e-6)
        elif k in (6, 7):
            c = lm.eye["L" if k == 6 else "R"]
            uu = cu + np.clip((q[:, 0] - c[0]) / lm.eye_r, -1, 1) * hw
            vv = np.clip((q[:, 1] - c[1]) / lm.eye_r * 0.5 + 0.5, 0, 1)
        else:
            uu = cu + np.clip(q[:, 0] / 0.035, -1, 1) * hw
            vv = (q[:, 1] - q[:, 1].min()) / max(np.ptp(q[:, 1]), 1e-6)
        uv[t] = np.stack([uu, STRIP_V[0] + vv * (STRIP_V[1] - STRIP_V[0])], 1)
    return uv


def wrap_faces(T, uv):
    """Per-corner UVs with faces that straddle the u wrap at the back moved to one side."""
    cu = uv[T].copy()
    if len(cu) == 0:
        return cu
    span = cu[:, :, 0].max(1) - cu[:, :, 0].min(1)
    bad = span > 0.5
    for f in np.where(bad)[0]:
        c = cu[f, :, 0]
        cu[f, :, 0] = np.where(c < 0.5, c + 1.0, c)
    return cu


# ---------------------------------------------------------------- the head


class Head:
    def __init__(self, fr, budgets=(3900, 820, 620)):
        self.fr = fr
        o = fr.o
        P = fr.P1
        self.lm = lm = Landmarks(fr)
        T_skin = fr.T[fr.head_tri]
        n = len(P)
        self.N_full = O.vertex_normals(P, fr.T, n)
        # importance: the face (front, eye to chin) high; scalp and the inner mouth low
        rel = P - lm.eye_mid
        front = B.smooth01(-0.02, 0.05, P[:, 2] - lm.zc - 0.04)
        face = front * B.smooth01(-0.13, -0.09, rel[:, 1]) * B.smooth01(0.06, 0.035, rel[:, 1])
        imp = 0.25 + 6.0 * face
        imp += 3.0 * (lm.lip_raw > lm.lip_raw.max() * 0.15)
        imp += 2.0 * (lm.ear_raw > lm.ear_raw.max() * 0.2)
        # eye lids: near the eye holes
        for s in "LR":
            d = np.linalg.norm(P - lm.eye[s], axis=1)
            imp += 8.0 * B.smooth01(0.03, 0.017, d)
        self.importance = imp
        res = O.decimate(P, T_skin, list(budgets), importance=imp, normals=self.N_full)
        self.lod_skin = dict(zip(("hi", "mid", "lo"), res))
        # helpers
        tri = lambda g: O.tris_from_faces([o.faces[i] for i in o.group_faces(g)])
        tongue = tri("helper-tongue")
        tongue = O.decimate(P, tongue, [max(60, len(tongue) // 4)])[0]      # barely seen: keep it light
        self.teeth = np.concatenate([tri("helper-upper-teeth"), tri("helper-lower-teeth"), tongue])
        self.teeth_kind = {}
        for g, k in (("helper-upper-teeth", 1), ("helper-lower-teeth", 2), ("helper-tongue", 3)):
            for v in o.group_verts(g):
                self.teeth_kind[int(v)] = k
        self.eyes = np.concatenate([tri("helper-l-eye"), tri("helper-r-eye")])
        self.eye_verts = set(np.unique(self.eyes).tolist())
        # shapes (full resolution, Unity frame)
        self.expr = {k: unity_delta(fr, v) for k, v in EXPRESSIONS.items()}
        self.ident = self.identity_shapes()

    # ------------------------------------------------------------ identity

    def id_mask(self):
        """1 on the face and ears, 0 on the scalp (where hair sits) and at the neck seam."""
        fr, lm = self.fr, self.lm
        P = fr.P1
        rel = P - lm.eye_mid
        th = np.degrees(np.abs(np.arctan2(P[:, 0], P[:, 2] - lm.zc)))
        # scalp: above the brows at the front, above the ears at the sides, the whole back
        above = B.smooth01(0.03, 0.055, rel[:, 1])
        back = B.smooth01(110, 135, th) * B.smooth01(-0.06, -0.02, rel[:, 1])
        scalp = np.maximum(above, back)
        seam = B.smooth01(0.015, 0.05, fr.seam_s)
        ears = (lm.ear_raw > 1e-6).astype(float)
        m = (1 - scalp) * seam
        m = np.maximum(m, ears * seam)
        return m

    def relative(self, P2, J2):
        """Delta of P2 from the base head with the head joint aligned (no rigid drift)."""
        h1 = self.fr.J1["head"][0]
        h2 = J2["head"][0]
        return (P2 - h2) - (self.fr.P1 - h1)

    def identity_shapes(self):
        fr = self.fr
        m = self.id_mask()[:, None]
        out = {}
        g = 1.0 if fr.frame == 0 else 0.0
        third = {"african": 1 / 3, "asian": 1 / 3, "caucasian": 1 / 3}
        for race in ("african", "asian", "caucasian"):
            r = {k: (1.0 if k == race else 0.0) for k in third}
            V = C.shape(B.params(fr.frame, 1, race=r))
            P2, J2 = fr.posed(V)
            out["id_" + race] = self.relative(P2, J2) * m
        for name, kw in (("id_old", dict(age=72.0)), ("id_teen", dict(age=16.5))):
            V = C.shape(B.params(fr.frame, 1, **kw))
            P2, J2 = fr.posed(V)
            out[name] = self.relative(P2, J2) * m
        for name, b in (("id_slim", 0), ("id_athletic", 2), ("id_heavy", 3)):
            V = C.shape(B.params(fr.frame, b))
            P2, J2 = fr.posed(V)
            out[name] = self.relative(P2, J2) * m
        for name, tg in FEATURES.items():
            out[name] = unity_delta(fr, tg) * m
        return out

    # ------------------------------------------------------------ entries

    def vertex_kinds(self):
        fr, lm = self.fr, self.lm
        P = fr.P1
        kind = np.zeros(len(P), np.int64)
        for v, k in self.teeth_kind.items():
            kind[v] = k
        for v in self.eye_verts:
            kind[v] = 6 if P[v][0] < 0 else 7
        hv = lm.head_verts
        q = P[hv]
        m = q - lm.mouth
        box = (np.abs(m[:, 0]) < 0.065) & (np.abs(m[:, 1]) < 0.045) & (q[:, 2] < lm.mouth_front - 0.004)
        # the mouth interior: skin hidden behind other skin when seen from the front
        from scipy.spatial import cKDTree
        tr = cKDTree(q[:, :2])
        occluded = np.zeros(len(q), bool)
        for i in np.where(box)[0]:
            js = tr.query_ball_point(q[i, :2], 0.0035)
            occluded[i] = any(q[j, 2] > q[i, 2] + 0.005 for j in js)
        # flood fill from the deepest point behind the lips, through occluded skin only
        cand = box & occluded
        idx_of = {int(v): i for i, v in enumerate(hv)}
        Th = fr.T[fr.head_tri]
        nb = {}
        for a, b, c in Th:
            for u, w in ((a, b), (b, c), (c, a)):
                nb.setdefault(int(u), set()).add(int(w))
                nb.setdefault(int(w), set()).add(int(u))
        seed_c = lm.mouth + np.array([0, 0, -0.025])
        ci = np.where(cand)[0]
        seed = hv[ci[np.argmin(np.linalg.norm(q[ci] - seed_c, axis=1))]]
        inner = set([int(seed)])
        stack = [int(seed)]
        while stack:
            v = stack.pop()
            for w in nb.get(v, ()):
                if w not in inner and w in idx_of and cand[idx_of[w]]:
                    inner.add(w)
                    stack.append(w)
        kind[np.array(sorted(inner))] = 4
        for s in "LR":
            # skin hidden behind the eyeball when seen from the front (the socket)
            c = lm.eye[s]
            dxy = np.hypot(q[:, 0] - c[0], q[:, 1] - c[1])
            inside = dxy < lm.eye_r * 0.97
            zf = c[2] + np.sqrt(np.maximum(lm.eye_r ** 2 - dxy ** 2, 0))
            sock = inside & (q[:, 2] < zf - 0.0008)
            kind[hv[sock & (kind[hv] == 0)]] = 5
        return kind

    def mesh(self, lod, eyes=None):
        """(src MakeHuman index per vertex, triangles, uv, kind) for a level of detail. The
        close-up head has separate animated eyeballs; the others carry simple eyes."""
        lm = self.lm
        parts = [self.lod_skin[lod]]
        if lod == "hi":
            parts.append(self.teeth)          # round 5: the crowd heads (mid/lo) skip teeth
        if (lod != "hi") if eyes is None else eyes:
            parts.append(self.eyes)
        T = np.concatenate(parts)
        P = self.fr.P1
        vk = self.vertex_kinds()
        # a face goes into the strip only when all its corners are of the same strip kind
        fk = vk[T]
        face_kind = np.where((fk[:, 0] == fk[:, 1]) & (fk[:, 1] == fk[:, 2]), fk[:, 0], 0)
        cu = np.zeros((len(T), 3, 2))
        for k in np.unique(face_kind):
            if k == 0:
                continue
            sel = face_kind == k
            vs = np.unique(T[sel])
            uv = np.zeros((len(P), 2))
            uv[vs] = head_uv(P[vs], lm, np.full(len(vs), k))
            cu[sel] = uv[T[sel]]
        sk = face_kind == 0
        cu[sk] = wrap_faces(T[sk], head_uv(P, lm, np.zeros(len(P), np.int64)))
        src, T2, uvs = B.weld_uv(T, cu, len(P))
        # kind per new vertex: from the face it was welded from
        kind = np.zeros(len(src), np.int64)
        for f in range(len(T2)):
            kind[T2[f]] = face_kind[f]
        return src, T2, uvs, kind

    def shapes_for(self, src, names=None, eps=1e-5):
        out = []
        for k in EXPR_ORDER:
            out.append((k, self.expr[k]))
        for k, d in self.ident.items():
            out.append((k, d))
        res = []
        for name, d in out:
            dd = d[src]
            nz = np.where(np.abs(dd).max(1) > eps)[0]
            if len(nz) == 0:
                continue
            res.append((name, nz, dd[nz]))
        return res
