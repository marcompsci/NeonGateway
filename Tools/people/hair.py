"""
Hair, beards, lashes, eyeballs, hats and glasses fitted to the CC0 head.

Hair styles are shells grown from the scalp (the same hairline as the face masks), offset by a
per-style thickness profile and relaxed into a volume, plus hanging parts built as hanging
sheets or tubes (curtains for bobs and long hair, braids, locs, a ponytail, a bun). The
runtime adds strand cards on top (HumanMeshes.HairCards) and shades them with NGHair.
Beards are shells over the beard area of the face and carry the face's expression and identity
shapes, so they move with the jaw and fit every face.
"""
import numpy as np
from scipy.spatial import cKDTree

import body as B
import garments as G
import meshops as O

S01 = B.smooth01


def hairline_field(head, P, female, drop=0.0):
    """Positive above the hairline (same curve as the scalp mask)."""
    lm = head.lm
    e = lm.eye_mid
    a = np.degrees(np.abs(np.arctan2(P[:, 0], P[:, 2] - lm.zc)))
    key_a = np.array([0, 22, 45, 62, 78, 92, 105, 130, 160, 180])
    if female:
        key_h = np.array([0.066, 0.066, 0.056, 0.040, 0.010, 0.020, 0.012, -0.030, -0.060, -0.068])
    else:
        key_h = np.array([0.064, 0.068, 0.058, 0.040, 0.004, 0.016, 0.008, -0.036, -0.064, -0.072])
    hl = e[1] + np.interp(a, key_a, key_h) - drop
    return P[:, 1] - hl


def skin_tris(head):
    fr = head.fr
    return fr.T[fr.head_tri]


def ear_free(head, P, d=0.004):
    """Negative on the ears (hair goes behind/over them, not through)."""
    lm = head.lm
    e = lm.ear_raw / max(lm.ear_raw.max(), 1e-9)
    return 0.15 - e


def scalp_piece(head, female, drop=0.0):
    P = head.fr.P1
    s = np.minimum(hairline_field(head, P, female, drop), ear_free(head, P))
    return G.clip(skin_tris(head), s, n_src=len(P))


def body_collider(fr):
    """KD tree over the body (below the head) for keeping hanging hair outside it."""
    hv = np.unique(fr.T[~fr.head_tri])
    N = O.vertex_normals(fr.P1, fr.T, len(fr.P1))
    return cKDTree(fr.P1[hv]), fr.P1[hv], N[hv]


def push_out(Q, coll, margin=0.012):
    tr, BP, BN = coll
    d, i = tr.query(Q)
    p = BP[i]
    n = BN[i]
    h = np.einsum("ij,ij->i", Q - p, n)
    push = np.maximum(margin - h, 0) * (d < 0.06)
    return Q + n * push[:, None]


def shell_from(piece, P, N, thick, relax=8, gap=None):
    S = G.shell(piece, P, N, thick, relax=relax, min_gap=gap if gap is not None else thick * 0.8)
    return S


def curtain(head, coll, phi0, phi1, y_top, length, flare, n_u=28, n_v=10, inset=0.0):
    """A hanging sheet round the back/sides of the head from angle phi0..phi1 (0 = front,
    radians, +x side positive), starting on the head at height y_top and falling `length`."""
    lm = head.lm
    P = head.fr.P1
    hv = lm.head_verts
    tr = cKDTree(P[hv][:, [0, 2]])
    verts = []
    for i in range(n_u + 1):
        phi = phi0 + (phi1 - phi0) * i / n_u
        d = np.array([np.sin(phi), 0, np.cos(phi)])
        # head radius at that angle and height (ray from the head axis)
        q = P[hv]
        band = np.abs(q[:, 1] - y_top) < 0.012
        qq = q[band]
        ang = np.arctan2(qq[:, 0], qq[:, 2] - lm.zc)
        dang = np.abs((ang - phi + np.pi) % (2 * np.pi) - np.pi)
        sel = dang < 0.12
        r0 = np.max(np.hypot(qq[sel][:, 0], qq[sel][:, 2] - lm.zc)) if sel.any() else 0.09
        for j in range(n_v + 1):
            t = j / n_v
            y = y_top - length * t
            r = r0 + 0.008 + flare * (t ** 1.3) - inset * t
            p = np.array([d[0] * r, y, lm.zc + d[2] * r])
            verts.append(p)
    V = np.array(verts)
    V = push_out(V, coll, 0.016)
    for _ in range(3):
        V = push_out(V, coll, 0.016)
    T = []
    for i in range(n_u):
        for j in range(n_v):
            a = i * (n_v + 1) + j
            b = (i + 1) * (n_v + 1) + j
            T.append([a, b, a + 1]); T.append([b, b + 1, a + 1])
    T = np.array(T)
    # outward faces: make sure cross points away from the head axis
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    c = V[T].mean(1)
    out = c - np.stack([np.zeros(len(c)), c[:, 1], np.full(len(c), lm.zc)], 1)
    if np.mean(np.einsum("ij,ij->i", fn, out)) < 0:
        T = T[:, ::-1]
    # double sided: add the back face as a slightly inset copy
    n = len(V)
    N = O.vertex_normals(V, T, n)
    V2 = V - N * 0.007
    return np.concatenate([V, V2]), np.concatenate([T, T[:, ::-1] + n])


def tube(path, radius, sides=8, taper=0.6):
    path = np.asarray(path, float)
    V, T = [], []
    n = len(path)
    for i in range(n):
        t = path[min(i + 1, n - 1)] - path[max(i - 1, 0)]
        t /= max(np.linalg.norm(t), 1e-9)
        a = np.cross(t, [0, 0, 1.0])
        if np.linalg.norm(a) < 1e-3:
            a = np.cross(t, [1.0, 0, 0])
        a /= np.linalg.norm(a)
        b = np.cross(t, a)
        r = radius * (1 - (1 - taper) * i / max(n - 1, 1))
        for k in range(sides):
            ang = 2 * np.pi * k / sides
            V.append(path[i] + (a * np.cos(ang) + b * np.sin(ang)) * r)
    for i in range(n - 1):
        for k in range(sides):
            a0 = i * sides + k
            a1 = i * sides + (k + 1) % sides
            b0 = a0 + sides
            b1 = a1 + sides
            T.append([a0, b0, a1]); T.append([a1, b0, b1])
    V = np.array(V)
    T = np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    c = V[T].mean(1)
    ctr = np.repeat(path[:-1], sides * 2, axis=0) if len(path) > 1 else c
    if np.mean(np.einsum("ij,ij->i", fn, c - ctr)) < 0:
        T = T[:, ::-1]
    return V, T


def sphere(c, r, seg=14, rings=9, scale=(1, 1, 1)):
    V, T = [], []
    for i in range(rings + 1):
        th = np.pi * i / rings
        for j in range(seg):
            ph = 2 * np.pi * j / seg
            V.append(c + np.array([np.sin(th) * np.cos(ph), np.cos(th), np.sin(th) * np.sin(ph)]) * r * np.array(scale))
    for i in range(rings):
        for j in range(seg):
            a = i * seg + j
            b = i * seg + (j + 1) % seg
            T.append([a, a + seg, b]); T.append([b, a + seg, b + seg])
    V, T = np.array(V), np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    if np.mean(np.einsum("ij,ij->i", fn, V[T].mean(1) - c)) < 0:
        T = T[:, ::-1]
    return V, T


def merge(parts):
    Vs, Ts, k = [], [], 0
    for V, T in parts:
        Vs.append(V)
        Ts.append(T + k)
        k += len(V)
    return np.concatenate(Vs), np.concatenate(Ts)


def hair_style(head, style, female, coll):
    """(V, T) of a hair style in character space (bind pose, build 1 head)."""
    fr, lm = head.fr, head.lm
    P = fr.P1
    N = head.N_full
    e = lm.eye_mid
    top_y = lm.top[1]

    def scalp(thick_fn, drop=0.0, relax=8, taper=0.0):
        pc = scalp_piece(head, female, drop)
        Pp = pc.eval(P)
        t = thick_fn(Pp)
        if taper > 0:
            # round 6: the shell thins to nothing at the hairline (no step or rim round the face: no bowl cut)
            t = t * (0.08 + 0.92 * S01(0.0, taper, hairline_field(head, Pp, female, drop)))
        S = shell_from(pc, P, N, t, relax=relax)
        scalp_n[0] = len(S)
        return S, pc.T

    rel = lambda Pp: Pp - e
    up = lambda Pp: S01(e[1] + 0.02, top_y - 0.01, Pp[:, 1])          # 0 at the sides .. 1 on top
    back = lambda Pp: S01(lm.zc + 0.03, lm.zc - 0.06, Pp[:, 2])
    parts = []
    scalp_n = [0]
    if style == "buzz":
        parts.append(scalp(lambda Pp: 0.0022 + 0.0008 * up(Pp)))
    elif style == "fade":
        parts.append(scalp(lambda Pp: 0.0015 + 0.010 * up(Pp) ** 1.5))
    elif style == "crop" and female:
        # round 6: a pixie - tight sides and nape, volume on top, a fringe swept to one side (+x), tapered edges
        front = lambda Pp: S01(lm.zc + 0.02, lm.zc + 0.085, Pp[:, 2])
        sweep = lambda Pp: 0.6 + 0.4 * S01(-0.06, 0.05, Pp[:, 0])
        parts.append(scalp(lambda Pp: 0.003 + 0.012 * up(Pp) ** 1.2 + 0.006 * up(Pp) * front(Pp) * sweep(Pp), taper=0.02, relax=10))
    elif style == "crop":
        parts.append(scalp(lambda Pp: 0.005 + 0.012 * up(Pp), taper=0.014))
    elif style == "cornrows":
        parts.append(scalp(lambda Pp: 0.0035))
    elif style == "curlytop":
        parts.append(scalp(lambda Pp: 0.003 + 0.034 * up(Pp) ** 1.6, relax=14))
    elif style == "afro":
        # round 6: the dense core under the coil cards (they give the volume and the curly edge); the crowd
        # levels of detail still read it as the full shape
        parts.append(scalp(lambda Pp: 0.026 + 0.028 * up(Pp) + 0.008 * back(Pp), drop=-0.004, relax=24, taper=0.012))
    elif style == "ponytail":
        parts.append(scalp(lambda Pp: 0.0045 + 0.003 * up(Pp)))
        tie = np.array([0.0, top_y - 0.065, lm.zc - 0.088])
        path = [tie + np.array([0, -0.03 * k ** 1.3, -0.012 * k + 0.003 * k * k]) for k in np.linspace(0, 6.5, 12)]
        path = push_out(np.array(path), coll, 0.03)
        parts.append(tube(path, 0.022, 10, 0.35))
        parts.append(sphere(tie + [0, 0, 0.004], 0.016, 10, 6, (1, 0.8, 1)))
    elif style == "bun":
        parts.append(scalp(lambda Pp: 0.0045 + 0.003 * up(Pp)))
        c = np.array([0.0, top_y - 0.03, lm.zc - 0.085])
        parts.append(sphere(c, 0.038, 16, 10, (1.0, 0.85, 0.95)))
    elif style in ("bob", "long", "braids", "locs"):
        thick = 0.010 if style in ("bob", "long") else 0.006
        parts.append(scalp(lambda Pp: thick + 0.006 * up(Pp)))
        if style == "bob":
            parts.append(curtain(head, coll, np.radians(62), np.radians(298), e[1] + 0.015, 0.105, 0.022, 22, 6))
        elif style == "long":
            parts.append(curtain(head, coll, np.radians(66), np.radians(294), e[1] + 0.02, 0.33 if female else 0.24, 0.05, 24, 10))
        else:
            # braids / locs: a ring of hanging tubes from the back and sides of the hairline
            n = 22 if style == "locs" else 16
            rng = np.random.default_rng(7 if style == "locs" else 11)
            L = 0.30 if female else 0.22
            for k in range(n):
                phi = np.radians(70 + 220 * (k + 0.5) / n)
                d = np.array([np.sin(phi), 0, np.cos(phi)])
                y0 = e[1] + 0.03 - 0.06 * S01(110, 180, np.degrees(abs((phi + np.pi) % (2 * np.pi) - np.pi)))
                start = np.array([d[0] * 0.095, y0, lm.zc + d[2] * 0.095])
                path = []
                for j in range(10):
                    t = j / 9
                    p = start + np.array([d[0] * 0.02 * t, -L * t * (0.85 + 0.3 * rng.random()), d[2] * 0.02 * t])
                    path.append(p)
                path = push_out(np.array(path), coll, 0.02)
                parts.append(tube(path, 0.0075 if style == "locs" else 0.006, 6, 0.75))
    V, T = merge(parts)
    hanging = np.zeros(len(V), bool)
    hanging[scalp_n[0]:] = True
    return V, T, hanging


def hair_uv(V, head, hanging=None):
    """Strand-texture UVs: u round the head, v down from the crown (the shader flows strands
    away from the crown radially anyway). Hanging parts (curtains, braids, tails) get u + 8:
    the runtime reads that as "never thin out at the silhouette" (the texture repeats)."""
    lm = head.lm
    th = np.arctan2(V[:, 0], V[:, 2] - lm.zc)
    u = (th / (2 * np.pi) + 0.5) * 4
    v = (lm.top[1] - V[:, 1]) * 6
    if hanging is not None:
        u = u + 8 * hanging
    return np.stack([u, v], 1)


# ---------------------------------------------------------------- beards


def beard_field(head, P, style, female):
    lm = head.lm
    e = lm.eye_mid
    a = np.degrees(np.abs(np.arctan2(P[:, 0], P[:, 2] - lm.zc)))
    key_a2 = np.array([0, 10, 25, 45, 65, 80, 92])
    key_c = np.array([-0.052, -0.050, -0.046, -0.040, -0.025, -0.005, 0.004])
    cl = e[1] + np.interp(a, key_a2, key_c)
    below_cheek = cl - P[:, 1]
    side = 96 - a
    neck_lo = lm.chin[1] - 0.04
    above_neck = P[:, 1] - neck_lo
    lip = lm.lip_raw / max(lm.lip_raw.max(), 1e-9)
    not_lip = 0.16 - lip
    s = np.minimum.reduce([below_cheek, side * 0.002, above_neck, not_lip * 0.1])
    m = P - lm.mouth
    if style == "goatee":
        s = np.minimum(s, 0.026 - np.abs(m[:, 0]) - np.maximum(0, m[:, 1] - 0.0) * 0.4)
        s = np.minimum(s, P[:, 1] - (lm.chin[1] - 0.012))
    elif style == "moustache":
        s = np.minimum(s, np.minimum(lm.mouth_w + 0.006 - np.abs(m[:, 0]), m[:, 1] - 0.002))
    return s


def beard_piece(head, style, female):
    P = head.fr.P1
    s = beard_field(head, P, style, female)
    # keep only the outer face skin (not the mouth interior)
    kinds = head.vertex_kinds()
    s = np.where(kinds > 0, -1.0, s)
    return G.clip(skin_tris(head), s, n_src=len(P))


def beard_shell(head, pc, style):
    P = head.fr.P1
    N = head.N_full
    Pp = pc.eval(P)
    lm = head.lm
    chin = S01(lm.mouth[1] - 0.01, lm.chin[1] - 0.01, Pp[:, 1])
    if style == "short":
        t = 0.0018 + 0.0018 * chin
    elif style == "full":
        t = 0.005 + 0.011 * chin
    elif style == "goatee":
        t = 0.0035 + 0.006 * chin
    else:
        t = 0.0035
    S = G.shell(pc, P, N, t, relax=4, min_gap=t * 0.7)
    return S


# ---------------------------------------------------------------- lashes


def lashes(head, female):
    """Upper lash strips along the lid margins: (V, T, UV, src blend piece rows)."""
    lm = head.lm
    P = head.fr.P1
    hv = lm.head_verts
    q = P[hv]
    out_V, out_T, out_uv, out_src = [], [], [], []
    for s, sx in (("L", -1.0), ("R", 1.0)):
        c = lm.eye[s]
        d = np.linalg.norm(q - c, axis=1) - lm.eye_r
        rim = (np.abs(d) < 0.0016) & (q[:, 2] > c[2] + 0.3 * lm.eye_r) & (q[:, 1] > c[1] - 0.0005)
        idx = hv[rim]
        if len(idx) < 4:
            continue
        # one point per 1.6 mm of width: the most forward
        bins = {}
        for v in idx:
            b = int(round((P[v][0] - c[0]) / 0.0016))
            if b not in bins or P[v][2] > P[bins[b]][2]:
                bins[b] = v
        keys = sorted(bins)
        if sx < 0:
            keys = keys[::-1]          # inner (towards the nose) first
        base = len(out_V)
        cnt = len(keys)
        for k, b in enumerate(keys):
            v = bins[b]
            root = P[v]
            t = k / max(cnt - 1, 1)
            L = (0.0058 + 0.0042 * np.sin(np.clip(t * 1.15, 0, 1) * np.pi * 0.85)) * (1.2 if female else 1.0)
            outward = np.array([sx * (0.05 + 0.5 * t * t), 0, 0])
            d1 = np.array([0, 0.35, 1.0]) + outward
            d1 /= np.linalg.norm(d1)
            d2 = np.array([0, 1.1, 0.6]) + outward
            d2 /= np.linalg.norm(d2)
            p0 = root + np.array([0, -0.0003, 0.0006])
            p1 = p0 + d1 * L * 0.55
            p2 = p1 + d2 * L * 0.45
            for p, vv in ((p0, 0.0), (p1, 0.55), (p2, 1.0)):
                out_V.append(p); out_uv.append([t * 3, vv]); out_src.append(v)
            if k > 0:
                a = base + (k - 1) * 3
                bb = base + k * 3
                out_T += [[a, bb, bb + 1], [a, bb + 1, a + 1], [a + 1, bb + 1, bb + 2], [a + 1, bb + 2, a + 2]]
    V = np.array(out_V)
    T = np.array(out_T)
    # facing: front/up
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    if np.mean(fn[:, 2] + fn[:, 1]) < 0:
        T = T[:, ::-1]
    return V, T, np.array(out_uv), np.array(out_src)


# ---------------------------------------------------------------- eyeball


def eyeball(r=0.0118, iris_scale=1.0, seg=18, rings=10):
    """Eyeball centred at the origin looking down +z; UV: polar, 0.5 at the pupil, the
    texture's angle scale (120 degrees per half texture) times iris_scale."""
    V, UV = [], []
    for i in range(rings + 1):
        th = np.pi * i / rings
        for j in range(seg):
            ph = 2 * np.pi * j / seg
            d = np.array([np.sin(th) * np.cos(ph), np.sin(th) * np.sin(ph), np.cos(th)])
            V.append(d * r)
            ang = np.degrees(th) * iris_scale
            rr = min(ang / 120.0, 0.5)
            UV.append([0.5 + np.cos(ph) * rr, 0.5 + np.sin(ph) * rr])
    T = []
    for i in range(rings):
        for j in range(seg):
            a = i * seg + j
            b = i * seg + (j + 1) % seg
            T.append([a, a + seg, b]); T.append([b, a + seg, b + seg])
    V, T = np.array(V), np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    if np.mean(np.einsum("ij,ij->i", fn, V[T].mean(1))) < 0:
        T = T[:, ::-1]
    N = V / np.linalg.norm(V, axis=1, keepdims=True)
    return V, N, np.array(UV), T


# ---------------------------------------------------------------- hats and glasses


def beanie(head, female):
    P = head.fr.P1
    lm = head.lm
    e = lm.eye_mid
    s = np.minimum(P[:, 1] - (e[1] + 0.028 - 0.03 * S01(lm.zc + 0.02, lm.zc - 0.08, P[:, 2])), ear_free(head, P) + 0.1)
    pc = G.clip(skin_tris(head), s, n_src=len(P))
    Pp = pc.eval(P)
    t = 0.016 + 0.012 * S01(e[1] + 0.06, lm.top[1], Pp[:, 1])
    S = G.shell(pc, P, head.N_full, t, relax=10)
    S2, T2, _ = G.add_hems(S, pc.T, O.vertex_normals(S, pc.T, len(S)), depth=0.03, thick=0.006)
    return S2, T2


def cap(head, female):
    P = head.fr.P1
    lm = head.lm
    e = lm.eye_mid
    s = P[:, 1] - (e[1] + 0.045 - 0.02 * S01(lm.zc + 0.02, lm.zc - 0.08, P[:, 2]))
    s = np.minimum(s, ear_free(head, P) + 0.1)
    pc = G.clip(skin_tris(head), s, n_src=len(P))
    S = G.shell(pc, P, head.N_full, 0.014, relax=10)
    S, T, _ = G.add_hems(S, pc.T, O.vertex_normals(S, pc.T, len(S)), depth=0.03, thick=0.004)
    # brim: grown forward out of the cap's own front edge, curving down at the sides
    bv, be = O.boundary_vertices(pc.T)
    Sb = pc.eval(P)[bv]
    Sb = S[bv]
    ang = np.degrees(np.arctan2(Sb[:, 0], Sb[:, 2] - lm.zc))
    front = np.abs(ang) < 72
    idx = bv[front][np.argsort(ang[front])]
    edge = S[idx]
    a_ = np.radians(np.degrees(np.arctan2(edge[:, 0], edge[:, 2] - lm.zc)))
    L = 0.075 * np.cos(np.clip(a_ * 1.15, -1.5, 1.5)) ** 0.7
    fwd = np.stack([np.sin(a_) * 0.35, np.zeros_like(a_), np.ones_like(a_)], 1)
    fwd /= np.linalg.norm(fwd, axis=1, keepdims=True)
    rows = []
    for t in np.linspace(0, 1, 4):
        p = edge + fwd * (L * t)[:, None] + np.array([0, -0.004, 0]) * t - np.array([0, 1, 0]) * (0.012 * t * t * np.abs(np.sin(a_)))[:, None]
        rows.append(p)
    Vb = np.concatenate(rows)
    m = len(edge)
    Tb = []
    for r in range(3):
        for k in range(m - 1):
            a0 = r * m + k
            Tb += [[a0, a0 + 1, a0 + m], [a0 + 1, a0 + m + 1, a0 + m]]
    Tb = np.array(Tb)
    fn = np.cross(Vb[Tb[:, 1]] - Vb[Tb[:, 0]], Vb[Tb[:, 2]] - Vb[Tb[:, 0]])
    if fn[:, 1].mean() < 0:
        Tb = Tb[:, ::-1]
    n = len(Vb)
    Vb2 = Vb - np.array([0, 0.006, 0])
    brim = (np.concatenate([Vb, Vb2]), np.concatenate([Tb, Tb[:, ::-1] + n]))
    return merge([(S, T), brim])


def brimmed(head, female, wide):
    """Round 5: a bucket hat (wide=False: soft crown, short brim sloping down all round) or a
    wide-brimmed sun hat (wide=True: taller crown, broad gently drooping brim)."""
    P = head.fr.P1
    lm = head.lm
    e = lm.eye_mid
    cut = e[1] + (0.05 if not wide else 0.048) - 0.024 * S01(lm.zc + 0.02, lm.zc - 0.08, P[:, 2])
    s = np.minimum(P[:, 1] - cut, ear_free(head, P) + 0.1)
    pc = G.clip(skin_tris(head), s, n_src=len(P))
    Pp = pc.eval(P)
    t = 0.012 + (0.02 if wide else 0.008) * S01(e[1] + 0.06, lm.top[1], Pp[:, 1])
    S = G.shell(pc, P, head.N_full, t, relax=12)
    T = pc.T
    bv, be = O.boundary_vertices(T)
    ang = np.degrees(np.arctan2(S[bv][:, 0], S[bv][:, 2] - lm.zc))
    order = np.argsort(ang)
    ring = S[bv][order]
    # resample the rim evenly round the head (closed loop)
    k = 48
    th = np.radians(np.linspace(-180, 180, k, endpoint=False))
    angs = np.radians(ang[order])
    rim = np.stack([np.interp(th, angs, ring[:, i], period=2 * np.pi) for i in range(3)], 1)
    c = np.array([0.0, rim[:, 1].mean(), lm.zc])
    out = rim - c
    out[:, 1] = 0
    out /= np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-9)
    L = 0.095 if wide else 0.045
    drop = (0.012 if wide else 0.022)
    rows = []
    nr = 5
    for r in range(nr):
        f = r / (nr - 1)
        rows.append(rim + out * (L * f) - np.array([0, 1.0, 0]) * (drop * f ** (1.6 if wide else 1.0)))
    Vb = np.concatenate(rows)
    Tb = []
    for r in range(nr - 1):
        for i in range(k):
            a0 = r * k + i
            a1 = r * k + (i + 1) % k
            Tb += [[a0, a1, a0 + k], [a1, a1 + k, a0 + k]]
    Tb = np.array(Tb)
    fn = np.cross(Vb[Tb[:, 1]] - Vb[Tb[:, 0]], Vb[Tb[:, 2]] - Vb[Tb[:, 0]])
    if fn[:, 1].mean() < 0:
        Tb = Tb[:, ::-1]
    n = len(Vb)
    Vb2 = Vb - np.array([0, 0.004, 0])
    brim = (np.concatenate([Vb, Vb2]), np.concatenate([Tb, Tb[:, ::-1] + n]))
    # brim edge: a short band closing the two layers
    e0 = (nr - 1) * k
    band = []
    for i in range(k):
        a0, a1 = e0 + i, e0 + (i + 1) % k
        band += [[a0, a1 + n, a1], [a0, a0 + n, a1 + n]]
    band = np.array(band)
    Vbb, Tbb = brim
    fn = np.cross(Vbb[band[:, 1]] - Vbb[band[:, 0]], Vbb[band[:, 2]] - Vbb[band[:, 0]])
    if np.mean(np.einsum("ij,ij->i", fn, out[np.arange(len(band)) % k])) < 0:
        band = band[:, ::-1]
    brim = (Vbb, np.concatenate([Tbb, band]))
    return merge([(S, T), brim])


def glasses(head, sun):
    lm = head.lm
    parts = []
    lens = []
    for s, sx in (("L", -1.0), ("R", 1.0)):
        c = lm.eye[s]
        cz = lm.eye_front[s][2] + 0.013
        ring = []
        for k in range(24):
            a = 2 * np.pi * k / 24
            # soft rectangle
            x = np.sign(np.cos(a)) * abs(np.cos(a)) ** 0.7 * 0.025
            y = np.sign(np.sin(a)) * abs(np.sin(a)) ** 0.7 * 0.017
            ring.append([c[0] + x, c[1] + y - 0.001, cz - 0.004 * (x * sx > 0) * abs(x) / 0.025])
        ring = np.array(ring)
        V, T = tube(np.concatenate([ring, ring[:1]]), 0.0022, 6, 1.0)
        parts.append((V, T))
        if sun:
            ctr = ring.mean(0)
            Vl = np.concatenate([[ctr], ring])
            Tl = np.array([[0, k + 1, (k + 1) % 24 + 1] for k in range(24)])
            fn = np.cross(Vl[Tl[:, 1]] - Vl[Tl[:, 0]], Vl[Tl[:, 2]] - Vl[Tl[:, 0]])
            if fn[:, 2].mean() < 0:
                Tl = Tl[:, ::-1]
            lens.append((Vl, Tl))
        # temple arm to the ear
        ear = lm.lobe[s] + np.array([0, 0.035, 0.0])
        start = np.array([c[0] + sx * 0.026, c[1] + 0.006, cz - 0.004])
        path = [start + (ear + np.array([sx * 0.004, 0, -0.01]) - start) * t for t in np.linspace(0, 1, 8)]
        path = np.array(path)
        path[:, 0] = np.where(np.abs(path[:, 0]) < 0.075, sx * np.maximum(np.abs(path[:, 0]), 0.075 * S01(0, 0.3, np.linspace(0, 1, 8)) + np.abs(start[0]) * (1 - S01(0, 0.3, np.linspace(0, 1, 8)))), path[:, 0])
        parts.append(tube(path, 0.0016, 5, 1.0))
    # bridge
    bl = lm.eye["L"] + np.array([0.026, 0.006, 0])
    br = lm.eye["R"] + np.array([-0.026, 0.006, 0])
    cz = lm.eye_front["L"][2] + 0.013
    path = [np.array([bl[0] + (br[0] - bl[0]) * t, bl[1] + 0.004 * np.sin(np.pi * t), cz + 0.002]) for t in np.linspace(0, 1, 6)]
    parts.append(tube(np.array(path), 0.0018, 5, 1.0))
    frame = merge(parts)
    return frame, (merge(lens) if lens else None)
