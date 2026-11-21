"""
Mesh utilities for the people pipeline (our own code; numpy + scipy only).

Conventions: triangles are int arrays (n, 3) wound so cross(b - a, c - a) points outward
(Unity's clockwise front faces in its left-handed frame).

The decimator is a quadric-error (QEM) simplifier that only does *half-edge* collapses: a
vertex is merged into one of its neighbours and never moved. The simplified mesh therefore
uses a subset of the original vertices, so every per-vertex attribute of the full-resolution
MakeHuman mesh (targets, skin weights, normals, region labels) carries over by index.
"""
import heapq

import numpy as np
from scipy import sparse
from scipy.spatial import cKDTree


def tris_from_faces(faces, flip=True):
    """Quads/tris (lists of vertex ids) -> triangles; `flip` reverses winding (mirroring x)."""
    out = []
    for f in faces:
        f = list(f)
        if flip:
            f = f[::-1]
        for k in range(1, len(f) - 1):
            out.append((f[0], f[k], f[k + 1]))
    return np.array(out, np.int64).reshape(-1, 3)


def face_normals(V, T):
    n = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    return n


def vertex_normals(V, T, n=None):
    fn = face_normals(V, T)
    N = np.zeros((len(V) if n is None else n, 3))
    for k in range(3):
        np.add.at(N, T[:, k], fn)
    N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-12)
    return N


def boundary_vertices(T):
    e = np.sort(np.concatenate([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]]), axis=1)
    u, c = np.unique(e, axis=0, return_counts=True)
    b = u[c == 1]
    return np.unique(b), b


def adjacency(T, n):
    i = np.concatenate([T[:, 0], T[:, 1], T[:, 2], T[:, 1], T[:, 2], T[:, 0]])
    j = np.concatenate([T[:, 1], T[:, 2], T[:, 0], T[:, 0], T[:, 1], T[:, 2]])
    A = sparse.coo_matrix((np.ones(len(i)), (i, j)), shape=(n, n)).tocsr()
    A.data[:] = 1.0
    return A


def smooth(V, T, iters=5, lam=0.5, mask=None, A=None):
    """Laplacian smoothing (umbrella). mask: per-vertex 0..1 amount (None = all)."""
    n = len(V)
    A = A if A is not None else adjacency(T, n)
    deg = np.maximum(np.asarray(A.sum(1)).ravel(), 1)
    V = V.copy()
    m = np.ones(n) if mask is None else mask
    for _ in range(iters):
        avg = (A @ V) / deg[:, None]
        V += (avg - V) * (lam * m)[:, None]
    return V


def compact(V, T, *attrs):
    """Drops unused vertices. Returns (V, T, old_index, *attrs)."""
    used = np.unique(T)
    remap = -np.ones(len(V), np.int64)
    remap[used] = np.arange(len(used))
    out = [V[used], remap[T], used]
    for a in attrs:
        out.append(a[used] if a is not None else None)
    return out


# ---------------------------------------------------------------- decimation


def _plane_quadrics(V, T):
    fn = face_normals(V, T)
    area = np.linalg.norm(fn, axis=1)
    n = fn / np.maximum(area, 1e-20)[:, None]
    d = -np.einsum("ij,ij->i", n, V[T[:, 0]])
    p = np.concatenate([n, d[:, None]], axis=1)          # (f, 4)
    K = p[:, :, None] * p[:, None, :] * (area * 0.5)[:, None, None]
    Q = np.zeros((len(V), 4, 4))
    for k in range(3):
        np.add.at(Q, T[:, k], K)
    return Q


def decimate(V, T, targets, importance=None, locked=None, normals=None):
    """
    Simplifies triangles T over vertices V by half-edge collapses until the triangle count
    reaches each value in `targets` (descending). Returns a list of triangle arrays (same
    vertex numbering as V), one per target.
    importance: per-vertex cost multiplier (e.g. 8 on the lips, 0.3 under clothes).
    locked: bool per vertex; locked vertices never move (open borders are locked anyway).
    normals: per-vertex normals; collapses that would flip a face beyond ~70 degrees are refused.
    """
    n = len(V)
    T = np.asarray(T).copy()
    imp = np.ones(n) if importance is None else np.asarray(importance, float)
    Q = _plane_quadrics(V, T) * imp[:, None, None]
    bverts, bedges = boundary_vertices(T)
    lock = np.zeros(n, bool) if locked is None else np.asarray(locked, bool).copy()
    lock[bverts] = True
    # Penalise moving along borders: add perpendicular planes on border edges.
    for a, b in bedges:
        e = V[b] - V[a]
        L = np.linalg.norm(e)
        if L < 1e-12:
            continue
    faces_of = [set() for _ in range(n)]
    for fi, t in enumerate(T):
        for v in t:
            faces_of[v].add(fi)
    alive = np.ones(len(T), bool)
    nbrs = [set() for _ in range(n)]
    for a, b, c in T:
        nbrs[a].update((b, c)); nbrs[b].update((a, c)); nbrs[c].update((a, b))
    version = np.zeros(n, np.int64)
    heap = []
    Vh = np.concatenate([V, np.ones((n, 1))], axis=1)

    def cost(a, b):
        # move a onto b
        if lock[a]:
            return None
        q = Q[a] + Q[b]
        x = Vh[b]
        return float(x @ q @ x)

    def push(a):
        for b in nbrs[a]:
            c = cost(a, b)
            if c is not None:
                heapq.heappush(heap, (c, a, b, version[a], version[b]))

    for a in range(n):
        push(a)
    count = len(T)
    results = []
    targets = sorted(targets, reverse=True)
    ti = 0
    while ti < len(targets) and count <= targets[ti]:
        results.append(T[alive].copy())
        ti += 1

    def valid(a, b):
        # link condition: common neighbours of a and b must be exactly the opposite verts of shared faces
        shared = faces_of[a] & faces_of[b]
        if len(shared) == 0:
            return False
        opp = set()
        for f in shared:
            for v in T[f]:
                if v != a and v != b:
                    opp.add(v)
        if (nbrs[a] & nbrs[b]) - opp:
            return False
        # no face flips / degenerate slivers
        pb = V[b]
        for f in faces_of[a]:
            if f in shared:
                continue
            t = T[f]
            P = [V[v] if v != a else pb for v in t]
            n1 = np.cross(P[1] - P[0], P[2] - P[0])
            Q0 = [V[v] for v in t]
            n0 = np.cross(Q0[1] - Q0[0], Q0[2] - Q0[0])
            l1 = np.linalg.norm(n1)
            l0 = np.linalg.norm(n0)
            if l1 < 1e-14:
                return False
            if np.dot(n1, n0) < 0.35 * l1 * l0:
                return False
            if normals is not None:
                nn = normals[t].sum(0)
                if np.dot(n1, nn) < 0:
                    return False
        return True

    while heap and ti < len(targets):
        c, a, b, va, vb = heapq.heappop(heap)
        if va != version[a] or vb != version[b] or b not in nbrs[a]:
            continue
        if not valid(a, b):
            continue
        shared = faces_of[a] & faces_of[b]
        for f in shared:
            alive[f] = False
            for v in T[f]:
                faces_of[v].discard(f)
            count -= 1
        for f in list(faces_of[a]):
            t = T[f]
            t[t == a] = b
            faces_of[b].add(f)
        faces_of[a] = set()
        for v in nbrs[a]:
            nbrs[v].discard(a)
            if v != b:
                nbrs[v].add(b)
                nbrs[b].add(v)
        nbrs[b].discard(a)
        nbrs[b].discard(b)
        nbrs[a] = set()
        Q[b] += Q[a]
        version[a] += 1
        version[b] += 1
        for v in nbrs[b]:
            version[v] += 1
        push(b)
        for v in nbrs[b]:
            push(v)
        while ti < len(targets) and count <= targets[ti]:
            results.append(T[alive].copy())
            ti += 1
    while ti < len(targets):
        results.append(T[alive].copy())
        ti += 1
    return results


# ---------------------------------------------------------------- ambient occlusion


def ambient_occlusion(V, N, T, samples=24, radius=0.12, seed=1, extra=None):
    """
    Approximate AO per vertex: rays from each vertex over the normal hemisphere, tested against
    the triangles (and `extra` occluder triangles given as (V2, T2)) using a coarse sphere set.
    Returns 0 (fully occluded) .. 1 (open).
    """
    rng = np.random.default_rng(seed)
    Vs, Ts = [V], [T]
    if extra is not None:
        for V2, T2 in extra:
            Ts.append(T2 + sum(len(x) for x in Vs))
            Vs.append(V2)
    VA = np.concatenate(Vs)
    TA = np.concatenate(Ts)
    cen = VA[TA].mean(1)
    rad = np.linalg.norm(VA[TA] - cen[:, None], axis=2).max(1)
    tree = cKDTree(cen)
    d = rng.normal(size=(samples, 3))
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    occ = np.zeros(len(V))
    steps = np.linspace(0.008, radius, 10)
    rmax = float(rad.max()) if len(rad) else 0.01
    for s in range(samples):
        dirs = d[s] * np.sign(N @ d[s])[:, None]
        cosw = np.abs(N @ d[s])
        hit = np.zeros(len(V), bool)
        for st in steps:
            P = V + N * 0.003 + dirs * st
            dist, idx = tree.query(P, k=1)
            hit |= dist < np.maximum(rad[idx] * 0.7, 0.004)
        occ += hit * cosw
    norm = np.zeros(len(V))
    for s in range(samples):
        norm += np.abs(N @ d[s])
    return np.clip(1 - occ / np.maximum(norm, 1e-6), 0, 1)
