"""Winding: every part has negative signed volume here (right-handed), which is outward-facing
once the loader mirrors x into Unity's left-handed space.

Mesh building blocks for the vehicle generator: a growing triangle mesh with material
slots, lofting of cross-sections, surfaces of revolution, boxes, tubes and ellipsoids, plus
the NGV1 writer the Unity game loads and a tiny software renderer for previews.

Coordinates: metres, y up, the vehicle's nose towards +z, ground at y = 0.
"""
import struct
import numpy as np

# Material slots (the game maps each to a material; paint takes the car's colour).
# Round 5 added slots 15-24: interior trim (dash, door cards, headliner), emissive gauge faces, seat stitching,
# fixed livery colours (taxi / bus / tow / delivery), LED daytime-running strips, reverse lamps, the right-hand
# indicator (INDICATOR is the left one: generator +x is the car's left once the loader mirrors x), lit signs
# (taxi roof sign, bus destination board), whitewall rubber and mirror glass.
(PAINT, GLASS, TRIM, CHROME, HEAD, TAIL, WELL, TYRE, RIM, DISC, CALIPER, CARBON, SEAT, PLATE, INDICATOR,
 DASH, GAUGE, STITCH, LIVERY, DRL, REVERSE, IND_R, SIGN, LIVERY2, MIRROR) = range(25)
NAMES = ["paint", "glass", "trim", "chrome", "head", "tail", "well", "tyre", "rim", "disc", "caliper", "carbon",
         "seat", "plate", "indicator", "dash", "gauge", "stitch", "livery", "drl", "reverse", "indicator_r", "sign",
         "livery2", "mirror"]
PREVIEW = {PAINT: (0.75, 0.08, 0.12), GLASS: (0.10, 0.13, 0.17), TRIM: (0.08, 0.08, 0.09), CHROME: (0.8, 0.8, 0.82),
           HEAD: (0.95, 0.95, 0.9), TAIL: (0.7, 0.02, 0.03), WELL: (0.03, 0.03, 0.03), TYRE: (0.07, 0.07, 0.07),
           RIM: (0.62, 0.63, 0.66), DISC: (0.45, 0.45, 0.45), CALIPER: (0.85, 0.15, 0.1), CARBON: (0.12, 0.12, 0.13),
           SEAT: (0.15, 0.12, 0.1), PLATE: (0.9, 0.9, 0.85), INDICATOR: (0.95, 0.55, 0.1),
           DASH: (0.12, 0.12, 0.13), GAUGE: (0.2, 0.6, 0.9), STITCH: (0.8, 0.65, 0.45), LIVERY: (0.95, 0.72, 0.1),
           DRL: (0.9, 0.95, 1.0), REVERSE: (0.92, 0.92, 0.92), IND_R: (0.95, 0.55, 0.1), SIGN: (1.0, 0.85, 0.4),
           LIVERY2: (0.05, 0.45, 0.5), MIRROR: (0.7, 0.75, 0.8)}


class Mesh:
    def __init__(self):
        self.v = []       # positions
        self.uv = []
        self.tris = {}    # material -> list of (a, b, c)

    def add_vertex(self, p, uv=(0.0, 0.0)):
        self.v.append(np.asarray(p, dtype=float))
        self.uv.append(uv)
        return len(self.v) - 1

    def tri(self, mat, a, b, c):
        self.tris.setdefault(mat, []).append((a, b, c))

    def quad(self, mat, a, b, c, d):
        self.tri(mat, a, b, c)
        self.tri(mat, a, c, d)

    def merge(self, other, transform=None):
        base = len(self.v)
        for p, uv in zip(other.v, other.uv):
            q = p if transform is None else transform(p)
            self.v.append(np.asarray(q, dtype=float))
            self.uv.append(uv)
        for m, ts in other.tris.items():
            for a, b, c in ts:
                self.tri(m, a + base, b + base, c + base)

    def mirrored_x(self):
        """A copy mirrored across x = 0 (triangles flipped so they still face out)."""
        out = Mesh()
        for p, uv in zip(self.v, self.uv):
            out.v.append(np.array([-p[0], p[1], p[2]]))
            out.uv.append(uv)
        for m, ts in self.tris.items():
            for a, b, c in ts:
                out.tri(m, a, c, b)
        return out

    def arrays(self):
        P = np.array(self.v, dtype=float).reshape(-1, 3)
        return P

    def normals(self, crease=None):
        """Smooth vertex normals (area weighted). Vertices are shared only where the builder
        shared them, so hard edges come from separate vertices."""
        P = self.arrays()
        N = np.zeros_like(P)
        for ts in self.tris.values():
            if not ts:
                continue
            T = np.array(ts)
            a, b, c = P[T[:, 0]], P[T[:, 1]], P[T[:, 2]]
            n = np.cross(b - a, c - a)
            for k in range(3):
                np.add.at(N, T[:, k], n)
        L = np.linalg.norm(N, axis=1, keepdims=True)
        L[L == 0] = 1
        return N / L


def loft(mesh, sections, mat_fn, close_start=True, close_end=True, uv_scale=(1.0, 1.0)):
    """Joins a list of cross-sections (each an (M, 3) array, same M) into a surface.
    `mat_fn(i, j)` picks the material of the quad between section i/i+1 and points j/j+1."""
    S = len(sections)
    M = len(sections[0])
    idx = np.zeros((S, M), dtype=int)
    for i, sec in enumerate(sections):
        for j, p in enumerate(sec):
            idx[i, j] = mesh.add_vertex(p, (i / max(S - 1, 1) * uv_scale[0], j / max(M - 1, 1) * uv_scale[1]))
    for i in range(S - 1):
        for j in range(M - 1):
            mesh.quad(mat_fn(i, j), idx[i, j], idx[i + 1, j], idx[i + 1, j + 1], idx[i, j + 1])
    for close, i, flip in ((close_start, 0, True), (close_end, S - 1, False)):
        if not close:
            continue
        sec = sections[i]
        c = mesh.add_vertex(sec.mean(axis=0))
        for j in range(M - 1):
            a, b = idx[i, j], idx[i, j + 1]
            if flip:
                mesh.tri(mat_fn(i, j), c, b, a)
            else:
                mesh.tri(mat_fn(min(i, S - 2), j), c, a, b)
    return idx


def revolve(mesh, profile, segments, mat, axis="x", center=(0, 0, 0), cap=False, mats=None):
    """Spins a 2D profile [(r, along)] around an axis (x for wheels)."""
    cx, cy, cz = center
    rings = []
    for k in range(segments + 1):
        a = 2 * np.pi * k / segments
        ring = []
        for j, (r, t) in enumerate(profile):
            if axis == "x":
                p = (cx + t, cy + r * np.cos(a), cz + r * np.sin(a))
            elif axis == "y":
                p = (cx + r * np.cos(a), cy + t, cz + r * np.sin(a))
            else:
                p = (cx + r * np.cos(a), cy + r * np.sin(a), cz + t)
            ring.append(mesh.add_vertex(p, (k / segments, j / max(len(profile) - 1, 1))))
        rings.append(ring)
    for k in range(segments):
        for j in range(len(profile) - 1):
            m = mats[j] if mats else mat
            q = (rings[k][j], rings[k][j + 1], rings[k + 1][j + 1], rings[k + 1][j])
            mesh.quad(m, *(reversed(q) if axis == "y" else q))
    return rings


def box(mesh, mat, center, size, bevel=0.0):
    """An axis-aligned box (optionally with chamfered vertical edges)."""
    cx, cy, cz = center
    sx, sy, sz = (s / 2 for s in size)
    corners = [(-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1), (-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)]
    faces = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (3, 7, 6, 2), (0, 4, 7, 3), (1, 2, 6, 5)]
    for f in faces:
        ids = [mesh.add_vertex((cx + corners[i][0] * sx, cy + corners[i][1] * sy, cz + corners[i][2] * sz)) for i in f]
        mesh.quad(mat, *reversed(ids))


def obox(mesh, mat, center, size, rx=0.0, ry=0.0, rz=0.0):
    """A box rotated by rx, then ry, then rz degrees about its own centre (rotation keeps the winding)."""
    tmp = Mesh()
    box(tmp, mat, (0, 0, 0), size)
    R = rot(rx, ry, rz)
    c = np.asarray(center, float)
    mesh.merge(tmp, transform=lambda p: R @ p + c)


def rot(rx=0.0, ry=0.0, rz=0.0):
    ax, ay, az = np.radians([rx, ry, rz])
    Rx = np.array([[1, 0, 0], [0, np.cos(ax), -np.sin(ax)], [0, np.sin(ax), np.cos(ax)]])
    Ry = np.array([[np.cos(ay), 0, np.sin(ay)], [0, 1, 0], [-np.sin(ay), 0, np.cos(ay)]])
    Rz = np.array([[np.cos(az), -np.sin(az), 0], [np.sin(az), np.cos(az), 0], [0, 0, 1]])
    return Rz @ Ry @ Rx


def polyline(mesh, mat, pts, r, segments=6):
    """Tubes joining a list of points (light strips, rails, piping)."""
    for a, b in zip(pts[:-1], pts[1:]):
        tube(mesh, mat, a, b, r, segments)


def signed_volume(mesh, mat=None):
    """Sum of signed tetra volumes (negative = the generator's outward convention)."""
    P = mesh.arrays()
    vol = 0.0
    for m, ts in mesh.tris.items():
        if mat is not None and m != mat or not ts:
            continue
        T = np.array(ts)
        vol += float(np.einsum("ij,ij->i", P[T[:, 0]], np.cross(P[T[:, 1]], P[T[:, 2]])).sum()) / 6.0
    return vol


def tube(mesh, mat, a, b, r, segments=10, r2=None):
    """A cylinder from a to b (radius r, or tapering to r2)."""
    a, b = np.asarray(a, float), np.asarray(b, float)
    d = b - a
    L = np.linalg.norm(d)
    if L < 1e-6:
        return
    d /= L
    up = np.array([0, 1, 0]) if abs(d[1]) < 0.9 else np.array([1, 0, 0])
    u = np.cross(d, up); u /= np.linalg.norm(u)
    w = np.cross(d, u)
    r2 = r if r2 is None else r2
    ra, rb = [], []
    for k in range(segments):
        t = 2 * np.pi * k / segments
        o = u * np.cos(t) + w * np.sin(t)
        ra.append(mesh.add_vertex(a + o * r))
        rb.append(mesh.add_vertex(b + o * r2))
    for k in range(segments):
        k2 = (k + 1) % segments
        mesh.quad(mat, ra[k], rb[k], rb[k2], ra[k2])
    ca, cb = mesh.add_vertex(a), mesh.add_vertex(b)
    for k in range(segments):
        k2 = (k + 1) % segments
        mesh.tri(mat, ca, ra[k2], ra[k])
        mesh.tri(mat, cb, rb[k], rb[k2])


def ellipsoid(mesh, mat, center, radii, rings=12, segments=16, cut=None):
    """An ellipsoid; `cut(p)` can drop a triangle (e.g. the flat bottom of a tank)."""
    cx, cy, cz = center
    rx, ry, rz = radii
    grid = []
    for i in range(rings + 1):
        th = np.pi * i / rings
        row = []
        for k in range(segments + 1):
            ph = 2 * np.pi * k / segments
            p = (cx + rx * np.sin(th) * np.cos(ph), cy + ry * np.cos(th), cz + rz * np.sin(th) * np.sin(ph))
            row.append(mesh.add_vertex(p))
        grid.append(row)
    for i in range(rings):
        for k in range(segments):
            ids = (grid[i][k], grid[i][k + 1], grid[i + 1][k + 1], grid[i + 1][k])
            if cut and cut(np.mean([mesh.v[x] for x in ids], axis=0)):
                continue
            mesh.quad(mat, ids[0], ids[3], ids[2], ids[1])


# ---------------------------------------------------------------------------------------------
# Output: NGV1, read by the game's VehicleLibrary.
#   "NGV1", u32 vertexCount, u32 partCount, then per part: u8 material, u32 indexCount, u32 indices
#   positions f32x3, normals f32x3, uv f32x2 (all vertices), then the "rig": u32 count, and per
#   point: u8 kind (0 wheel, 1 steering wheel, 2 seat, 3 handlebar), f32x3 position, f32 radius,
#   f32 width, u8 flags (bit0 front, bit1 left).
# ---------------------------------------------------------------------------------------------

def write_ngv(path, mesh, rig):
    P = mesh.arrays().astype(np.float32)
    N = mesh.normals().astype(np.float32)
    UV = np.array(mesh.uv, dtype=np.float32).reshape(-1, 2)
    parts = [(m, ts) for m, ts in sorted(mesh.tris.items()) if ts]
    with open(path, "wb") as f:
        f.write(b"NGV1")
        f.write(struct.pack("<II", len(P), len(parts)))
        for m, ts in parts:
            T = np.array(ts, dtype=np.uint32).reshape(-1)
            f.write(struct.pack("<BI", m, len(T)))
            f.write(T.tobytes())
        f.write(P.tobytes())
        f.write(N.tobytes())
        f.write(UV.tobytes())
        f.write(struct.pack("<I", len(rig)))
        for kind, pos, radius, width, flags in rig:
            f.write(struct.pack("<B3fffB", kind, *[float(x) for x in pos], float(radius), float(width), flags))


# ---------------------------------------------------------------------------------------------
# Preview: a small z-buffered rasteriser (Lambert + a sky term), good enough to judge shapes.
# ---------------------------------------------------------------------------------------------

def render(mesh, path, eye=(4.5, 1.6, 5.0), target=(0, 0.6, 0), size=(640, 400), fov=34, paint=None, cull=False, hide=(), near=0.05, colors=None):
    """`cull` drops back faces like the game does (the generator's outward side is -(b-a)x(c-a));
    `hide` lists materials not drawn (e.g. GLASS for a look at the interior)."""
    from PIL import Image
    W, H = size
    P = mesh.arrays()
    Nrm = mesh.normals()
    eye, target = np.array(eye, float), np.array(target, float)
    f = target - eye; f /= np.linalg.norm(f)
    r = np.cross(f, [0, 1, 0]); r /= np.linalg.norm(r)
    u = np.cross(r, f)
    rel = P - eye
    cam = np.stack([rel @ r, rel @ u, rel @ f], axis=1)
    s = 1 / np.tan(np.radians(fov) / 2)
    sx = W / 2 + cam[:, 0] / np.maximum(cam[:, 2], 1e-3) * s * H / 2
    sy = H / 2 - cam[:, 1] / np.maximum(cam[:, 2], 1e-3) * s * H / 2
    img = np.zeros((H, W, 3)); img[:] = (0.86, 0.88, 0.9)
    img[int(H * 0.62):] = (0.55, 0.56, 0.58)
    zb = np.full((H, W), np.inf)
    light = np.array([0.4, 0.8, 0.45]); light /= np.linalg.norm(light)
    cols = dict(PREVIEW)
    if paint is not None:
        cols[PAINT] = paint
    if colors:
        cols.update(colors)
    for m, ts in mesh.tris.items():
        if m in hide:
            continue
        base = np.array(cols.get(m, (0.5, 0.5, 0.5)))
        for a, b, c in ts:
            za, zb_, zc = cam[a, 2], cam[b, 2], cam[c, 2]
            if min(za, zb_, zc) < near:
                continue
            if cull:
                gn = -np.cross(P[b] - P[a], P[c] - P[a])
                if np.dot(gn, eye - P[a]) <= 0:
                    continue
            xs = np.array([sx[a], sx[b], sx[c]]); ys = np.array([sy[a], sy[b], sy[c]])
            area = (xs[1] - xs[0]) * (ys[2] - ys[0]) - (xs[2] - xs[0]) * (ys[1] - ys[0])
            if abs(area) < 1e-9:
                continue
            n = (Nrm[a] + Nrm[b] + Nrm[c]); n /= (np.linalg.norm(n) + 1e-9)
            view = eye - (P[a] + P[b] + P[c]) / 3; view /= np.linalg.norm(view)
            if np.dot(n, view) < 0:
                n = -n
            diff = max(0.0, float(n @ light))
            spec = max(0.0, float(n @ ((light + view) / np.linalg.norm(light + view)))) ** 40
            glow = m in (GAUGE, DRL, SIGN)
            shade = base if glow else base * (0.32 + 0.68 * diff) + (0.35 if m in (PAINT, GLASS, CHROME, LIVERY, MIRROR) else 0.08) * spec
            x0, x1 = int(max(0, np.floor(xs.min()))), int(min(W - 1, np.ceil(xs.max())))
            y0, y1 = int(max(0, np.floor(ys.min()))), int(min(H - 1, np.ceil(ys.max())))
            if x0 > x1 or y0 > y1:
                continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            w0 = ((xs[1] - gx) * (ys[2] - gy) - (xs[2] - gx) * (ys[1] - gy)) / area
            w1 = ((xs[2] - gx) * (ys[0] - gy) - (xs[0] - gx) * (ys[2] - gy)) / area
            w2 = 1 - w0 - w1
            inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6)
            if not inside.any():
                continue
            z = w0 * za + w1 * zb_ + w2 * zc
            sub = zb[y0:y1 + 1, x0:x1 + 1]
            upd = inside & (z < sub)
            sub[upd] = z[upd]
            img[y0:y1 + 1, x0:x1 + 1][upd] = np.clip(shade, 0, 1)
    Image.fromarray((img * 255).astype(np.uint8)).save(path)
