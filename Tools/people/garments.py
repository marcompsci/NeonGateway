"""
Clothes fitted to the CC0 body: every garment is cut out of the body surface (or, for skirts,
out of MakeHuman's CC0 skirt helper) along smooth hem/neck/cuff lines, then pushed off the body
into a fabric shell: offset along the normals, relaxed so it bridges hollows the way cloth does
(never closer to the skin than the fabric's ease), sleeves and trouser legs hang as tubes, and
every open edge gets a turned-back hem so it has thickness. Each garment vertex is a blend of
two MakeHuman vertices, so it follows every build and carries the same skin weights as the
skin under it (garments move exactly with the body).
"""
import numpy as np

import body as B
import meshops as O
import rig

S01 = B.smooth01

ARM_BONES = [i for i, n in enumerate(rig.GAME_NAMES) if n.startswith(("upperArm", "forearm", "hand", "thumb", "index", "middle", "ring", "pinky"))]
LEG_BONES = [i for i, n in enumerate(rig.GAME_NAMES) if n.startswith(("thigh", "shin", "foot", "toe"))]


class Fields:
    """Scalar fields over all MakeHuman vertices (build-1 bind pose of the frame)."""

    def __init__(self, fr):
        self.fr = fr
        P = fr.P1
        g = rig.game_skeleton(fr.J1)
        self.g = g
        G = fr.game_w[2]
        tot = np.maximum(G.sum(1), 1e-9)
        self.arm = G[:, ARM_BONES].sum(1) / tot
        self.leg = G[:, LEG_BONES].sum(1) / tot
        self.y = P[:, 1]
        # along-arm distance from the shoulder joint, per side
        self.a = np.zeros(len(P))
        for s, sx in (("L", -1), ("R", 1)):
            sh = g["upperArm" + s]
            ax = g["hand" + s] - sh
            ax /= np.linalg.norm(ax)
            m = P[:, 0] * sx > 0
            self.a[m] = (P[m] - sh) @ ax
        self.elbow_a = np.linalg.norm(g["forearmL"] - g["upperArmL"])
        self.wrist_a = np.linalg.norm(g["handL"] - g["upperArmL"])
        self.neck_y = g["neck"][1]
        self.chest_y = g["chest"][1]
        self.hip_y = g["hips"][1]
        self.knee_y = g["shinL"][1]
        self.ankle_y = g["footL"][1]
        self.crotch_y = self.hip_y - 0.10
        self.waist_y = self.hip_y + 0.055


TEE_SLEEVE = 0.17
TEE_NECK = (0.055, 0.02)


def part_labels(F):
    """Body part (body.PARTS) per MakeHuman vertex. The bounds match the garment cuts below,
    so a garment always covers every part it hides."""
    fr = F.fr
    P = fr.P1
    G = fr.game_w[2]
    names = np.array(rig.GAME_NAMES)
    dom = names[np.argmax(G, axis=1)]
    PART = B.PART
    lab = np.full(len(P), PART["chest"], np.int64)
    tee_neck = neckline(F, P, *TEE_NECK)
    y = P[:, 1]
    for i in range(len(P)):
        d = dom[i]
        if F.arm[i] >= 0.5:
            s = "L" if P[i, 0] < 0 else "R"
            if d.startswith(("hand", "thumb", "index", "middle", "ring", "pinky")):
                lab[i] = PART["hand" + s]
            else:
                a = F.a[i]
                lab[i] = PART["shoulder" + s] if a < TEE_SLEEVE - 0.03 else PART["upperArm" + s] if a < F.elbow_a - 0.05 \
                    else PART["elbow" + s] if a < F.elbow_a + 0.05 else PART["forearm" + s]
        elif F.leg[i] >= 0.5:
            s = "L" if P[i, 0] < 0 else "R"
            if d.startswith(("foot", "toe")) and y[i] < 0.068:
                lab[i] = PART["feet"]
            elif abs(y[i] - F.knee_y) < 0.06:
                lab[i] = PART["knee" + s]
            elif y[i] > F.knee_y + SHORTS_HEM + 0.03:
                lab[i] = PART["hip" + s] if y[i] < F.waist_y else PART["pelvis"]
            elif y[i] > F.knee_y:
                lab[i] = PART["thigh" + s]
            else:
                lab[i] = PART["shin" + s]
        else:
            if d in ("neck", "head"):
                lab[i] = PART["neck"]
            elif tee_neck[i] < 0.012:
                lab[i] = PART["collar"]
            elif y[i] > F.chest_y + 0.05:
                lab[i] = PART["chest"]
            elif y[i] > F.waist_y:
                lab[i] = PART["belly"]
            else:
                lab[i] = PART["pelvis"]
    return lab


SHORTS_HEM = 0.13


def neckline(F, P, drop_front, drop_back, width=0.0):
    """Positive below a neckline round the base of the neck (front lower than back)."""
    z = P[:, 2]
    front = S01(-0.04, 0.06, z)
    yl = F.neck_y - 0.015 - drop_front * front - drop_back * (1 - front) - width * 0
    return yl - P[:, 1]


# ---------------------------------------------------------------- clipping


class Piece:
    """A garment surface: each vertex is a fixed blend of source vertices (sparse rows of W),
    plus triangles. Attributes of the source (positions of any build, weights) map with eval."""

    def __init__(self, W, T):
        self.W, self.T = W, T

    @property
    def I(self):
        """The source vertex with the largest share, per vertex (for labels)."""
        W = self.W.tocsr()
        out = np.zeros(W.shape[0], np.int64)
        for r in range(W.shape[0]):
            a, b = W.indptr[r], W.indptr[r + 1]
            out[r] = W.indices[a + np.argmax(W.data[a:b])]
        return out

    def eval(self, A):
        return self.W @ A


def clip(T, s, n_src=None):
    """Keeps the part of triangles T where field s >= 0, cutting exactly along s = 0.
    Returns a Piece whose vertices blend (at most two) vertices of the input."""
    from scipy import sparse
    verts = {}
    rows, cols, vals = [], [], []

    def vid(i, j=None, t=0.0):
        if j is None or t <= 1e-6:
            key = (int(i), -1)
            if key not in verts:
                r = len(verts)
                verts[key] = r
                rows.append(r); cols.append(int(i)); vals.append(1.0)
            return verts[key]
        if t >= 1 - 1e-6:
            return vid(j)
        a, b = (int(i), int(j)) if i < j else (int(j), int(i))
        tt = t if i < j else 1 - t
        key = (a, b)
        if key not in verts:
            r = len(verts)
            verts[key] = r
            rows.extend([r, r]); cols.extend([a, b]); vals.extend([1 - tt, tt])
        return verts[key]

    out = []
    for tri in T:
        v3 = s[tri]
        if (v3 >= 0).all():
            out.append([vid(v) for v in tri])
            continue
        if (v3 < 0).all():
            continue
        poly = []
        for k in range(3):
            a, b = tri[k], tri[(k + 1) % 3]
            sa, sb = s[a], s[b]
            if sa >= 0:
                poly.append(vid(a))
            if (sa >= 0) != (sb >= 0):
                poly.append(vid(a, b, sa / (sa - sb)))
        for k in range(1, len(poly) - 1):
            out.append([poly[0], poly[k], poly[k + 1]])
    out = np.array(out, np.int64).reshape(-1, 3)
    ok = (out[:, 0] != out[:, 1]) & (out[:, 1] != out[:, 2]) & (out[:, 0] != out[:, 2])
    n = n_src if n_src is not None else (int(np.max(T)) + 1 if len(T) else 0)
    W = sparse.csr_matrix((vals, (rows, cols)), shape=(len(verts), max(n, int(np.max(cols)) + 1 if cols else 0)))
    return Piece(W, out[ok])


def compose(p2, p1):
    """A piece cut from piece p1's surface (p2 indexes p1's vertices) as a piece of p1's source."""
    from scipy import sparse
    W2 = p2.W
    if W2.shape[1] < p1.W.shape[0]:
        W2 = sparse.csr_matrix((W2.data, W2.indices, W2.indptr), shape=(W2.shape[0], p1.W.shape[0]))
    return Piece((W2 @ p1.W).tocsr(), p2.T)


# ---------------------------------------------------------------- shells


def shell(piece, P_body, N_body, ease, relax=10, tube=None, min_gap=None):
    """
    Fabric surface for a piece: body position + normal * ease (per garment vertex), relaxed
    with Laplacian smoothing that may only move outward from the skin (so hollows are bridged
    and nothing dips into the body). `tube(p, i) -> (axis point, axis dir, radius)` makes limb
    sections at least that round.
    """
    P0 = piece.eval(P_body)
    N0 = piece.eval(N_body)
    N0 /= np.maximum(np.linalg.norm(N0, axis=1, keepdims=True), 1e-9)
    ease = np.broadcast_to(np.asarray(ease, float), (len(P0),)).copy()
    gap = ease * 0.6 if min_gap is None else np.broadcast_to(np.asarray(min_gap, float), (len(P0),))
    S = P0 + N0 * ease[:, None]
    A = O.adjacency(piece.T, len(P0))
    deg = np.maximum(np.asarray(A.sum(1)).ravel(), 1)
    bnd, _ = O.boundary_vertices(piece.T)
    free = np.ones(len(P0))
    # hems, cuffs and necklines stay where they were cut (smoothing an open edge shrinks it)
    free[bnd] = 0.0
    if len(bnd):
        # and their neighbours only a little, so the edge doesn't kink
        A0 = O.adjacency(piece.T, len(P0))
        near = np.asarray(A0[bnd].sum(0)).ravel() > 0
        free[near & (free > 0)] = 0.35
    for it in range(relax):
        avg = (A @ S) / deg[:, None]
        S = S + (avg - S) * 0.5 * free[:, None]
        # stay outside the skin by at least the minimum gap
        h = np.einsum("ij,ij->i", S - P0, N0)
        push = np.maximum(gap - h, 0)
        S += N0 * push[:, None]
        if tube is not None:
            S = tube(S)
    return S


def normals_for(S, T):
    return O.vertex_normals(S, T, len(S))


def add_hems(S, T, N, depth=0.045, thick=0.0035):
    """
    Turned-back hems on every open edge so edges have thickness and the inside isn't seen as a
    paper-thin cut: a lip folding under at the edge and an inner facing - a copy of the
    garment's own surface within `depth` of the edge, `thick` inside it with reversed faces (so
    it follows the body's curvature instead of poking out). Returns (S, T, src) with src mapping
    every vertex to the garment vertex it copies (for weights/uvs).
    """
    import heapq
    bverts, bedges = O.boundary_vertices(T)
    if len(bedges) == 0:
        return S, T, np.arange(len(S))
    n = len(S)
    nb = [[] for _ in range(n)]
    for a, b, c in T:
        for u, v in ((a, b), (b, c), (c, a)):
            nb[u].append(v)
            nb[v].append(u)
    dist = np.full(n, np.inf)
    heap = []
    for v in bverts:
        dist[v] = 0.0
        heap.append((0.0, int(v)))
    heapq.heapify(heap)
    while heap:
        d, v = heapq.heappop(heap)
        if d > dist[v] or d > depth:
            continue
        for w in nb[v]:
            nd = d + float(np.linalg.norm(S[w] - S[v]))
            if nd < dist[w]:
                dist[w] = nd
                heapq.heappush(heap, (nd, w))
    near = dist <= depth
    # facing faces: garment faces with every corner near the edge
    fmask = near[T].all(1)
    fv = np.unique(T[fmask])
    copy = -np.ones(n, np.int64)
    copy[fv] = n + np.arange(len(fv))
    S_in = S[fv] - N[fv] * thick
    facing = copy[T[fmask]][:, ::-1]
    tri_edge = set()
    for a, b, c in T:
        tri_edge.update(((int(a), int(b)), (int(b), int(c)), (int(c), int(a))))
    lip = []
    for a, b in bedges:
        a, b = int(a), int(b)
        if (a, b) not in tri_edge:
            a, b = b, a
        if copy[a] < 0 or copy[b] < 0:
            continue
        a1, b1 = copy[a], copy[b]
        lip += [[b, a, a1], [b, a1, b1]]
    # round 6: a rolled edge - the outer surface swells a little near the edge (the hem's own thickness shows in
    # silhouette instead of a knife edge), most at the edge itself
    roll = np.where(near, np.clip(1.0 - dist / max(depth * 0.5, 1e-6), 0, 1), 0.0)
    S = S + N * (thick * 0.45 * roll)[:, None]
    S2 = np.concatenate([S, S_in])
    T2 = np.concatenate([T, facing, np.array(lip, np.int64).reshape(-1, 3)])
    src = np.concatenate([np.arange(n), fv])
    return S2, T2, src
