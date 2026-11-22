"""
Strand-card hair, beards and brows (round 5), and real strand geometry for braids, locs and
cornrows. Our own code; only the CC0 head surface is used.

Hair cards are grown, not scattered: roots are sampled over the scalp (blue-noise, area
weighted), every root grows a strand through a per-style flow field (away from the crown, swept
back from the hairline, combed towards a tie, coiled outwards) with gravity, and the strand is
kept outside the head and body at its layer's offset (inner layers hug the scalp, outer layers
give the volume). Strands are pulled towards guide strands near their tips (clumping), then each
strand becomes a ribbon (a card) lying in the hair surface, widest at the root and tapering.

Card UVs: u = 16 + layer + clump column (one of four strand clumps of the card texture, 0.25
wide), v root (0) -> tip (1). The runtime reads u >= 15.5 as "card" and floor(u) - 16 as the
layer (inner layers are darker and more opaque). The strand direction is the mesh's v
direction (tangent frame from the UVs).

Beard and brow cards are short cards rooted on face vertices; every card vertex carries the
source vertex it grows from, so the cards take the head's skin weights and its expression and
identity blend shapes (they follow the jaw, the brow raise and every face shape).
"""
import numpy as np
from scipy.spatial import cKDTree

import body as B
import hair as HR
import meshops as O

S01 = B.smooth01


def _norm(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


# ---------------------------------------------------------------- surfaces and colliders


class Surface:
    """Triangles over points with area-weighted, blue-noise-ish sampling."""

    def __init__(self, P, T, N=None):
        self.P, self.T = np.asarray(P, float), np.asarray(T, np.int64)
        self.N = N if N is not None else O.vertex_normals(self.P, self.T, len(self.P))
        a = self.P[self.T]
        self.area = np.linalg.norm(np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]), axis=1) * 0.5
        self.cum = np.cumsum(self.area)

    def sample(self, n, rng, min_d=None, weight=None, oversample=4):
        """n points (fewer if min_d rejects): positions, normals, (tri, barycentrics)."""
        m = n * oversample
        r = rng.random(m) * self.cum[-1]
        t = np.searchsorted(self.cum, r)
        t = np.minimum(t, len(self.T) - 1)
        u, v = rng.random(m), rng.random(m)
        flip = u + v > 1
        u[flip], v[flip] = 1 - u[flip], 1 - v[flip]
        w = np.stack([1 - u - v, u, v], 1)
        tri = self.T[t]
        p = np.einsum("ij,ijk->ik", w, self.P[tri])
        nn = _norm(np.einsum("ij,ijk->ik", w, self.N[tri]))
        keep = np.ones(m, bool)
        if weight is not None:
            keep &= rng.random(m) < np.clip(weight(p), 0, 1)
        idx = np.where(keep)[0]
        if min_d:
            # dart throwing on a grid (blue noise): keep a point if none closer than min_d
            cell = min_d / np.sqrt(3)
            grid = {}
            out = []
            for i in idx:
                k = tuple(np.floor(p[i] / cell).astype(int))
                ok = True
                for dx in (-2, -1, 0, 1, 2):
                    for dy in (-2, -1, 0, 1, 2):
                        for dz in (-2, -1, 0, 1, 2):
                            j = grid.get((k[0] + dx, k[1] + dy, k[2] + dz))
                            if j is not None and np.sum((p[j] - p[i]) ** 2) < min_d * min_d:
                                ok = False
                                break
                        if not ok:
                            break
                    if not ok:
                        break
                if ok:
                    grid[k] = i
                    out.append(i)
                    if len(out) >= n:
                        break
            idx = np.array(out, np.int64)
        else:
            idx = idx[:n]
        return p[idx], nn[idx], tri[idx], w[idx]


class Collider:
    """Nearest-point offset test against a surface (points + outward normals)."""

    def __init__(self, P, N, reach=0.05):
        self.P, self.N = P, _norm(N)
        self.tree = cKDTree(P)
        self.reach = reach

    def push(self, Q, offset, max_offset=None):
        d, i = self.tree.query(Q)
        p, n = self.P[i], self.N[i]
        h = np.einsum("ij,ij->i", Q - p, n)
        off = np.broadcast_to(offset, (len(Q),))
        push = np.maximum(off - h, 0) * (d < self.reach)
        if max_offset is not None:
            # a bounded volume: strands that stray out are pulled back to the layer's outer limit
            push -= np.maximum(h - max_offset, 0) * (d < self.reach * 0.6)
        return Q + n * push[:, None], n

    def normal_at(self, Q):
        _, i = self.tree.query(Q)
        return self.N[i]


def head_collider(head):
    P = head.fr.P1
    hv = head.lm.head_verts
    return Collider(P[hv], head.N_full[hv], reach=0.06)


def body_collider(head):
    fr = head.fr
    hv = np.unique(fr.T[~fr.head_tri])
    N = O.vertex_normals(fr.P1, fr.T, len(fr.P1))
    hv = hv[fr.P1[hv][:, 1] > 1.0]
    return Collider(fr.P1[hv], N[hv], reach=0.06)


# ---------------------------------------------------------------- strand growth


def grow(roots, nrm, dir0, length, nseg, flow, gravity, cols, offset, face_keep=None, stiff=0.6, curl=None, rng=None, max_extra=None):
    """Grows strands (all at once). Returns points (n, nseg+1, 3).
    flow(p, n, t) -> preferred direction; gravity: per-strand strength; cols: [(collider, offset(t))]."""
    n = len(roots)
    pts = np.zeros((n, nseg + 1, 3))
    pts[:, 0] = roots
    p = roots + nrm * 0.0008
    d = _norm(dir0)
    seg = length / nseg
    for s in range(nseg):
        t = (s + 1) / nseg
        want = flow(p, d, t)
        d = _norm(d * stiff + want * (1 - stiff) + np.array([0, -1.0, 0]) * gravity[:, None] * t)
        if curl is not None:
            d = _norm(d + curl(p, d, t, s))
        q = p + d * seg[:, None]
        for k, (col, off) in enumerate(cols):
            o = off(t) if callable(off) else off
            q, _ = col.push(q, o, (o + max_extra) if (k == 0 and max_extra is not None) else None)
        if face_keep is not None:
            q = face_keep(q)
        d = _norm(q - p)
        p = q
        pts[:, s + 1] = p
    return pts


def clump(pts, guides, strength, rng):
    """Pulls strands towards their nearest guide strand near the tips."""
    if len(guides) == 0:
        return pts
    tr = cKDTree(guides[:, 0])
    _, gi = tr.query(pts[:, 0])
    G = guides[gi]
    ns = pts.shape[1]
    t = np.linspace(0, 1, ns)[None, :, None]
    rel0 = (pts[:, :1] - G[:, :1])
    target = G + rel0 * (1 - 0.85 * t)
    k = (strength[:, None, None] if np.ndim(strength) else strength) * t ** 0.8
    return pts * (1 - k) + target * k


def ribbons(strands, width, out_fn, layer, rng, cols=4, taper=0.55, twist=0.0, v_end=1.0):
    """Strands (n, s+1, 3) -> card mesh (V, N, UV, T). out_fn(points) gives the outward normals.
    v_end: how far along the strand texture the card's tip reaches (its v runs root 0 -> v_end; the shader's
    root-to-tip colour follows v, so short cards among long hair use only the root part - round 7)."""
    n, ns, _ = strands.shape
    V = np.zeros((n, ns, 2, 3))
    Nn = np.zeros((n, ns, 2, 3))
    UV = np.zeros((n, ns, 2, 2))
    flat = strands.reshape(-1, 3)
    out = _norm(out_fn(flat)).reshape(n, ns, 3)
    tang = np.zeros_like(strands)
    tang[:, 1:-1] = strands[:, 2:] - strands[:, :-2]
    tang[:, 0] = strands[:, 1] - strands[:, 0]
    tang[:, -1] = strands[:, -1] - strands[:, -2]
    tang = _norm(tang)
    side = _norm(np.cross(tang, out))
    if twist:
        a = (rng.random(n) - 0.5)[:, None, None] * twist * np.linspace(0, 1, ns)[None, :, None]
        side = _norm(side * np.cos(a) + out * np.sin(a))
    nrm = _norm(np.cross(side, tang))
    flip = np.einsum("ijk,ijk->ij", nrm, out) < 0
    nrm[flip] *= -1
    t = np.linspace(0, 1, ns)
    w = width[:, None] * (1 - taper * t[None, :] ** 1.2)
    col = rng.integers(0, cols, n)
    lay = layer if np.ndim(layer) else np.full(n, layer)
    for k, sgn in enumerate((-0.5, 0.5)):
        V[:, :, k] = strands + side * (w * sgn)[:, :, None]
        Nn[:, :, k] = nrm
        UV[:, :, k, 0] = 16 + lay[:, None] + (col[:, None] + (0.02 if k == 0 else 0.98)) * 0.25
        UV[:, :, k, 1] = t[None, :] * v_end
    base = (np.arange(n) * ns * 2)[:, None] + np.arange(ns - 1)[None, :] * 2
    a = base.ravel()
    # clockwise front faces (Unity) seen from the outside
    T = np.concatenate([np.stack([a, a + 2, a + 1], 1), np.stack([a + 1, a + 2, a + 3], 1)])
    Vf = V.reshape(-1, 3)
    fn = np.cross(Vf[T[:, 1]] - Vf[T[:, 0]], Vf[T[:, 2]] - Vf[T[:, 0]])
    if np.mean(np.einsum("ij,ij->i", fn, Nn.reshape(-1, 3)[T[:, 0]])) < 0:
        T = T[:, ::-1]
    return Vf, Nn.reshape(-1, 3), UV.reshape(-1, 2), T


def merge(parts):
    Vs, Ns, Us, Ts, k = [], [], [], [], 0
    for V, N, U, T in parts:
        Vs.append(V); Ns.append(N); Us.append(U); Ts.append(T + k)
        k += len(V)
    if not Vs:
        return np.zeros((0, 3)), np.zeros((0, 3)), np.zeros((0, 2)), np.zeros((0, 3), np.int64)
    return np.concatenate(Vs), np.concatenate(Ns), np.concatenate(Us), np.concatenate(Ts)


# ---------------------------------------------------------------- hair styles


def _flows(head):
    lm = head.lm
    e = lm.eye_mid
    crown = lm.crown.copy()
    hc = head_collider(head)

    def tangent(p, v):
        n = hc.normal_at(p)
        v = v - n * np.einsum("ij,ij->i", v, n)[:, None]
        return _norm(v), n

    def radial(p, d, t):
        v, _ = tangent(p, p - crown)
        return v

    def swept_back(part_x=0.022):
        """Away from the crown, but the front is combed back and to the side of a side part."""
        def f(p, d, t):
            v = p - crown
            front = S01(lm.zc - 0.01, lm.zc + 0.06, p[:, 2])
            side = np.where(p[:, 0] > part_x, 1.0, -1.0)
            v = v * (1 - front[:, None]) + (np.stack([side * 0.9, -0.1 * np.ones(len(p)), -0.55 * np.ones(len(p))], 1)) * front[:, None] * 0.12
            v, _ = tangent(p, v)
            return v
        return f

    def forward_top(p, d, t):
        """Crop: the top is brushed forward and to one side, the sides and back down."""
        up = S01(e[1] + 0.045, lm.top[1] - 0.015, p[:, 1])
        v = (p - crown) * (1 - up[:, None]) + np.array([0.35, -0.05, 1.0]) * up[:, None] * 0.1
        v, _ = tangent(p, v)
        return v

    def towards(point):
        def f(p, d, t):
            v, _ = tangent(p, point - p)
            return v
        return f

    def outward(p, d, t):
        return hc.normal_at(p)

    def keep_face(q):
        # never hang in front of the face: points ahead of the ears and below the hairline go
        # round the face sideways
        front = (q[:, 2] > lm.zc + 0.035) & (q[:, 1] < e[1] + 0.05)
        wx = 0.074
        inside = front & (np.abs(q[:, 0]) < wx)
        q = q.copy()
        q[inside, 0] = np.sign(q[inside, 0] + 1e-6) * wx
        # at the sides, below the temples, hair goes behind the ears (not down the cheeks)
        zl = lm.zc + 0.012 + 0.03 * S01(e[1] - 0.0, e[1] + 0.045, q[:, 1])
        cheek = (q[:, 1] < e[1] + 0.045) & (np.abs(q[:, 0]) > 0.035) & (q[:, 2] > zl)
        q[cheek, 2] = zl[cheek]
        return q

    return dict(radial=radial, swept=swept_back(), forward=forward_top, towards=towards, outward=outward,
                keep_face=keep_face, tangent=tangent, hc=hc)


def _scalp_surface(head, female, drop=0.0):
    pc = HR.scalp_piece(head, female, drop)
    Pp = pc.eval(head.fr.P1)
    return Surface(Pp, pc.T)


def _layer_cards(head, female, rng, style, F, hc, bc, layer, count, min_d, length, width, nseg, flow,
                 gravity, off, keep=True, weight=None, clump_k=0.6, lift=0.35, root_surface=None, curl=None, stiff=0.6, twist=0.0, max_extra=0.007,
                 cap=None, v_end=1.0):
    S = root_surface if root_surface is not None else _scalp_surface(head, female)
    p, n, _, _ = S.sample(count, rng, min_d=min_d, weight=weight)
    m = len(p)
    if m == 0:
        return None
    L = length(p) if callable(length) else rng.uniform(length[0], length[1], m)
    L = np.asarray(L) * (0.85 + 0.3 * rng.random(m))
    d0 = flow(p, np.zeros_like(p), 0.0)
    d0 = _norm(d0 + n * lift)
    g = gravity(p) if callable(gravity) else np.full(m, gravity)
    cols = [(hc, off)]
    if bc is not None:
        cols.append((bc, 0.012))
    pts = grow(p, n, d0, L, nseg, flow, g, cols, off, F["keep_face"] if keep else None, stiff=stiff, curl=curl, rng=rng, max_extra=max_extra)
    if clump_k > 0 and m > 8:
        gi = rng.choice(m, max(4, m // 9), replace=False)
        pts = clump(pts, pts[gi], np.full(m, clump_k) * (0.6 + 0.4 * rng.random(m)), rng)
        flat = pts.reshape(-1, 3)
        flat, _ = hc.push(flat, np.repeat(np.linspace(0.0015, 1, nseg + 1)[None, :] * 0, m, 0).ravel() + (off(0.5) if callable(off) else off) * 0.7)
        if keep:
            flat = F["keep_face"](flat)
        pts = flat.reshape(pts.shape)
        pts[:, 0] = p
    # strays: strands that left the hair volume (rising off the crown) are dropped
    if keep and root_surface is None:
        dd, _ = hc.tree.query(pts.reshape(-1, 3))
        far = dd.reshape(len(pts), -1).max(1) > (off(1.0) if callable(off) else off) + 0.03
        near_body = pts[:, :, 1].min(1) < head.lm.chin[1]          # long hair falling past the jaw is fine
        ok = ~(far & ~near_body)
        pts, p = pts[ok], p[ok]
        m = len(p)
    if cap is not None and m:
        # round 6: no strand stands proud of the hair volume (stray strands above long hair): points higher above
        # the scalp than cap(point) are pulled back down along the scalp normal
        flat = pts.reshape(-1, 3)
        d_, i_ = hc.tree.query(flat)
        nrm_ = hc.N[i_]
        h_ = np.einsum("ij,ij->i", flat - hc.P[i_], nrm_)
        lim = cap(flat)
        over = np.maximum(h_ - lim, 0) * (d_ < hc.reach)
        flat = flat - nrm_ * over[:, None]
        pts = flat.reshape(pts.shape)
    w = width(p) if callable(width) else rng.uniform(width[0], width[1], m)
    return ribbons(pts, w, lambda q: hc.normal_at(q) * 0.7 + _norm(q - head.lm.crown + np.array([0, 0.06, 0])) * 0.3, layer, rng, twist=twist,
                   v_end=v_end)


def style_cards(head, style, female, rng=None):
    """Strand cards for a hair style (character space). Returns (V, N, UV, T)."""
    # round 6: a stable seed (Python's str hash changes per process, so heads were not reproducible)
    import zlib
    rng = rng or np.random.default_rng(zlib.crc32(style.encode()) % (2 ** 31) + (7 if female else 0))
    lm = head.lm
    e = lm.eye_mid
    F = _flows(head)
    hc = F["hc"]
    bc = body_collider(head)
    up = lambda p: S01(e[1] + 0.02, lm.top[1] - 0.01, p[:, 1])
    parts = []

    def add(r):
        if r is not None:
            parts.append(r)

    def scalp_off(base):
        return lambda t: base

    if style == "buzz":
        for lay, (cnt, md, L, off) in enumerate([(1500, 0.0026, (0.004, 0.007), 0.0016), (800, 0.0036, (0.005, 0.008), 0.0026)]):
            add(_layer_cards(head, female, rng, style, F, hc, None, lay, cnt, md, L, (0.0045, 0.0065), 1, F["radial"], 0.0,
                             scalp_off(off), clump_k=0, lift=0.5))
    elif style == "fade":
        # skin fade: density and length fall away down the sides and back
        dens = lambda p: 0.08 + 0.92 * S01(e[1] + 0.03, e[1] + 0.075, p[:, 1])
        length = lambda p: 0.003 + 0.016 * S01(e[1] + 0.05, lm.top[1] - 0.02, p[:, 1]) ** 1.3
        for lay, (cnt, md, off) in enumerate([(1100, 0.003, 0.002), (600, 0.0042, 0.0045)]):
            add(_layer_cards(head, female, rng, style, F, hc, None, lay, cnt, md, length, (0.005, 0.0075), 2, F["forward"], 0.02,
                             lambda t, o=off: o + 0.004 * t, weight=dens, clump_k=0.25, lift=0.5))
    elif style == "crop" and female:
        # round 6: a textured pixie (no bowl): tapered, tight sides and nape, a soft hairline (sparser, shorter
        # strands round the edge), length and lift on top, and a fringe swept across the forehead to one side
        hl = lambda p: HR.hairline_field(head, p, True)
        edge = lambda p: S01(0.0, 0.022, hl(p))                      # 0 at the hairline .. 1 inside
        front = lambda p: S01(lm.zc + 0.02, lm.zc + 0.085, p[:, 2])
        def length(p):
            return (0.010 + 0.030 * up(p) ** 1.1 + 0.032 * up(p) * front(p)) * (0.45 + 0.55 * edge(p))
        def swept(p, d, t):
            # from the crown outward, but the top and front sweep forward and across to +x (a side part at -x)
            v = p - lm.crown
            topf = up(p)
            sweep = np.array([0.85, 0.0, 0.55])
            v = v * (1 - topf[:, None] * 0.8) + sweep[None, :] * topf[:, None] * 0.12
            v, _ = F["tangent"](p, v)
            return v
        dens = lambda p: 0.35 + 0.65 * edge(p)
        for lay, (cnt, md, off) in enumerate([(1100, 0.0034, 0.0025), (750, 0.0045, 0.006), (420, 0.0062, 0.0105)]):
            add(_layer_cards(head, female, rng, style, F, hc, None, lay, cnt, md, length, (0.006, 0.011), 3, swept, 0.12,
                             lambda t, o=off: o + 0.005 * t, weight=dens, clump_k=0.55, lift=0.5, stiff=0.55,
                             cap=lambda q: 0.004 + 0.024 * S01(e[1] + 0.03, lm.top[1] - 0.02, q[:, 1])))
    elif style == "crop":
        hl = lambda p: HR.hairline_field(head, p, False)
        edge = lambda p: S01(0.0, 0.018, hl(p))
        length = lambda p: (0.008 + 0.032 * up(p) ** 1.2) * (0.5 + 0.5 * edge(p))
        for lay, (cnt, md, off) in enumerate([(900, 0.0038, 0.003), (600, 0.005, 0.007), (300, 0.007, 0.011)]):
            add(_layer_cards(head, female, rng, style, F, hc, None, lay, cnt, md, length, (0.007, 0.012), 2, F["forward"], 0.08,
                             lambda t, o=off: o + 0.004 * t, weight=lambda p: 0.4 + 0.6 * edge(p), clump_k=0.45, lift=0.45))
    elif style == "afro":
        # round 6: real curl volume - coiled cards rooted through the whole volume (inner layers sunk into it,
        # outer coils springing past the shell, a few loose ones beyond), not a soft shell with fuzz at the edge
        Vh, Th, _ = HR.hair_style(head, style, female, HR.body_collider(head.fr))
        shell = Surface(Vh, Th)
        add(_coils(head, shell, rng, [
            # (count, min spacing, sink below the shell surface, length range, coil radius, turns, width, layer)
            (800, 0.0070, 0.016, (0.018, 0.028), 0.0045, 1.5, (0.014, 0.020), 0),
            (750, 0.0075, 0.008, (0.022, 0.034), 0.0052, 1.8, (0.014, 0.020), 1),
            (620, 0.0085, 0.000, (0.024, 0.038), 0.0058, 2.0, (0.013, 0.019), 2),
            (160, 0.0140, -0.004, (0.026, 0.042), 0.0065, 2.2, (0.010, 0.014), 2),
        ]))
    elif style in ("curlytop", "afro"):
        # coils: short cards standing out of the volume at several depths, curling
        Vh, Th, _ = HR.hair_style(head, style, female, HR.body_collider(head.fr))
        shell = Surface(Vh, Th)
        top = (lambda p: S01(e[1] + 0.04, e[1] + 0.07, p[:, 1])) if style == "curlytop" else None
        curl = lambda p, d, t, s: np.cross(d, F["hc"].normal_at(p)) * 1.1 * (1 if s % 2 else -1) - F["hc"].normal_at(p) * 0.4
        for lay, (cnt, md, L) in enumerate([(1000, 0.005, (0.008, 0.013)), (800, 0.006, (0.009, 0.015)), (450, 0.008, (0.010, 0.017))]):
            r = _layer_cards(head, female, rng, style, F, hc, None, lay, cnt, md, L, (0.010, 0.016), 2,
                             lambda p, d, t: _norm(F["outward"](p, d, t) * 0.45 + F["radial"](p, d, t)), 0.0,
                             lambda t: 0.0, keep=False, weight=top, clump_k=0.0, lift=0.4, root_surface=shell, curl=curl, stiff=0.5, twist=1.4)
            if r is not None:
                V, N, U, T = r
                # sink the inner layers into the volume
                V = V - N * (0.010 - 0.004 * lay)
                add((V, N, U, T))
    elif style == "cornrows":
        # flyaways along the rows only (the rows are real geometry in the shell)
        add(_layer_cards(head, female, rng, style, F, hc, None, 2, 500, 0.004, (0.004, 0.009), (0.004, 0.006), 1, F["radial"], 0.0,
                         scalp_off(0.008), clump_k=0, lift=0.6))
    elif style in ("ponytail", "bun"):
        tie = np.array([0.0, lm.top[1] - (0.065 if style == "ponytail" else 0.03), lm.zc - 0.088])
        for lay, (cnt, md, off) in enumerate([(800, 0.0045, 0.004), (400, 0.0065, 0.007)]):
            add(_layer_cards(head, female, rng, style, F, hc, None, lay, cnt, md, (0.06, 0.16), (0.010, 0.015), 3, F["towards"](tie), 0.0,
                             lambda t, o=off: o, clump_k=0.35, lift=0.1, stiff=0.3))
        if style == "ponytail":
            path = [tie + np.array([0, -0.03 * k ** 1.3, -0.012 * k + 0.003 * k * k]) for k in np.linspace(0, 6.5, 12)]
            path = HR.push_out(np.array(path), HR.body_collider(head.fr), 0.03)
            add(_tail_cards(path, 0.020, 260, rng, bc))
        else:
            add(_bun_cards(tie + np.array([0, 0, 0.0]) + np.array([0, 0.0, 0.003]), 0.038, 260, rng))
    elif style in ("bob", "long"):
        long_ = style == "long"
        Lmax = (0.36 if female else 0.26) if long_ else 0.15
        def length(p):
            # longer from the back and sides; the crown's hair has to cover the head first
            back = S01(lm.zc + 0.04, lm.zc - 0.06, p[:, 2])
            return Lmax * (0.75 + 0.25 * back) + 0.06 * (1 - up(p))
        grav = lambda p: np.full(len(p), 0.55 if long_ else 0.45)
        layers = [(650, 0.006, 0.004, (0.014, 0.022)), (420, 0.0075, 0.010, (0.014, 0.020)), (230, 0.010, 0.016, (0.009, 0.014))]
        for lay, (cnt, md, off, wd) in enumerate(layers):
            def offf(t, o=off):
                return o + (0.006 if long_ else 0.004) * t
            curl = None
            if not long_:
                # bob ends turn under
                curl = lambda p, d, t, s: (-F["hc"].normal_at(p)) * 0.35 * S01(0.7, 1.0, t)
            # round 6: on the top of the head no strand rises above the shell (no strays over long hair)
            shell_top = (0.010 + 0.006) + 0.003 + 0.0015 * lay
            cap = lambda q, st=shell_top: np.where(q[:, 1] > e[1] + 0.035, st, 1.0)
            add(_layer_cards(head, female, rng, style, F, hc, bc, lay, cnt, md, length, wd, 6 if long_ else 5, F["swept"], grav,
                             offf, clump_k=0.55, lift=0.08, stiff=0.55, curl=curl, cap=cap))
        # round 6: the parting - short flat cards either side of the part, combed away from it, so the scalp
        # doesn't show as a bare stripe between the two curtains
        part_x = 0.022
        on_part = lambda p: S01(0.03, 0.0, np.abs(p[:, 0] - part_x)) * S01(lm.top[1] - 0.06, lm.top[1] - 0.01, p[:, 1]) * S01(lm.zc - 0.09, lm.zc - 0.03, p[:, 2])
        def away(p, d, t):
            v = np.stack([np.sign(p[:, 0] - part_x + 1e-6), -0.35 * np.ones(len(p)), -0.25 * np.ones(len(p))], 1)
            v, _ = F["tangent"](p, v)
            return v
        add(_layer_cards(head, female, rng, style, F, hc, None, 0, 420, 0.0022, (0.035, 0.06), (0.010, 0.016), 3, away, 0.3,
                         lambda t: 0.0035 + 0.003 * t, weight=on_part, clump_k=0.2, lift=0.05, stiff=0.5,
                         cap=lambda q: np.full(len(q), 0.012), v_end=0.3))
        # and the crown whorl, where the strands part radially: short flat cards fanning out from it
        crown = lm.crown
        near_crown = lambda p: S01(0.055, 0.02, np.linalg.norm(p - crown, axis=1))
        add(_layer_cards(head, female, rng, style, F, hc, None, 1, 380, 0.0024, (0.04, 0.07), (0.010, 0.016), 3, F["radial"], 0.35,
                         lambda t: 0.004 + 0.004 * t, weight=near_crown, clump_k=0.25, lift=0.05, stiff=0.5,
                         cap=lambda q: np.full(len(q), 0.014), v_end=0.3))
        # round 7: those short parting/whorl cards run root -> 0.3 of the strand texture (they are roots among the
        # long hair's roots: full root-to-tip made them a pale patch at the crown and along the part)
    elif style in ("braids", "locs"):
        # frizz along the parts/roots; the braids themselves are geometry in the shell
        add(_layer_cards(head, female, rng, style, F, hc, None, 2, 700, 0.004, (0.005, 0.012), (0.005, 0.008), 1, F["radial"], 0.0,
                         scalp_off(0.007), clump_k=0, lift=0.5))
    return merge(parts)


def _tail_cards(path, radius, count, rng, bc):
    path = np.asarray(path, float)
    n = len(path)
    tang = _norm(np.gradient(path, axis=0))
    a = np.cross(tang, [1.0, 0, 0])
    a = _norm(a)
    b = np.cross(tang, a)
    ang = rng.random(count) * 2 * np.pi
    rr = np.sqrt(rng.random(count)) * radius
    start = rng.random(count) * 0.15
    end = 0.75 + 0.25 * rng.random(count)
    ns = 9
    pts = np.zeros((count, ns, 3))
    outs = np.zeros((count, ns, 3))
    for k in range(ns):
        t = start + (end - start) * k / (ns - 1)
        f = t * (n - 1)
        i0 = np.minimum(np.floor(f).astype(int), n - 2)
        fr = (f - i0)[:, None]
        c = path[i0] * (1 - fr) + path[i0 + 1] * fr
        A = a[i0] * (1 - fr) + a[i0 + 1] * fr
        Bv = b[i0] * (1 - fr) + b[i0 + 1] * fr
        rad = rr * (1 - 0.5 * t) + 0.002 * np.sin(t * 20 + ang * 3)
        o = A * np.cos(ang)[:, None] + Bv * np.sin(ang)[:, None]
        pts[:, k] = c + o * rad[:, None]
        outs[:, k] = o
    w = rng.uniform(0.010, 0.016, count)
    tr = cKDTree(pts.reshape(-1, 3))
    O_ = outs.reshape(-1, 3)
    return ribbons(pts, w, lambda q: O_[tr.query(q)[1]], 1, rng)


def _coils(head, shell, rng, layers):
    """Round 6 afro: coiled cards. Each card is a helix (radius r, `turns` turns) along a strand that leaves the
    hair volume outward (the shell normal blended with the radial direction from the head's centre), rooted
    `sink` below the shell surface so the inner layers fill the volume and the outer ones make the curly edge."""
    lm = head.lm
    centre = np.array([0.0, lm.eye_mid[1] + 0.02, lm.zc - 0.01])
    parts = []
    nseg = 5
    for count, md, sink, Lr, rad, turns, wr, layer in layers:
        p, _, _, _ = shell.sample(count, rng, min_d=md)
        m = len(p)
        if m == 0:
            continue
        # the outward direction from the scalp under the point (the shell's own winding isn't relied on)
        n = head_collider(head).normal_at(p)
        radial = _norm(p - centre)
        out = _norm(n * 0.6 + radial * 0.4 + (rng.random((m, 3)) - 0.5) * 0.5)
        root = p - n * sink
        L = rng.uniform(Lr[0], Lr[1], m)
        a = _norm(np.cross(out, np.array([0.0, 1.0, 0.0])) + (rng.random((m, 3)) - 0.5) * 0.2)
        b = np.cross(out, a)
        ph = rng.random(m) * 2 * np.pi
        hand = np.where(rng.random(m) < 0.5, 1.0, -1.0)
        tw = turns * (0.8 + 0.4 * rng.random(m))
        pts = np.zeros((m, nseg + 1, 3))
        for k in range(nseg + 1):
            t = k / nseg
            ang = ph + hand * tw * 2 * np.pi * t
            r = rad * (0.4 + 0.6 * np.minimum(1.0, t * 3)) * (0.85 + 0.3 * rng.random(m))
            pts[:, k] = root + out * (L * t)[:, None] + (a * np.cos(ang)[:, None] + b * np.sin(ang)[:, None]) * r[:, None] \
                - np.array([0.0, 1.0, 0.0]) * (0.006 * t * t)
        # nothing inside the head
        hc = head_collider(head)
        flat, _ = hc.push(pts.reshape(-1, 3), 0.004)
        pts = flat.reshape(pts.shape)
        w = rng.uniform(wr[0], wr[1], m)
        tr = cKDTree(pts[:, -1])
        V, N, U, T = ribbons(pts, w, lambda q: _norm(q - centre), layer, rng, taper=0.35, twist=1.2)
        parts.append((V, N, U, T))
    return merge(parts)


def _bun_cards(c, r, count, rng):
    # strands wrapping round the bun (a coiled knot): circles of latitude with a twist
    ns = 8
    pts = np.zeros((count, ns, 3))
    outs = np.zeros((count, ns, 3))
    lat = (rng.random(count) - 0.5) * 2.4
    ph0 = rng.random(count) * 2 * np.pi
    span = 1.2 + 1.5 * rng.random(count)
    for k in range(ns):
        ph = ph0 + span * k / (ns - 1)
        la = lat + 0.3 * np.sin(ph * 2)
        o = np.stack([np.cos(la) * np.cos(ph), np.sin(la) * 0.85, np.cos(la) * np.sin(ph) * 0.95], 1)
        pts[:, k] = c + o * (r * (1.02 + 0.06 * rng.random(count)))[:, None]
        outs[:, k] = o
    w = rng.uniform(0.010, 0.016, count)
    tr = cKDTree(pts.reshape(-1, 3))
    O_ = outs.reshape(-1, 3)
    return ribbons(pts, w, lambda q: O_[tr.query(q)[1]], 1, rng, taper=0.3)


# ---------------------------------------------------------------- braids, locs, cornrows (shell geometry)


def twisted_tube(path, radius, lobes=3, ring=9, pitch=0.016, taper=0.7, lobe_depth=0.28, noise=0.0, rng=None, phase=0.0):
    """A tube whose cross-section has `lobes` rounded lobes rotating along the path: the plies of
    a braid / twist / loc. Returns (V, N, UV, T); u runs round (one texture repeat per lobe),
    v along (metres * 6, like the shells)."""
    path = np.asarray(path, float)
    n = len(path)
    seglen = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    tang = _norm(np.gradient(path, axis=0))
    ref = np.array([0, 0, 1.0])
    a = _norm(np.cross(tang, ref) + 1e-6)
    b = np.cross(tang, a)
    V, N, UV = [], [], []
    for i in range(n):
        s = seglen[i]
        r0 = radius * (1 - (1 - taper) * (s / max(seglen[-1], 1e-6)) ** 1.5)
        rot = phase + 2 * np.pi * s / pitch
        for k in range(ring + 1):
            th = 2 * np.pi * k / ring
            lob = 1 - lobe_depth * (0.5 - 0.5 * np.cos(lobes * (th - rot)))
            nz = (noise * (rng.random() - 0.5)) if (noise and rng is not None) else 0.0
            r = r0 * (lob + nz)
            o = a[i] * np.cos(th) + b[i] * np.sin(th)
            V.append(path[i] + o * r)
            # normal: the lobes tilt the surface (derivative of the radius round the ring)
            dr = r0 * lobe_depth * 0.5 * lobes * np.sin(lobes * (th - rot))
            t_ring = -a[i] * np.sin(th) + b[i] * np.cos(th)
            nn = o * r - t_ring * dr
            N.append(nn / max(np.linalg.norm(nn), 1e-9))
            UV.append([k / ring * lobes + rot / (2 * np.pi) * lobes, s * 6])
    V, N, UV = np.array(V), np.array(N), np.array(UV)
    T = []
    R = ring + 1
    for i in range(n - 1):
        for k in range(ring):
            p0 = i * R + k
            T += [[p0, p0 + R, p0 + 1], [p0 + 1, p0 + R, p0 + R + 1]]
    T = np.array(T)
    fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    if np.mean(np.einsum("ij,ij->i", fn, N[T[:, 0]])) < 0:
        T = T[:, ::-1]
    # end cap at the tip
    tip = len(V)
    V = np.concatenate([V, [path[-1] + tang[-1] * radius * taper * 0.6]])
    N = np.concatenate([N, [tang[-1]]])
    UV = np.concatenate([UV, [[0.5, seglen[-1] * 6]]])
    cap = [[(n - 1) * R + k, (n - 1) * R + k + 1, tip] for k in range(ring)]
    cap = np.array(cap)
    fn = np.cross(V[cap[:, 1]] - V[cap[:, 0]], V[cap[:, 2]] - V[cap[:, 0]])
    if np.mean(fn @ tang[-1]) < 0:
        cap = cap[:, ::-1]
    return V, N, UV, np.concatenate([T, cap])


def hanging_paths(head, style, female, coll, rng, n):
    """Paths of braids / locs hanging from the back and sides of the hairline (same layout as the
    shell version), resampled finer, with a gentle outward fall over the shoulders."""
    lm = head.lm
    e = lm.eye_mid
    L = 0.30 if female else 0.22
    paths = []
    for k in range(n):
        phi = np.radians(70 + 220 * (k + 0.5) / n) + (rng.random() - 0.5) * 0.08
        d = np.array([np.sin(phi), 0, np.cos(phi)])
        y0 = e[1] + 0.03 - 0.06 * S01(110, 180, np.degrees(abs((phi + np.pi) % (2 * np.pi) - np.pi)))
        start = np.array([d[0] * 0.095, y0, lm.zc + d[2] * 0.095])
        Lk = L * (0.85 + 0.3 * rng.random())
        pts = []
        m = 30
        for j in range(m):
            t = j / (m - 1)
            pts.append(start + np.array([d[0] * 0.02 * t, -Lk * t, d[2] * 0.02 * t]))
        pts = np.array(pts)
        for _ in range(3):
            pts = HR.push_out(pts, coll, 0.02)
        paths.append(pts)
    return paths


def braided_shell(head, style, female, coll):
    """The close-up braids/locs: the scalp shell plus twisted, lobed strands (real geometry)."""
    rng = np.random.default_rng(11 if style == "braids" else 7)
    n = 16 if style == "braids" else 22
    parts = []
    for path in hanging_paths(head, style, female, coll, rng, n):
        if style == "braids":
            V, N, UV, T = twisted_tube(path, 0.0068, lobes=3, ring=9, pitch=0.021, taper=0.65, lobe_depth=0.34, phase=rng.random() * 6)
        else:
            V, N, UV, T = twisted_tube(path, 0.0082, lobes=4, ring=8, pitch=0.05, taper=0.8, lobe_depth=0.18, noise=0.12, rng=rng, phase=rng.random() * 6)
        UV[:, 0] += 8          # hanging: never thinned at the silhouette
        parts.append((V, N, UV, T))
    return parts


def cornrow_rows(head, female):
    """Cornrows: braided rows lying on the scalp from the hairline back to the nape."""
    lm = head.lm
    e = lm.eye_mid
    hc = head_collider(head)
    parts = []
    nrows = 9
    C = np.array([0.0, lm.yc + 0.015, lm.zc])
    for k in range(nrows):
        x0 = (k - (nrows - 1) / 2) * 0.019
        al = np.radians(np.linspace(30, 205, 40))
        spread = 1.0 + 0.45 * np.sin(np.clip((al - np.radians(30)) / np.radians(175), 0, 1) * np.pi)
        dirs = np.stack([x0 * spread / 0.1, np.sin(al), np.cos(al)], 1)
        pts = C + _norm(dirs) * 0.1
        # project onto the scalp at the row's offset
        for _ in range(4):
            d, i = hc.tree.query(pts)
            pn = hc.N[i]
            h = np.einsum("ij,ij->i", pts - hc.P[i], pn)
            pts = pts - pn * (h - 0.0042)[:, None]
        # keep only the part over the scalp (above the hairline)
        hl = HR.hairline_field(head, pts, female)
        pts = pts[hl > -0.004]
        if len(pts) < 6:
            continue
        V, N, UV, T = twisted_tube(pts, 0.0048, lobes=3, ring=7, pitch=0.014, taper=0.85, lobe_depth=0.4, phase=k)
        # flatten onto the scalp a little
        d, i = hc.tree.query(V)
        pn = hc.N[i]
        h = np.einsum("ij,ij->i", V - hc.P[i], pn)
        V = V - pn * (np.minimum(h, 0.012) * 0.25)[:, None]
        parts.append((V, N, UV, T))
    return parts


# ---------------------------------------------------------------- beards


def _face_surface(head, field):
    """Skin triangles of the head where field(P) > 0, with their source vertices."""
    import garments as G
    P = head.fr.P1
    s = field(P)
    kinds = head.vertex_kinds()
    s = np.where(kinds > 0, -1.0, s)
    pc = G.clip(HR.skin_tris(head), s, n_src=len(P))
    Pp = pc.eval(P)
    return Surface(Pp, pc.T), pc


def _src_of(pc, tri, w):
    """Source (head) vertex with the largest share at a sample: blend weights of the piece."""
    Wc = pc.W.tocsr()
    out = np.zeros(len(tri), np.int64)
    for k in range(len(tri)):
        j = tri[k][np.argmax(w[k])]
        a, b = Wc.indptr[j], Wc.indptr[j + 1]
        out[k] = Wc.indices[a + np.argmax(Wc.data[a:b])]
    return out


def beard_cards(head, style, female, rng=None):
    """Strand cards for a beard style: (V, N, UV, T, src) with src the head vertex per card vertex."""
    rng = rng or np.random.default_rng({"short": 3, "full": 5, "goatee": 9, "moustache": 13, "stubble": 17}[style])
    lm = head.lm
    fieldstyle = "short" if style == "stubble" else style
    S, pc = _face_surface(head, lambda P: HR.beard_field(head, P, fieldstyle, female))
    cfg = {
        "stubble": (5200, 0.0011, (0.0012, 0.0024), (0.0012, 0.0018), 1, 0.15),
        "short": (2300, 0.0019, (0.004, 0.008), (0.0030, 0.0046), 1, 0.30),
        "full": (1600, 0.0024, (0.008, 0.020), (0.0042, 0.0062), 2, 0.38),
        "goatee": (900, 0.0018, (0.006, 0.014), (0.0034, 0.005), 2, 0.34),
        "moustache": (600, 0.0015, (0.006, 0.011), (0.003, 0.0045), 2, 0.25),
    }[style]
    cnt, md, Lr, Wr, nseg, lift = cfg
    p, n, tri, w = S.sample(cnt, rng, min_d=md, oversample=3)
    m = len(p)
    src = _src_of(pc, tri, w)
    m_ = p - lm.mouth
    # longer at the chin / jaw for full beards, shorter on the cheeks and neck
    chin = S01(lm.mouth[1] - 0.005, lm.chin[1] - 0.005, p[:, 1])
    neck = S01(lm.chin[1] - 0.005, lm.chin[1] - 0.04, p[:, 1])
    L = rng.uniform(Lr[0], Lr[1], m)
    if style == "full":
        L *= 0.65 + 0.7 * chin - 0.35 * neck
    elif style == "goatee":
        L *= 0.7 + 0.5 * chin
    # growth: down the face, a little out from the midline; the moustache grows down and out
    # from the philtrum; on the neck, down and forward to the jawline
    down = np.tile([0, -1.0, 0], (m, 1))
    lat = np.stack([np.sign(p[:, 0] + 1e-6) * 0.45, np.zeros(m), np.zeros(m)], 1)
    if style == "moustache":
        lat *= 2.2
    d = down + lat * S01(0.004, 0.03, np.abs(p[:, 0]))[:, None]
    d[:, 2] += 0.6 * neck
    d = d - n * np.einsum("ij,ij->i", d, n)[:, None]
    d = _norm(_norm(d) + n * lift + (rng.random((m, 3)) - 0.5) * 0.5)
    pts = np.zeros((m, nseg + 1, 3))
    pts[:, 0] = p - n * 0.0004
    cur = pts[:, 0].copy()
    for s in range(nseg):
        t = (s + 1) / nseg
        dd = _norm(d + np.array([0, -0.35, 0]) * t - n * 0.25 * t)    # curl back towards the face
        cur = cur + dd * (L / nseg)[:, None]
        pts[:, s + 1] = cur
    # cards lie across the strand, facing out of the face
    outward = n
    tr = cKDTree(p)
    V, N, UV, T = ribbons(pts, rng.uniform(Wr[0], Wr[1], m), lambda q: outward[tr.query(q)[1]], 1, rng, taper=0.6)
    srcv = np.repeat(src, (nseg + 1) * 2)
    return V, N, UV, T, srcv


# ---------------------------------------------------------------- brows


def brow_field(head, P, female, thickness=1.0):
    """The same brow band as the face masks (masks.py), signed: > 0 inside, widened by `thickness`."""
    lm = head.lm
    out = np.full(len(P), -1.0)
    x, y = P[:, 0], P[:, 1]
    for s, sx in (("L", -1.0), ("R", 1.0)):
        c = lm.eye[s]
        xin = c[0] - sx * 0.018
        xout = c[0] + sx * 0.032
        t = (x - xin) / (xout - xin)
        yc = c[1] + 0.0165 + 0.0055 * np.sin(np.pi * np.clip(t * 1.15, 0, 1)) - 0.004 * S01(0.6, 1.05, t)
        half = ((0.0036 if not female else 0.0026) * (1 - t) + 0.0013) * thickness
        f = np.minimum(half - np.abs(y - yc), np.minimum(t + 0.05, 1.04 - t) * 0.02)
        f = np.where((x * sx > 0) & (P[:, 2] > lm.eye[s][2] - 0.01), f, -1.0)
        out = np.maximum(out, f)
    return out


def brow_cards(head, female, thickness=1.0, rng=None):
    """Card brows: short hairs over the brow band, rising at the inner end, sweeping out along
    the ridge and down at the tail, lying close to the skin. (V, N, UV, T, src)."""
    rng = rng or np.random.default_rng(int(thickness * 100) + (1 if female else 0))
    lm = head.lm
    S, pc = _face_surface(head, lambda P: brow_field(head, P, female, thickness))
    cnt = int((520 if not female else 400) * thickness ** 1.2)
    p, n, tri, w = S.sample(cnt, rng, min_d=0.0006, oversample=4)
    m = len(p)
    src = _src_of(pc, tri, w)
    sx = np.sign(p[:, 0])
    xin = np.where(sx < 0, lm.eye["L"][0] + 0.018, lm.eye["R"][0] - 0.018)
    xout = np.where(sx < 0, lm.eye["L"][0] - 0.032, lm.eye["R"][0] + 0.032)
    t = np.clip((p[:, 0] - xin) / (xout - xin), 0, 1)
    ang = np.radians(np.interp(t, [0, 0.18, 0.45, 1.0], [75, 40, 12, -18]) + (rng.random(m) - 0.5) * 18)
    d = np.stack([sx * np.cos(ang), np.sin(ang), np.zeros(m)], 1)
    d = d - n * np.einsum("ij,ij->i", d, n)[:, None]
    d = _norm(_norm(d) + n * 0.15)
    L = rng.uniform(0.005, 0.0085, m) * (1 - 0.3 * t)
    nseg = 2
    pts = np.zeros((m, nseg + 1, 3))
    pts[:, 0] = p - n * 0.0003
    for s in range(nseg):
        tt = (s + 1) / nseg
        pts[:, s + 1] = pts[:, s] + _norm(d - n * 0.3 * tt) * (L / nseg)[:, None]
    tr = cKDTree(p)
    V, N, UV, T = ribbons(pts, rng.uniform(0.0008, 0.0012, m), lambda q: n[tr.query(q)[1]], 1, rng, taper=0.7)
    srcv = np.repeat(src, (nseg + 1) * 2)
    return V, N, UV, T, srcv
