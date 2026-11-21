"""
Shoes built on a parametric last fitted to each CC0 foot: the foot is measured station by
station along its length (width, height, centre line), and the shoe is lofted round it with
superellipse cross-sections - flat sole, rounded toe box, heel counter - then the top is cut
open at the collar line (sneaker, low dress shoe, pump, boot shaft) and the collar gets a padded
turned-in edge. Skinned with the weights of the nearest foot/leg vertex. The runtime re-maps
UVs into the shoe atlas (HumanMeshes.Shoe).
"""
import numpy as np
from scipy.spatial import cKDTree

import body as B
import garments as G
import meshops as O
import rig

S01 = B.smooth01


def measure_foot(P, verts, side):
    """Foot frame: heel point, forward axis (ground plane), length, and per-station extents."""
    q = P[verts]
    q = q[(q[:, 0] < 0) if side == "L" else (q[:, 0] > 0)]
    low = q[q[:, 1] < 0.11]
    # forward axis from the heel to the toe tip in the ground plane (PCA of the sole points)
    xz = low[:, [0, 2]]
    c = xz.mean(0)
    u, s, vt = np.linalg.svd(xz - c)
    fwd = vt[0]
    if fwd[1] < 0:
        fwd = -fwd
    t = (xz - c) @ fwd
    heel = c + fwd * t.min()
    L = t.max() - t.min()
    lat = np.array([fwd[1], -fwd[0]])          # perpendicular in the ground plane
    return dict(heel=np.array([heel[0], 0.0, heel[1]]), fwd=np.array([fwd[0], 0, fwd[1]]),
                lat=np.array([lat[0], 0, lat[1]]), L=L, pts=low, allpts=q)


def last(P, verts, side, kind, coll_leg):
    m = measure_foot(P, verts, side)
    heel, fwd, lat, L = m["heel"], m["fwd"], m["lat"], m["L"]
    pts = m["allpts"]
    rel = pts - heel
    zz = rel @ fwd
    xx = rel @ lat
    yy = pts[:, 1]
    nst = 26
    stations = np.linspace(0.0, 1.0, nst)
    margin = 0.0065 if kind != "heel" else 0.0045
    toe_extra = {"sneaker": 0.014, "boot": 0.012, "dress": 0.022, "heel": 0.02}[kind]
    Ltot = L + toe_extra + 0.008
    secs = []
    for s in stations:
        z = -0.008 + s * Ltot
        band = (np.abs(zz - z) < 0.012) & (yy < (0.17 if kind == "boot" else 0.13))
        if band.sum() < 3:
            band = np.abs(zz - np.clip(z, zz.min() + 0.01, zz.max() - 0.01)) < 0.02
        xs, ys = xx[band], yy[band]
        cx = (xs.max() + xs.min()) / 2
        w = (xs.max() - xs.min()) / 2 + margin
        top = ys[ys < 0.13].max() + margin if (ys < 0.13).any() else 0.06
        # toe box and heel rounding
        tip = S01(0.80, 1.0, s)
        w *= np.sqrt(np.clip(1 - tip ** 2 * 0.85, 0.02, 1))
        back = S01(0.06, 0.0, s)
        w *= np.sqrt(np.clip(1 - back ** 2 * 0.7, 0.05, 1))
        top = min(top, 0.11 if kind != "boot" else 0.16)
        top = max(top, 0.035 + 0.02 * (1 - tip))
        top = top * (1 - 0.45 * tip ** 2) + 0.01 * tip
        if kind == "dress" or kind == "heel":
            top = min(top, 0.05 + 0.04 * S01(0.6, 0.3, s))
        secs.append([z, cx, w, top])
    # smooth the measured profile along the foot (no lumps from individual toes)
    A = np.array(secs)
    for _ in range(3):
        A[1:-1, 1:] = A[1:-1, 1:] * 0.5 + (A[:-2, 1:] + A[2:, 1:]) * 0.25
    if kind == "sneaker":
        A[:, 3] = np.maximum(A[:, 3], 0.05 * S01(1.0, 0.75, stations))
    secs = [tuple(r) for r in A]
    n_ring = 28
    V = []
    for z, cx, w, top in secs:
        for k in range(n_ring):
            a = 2 * np.pi * k / n_ring
            ca, sa = np.cos(a), np.sin(a)
            ex = 2.0 / (3.2 if sa < 0 else 2.4)       # flatter bottom
            x = cx + w * np.sign(ca) * abs(ca) ** ex
            yv = top / 2 + top / 2 * np.sign(sa) * abs(sa) ** ex
            yv = max(yv, 0.0)
            V.append(heel + fwd * z + lat * x + np.array([0, yv, 0]))
    V = np.array(V)
    T = []
    for i in range(nst - 1):
        for k in range(n_ring):
            a = i * n_ring + k
            b = i * n_ring + (k + 1) % n_ring
            T += [[a, a + n_ring, b], [b, a + n_ring, b + n_ring]]
    # caps (heel back and toe tip)
    cb = len(V)
    V = np.concatenate([V, [V[:n_ring].mean(0)], [V[-n_ring:].mean(0)]])
    for k in range(n_ring):
        T.append([cb, k, (k + 1) % n_ring])
        T.append([cb + 1, (nst - 1) * n_ring + (k + 1) % n_ring, (nst - 1) * n_ring + k])
    T = np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    ctr = V.mean(0)
    if np.mean(np.einsum("ij,ij->i", fn, V[T].mean(1) - ctr)) < 0:
        T = T[:, ::-1]
    # boot shaft: a tube round the lower leg from the ankle up
    if False:
        tr, LP, LN = coll_leg
        ring_h = np.linspace(0.085, 0.2, 6)
        a0 = heel + fwd * 0.05
        Vs = []
        for h in ring_h:
            sel = (np.abs(LP[:, 1] - h) < 0.012) & ((LP[:, 0] < 0) if side == "L" else (LP[:, 0] > 0))
            q = LP[sel]
            c = q.mean(0) if len(q) else a0 + [0, h, 0]
            for k in range(n_ring):
                ang = 2 * np.pi * k / n_ring
                d = np.array([np.sin(ang), 0, np.cos(ang)])
                proj = (q - c) @ d if len(q) else np.array([0.05])
                r = max(proj.max(), 0.04) + 0.009
                Vs.append(np.array([c[0], h, c[2]]) + d * r)
        Vs = np.array(Vs)
        Ts = []
        for i in range(len(ring_h) - 1):
            for k in range(n_ring):
                a = i * n_ring + k
                b = i * n_ring + (k + 1) % n_ring
                Ts += [[a, a + n_ring, b], [b, a + n_ring, b + n_ring]]
        Ts = np.array(Ts)
        fn = np.cross(Vs[Ts[:, 1]] - Vs[Ts[:, 0]], Vs[Ts[:, 2]] - Vs[Ts[:, 0]])
        cc = np.stack([np.full(len(Ts), Vs[:, 0].mean()), Vs[Ts].mean(1)[:, 1], np.full(len(Ts), Vs[:, 2].mean())], 1)
        if np.mean(np.einsum("ij,ij->i", fn, Vs[Ts].mean(1) - cc)) < 0:
            Ts = Ts[:, ::-1]
        V0 = len(V)
        V = np.concatenate([V, Vs])
        T = np.concatenate([T, Ts + V0])
    return V, T, m


def collar_field(V, m, kind):
    rel = V - m["heel"]
    z = (rel @ m["fwd"]) / m["L"]
    y = V[:, 1]
    if kind == "sneaker":
        h = 0.105 - 0.022 * S01(0.15, 0.55, z)
        opening = S01(0.62, 0.55, z)
    elif kind == "boot":
        h = 0.15 - 0.01 * S01(0.1, 0.4, z)
        opening = S01(0.5, 0.42, z)
    elif kind == "dress":
        h = 0.083 - 0.012 * S01(0.15, 0.6, z)
        opening = S01(0.66, 0.6, z)
    else:   # pump
        h = 0.052 - 0.024 * S01(0.1, 0.45, z)
        opening = S01(0.72, 0.66, z)
    # inside the opening: cut above h; in front of it the upper is closed
    return np.where(opening > 0.5, h - y, 1.0)


def shoe_lods(fr, F, kind, builds, budgets=(640, 320, 150)):
    P = fr.P1
    G_full = fr.game_w[2]
    out = {lod: {} for lod in ("hi", "mid", "lo")}
    feetv = np.unique(fr.T[~fr.head_tri])
    feetv = feetv[(F.leg[feetv] > 0.5) & (P[feetv][:, 1] < 0.26)]
    # one shoe per frame (feet barely change with the build), copied to every build
    for b, (Pb, Jb, Nb) in [(1, builds[1])]:
        tr = cKDTree(Pb[feetv])
        coll = (tr, Pb[feetv], Nb[feetv])
        Vs, Ts, Ns, Is, Ws, grp_heel = [], [], [], [], [], []
        k0 = 0
        for side in "LR":
            V, T, m = last(Pb, feetv, side, kind, coll)
            s = collar_field(V, m, kind)
            pc = G.clip(T, s, n_src=len(V))
            S = pc.eval(V)
            Tc = pc.T
            Nn = O.vertex_normals(S, Tc, len(S))
            S, Tc, src = G.add_hems(S, Tc, Nn, depth=0.025, thick=0.006)
            Nn = O.vertex_normals(S, Tc, len(S))
            # weights of the nearest foot vertex
            d, i = tr.query(S)
            W = G_full[feetv[i]]
            Vs.append(S); Ts.append(Tc + k0); Ns.append(Nn); Ws.append(W)
            k0 += len(S)
            if kind == "heel":
                hp = m["heel"] + m["fwd"] * 0.03
                grp_heel.append(hp)
        V = np.concatenate(Vs); T = np.concatenate(Ts); N = np.concatenate(Ns); W = np.concatenate(Ws)
        res = O.decimate(V, T, list(budgets), normals=N)
        lod_T = dict(zip(("hi", "mid", "lo"), res))
        for lod in ("hi", "mid", "lo"):
            Tl = lod_T[lod]
            used = np.unique(Tl)
            remap = -np.ones(len(V), np.int64)
            remap[used] = np.arange(len(used))
            Vl, Nl, Wl, Tl2 = V[used], N[used], W[used], remap[Tl]
            idx = np.argsort(-Wl, axis=1)[:, :4]
            w = np.take_along_axis(Wl, idx, axis=1)
            groups = [(0, Tl2)]
            if kind == "heel":
                hv, ht, hi_, hw = [], [], [], []
                kk = len(Vl)
                for hp in grp_heel:
                    sx = "L" if hp[0] < 0 else "R"
                    pts = []
                    for yy, hwid in ((0.0, 0.0055), (0.022, 0.011)):
                        for dx, dz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                            pts.append([hp[0] + dx * hwid, yy, hp[2] + dz * hwid * 1.1])
                    pts = np.array(pts)
                    q = np.array([[0, 1, 5], [0, 5, 4], [1, 2, 6], [1, 6, 5], [2, 3, 7], [2, 7, 6], [3, 0, 4], [3, 4, 7], [0, 3, 2], [0, 2, 1]])
                    fn = np.cross(pts[q[:, 1]] - pts[q[:, 0]], pts[q[:, 2]] - pts[q[:, 0]])
                    cc = pts.mean(0)
                    if np.mean(np.einsum("ij,ij->i", fn, pts[q].mean(1) - cc)) < 0:
                        q = q[:, ::-1]
                    hv.append(pts); ht.append(q + kk); kk += 8
                    bi = rig.GAME_INDEX["foot" + sx]
                    hi_.append(np.tile([bi, 0, 0, 0], (8, 1))); hw.append(np.tile([1.0, 0, 0, 0], (8, 1)))
                hv = np.concatenate(hv)
                Vl = np.concatenate([Vl, hv])
                Nl = np.concatenate([Nl, (hv - hv.mean(0)) / np.linalg.norm(hv - hv.mean(0), axis=1, keepdims=True)])
                idx = np.concatenate([idx] + hi_); w = np.concatenate([w] + hw)
                groups.append((1, np.concatenate(ht)))
            for bb in builds:
                out[lod][bb] = dict(V=Vl, N=Nl, UV=np.zeros((len(Vl), 2)), idx=idx, w=w, groups=groups)
    return out
