"""
The game's garment kinds (HumanLook TopKind / BottomKind / Jacket) built with garments.py.
Each spec gives the cut (a signed field over the MakeHuman vertices), the fabric ease, how
limbs hang and any extra pieces (collars, hood, cuffs, waistbands).
"""
import numpy as np

import body as B
import garments as G
import meshops as O

S01 = B.smooth01


def mix(F, s_torso, s_arm=None, s_leg=None):
    """Blends torso / arm / leg cut fields by how much each vertex belongs to the limbs."""
    s = s_torso * (1 - F.arm - F.leg)
    s = s + (s_arm if s_arm is not None else -0.2) * F.arm
    s = s + (s_leg if s_leg is not None else -0.2) * F.leg
    return s


def top_field(F, P, neck, sleeve, hem, armhole=None, strap=None):
    nl = G.neckline(F, P, *neck)
    if strap is not None:
        nl = np.maximum(nl, np.abs(P[:, 0]) - strap)
    s_t = np.minimum(nl, P[:, 1] - hem)
    if armhole is not None:
        d = np.minimum(np.linalg.norm(P - F.g["upperArmL"], axis=1), np.linalg.norm(P - F.g["upperArmR"], axis=1))
        s_t = np.minimum(s_t, d - armhole)
        # the shoulder strap region is partly weighted to the arm: only the arm proper is cut
        aw = S01(0.45, 0.7, F.arm)
        return s_t * (1 - aw) - 0.2 * aw
    return mix(F, s_t, sleeve - F.a, s_t)


def bottom_field(F, P, waist, hem):
    s = np.minimum(waist - P[:, 1], P[:, 1] - hem)
    return mix(F, s, None, s)


class Spec:
    def __init__(self, kind, field, ease, gap=None, tubes=(), source="body", hem_depth=0.03, extra=None, budgets=(1500, 650, 300), post=None, relax=12, hem_thick=None):
        self.kind, self.field, self.ease, self.gap, self.tubes = kind, field, ease, gap, tubes
        # round 5: thicker turned edges (cuffs, hems, collars read as cloth with body)
        # round 6: thicker again (a plain tee's hem, cuffs and neckline had no visible body)
        self.hem_thick = hem_thick if hem_thick is not None else {"jacket": 0.010, "hoodie": 0.009, "shirt": 0.007, "trousers": 0.007, "puffer": 0.012}.get(kind, 0.0068)
        self.post, self.relax = post, relax
        self.source, self.hem_depth, self.extra, self.budgets = source, hem_depth, extra, budgets


def specs(F, female):
    P = F.fr.P1
    y = P[:, 1]
    sp = {}
    over_band = lambda Pb: 0.011 * S01(F.waist_y + 0.08, F.waist_y + 0.015, Pb[:, 1])
    hem_top = F.waist_y - 0.085
    # ease: torso looser over the belly/back, snug at the shoulders
    def torso_ease(base, loose):
        return lambda Pb: base + loose * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1])
    # round 6: tops stand off the body more over the chest, the back and the belly (looser drape: they read as
    # cloth over a body, not paint on it) - full below the chest line, fading out toward the shoulders and neck
    def drape(Pb, amount):
        y = Pb[:, 1]
        return amount * (0.45 + 0.55 * S01(F.chest_y + 0.1, F.chest_y - 0.06, y)) * S01(F.neck_y - 0.02, F.chest_y + 0.12, y)
    sp["tee"] = Spec("tee", top_field(F, P, G.TEE_NECK, G.TEE_SLEEVE, hem_top - 0.07), post=hem_top,
                     ease=lambda Pb, Fv: over_band(Pb) + 0.0065 + 0.006 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + drape(Pb, 0.011) * (1 - Fv.arm_t) + 0.012 * Fv.arm_t * S01(0.06, G.TEE_SLEEVE, Fv.a),
                     tubes=[("arm", G.TEE_SLEEVE, 0.068, 0.072)], extra="rib", budgets=(1100, 520, 260))
    sp["longsleeve"] = Spec("longsleeve", top_field(F, P, (0.045, 0.015), F.wrist_a - 0.012, hem_top - 0.07), post=hem_top,
                            ease=lambda Pb, Fv: over_band(Pb) + 0.006 + 0.005 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + drape(Pb, 0.010) * (1 - Fv.arm_t) + 0.006 * Fv.arm_t,
                            tubes=[("arm", F.wrist_a, 0.054, 0.040)], extra="rib", budgets=(1200, 560, 280))
    sp["shirt"] = Spec("shirt", top_field(F, P, (0.035, 0.008), F.wrist_a - 0.004, hem_top - 0.11), post=hem_top - 0.04,
                       ease=lambda Pb, Fv: over_band(Pb) + 0.009 + 0.009 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + drape(Pb, 0.008) * (1 - Fv.arm_t) + 0.006 * Fv.arm_t,
                       tubes=[("arm", F.wrist_a, 0.056, 0.04)], extra="collar", budgets=(1300, 600, 300))
    sp["tank"] = Spec("tank", top_field(F, P, (0.10, 0.05), 0, hem_top - 0.06, armhole=0.088, strap=0.064), post=hem_top + 0.01,
                      ease=lambda Pb, Fv: over_band(Pb) + 0.005 + 0.005 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + drape(Pb, 0.007), budgets=(800, 400, 190))
    sp["hoodie"] = Spec("hoodie", top_field(F, P, (0.03, 0.0), F.wrist_a - 0.01, hem_top - 0.1), post=hem_top - 0.03,
                        ease=lambda Pb, Fv: over_band(Pb) + 0.016 + 0.012 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) * S01(hem_top - 0.02, hem_top + 0.05, Pb[:, 1]) + drape(Pb, 0.008) * (1 - Fv.arm_t) + 0.012 * Fv.arm_t * S01(F.wrist_a, F.wrist_a - 0.07, Fv.a),
                        tubes=[("arm", F.wrist_a, 0.062, 0.042)], extra="hood", hem_depth=0.035, budgets=(1300, 620, 300))
    sp["jacket"] = Spec("jacket", top_field(F, P, (0.035, 0.0), F.wrist_a + 0.004, hem_top - 0.105), post=hem_top - 0.035,
                        ease=lambda Pb, Fv: 0.03 + 0.01 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + 0.008 * Fv.arm_t,
                        tubes=[("arm", F.wrist_a, 0.088, 0.056)], extra="stand", hem_depth=0.035, budgets=(1300, 620, 300))
    knee = F.knee_y
    sp["trousers"] = Spec("trousers", bottom_field(F, P, F.waist_y + 0.012, F.ankle_y + 0.03),
                          ease=lambda Pb, Fv: 0.005 + 0.006 * S01(F.waist_y, F.waist_y - 0.08, Pb[:, 1]),
                          tubes=[("leg", knee + 0.08, 0.072 if not female else 0.064, 0.066 if not female else 0.058)], budgets=(1100, 520, 260), relax=40)
    sp["shorts"] = Spec("shorts", bottom_field(F, P, F.waist_y + 0.012, knee + G.SHORTS_HEM),
                        ease=lambda Pb, Fv: 0.006 + 0.008 * S01(F.waist_y, F.waist_y - 0.1, Pb[:, 1]),
                        tubes=[("leg", F.crotch_y, 0.085, 0.09)], budgets=(800, 400, 190), relax=40)
    # round 5: knee-length board shorts (beachwear), a work vest and a quilted puffer jacket
    sp["boardshorts"] = Spec("boardshorts", bottom_field(F, P, F.waist_y + 0.012, knee + 0.035),
                             ease=lambda Pb, Fv: 0.010 + 0.012 * S01(F.waist_y, F.waist_y - 0.1, Pb[:, 1]),
                             tubes=[("leg", F.crotch_y, 0.095, 0.1)], budgets=(850, 420, 200), relax=40, hem_thick=0.004)
    sp["vest"] = Spec("vest", top_field(F, P, (0.06, 0.012), 0, hem_top - 0.1, armhole=0.1), post=hem_top - 0.03,
                      ease=lambda Pb, Fv: 0.02 + 0.008 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]), budgets=(900, 420, 200), hem_thick=0.006)
    sp["puffer"] = Spec("puffer", top_field(F, P, (0.035, 0.0), F.wrist_a + 0.004, hem_top - 0.1), post=hem_top - 0.03,
                        ease=lambda Pb, Fv: 0.045 + 0.012 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + 0.014 * Fv.arm_t,
                        tubes=[("arm", F.wrist_a, 0.1, 0.07)], extra="stand", hem_depth=0.035, budgets=(1400, 650, 300), hem_thick=0.012)
    sp["skirt"] = Spec("skirt", None, ease=lambda Pb, Fv: 0.004 + 0.03 * S01(F.waist_y - 0.08, knee + 0.05, Pb[:, 1]) ** 1.5, source="skirt",
                       budgets=(700, 360, 180))
    sp["dress"] = Spec("dress", top_field(F, P, (0.085, 0.04), 0, F.waist_y - 0.04, armhole=0.088, strap=0.066),
                       ease=lambda Pb, Fv: 0.005 + 0.004 * S01(F.chest_y + 0.12, F.waist_y, Pb[:, 1]) + 0.028 * S01(F.waist_y - 0.08, knee + 0.05, Pb[:, 1]) ** 1.5, source="dress",
                       budgets=(1300, 620, 300))
    return sp


# ---------------------------------------------------------------- building


def hug_skirt(fr, Pb, Nb, F):
    """The skirt helper is cut for an ankle-length A-line; near the waist pull it onto the hips
    (8 mm off the skin) so waistbands sit on the body, flaring into the helper below."""
    from scipy.spatial import cKDTree
    hv = np.unique(fr.T[~fr.head_tri])
    tr = cKDTree(Pb[hv])
    sk = fr.o.group_verts("helper-skirt")
    q = Pb[sk]
    d, i = tr.query(q)
    bp = Pb[hv][i]
    bn = Nb[hv][i]
    hug = bp + bn * 0.008
    t = S01(F.waist_y - 0.02, F.waist_y - 0.17, q[:, 1])[:, None]
    out = Pb.copy()
    out[sk] = hug * (1 - t) + q * t
    return out


class Vfields:
    """Per garment-vertex fields (blended from the MakeHuman vertex fields)."""

    def __init__(self, F, piece):
        self.arm_t = piece.eval(F.arm)
        self.leg_t = piece.eval(F.leg)
        self.a = piece.eval(F.a)


def source_tris(fr, which):
    o = fr.o
    if which == "skirt":
        return O.tris_from_faces([o.faces[i] for i in o.group_faces("helper-skirt")])
    return fr.T[~fr.head_tri]


def make_pieces(fr, F, spec, female):
    P = fr.P1
    y = P[:, 1]
    knee = F.knee_y
    out = []
    if spec.source in ("body", "dress"):
        out.append(("body", G.clip(source_tris(fr, "body"), spec.field, n_src=len(P))))
    if spec.source in ("skirt", "dress"):
        top = F.waist_y + (0.012 if spec.source == "skirt" else -0.01)
        hem = knee + (0.06 if spec.source == "skirt" else 0.04)
        s = np.minimum(top - y, y - hem)
        out.append(("skirt", G.clip(source_tris(fr, "skirt"), s, n_src=len(P))))
    return out


def tube_fn(F, g, tubes, Fv, female):
    if not tubes:
        return None

    def apply(S):
        S = S.copy()
        for limb, start, r0, r1 in tubes:
            for s, sx in (("L", -1), ("R", 1)):
                if limb == "arm":
                    sh = g["upperArm" + s]
                    ax = g["hand" + s] - sh
                    ax /= np.linalg.norm(ax)
                    m = (Fv.arm_t > 0.5) & (S[:, 0] * sx > 0) & (Fv.a > 0.05)
                    if not m.any():
                        continue
                    d = S[m] - sh
                    t = d @ ax
                    radial = d - t[:, None] * ax
                    r = np.linalg.norm(radial, axis=1)
                    end = start
                    k = np.clip((t - 0.05) / max(end - 0.05, 1e-3), 0, 1)
                    R = r0 + (r1 - r0) * k
                    R *= S01(0.04, 0.12, t) * 0.25 + 0.75
                    grow = np.maximum(R - r, 0) * S01(0.03, 0.10, t)
                    S[m] += radial / np.maximum(r, 1e-6)[:, None] * grow[:, None]
                else:
                    kn = g["shin" + s]
                    an = g["foot" + s]
                    hp = g["thigh" + s]
                    m = (Fv.leg_t > 0.5) & (S[:, 0] * sx > 0) & (S[:, 1] < start)
                    if not m.any():
                        continue
                    q = S[m]
                    # leg axis: straight down from the knee (trousers hang plumb), blending to
                    # the hip-knee line above the knee
                    tq = np.clip((kn[1] - q[:, 1]) / max(kn[1] - an[1], 1e-3), 0, 1)
                    axp = kn + (np.array([an[0], kn[1], an[2]]) - kn) * 0.0
                    cx = np.where(q[:, 1] < kn[1], kn[0] + (an[0] - kn[0]) * tq * 0.6, kn[0] + (hp[0] - kn[0]) * np.clip((q[:, 1] - kn[1]) / (hp[1] - kn[1]), 0, 1))
                    cz = np.where(q[:, 1] < kn[1], kn[2] + (an[2] - kn[2]) * tq * 0.6 - 0.004, kn[2] + (hp[2] - kn[2]) * np.clip((q[:, 1] - kn[1]) / (hp[1] - kn[1]), 0, 1))
                    radial = q - np.stack([cx, q[:, 1], cz], 1)
                    radial[:, 1] = 0
                    r = np.linalg.norm(radial, axis=1)
                    k = np.clip((start - q[:, 1]) / max(start - an[1], 1e-3), 0, 1)
                    R = r0 + (r1 - r0) * k
                    grow = np.maximum(R - r, 0) * S01(0.0, 0.05, start - q[:, 1])
                    S[np.where(m)[0]] += radial / np.maximum(r, 1e-6)[:, None] * grow[:, None]
        return S
    return apply


def neck_band(S, T, W, F, kind):
    """Collar (shirt), stand collar (jacket) or folded hood (hoodie) grown from the garment's
    neckline: returns (V, T, W) to append (double sided)."""
    bverts, _ = O.boundary_vertices(T)
    q = S[bverts]
    sel = bverts[(q[:, 1] > F.chest_y + 0.13) & (np.abs(q[:, 0]) < 0.14)]
    if len(sel) < 6:
        return None
    zc = S[sel][:, 2].mean()
    ang = np.arctan2(S[sel][:, 0], S[sel][:, 2] - zc)
    order = sel[np.argsort(ang)]
    # thin the loop to ~1.2 cm spacing
    pts, keep = [], []
    for v in order:
        if not pts or np.linalg.norm(S[v] - pts[-1]) > 0.012:
            pts.append(S[v]); keep.append(v)
    keep = np.array(keep)
    P0 = S[keep]
    a = np.arctan2(P0[:, 0], P0[:, 2] - zc)
    out = np.stack([np.sin(a), np.zeros_like(a), np.cos(a)], 1)
    up = np.array([0, 1.0, 0])
    if kind == "stand":
        prof = [(0.003, 0.0), (0.006, 0.03), (0.01, 0.036)]
        amt = np.ones_like(a)
    elif kind == "rib":
        # round 6: a knitted neckband - a rolled rib standing just proud of the neckline (the edge has body)
        prof = [(0.0, -0.004), (0.0045, 0.002), (0.006, 0.009), (0.0035, 0.0135), (0.0, 0.0135)]
        amt = np.ones_like(a)
    elif kind == "collar":
        prof = [(0.002, 0.0), (0.004, 0.022), (0.011, 0.026), (0.028, 0.002)]
        amt = np.ones_like(a)
    else:   # hood bunched behind the neck and on the shoulders
        prof = [(0.0, 0.0), (0.025, 0.035), (0.06, 0.045), (0.085, 0.01), (0.07, -0.035)]
        amt = S01(0.9, 1.9, np.abs(a))
    rows = []
    for o_, u_ in prof:
        rows.append(P0 + out * (o_ * np.maximum(amt, 0.15 if kind == "hood" else 1))[:, None] + up * (u_ * np.maximum(amt, 0.1 if kind == "hood" else 1))[:, None])
    m = len(P0)
    V = np.concatenate(rows)
    Tn = []
    closed = np.linalg.norm(P0[0] - P0[-1]) < 0.05
    for r in range(len(prof) - 1):
        for k in range(m if closed else m - 1):
            k2 = (k + 1) % m
            a0, a1, b0, b1 = r * m + k, r * m + k2, (r + 1) * m + k, (r + 1) * m + k2
            Tn += [[a0, b0, a1], [a1, b0, b1]]
    Tn = np.array(Tn)
    fn = np.cross(V[Tn[:, 1]] - V[Tn[:, 0]], V[Tn[:, 2]] - V[Tn[:, 0]])
    ctr = np.array([0, 0, zc])
    cen = V[Tn].mean(1)
    rad = cen - np.stack([np.zeros(len(cen)), cen[:, 1], np.full(len(cen), zc)], 1)
    if np.mean(np.einsum("ij,ij->i", fn, rad)) < 0:
        Tn = Tn[:, ::-1]
    n = len(V)
    Nn = O.vertex_normals(V, Tn, n)
    V2 = V - Nn * 0.003
    Vall = np.concatenate([V, V2])
    Tall = np.concatenate([Tn, Tn[:, ::-1] + n])
    Wv = np.tile(W[keep], (len(prof), 1))
    return Vall, Tall, np.concatenate([Wv, Wv])


def garment_lods(fr, F, labels, spec, builds, female):
    """
    builds: {b: (P_b, J_b, N_b)} reposed full-resolution positions, joints and body normals.
    Returns {lod: {b: dict(V, N, UV, idx, w, T)}} for lod in hi/mid/lo.
    """
    import rig
    pieces = make_pieces(fr, F, spec, female)
    G_full = fr.game_w[2]
    out = {lod: {} for lod in ("hi", "mid", "lo")}
    shells = {}
    for b, (Pb, Jb, Nb) in builds.items():
        g = rig.game_skeleton(Jb)
        parts = []
        for which, pc in pieces:
            Fv = Vfields(F, pc)
            Pc = Pb
            if which == "skirt":
                Ts = source_tris(fr, "skirt")
                Pc = hug_skirt(fr, Pb, Nb, F)
                Nsrc = O.vertex_normals(Pc, Ts, len(Pc))
            else:
                Nsrc = Nb
            ease = spec.ease(pc.eval(Pc), Fv)
            S = G.shell(pc, Pc, Nsrc, ease, relax=spec.relax if which == "body" else 6,
                        tube=tube_fn(F, g, spec.tubes, Fv, female) if which == "body" else None)
            parts.append([which, pc, S, Fv])
        shells[b] = (parts, g)
    # second cut in fabric space: hems hang level (offsetting along the belly normals would tilt them)
    if spec.post is not None:
        for k, (which, pc, S1, Fv1) in enumerate(shells[1][0]):
            if which != "body":
                continue
            s2 = np.where(Fv1.arm_t < 0.5, S1[:, 1] - spec.post, 1.0)
            p2 = G.clip(pc.T, s2, n_src=len(S1))
            pc2 = G.compose(p2, pc)
            for b in shells:
                part = shells[b][0][k]
                part[1] = pc2
                part[2] = p2.eval(part[2])
                part[3] = Vfields(F, pc2)
    # decimate on build 1, per piece
    lod_tris = {}
    for k, (which, pc, S, Fv) in enumerate(shells[1][0]):
        n = len(pc.T)
        bud = [min(n, x) for x in spec.budgets]
        bud[1] = min(n, int(spec.budgets[1] * 0.8))            # round 5: crowd budget
        if which == "skirt" and spec.source == "dress":
            bud = [min(n, int(x * 0.4)) for x in spec.budgets]
        elif spec.source == "dress":
            bud = [min(n, int(x * 0.6)) for x in spec.budgets]
        res = O.decimate(S, pc.T, bud)
        lod_tris[k] = dict(zip(("hi", "mid", "lo"), res))
    for b, (parts, g) in shells.items():
        Pb = builds[b][0]
        for lod in ("hi", "mid", "lo"):
            Vs, Ns, UVs, Ws, Ts = [], [], [], [], []
            base = 0
            for k, (which, pc, S, Fv) in enumerate(parts):
                T = lod_tris[k][lod]
                Nfull = O.vertex_normals(S, pc.T, len(S))
                used = np.unique(T)
                remap = -np.ones(len(S), np.int64)
                remap[used] = np.arange(len(used))
                Tl = remap[T]
                Sl = S[used]
                Nl = Nfull[used]
                Wl = pc.eval(G_full)[used]
                surf = pc.eval(Pb)[used]
                lab = labels[pc.I[used]]
                if lod == "hi":
                    Sl2, Tl2, src = G.add_hems(Sl, Tl, Nl, depth=spec.hem_depth, thick=spec.hem_thick)
                    Nl2 = np.concatenate([Nl, O.vertex_normals(Sl2, Tl2, len(Sl2))[len(Sl):]])
                    n0 = len(Sl)
                    Sl, Tl, Nl = Sl2, Tl2, Nl2
                    Wl, surf, lab = Wl[src], surf[src], lab[src]
                    # hem lips/facings: UVs from their own positions (not the skin under the
                    # hem edge), so their UV triangles have area and get sane tangents
                    surf[n0:] = Sl[n0:] - Nl[n0:] * 0.0
                # face islands from the labels of the skin under the garment
                fl = lab[Tl]
                face_part = np.array([np.bincount(r).argmax() for r in fl])
                if which == "skirt":
                    face_part[:] = B.PART["pelvis"]
                if spec.extra and which == "body":
                    band = neck_band(Sl, Tl[: len(lod_tris[k][lod])] if lod != "lo" else Tl, Wl, F, spec.extra)
                    if band is not None:
                        Vb, Tb, Wb = band
                        nb = len(Sl)
                        Sl = np.concatenate([Sl, Vb])
                        Nl = np.concatenate([Nl, O.vertex_normals(Vb, Tb, len(Vb))])
                        Wl = np.concatenate([Wl, Wb])
                        surf = np.concatenate([surf, Vb])
                        lab = np.concatenate([lab, np.full(len(Vb), B.PART["chest"])])
                        Tl = np.concatenate([Tl, Tb + nb])
                        fl = lab[Tl]
                        face_part = np.array([np.bincount(r).argmax() for r in fl])
                cu = B.atlas_uv_for(Tl, surf, face_part, g)
                srcv, T2, uv = B.weld_uv(Tl, cu, len(Sl))
                Vs.append(Sl[srcv]); Ns.append(Nl[srcv]); UVs.append(uv); Ws.append(Wl[srcv]); Ts.append(T2 + base)
                base += len(srcv)
            V = np.concatenate(Vs); N = np.concatenate(Ns); UV = np.concatenate(UVs); W = np.concatenate(Ws); T = np.concatenate(Ts)
            idx = np.argsort(-W, axis=1)[:, :4]
            w = np.take_along_axis(W, idx, axis=1)
            out[lod][b] = dict(V=V, N=N, UV=UV, idx=idx, w=w, T=T)
    return out
