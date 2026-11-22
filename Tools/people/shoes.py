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
    m["secs"] = A.copy()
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


# ---------------------------------------------------------------- sole, welt, heel, laces (round 5)


def _outline(m, step=1):
    """Right/left sole outline points per station (ground plane), with the end stations closing."""
    A = m["secs"][::step]
    if len(m["secs"]) - 1 not in range(0, len(m["secs"]), step):
        A = np.concatenate([A, m["secs"][-1:]])
    heel, fwd, lat = m["heel"], m["fwd"], m["lat"]
    R = np.array([heel + fwd * z + lat * (cx + w) for z, cx, w, top in A])
    L = np.array([heel + fwd * z + lat * (cx - w) for z, cx, w, top in A])
    return R, L, A


def _loop_normals(loop):
    """Outward 2D (xz) normals of a closed loop of points."""
    nxt = np.roll(loop, -1, 0)
    prv = np.roll(loop, 1, 0)
    t = nxt - prv
    n = np.stack([t[:, 2], np.zeros(len(t)), -t[:, 0]], 1)
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    c = loop.mean(0)
    if np.mean(np.einsum("ij,ij->i", n, loop - c)) < 0:
        n = -n
    return n


def slab(R, L, rings):
    """A closed sole-like solid over the outline: rings = [(y, outward offset), ...] bottom to
    top; flat caps at the first and last ring. Returns V, T (outward faces, clockwise)."""
    loop = np.concatenate([R, L[::-1]])
    nrm = _loop_normals(loop)
    n = len(loop)
    V = []
    for y, off in rings:
        V.append(loop + nrm * off + np.array([0, y, 0]) - loop * np.array([0, 1, 0]))
    V = np.concatenate(V)
    T = []
    for r in range(len(rings) - 1):
        for k in range(n):
            a = r * n + k
            b = r * n + (k + 1) % n
            T += [[a, b, a + n], [b, b + n, a + n]]
    # caps: ladder between the right and left halves of the loop
    m = len(R)
    for r, up in ((0, False), (len(rings) - 1, True)):
        base = r * n
        for i in range(m - 1):
            ri, rj = base + i, base + i + 1
            li, lj = base + n - 1 - i, base + n - 2 - i
            T += [[ri, rj, li], [rj, lj, li]] if up else [[ri, li, rj], [rj, li, lj]]
    V, T = np.array(V), np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    c = V.mean(0)
    if np.mean(np.einsum("ij,ij->i", fn, V[T].mean(1) - c)) < 0:
        T = T[:, ::-1]
    return V, T


def _tube(path, r, sides=4, flat=1.0):
    path = np.asarray(path, float)
    V, T = [], []
    n = len(path)
    for i in range(n):
        t = path[min(i + 1, n - 1)] - path[max(i - 1, 0)]
        t /= max(np.linalg.norm(t), 1e-9)
        a = np.cross(t, [0, 1.0, 0])
        a /= max(np.linalg.norm(a), 1e-9)
        b = np.cross(a, t)
        for k in range(sides):
            ang = 2 * np.pi * (k + 0.5) / sides
            V.append(path[i] + a * np.cos(ang) * r + b * np.sin(ang) * r * flat)
    for i in range(n - 1):
        for k in range(sides):
            a0 = i * sides + k
            a1 = i * sides + (k + 1) % sides
            T += [[a0, a0 + sides, a1], [a1, a0 + sides, a1 + sides]]
    V, T = np.array(V), np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    ctr = np.repeat(path[:-1], sides * 2, axis=0)
    if np.mean(np.einsum("ij,ij->i", fn, V[T].mean(1) - ctr)) < 0:
        T = T[:, ::-1]
    return V, T


def _merge(parts):
    Vs, Ts, k = [], [], 0
    for V, T in parts:
        Vs.append(V); Ts.append(T + k); k += len(V)
    if not Vs:
        return np.zeros((0, 3)), np.zeros((0, 3), np.int64)
    return np.concatenate(Vs), np.concatenate(Ts)


def sole_parts(m, kind, lod):
    """Sole geometry per foot: sneaker midsole + outsole (rounded, flared); boot outsole, welt
    and stacked heel; dress shoe sole, welt and heel block; pump: a thin sole (the heel is its
    own group). lod: 'hi' full, 'mid' one simple slab, 'lo' none."""
    if lod != "hi":
        # crowd shoes: the painted sole band on the upper is enough at 10 m+
        return np.zeros((0, 3)), np.zeros((0, 3), np.int64)
    step = 2
    R, L, A = _outline(m, step)
    s = (A[:, 0] - A[0, 0]) / max(A[-1, 0] - A[0, 0], 1e-6)
    parts = []
    if kind == "sneaker":
        if lod == "hi":
            parts.append(slab(R, L, [(0.0, 0.0012), (0.004, 0.0022), (0.008, 0.0026)]))                      # outsole
            parts.append(slab(R, L, [(0.0075, 0.0032), (0.016, 0.0042), (0.026, 0.0036), (0.030, 0.0012)]))  # midsole
        else:
            parts.append(slab(R, L, [(0.0, 0.002), (0.016, 0.004), (0.029, 0.0015)]))
    elif kind in ("boot", "dress"):
        boot = kind == "boot"
        so = 0.011 if boot else 0.006
        parts.append(slab(R, L, [(0.0, 0.0028 if boot else 0.0018), (so, 0.0034 if boot else 0.0022)]))     # outsole
        if lod == "hi":
            parts.append(slab(R, L, [(so, 0.0046 if boot else 0.0036), (so + 0.0045, 0.0048 if boot else 0.0038)]))   # welt
        hs = s < 0.27
        if hs.sum() >= 2:
            Rh, Lh = R[hs], L[hs]
            parts.append(slab(Rh, Lh, [(0.0, 0.0022), (0.025 if boot else 0.016, 0.0028)]))                 # heel block
    else:
        parts.append(slab(R, L, [(0.0, 0.0008), (0.004, 0.0014)]))
    return _merge(parts)


def lace_parts(m, kind, upperV):
    """Laces (criss-cross over the vamp, eyelet to eyelet) and a tongue rising out of the throat
    (sneakers and boots, close-ups only). Laces follow the upper's real top surface."""
    if kind not in ("sneaker", "boot"):
        return (np.zeros((0, 3)), np.zeros((0, 3), np.int64)), (np.zeros((0, 3)), np.zeros((0, 3), np.int64))
    heel, fwd, lat, Lf = m["heel"], m["fwd"], m["lat"], m["L"]
    rel = upperV - heel
    uz, ux = rel @ fwd, rel @ lat
    tr = cKDTree(np.stack([uz, ux], 1))

    def top_at(z, x):
        i = tr.query_ball_point([z, x], 0.006)
        if not i:
            i = [tr.query([z, x])[1]]
        return upperV[i][:, 1].max()

    A = m["secs"]
    rows = np.linspace(0.56, 0.77, 5) if kind == "sneaker" else np.linspace(0.45, 0.70, 6)
    eyes = []
    for fz in rows:
        z = A[0, 0] + fz * (A[-1, 0] - A[0, 0])
        cx = np.interp(z, A[:, 0], A[:, 1])
        w = np.interp(z, A[:, 0], A[:, 2])
        half = min(0.016, w * 0.42)
        pr = []
        for side in (-1, 1):
            x = cx + side * half
            y = top_at(z, x) + 0.0015
            pr.append(heel + fwd * z + lat * x + np.array([0, y, 0]))
        eyes.append(pr)
    laces = []
    for i in range(len(eyes) - 1):
        for a, b in ((eyes[i][0], eyes[i + 1][1]), (eyes[i][1], eyes[i + 1][0])):
            mid = (a + b) / 2 + np.array([0, 0.0018, 0])
            laces.append(_tube([a, mid, b], 0.0016, 4, 0.55))
    a, b = eyes[-1]
    laces.append(_tube([a, (a + b) / 2 + np.array([0, 0.002, 0]), b], 0.0016, 4, 0.55))
    # the bow: two loops and two ends at the top row
    a, b = eyes[0]
    c = (a + b) / 2 + np.array([0, 0.003, 0])
    for sgn in (-1, 1):
        loop = [c, c + lat * sgn * 0.012 + np.array([0, 0.004, 0]) - fwd * 0.004, c + lat * sgn * 0.016 - fwd * 0.012, c + lat * sgn * 0.006 - fwd * 0.01 + np.array([0, 0.002, 0]), c]
        laces.append(_tube(loop, 0.0015, 4, 0.6))
        laces.append(_tube([c, c + lat * sgn * 0.006 + fwd * 0.012 - np.array([0, 0.003, 0]), c + lat * sgn * 0.01 + fwd * 0.026 - np.array([0, 0.004, 0])], 0.0014, 4, 0.6))
    # tongue: from under the top row, up and slightly back out of the throat
    c0 = (eyes[0][0] + eyes[0][1]) / 2
    up = np.array([0, 1.0, 0])
    pts = [c0 - fwd * 0.004 * k + up * (0.009 * k) for k in range(4)]
    W = 0.016
    Vt, Tt = [], []
    for k, p in enumerate(pts):
        for sgn in (-1, 1):
            Vt.append(p + lat * sgn * W * (1 - 0.15 * k / 3))
    for k, p in enumerate(pts):
        for sgn in (-1, 1):
            Vt.append(p + lat * sgn * W * (1 - 0.15 * k / 3) - fwd * 0.003)
    Vt = np.array(Vt)
    n = 8
    for k in range(3):
        a0 = k * 2
        Tt += [[a0, a0 + 2, a0 + 1], [a0 + 1, a0 + 2, a0 + 3]]
        Tt += [[n + a0, n + a0 + 1, n + a0 + 2], [n + a0 + 1, n + a0 + 3, n + a0 + 2]]
    # rounded top edge
    Tt += [[6, 7, 14], [7, 15, 14]]
    Tt = np.array(Tt)
    # the front panel faces forward (outward), the back panel backward
    front, back = Tt[:6], Tt[6:12]
    fn = np.cross(Vt[front[:, 1]] - Vt[front[:, 0]], Vt[front[:, 2]] - Vt[front[:, 0]])
    if np.mean(fn @ fwd) < 0:
        front = front[:, ::-1]
    fn = np.cross(Vt[back[:, 1]] - Vt[back[:, 0]], Vt[back[:, 2]] - Vt[back[:, 0]])
    if np.mean(fn @ fwd) > 0:
        back = back[:, ::-1]
    topf = Tt[12:]
    fn = np.cross(Vt[topf[:, 1]] - Vt[topf[:, 0]], Vt[topf[:, 2]] - Vt[topf[:, 0]])
    if np.mean(fn[:, 1]) < 0:
        topf = topf[:, ::-1]
    return _merge(laces), (Vt, np.concatenate([front, back, topf]))


def shoe_lods(fr, F, kind, builds, budgets=(640, 230, 120)):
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
        measures = []
        k0 = 0
        for side in "LR":
            V, T, m = last(Pb, feetv, side, kind, coll)
            measures.append(m)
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
                    # a tapered block heel, its back flush with the heel counter (round 5)
                    for yy, hwid, back in ((0.0, 0.0058, 0.006), (0.024, 0.0125, 0.0)):
                        for dx, dz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                            pts.append([hp[0] + dx * hwid, yy, hp[2] - 0.012 + back + dz * hwid * 1.15])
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
            # round 5: real sole / welt / heel geometry (group 2), laces (group 3) and a tongue
            # (with the upper, group 0) - close-ups get everything, mid a simple sole, lo none
            extra = {0: [], 2: [], 3: []}
            for side_i, mm in enumerate(measures):
                sv, st = sole_parts(mm, kind, lod)
                if len(st):
                    extra[2].append((sv, st))
                if lod == "hi":
                    upper_side = Vs[side_i]
                    (lv, lt), (tv, tt) = lace_parts(mm, kind, upper_side)
                    if len(lt):
                        extra[3].append((lv, lt))
                    if len(tt):
                        extra[0].append((tv, tt))
            for gid in (0, 2, 3):
                if not extra[gid]:
                    continue
                pv, pt = _merge(extra[gid])
                pn = O.vertex_normals(pv, pt, len(pv))
                _, ii = tr.query(pv)
                pw = G_full[feetv[ii]]
                pidx = np.argsort(-pw, axis=1)[:, :4]
                pww = np.take_along_axis(pw, pidx, axis=1)
                base = len(Vl)
                Vl = np.concatenate([Vl, pv]); Nl = np.concatenate([Nl, pn])
                idx = np.concatenate([idx, pidx]); w = np.concatenate([w, pww])
                if gid == 0:
                    groups[0] = (0, np.concatenate([groups[0][1], pt + base]))
                else:
                    groups.append((gid, pt + base))
            for bb in builds:
                out[lod][bb] = dict(V=Vl, N=Nl, UV=np.zeros((len(Vl), 2)), idx=idx, w=w, groups=groups)
    return out
