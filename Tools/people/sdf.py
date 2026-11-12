"""Signed-distance primitives, meshing and mesh utilities for the people generator.

Everything here is in Unity's frame: metres, y up, +z forward (the way a character faces),
+x to the character's right. Triangles are wound so that cross(b - a, c - a) points outward
(Unity's clockwise-from-outside front faces with its left-handed maths).
"""
import numpy as np
from scipy import sparse
from scipy.spatial import cKDTree
from skimage import measure
import fast_simplification


# ---------------------------------------------------------------- primitives

def smin(a, b, k):
    if k <= 0:
        return np.minimum(a, b)
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b * (1 - h) + a * h - k * h * (1 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def sphere(p, c, r):
    return np.linalg.norm(p - np.asarray(c, float), axis=1) - r


def ellipsoid(p, c, r):
    r = np.asarray(r, float)
    q = (p - np.asarray(c, float)) / r
    k0 = np.linalg.norm(q, axis=1)
    k1 = np.linalg.norm(q / r, axis=1)
    return k0 * (k0 - 1) / np.maximum(k1, 1e-9)


def box(p, c, h, r=0.0):
    q = np.abs(p - np.asarray(c, float)) - (np.asarray(h, float) - r)
    return np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(np.max(q, axis=1), 0) - r


def capsule(p, a, b, r):
    a = np.asarray(a, float); b = np.asarray(b, float)
    pa = p - a; ba = b - a
    h = np.clip((pa @ ba) / (ba @ ba), 0, 1)
    return np.linalg.norm(pa - np.outer(h, ba), axis=1) - r


def round_cone(p, a, b, r1, r2):
    """Tapered capsule from a (radius r1) to b (radius r2) (after iq)."""
    a = np.asarray(a, float); b = np.asarray(b, float)
    ba = b - a
    l2 = ba @ ba
    rr = r1 - r2
    a2 = l2 - rr * rr
    il2 = 1.0 / l2
    pa = p - a
    y = pa @ ba
    z = y - l2
    xv = pa * l2 - np.outer(y, ba)
    x2 = np.einsum("ij,ij->i", xv, xv)
    y2 = y * y * l2
    z2 = z * z * l2
    k = np.sign(rr) * rr * rr * x2
    out = (np.sqrt(x2 * a2 * il2) + y * rr) * il2 - r1
    m1 = np.sign(z) * a2 * z2 > k
    m2 = np.sign(y) * a2 * y2 < k
    out = np.where(m1, np.sqrt(x2 + z2) * il2 - r2, out)
    out = np.where(m2 & ~m1, np.sqrt(x2 + y2) * il2 - r1, out)
    return out


def smooth01(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def rot_axis(p, centre, axis, ang):
    """Rotate points about an axis through centre (right-hand rule, same formula as Unity's
    Quaternion.AngleAxis)."""
    axis = np.asarray(axis, float); axis = axis / np.linalg.norm(axis)
    q = p - centre
    c, s = np.cos(ang), np.sin(ang)
    return q * c + np.cross(axis, q) * s + np.outer(q @ axis, axis) * (1 - c) + centre


def rot_z(p, centre, ang):
    return rot_axis(p, np.asarray(centre, float), (0, 0, 1), ang)


# ---------------------------------------------------------------- meshing

def grid_eval(fn, lo, hi, step, chunk=250_000):
    xs = np.arange(lo[0], hi[0] + step, step)
    ys = np.arange(lo[1], hi[1] + step, step)
    zs = np.arange(lo[2], hi[2] + step, step)
    vol = np.empty((len(xs), len(ys), len(zs)), np.float32)
    # Evaluate slab by slab (x) to bound memory.
    Y, Z = np.meshgrid(ys, zs, indexing="ij")
    yz = np.stack([Y.ravel(), Z.ravel()], 1)
    per = max(1, chunk // len(yz))
    for i in range(0, len(xs), per):
        xx = xs[i:i + per]
        pts = np.concatenate([np.column_stack([np.full(len(yz), x), yz]) for x in xx])
        vol[i:i + len(xx)] = fn(pts).reshape(len(xx), len(ys), len(zs))
    return vol


def gradient(fn, v, e=0.0006):
    g = np.zeros_like(v)
    for i in range(3):
        o = np.zeros(3); o[i] = e
        g[:, i] = fn(v + o) - fn(v - o)
    return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-12)


def orient_outward(v, f, n):
    """Make cross(b-a, c-a) agree with the outward normals n."""
    fn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    nn = n[f[:, 0]] + n[f[:, 1]] + n[f[:, 2]]
    flip = np.einsum("ij,ij->i", fn, nn) < 0
    f = f.copy()
    f[flip] = f[flip][:, [0, 2, 1]]
    return f


def mesh_sdf(fn, lo, hi, step, target_tris, project=True, grad_e=None):
    vol = grid_eval(fn, lo, hi, step)
    v, f, _, _ = measure.marching_cubes(vol, 0.0, spacing=(step, step, step))
    v = v.astype(np.float64) + np.asarray(lo, float)
    f = f.astype(np.int64)
    v, f = clean(v, f)
    if len(f) > target_tris:
        v, f = decimate(v, f, target_tris)
    e = grad_e or step * 0.4
    if project:
        for _ in range(3):
            n = gradient(fn, v, e)
            d = fn(v)
            v = v - n * np.clip(d, -step, step)[:, None]
    n = gradient(fn, v, e)
    f = orient_outward(v, f, n)
    return v, f, n


def decimate(v, f, target_tris):
    red = 1.0 - target_tris / len(f)
    v2, f2 = fast_simplification.simplify(v.astype(np.float32), f.astype(np.int64), target_reduction=red, agg=5)
    return clean(v2.astype(np.float64), f2.astype(np.int64))


def clean(v, f):
    """Drop degenerate triangles and unreferenced vertices."""
    good = (f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 0] != f[:, 2])
    f = f[good]
    used = np.zeros(len(v), bool); used[f.ravel()] = True
    idx = np.full(len(v), -1); idx[used] = np.arange(used.sum())
    return v[used], idx[f]


def keep_components(v, f, min_tris=20):
    """Drop tiny disconnected islands (marching-cubes crumbs)."""
    n = len(v)
    i = np.concatenate([f[:, 0], f[:, 1], f[:, 2]])
    j = np.concatenate([f[:, 1], f[:, 2], f[:, 0]])
    A = sparse.coo_matrix((np.ones(len(i)), (i, j)), shape=(n, n))
    nc, lab = sparse.csgraph.connected_components(A, directed=False)
    tl = lab[f[:, 0]]
    counts = np.bincount(tl, minlength=nc)
    f = f[counts[tl] >= min_tris]
    return clean(v, f)


def vertex_normals(v, f):
    n = np.zeros_like(v)
    fn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    for c in range(3):
        np.add.at(n, f[:, c], fn)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def adjacency(f, n):
    i = np.concatenate([f[:, 0], f[:, 1], f[:, 2], f[:, 1], f[:, 2], f[:, 0]])
    j = np.concatenate([f[:, 1], f[:, 2], f[:, 0], f[:, 0], f[:, 1], f[:, 2]])
    A = sparse.coo_matrix((np.ones(len(i)), (i, j)), shape=(n, n)).tocsr()
    A.data[:] = 1
    return A


def smooth_values(W, f, n, iters, keep=0.5):
    A = adjacency(f, n)
    deg = np.maximum(np.asarray(A.sum(axis=1)).ravel(), 1)
    for _ in range(iters):
        W = keep * W + (1 - keep) * (A @ W) / (deg[:, None] if W.ndim == 2 else deg)
    return W


def ambient_occlusion(fn, v, n, scale=0.012, k=9.0, lo=0.45):
    occ = np.zeros(len(v)); w = 1.0
    for i in range(1, 7):
        h = scale * i
        d = fn(v + n * h)
        occ += (h - np.minimum(d, h)) * w
        w *= 0.7
    return np.clip(1.0 - k * occ / scale * 0.012, lo, 1.0)


def split_uv_seam(v, f, u, extra):
    """Duplicate vertices of triangles that straddle the u wrap so u doesn't run backwards.
    `extra` is a list of per-vertex arrays carried along. Returns new v, f, u, extra."""
    v = list(v); u = list(u); extra = [list(e) for e in extra]
    f = f.copy()
    remap = {}
    uu = np.asarray(u)
    for t in range(len(f)):
        us = uu[f[t]]
        if us.max() - us.min() > 0.5:
            for c in range(3):
                k = f[t, c]
                if uu[k] < 0.5:
                    if k not in remap:
                        remap[k] = len(v)
                        v.append(v[k]); u.append(u[k] + 1.0)
                        for e in extra:
                            e.append(e[k])
                    f[t, c] = remap[k]
    return np.array(v), f, np.array(u), [np.array(e) for e in extra]


def nearest(src, dst, k=1):
    tree = cKDTree(src)
    return tree.query(dst, k=k)


# ---------------------------------------------------------------- adaptive meshing

def make_warp(centres):
    """centres: list of (c, sigma(3), k). Returns forward and inverse warps that magnify the
    regions around each centre (so decimation spends more triangles there)."""
    def g(p):
        s = np.zeros((len(p), 3))
        for c, sig, k in centres:
            q = (p - np.asarray(c)) / np.asarray(sig)
            w = k * np.exp(-np.einsum("ij,ij->i", q, q))
            s += (p - np.asarray(c)) * w[:, None]
        return s

    def fwd(p):
        return p + g(p)

    def inv(pw):
        q = pw.copy()
        for _ in range(40):
            q = pw - g(q)
        return q
    return fwd, inv


def relax(v, f, fn, iters=4, lam=0.4, step=0.001, fixed=None):
    """Tangential Laplacian relaxation with re-projection onto the SDF surface."""
    A = adjacency(f, len(v))
    deg = np.maximum(np.asarray(A.sum(axis=1)).ravel(), 1)
    for _ in range(iters):
        n = gradient(fn, v, step * 0.4)
        avg = (A @ v) / deg[:, None]
        d = avg - v
        d -= n * np.einsum("ij,ij->i", d, n)[:, None]
        if fixed is not None:
            d[fixed] = 0
        v = v + lam * d
        for _ in range(2):
            n = gradient(fn, v, step * 0.4)
            v = v - n * np.clip(fn(v), -step, step)[:, None]
    return v


def mesh_adaptive(fn, lo, hi, step, target_tris, warp=None, relax_iters=4, min_component=200, proj_e=0.0004):
    vol = grid_eval(fn, lo, hi, step)
    v, f, _, _ = measure.marching_cubes(vol, 0.0, spacing=(step, step, step))
    del vol
    v = v.astype(np.float64) + np.asarray(lo, float)
    v, f = clean(v, f.astype(np.int64))
    v, f = keep_components(v, f, min_component)
    if warp is not None:
        fwd, inv = make_warp(warp)
        v = fwd(v)
    if len(f) > target_tris:
        v, f = decimate(v, f, target_tris)
    if warp is not None:
        v = inv(v)
    for _ in range(3):
        n = gradient(fn, v, proj_e)
        v = v - n * np.clip(fn(v), -step * 2, step * 2)[:, None]
    if relax_iters:
        v = relax(v, f, fn, relax_iters, 0.35, step)
    n = gradient(fn, v, proj_e)
    f = orient_outward(v, f, n)
    return v, f, n
