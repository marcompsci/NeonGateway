"""Heads for the people: skull, jaw, cheekbones, eyelids around separate eyeballs, nose,
lips with a philtrum, ears; face feature masks for the runtime face texture; blend shapes
(blinks, smile, frown, brows, jaw, mouth shapes).

Coordinates: Unity frame, world metres in the bind pose (the head joint is HEAD_JOINT).
"""
import numpy as np
from sdf import (smin, smax, sphere, ellipsoid, round_cone, capsule, box, smooth01, rot_axis,
                 mesh_sdf, vertex_normals, decimate, gradient, keep_components)

HEAD_JOINT = np.array([0.0, 1.565, -0.005])
NECK_JOINT = np.array([0.0, 1.475, -0.012])
EYE_R = 0.0118


class Head:
    """frame 0 = male, 1 = female."""

    def __init__(self, frame):
        self.f = frame
        fem = frame == 1
        self.eye_c = np.array([0.0315, 1.651, 0.0655])          # right eye centre (x mirrored for left)
        self.eye_w = 0.0145 if fem else 0.0138                  # half width of the opening
        self.eye_up = 0.0062 if fem else 0.0055                 # opening above the centre line
        self.eye_lo = 0.0041 if fem else 0.0039
        self.lid_r = EYE_R + 0.0021

    # ------------------------------------------------ the parts

    def skull(self, p):
        fem = self.f == 1
        d = ellipsoid(p, (0, 1.676, -0.010), (0.0775 if fem else 0.080, 0.090, 0.097))          # cranium
        d = smin(d, ellipsoid(p, (0, 1.700, 0.020), (0.072 if fem else 0.074, 0.070, 0.070)), 0.03)   # forehead
        d = smin(d, ellipsoid(p, (0, 1.618, 0.012), (0.068 if fem else 0.071, 0.080, 0.074)), 0.03)   # face mass
        # Jaw: wider and squarer on the male frame, a softer V on the female.
        jw = 0.056 if fem else 0.063
        d = smin(d, ellipsoid(p, (0, 1.578, 0.016), (jw, 0.052, 0.068)), 0.03)
        for s in (-1, 1):
            d = smin(d, ellipsoid(p, (s * (0.046 if fem else 0.050), 1.566, 0.010), (0.018, 0.024, 0.04)), 0.022)  # jaw angle
        return d

    def eye_opening(self, p, s):
        """Almond-shaped opening, as a 2D field in the eye's front projection (negative inside)."""
        e = self.eye_c * [s, 1, 1]
        x = (p[:, 0] - e[0]) * s                    # + towards the ear
        y = p[:, 1] - e[1]
        t = np.clip(x / self.eye_w, -1.5, 1.5)
        # Upper lid arc peaks a little towards the nose; outer corner a touch higher (canthal tilt).
        sh = np.clip(1 - t * t, 0, 1)
        up = self.eye_up * sh ** 0.62 * (1 - 0.12 * t) + 0.0012 * t
        lo = -self.eye_lo * sh ** 0.75 * (1 + 0.15 * t) + 0.0010 * t
        mid = (up + lo) / 2; half = (up - lo) / 2
        dy = np.abs(y - mid) - half
        dx = np.abs(x) - self.eye_w
        return np.maximum(dy, dx * 0.6)

    def features(self, p, with_eyes=False):
        fem = self.f == 1
        d = self.skull(p)
        # Cheekbones (zygomatic), soft under-eye fullness.
        for s in (-1, 1):
            d = smin(d, ellipsoid(p, (s * 0.049, 1.628, 0.054), (0.026, 0.017, 0.024)), 0.022)
            d = smin(d, ellipsoid(p, (s * 0.030, 1.632, 0.070), (0.018, 0.010, 0.012)), 0.012)
        # Brow ridge: gentle on the female frame.
        for s in (-1, 1):
            d = smin(d, ellipsoid(p, (s * 0.028, 1.672, 0.080), (0.026, 0.0085 if fem else 0.0105, 0.013)), 0.016)
        d = smin(d, ellipsoid(p, (0, 1.671, 0.082), (0.016, 0.010, 0.012)), 0.012)          # glabella
        # Chin.
        d = smin(d, ellipsoid(p, (0, 1.548, 0.070), (0.024 if fem else 0.028, 0.021, 0.020)), 0.02)
        # Eye sockets and lids around separate eyeballs.
        for s in (-1, 1):
            e = self.eye_c * [s, 1, 1]
            d = smax(d, -sphere(p, e + [0, 0.003, 0.002], 0.0152), 0.008)                 # orbit hollow
            lid = sphere(p, e, self.lid_r)
            d = smin(d, lid, 0.0045)
            # Upper-lid crease: a soft groove just above the lid.
            crease = ellipsoid(p, e + [s * 0.001, 0.0088, 0.0095], (0.0135, 0.0016, 0.006))
            d = smax(d, -crease, 0.0025)
            if not with_eyes:
                # Open the lids: an almond prism, cut down to just inside the eyeball.
                op = self.eye_opening(p, s)
                depth = smax(EYE_R - 0.0016 - np.linalg.norm(p - e, axis=1), e[2] - 0.004 - p[:, 2], 0.001)
                cut = smax(op, depth, 0.0008)
                d = smax(d, -cut, 0.0011)
            else:
                d = smin(d, sphere(p, e, EYE_R), 0.0012)
        # Nose: bridge, tip, alar wings, columella; nostrils.
        d = smin(d, round_cone(p, (0, 1.660, 0.084), (0, 1.619, 0.104), 0.0058, 0.0080), 0.010)
        d = smin(d, sphere(p, (0, 1.6125, 0.1045), 0.0098 if fem else 0.0108), 0.008)
        for s in (-1, 1):
            d = smin(d, ellipsoid(p, (s * 0.0122, 1.6075, 0.0935), (0.0082, 0.0068, 0.0080)), 0.0055)
            d = smax(d, -ellipsoid(p, (s * 0.0068, 1.6015, 0.0985), (0.0032, 0.0017, 0.0042)), 0.0018)
        # Muzzle (the teeth/maxilla under the lips).
        d = smin(d, ellipsoid(p, (0, 1.586, 0.072), (0.033, 0.026, 0.024)), 0.018)
        # Philtrum: two soft ridges with a groove between.
        for s in (-1, 1):
            d = smin(d, capsule(p, (s * 0.0042, 1.5985, 0.0935), (s * 0.0052, 1.5885, 0.0965), 0.0018), 0.003)
        # Lips: upper lip with a cupid's bow, fuller lower lip, corners tucked in.
        uy, ly = (1.5835, 1.5745)
        lw = 0.0215 if fem else 0.0205
        d = smin(d, ellipsoid(p, (0, uy, 0.0925), (lw, 0.0062 if fem else 0.0054, 0.0088)), 0.0045)
        for s in (-1, 1):
            d = smin(d, ellipsoid(p, (s * 0.0055, uy + 0.0012, 0.0962), (0.0068, 0.0032, 0.0048)), 0.002)
        d = smin(d, ellipsoid(p, (0, ly, 0.0910), (lw * 0.9, 0.0076 if fem else 0.0066, 0.0094)), 0.0045)
        d = smax(d, -ellipsoid(p, (0, 1.5792, 0.1), (lw * 1.0, 0.0006, 0.011)), 0.0009)        # mouth line
        for s in (-1, 1):
            d = smax(d, -sphere(p, (s * (lw + 0.0005), 1.5795, 0.0905), 0.0022), 0.002)          # corners
        d = smax(d, -ellipsoid(p, (0, 1.5655, 0.088), (0.012, 0.0035, 0.006)), 0.004)         # mentolabial fold
        # Ears.
        for s in (-1, 1):
            d = smin(d, self.ear(p, s), 0.006)
        # Neck.
        nr = 0.047 if fem else 0.054
        d = smin(d, round_cone(p, (0, 1.43, -0.012), (0, 1.60, -0.005), nr, nr * 0.95), 0.022)
        return d

    def ear(self, p, s):
        c = np.array([s * 0.0775, 1.646, -0.010])
        q = rot_axis(p, c, (0, 0, 1), -s * 0.0)            # (ear frame = world here)
        q = rot_axis(q, c, (1, 0, 0), 0.12)                 # tilt back slightly
        lx = (q[:, 0] - c[0]) * s                           # outward
        # The flap: a thin rounded shell, flared out from the head at the back.
        flare = 0.35 * np.clip(-(q[:, 2] - c[2]) / 0.02, -0.4, 1.0)
        local = np.stack([lx - 0.004 - flare * 0.008, q[:, 1] - c[1], q[:, 2] - c[2]], 1)
        flap = ellipsoid(local, (0, 0, 0), (0.0062, 0.030, 0.0185))
        lobe = ellipsoid(local, (0.0005, -0.021, 0.002), (0.0055, 0.009, 0.0085))
        flap = smin(flap, lobe, 0.004)
        # Helix rim and the bowl (concha) with the antihelix ridge between.
        bowl = ellipsoid(local, (0.0065, -0.002, 0.003), (0.0042, 0.0125, 0.0085))
        flap = smax(flap, -bowl, 0.0022)
        fossa = ellipsoid(local, (0.0058, 0.014, -0.0015), (0.0028, 0.008, 0.009))
        flap = smax(flap, -fossa, 0.0016)
        canal = sphere(local, (0.002, -0.004, 0.0085), 0.004)
        flap = smax(flap, -canal, 0.002)
        tragus = ellipsoid(local, (0.004, -0.006, 0.0125), (0.0028, 0.004, 0.003))
        return smin(flap, tragus, 0.002)

    def sdf(self, p, with_eyes=False):
        return self.features(p, with_eyes)


BOUNDS = ((-0.105, 1.42, -0.125), (0.105, 1.795, 0.128))


FACE_WARP = [((0, 1.615, 0.085), (0.05, 0.065, 0.05), 1.3),
             ((0.0315, 1.651, 0.07), (0.018, 0.012, 0.02), 0.7),
             ((-0.0315, 1.651, 0.07), (0.018, 0.012, 0.02), 0.7),
             ((0, 1.58, 0.095), (0.025, 0.012, 0.02), 0.6),
             ((0.08, 1.646, -0.01), (0.015, 0.03, 0.025), 0.5),
             ((-0.08, 1.646, -0.01), (0.015, 0.03, 0.025), 0.5)]


def build_head(frame, step=0.0011, target=3600, with_eyes=False, relax_iters=4):
    from sdf import mesh_adaptive, clean, orient_outward
    h = Head(frame)
    fn = lambda p: h.sdf(p, with_eyes)
    v, f, n = mesh_adaptive(fn, BOUNDS[0], BOUNDS[1], step, target, warp=FACE_WARP, relax_iters=relax_iters)
    # Drop the bottom of the neck stub (it sits inside the body).
    keep = v[:, 1] > 1.44
    f = f[np.all(keep[f], axis=1)]
    v, f = clean(v, f)
    n = gradient(fn, v, 0.0004)
    f = orient_outward(v, f, n)
    return h, v, f, n


def eyeball(rings=10, segs=16):
    """A UV sphere around the origin facing +z; uv is a front projection (iris at 0.5,0.5)."""
    vs, uvs = [], []
    for i in range(rings + 1):
        th = np.pi * i / rings                      # 0 = front pole
        for j in range(segs):
            ph = 2 * np.pi * j / segs
            d = np.array([np.sin(th) * np.cos(ph), np.sin(th) * np.sin(ph), np.cos(th)])
            vs.append(d * EYE_R)
            r = th / np.pi                           # 0..1 from the front pole
            uvs.append((0.5 + 0.5 * r * np.cos(ph), 0.5 + 0.5 * r * np.sin(ph)))
    vs = np.array(vs); uvs = np.array(uvs)
    f = []
    for i in range(rings):
        for j in range(segs):
            a = i * segs + j; b = i * segs + (j + 1) % segs
            c = (i + 1) * segs + j; d = (i + 1) * segs + (j + 1) % segs
            if i > 0:
                f.append((a, b, c))
            if i < rings - 1:
                f.append((b, d, c))
    f = np.array(f)
    from sdf import clean, orient_outward
    n = vs / np.linalg.norm(vs, axis=1, keepdims=True)
    f = orient_outward(vs, f, n)
    return vs, f, n, uvs
