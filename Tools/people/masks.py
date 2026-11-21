"""
Face feature masks in the head's UV space, read by HumanDetail.Face / HumanTextures.PaintFace:
  A: R shade (ambient occlusion, 1 = open), G warm (flush), B lips, A brows
  B: R lash line, G beard area, B scalp (hair-bearing), A mouth interior (dark)
  C: R sclera, G iris, B pupil, A teeth
  D: R eyelid, G nostril, B tongue, A gums
Everything is evaluated per texel from the rasterised bind-space position, so feature edges
are as sharp as the texture allows (not limited by the mesh density).
"""
import numpy as np

import body as B
import meshops as O
import raster as RS

S01 = B.smooth01


def gauss(d2, s):
    return np.exp(-d2 / (2 * s * s))


def face_masks(head, lod_src, T2, uv, kind, size=512, female=False):
    fr, lm = head.fr, head.lm
    P = fr.P1[lod_src]
    N = head.N_full[lod_src]
    src = lod_src
    is_eye = np.array([1.0 if int(s) in head.eye_verts else 0.0 for s in src])
    tk = kind.astype(float)
    # AO on the skin (cheap ray test against the head itself)
    skin_tris = T2[(kind[T2].max(1) == 0) & (is_eye[T2].max(1) == 0)]
    if len(skin_tris) == 0:
        skin_tris = T2
    ao = O.ambient_occlusion(P, N, skin_tris, samples=20, radius=0.05)
    attrs = np.concatenate([P, N, is_eye[:, None], tk[:, None], ao[:, None]], 1)
    # eyes first, then skin over them (in the openings only the eyeball shows)
    eye_t = T2[is_eye[T2].max(1) > 0]
    other_t = T2[is_eye[T2].max(1) == 0]
    # painter's order in UV space: where surfaces overlap in the cylindrical layout (inner lids,
    # nostrils, lips' inner faces), the outermost one (furthest from the head's axis) wins
    rad = np.hypot(P[other_t][:, :, 0].mean(1), P[other_t][:, :, 2].mean(1) - lm.zc)
    other_t = other_t[np.argsort(rad)]
    img_e, cov_e = RS.rasterise(uv, eye_t, attrs, size, size, fill=False) if len(eye_t) else (np.zeros((size, size, attrs.shape[1])), np.zeros((size, size), bool))
    img_s, cov_s = RS.rasterise(uv, other_t, attrs, size, size, fill=False)
    img = np.where(cov_s[..., None], img_s, img_e)
    cov = cov_s | cov_e
    # fill uncovered texels from neighbours
    from scipy import ndimage
    _, (iy, ix) = ndimage.distance_transform_edt(~cov, return_indices=True)
    img = img[iy, ix]
    p = img[..., 0:3]
    n = img[..., 3:6]
    eye = img[..., 6] > 0.5
    teeth = np.round(img[..., 7])
    aov = img[..., 8]
    x, y, z = p[..., 0], p[..., 1], p[..., 2]
    e = lm.eye_mid
    rel_y = y - e[1]
    H, W = x.shape
    A = np.zeros((H, W, 4))
    Bm = np.zeros((H, W, 4))
    Cm = np.zeros((H, W, 4))
    D = np.zeros((H, W, 4))
    skin = (~eye) & (teeth < 0.5)
    strip = (teeth > 0.5)
    eye = (teeth > 5.5)
    # ---- eyes: sclera / iris / pupil on the eyeballs (angle from each eye's forward axis)
    for s in "LR":
        c = lm.eye[s]
        front = lm.eye_front[s]
        ax = front - c
        ax /= np.linalg.norm(ax)
        d = p - c
        dn = d / np.maximum(np.linalg.norm(d, axis=-1, keepdims=True), 1e-9)
        ang = np.degrees(np.arccos(np.clip(dn @ ax, -1, 1)))
        near = np.linalg.norm(d, axis=-1) < 0.03
        m = near & (np.round(img[..., 7]) == (6 if s == "L" else 7))
        Cm[..., 0] = np.where(m, 1.0, Cm[..., 0])
        Cm[..., 1] = np.where(m, S01(31.5, 29.0, ang), Cm[..., 1])
        Cm[..., 2] = np.where(m, S01(13.0, 11.0, ang), Cm[..., 2])
    # ---- teeth (1 upper, 2 lower) and tongue (3)
    t_teeth = (teeth > 0.5) & (teeth < 2.5)
    Cm[..., 3] = np.where(t_teeth, 1.0, 0.0)
    D[..., 2] = np.where((teeth > 2.5) & (teeth < 3.5), 1.0, 0.0)
    # gums: the root end of the teeth (top of the uppers, bottom of the lowers)
    up = (teeth > 0.5) & (teeth < 1.5)
    lo = (teeth > 1.5) & (teeth < 2.5)
    mty = lm.mouth[1]
    D[..., 3] = np.where(up, S01(mty + 0.004, mty + 0.009, y), 0) + np.where(lo, S01(mty - 0.006, mty - 0.011, y), 0)
    # ---- lips (from the lip-volume targets, sharpened)
    lipv = np.array([lm.lip_raw[int(s)] for s in src])
    lip_img, _ = RS.rasterise(uv, other_t, lipv[:, None], size, size)
    lip = S01(0.18, 0.42, lip_img[..., 0] / max(lm.lip_raw.max(), 1e-9))
    lip *= skin * (z > lm.mouth_front - 0.014)
    A[..., 2] = lip
    # ---- mouth interior: behind the lips around the mouth
    mrel = p - lm.mouth
    inside = (np.abs(mrel[..., 0]) < lm.mouth_w + 0.004) & (np.abs(mrel[..., 1]) < 0.02) & (z < lm.mouth_front - 0.012)
    Bm[..., 3] = np.where((teeth > 3.5) & (teeth < 5.5), 1.0, 0.0)
    # ---- brows (painted hairs follow this band)
    brow = np.zeros_like(x)
    for s, sx in (("L", -1.0), ("R", 1.0)):
        c = lm.eye[s]
        xin = c[0] - sx * 0.017
        xout = c[0] + sx * 0.031
        t = (x - xin) / (xout - xin)
        yc = c[1] + 0.0165 + 0.0055 * np.sin(np.pi * np.clip(t * 1.15, 0, 1)) - 0.004 * S01(0.6, 1.05, t)
        half = (0.0036 if not female else 0.0027) * (1 - t) + 0.0013
        across = np.abs(y - yc)
        inside_t = S01(-0.08, 0.02, t) * S01(1.08, 0.95, t)
        b = S01(half + 0.0016, half - 0.0008, across) * inside_t
        b *= (n[..., 2] > 0.15) & (x * sx > 0)
        brow = np.maximum(brow, b)
    A[..., 3] = brow * skin
    # ---- lash line and eyelid
    # lid margins: skin touching the front of the eyeball (MakeHuman's lids rest on it), as a
    # smoothed polyline per lid; distances to it give a clean lash line
    hv = lm.head_verts
    q = fr.P1[hv]
    segs = []          # (a, b, upper)
    for s_ in "LR":
        c = lm.eye[s_]
        d = np.linalg.norm(q - c, axis=1) - lm.eye_r
        rim = q[(np.abs(d) < 0.0014) & (q[:, 2] > c[2] + 0.3 * lm.eye_r)]
        for upper in (True, False):
            r = rim[(rim[:, 1] >= c[1] - 0.001) if upper else (rim[:, 1] < c[1] - 0.001)]
            if len(r) < 3:
                continue
            # one point per 1.5 mm across, the outermost (lid edge) in each bin
            bins = {}
            for p_ in r:
                k = int(round((p_[0] - c[0]) / 0.0015))
                score = p_[1] if upper else -p_[1]
                if k not in bins or score > bins[k][0]:
                    bins[k] = (score, p_)
            pts = np.array([bins[k][1] for k in sorted(bins)])
            for _ in range(2):
                if len(pts) > 2:
                    pts[1:-1] = pts[1:-1] * 0.5 + (pts[:-2] + pts[2:]) * 0.25
            for i in range(len(pts) - 1):
                segs.append((pts[i], pts[i + 1], upper))
    flat = p.reshape(-1, 3)
    dist = np.full(len(flat), 1.0)
    up_d = np.full(len(flat), 1.0)
    for a_, b_, upper in segs:
        ab = b_ - a_
        t = np.clip(((flat - a_) @ ab) / max(ab @ ab, 1e-12), 0, 1)
        dd = np.linalg.norm(flat - (a_ + t[:, None] * ab), axis=1)
        dist = np.minimum(dist, dd)
        if upper:
            up_d = np.minimum(up_d, dd)
    dist = dist.reshape(x.shape)
    upper = (up_d.reshape(x.shape) <= dist + 1e-9)
    lash = np.where(upper, S01(0.0022, 0.0007, dist), 0.3 * S01(0.0012, 0.0004, dist)) * skin
    Bm[..., 0] = lash
    D[..., 0] = S01(0.008, 0.003, dist) * upper * skin * (1 - lash) * 0.7
    # ---- nostrils: two small openings under the nose tip (downward-facing skin only)
    nt = lm.nose_tip
    nos = np.zeros_like(x)
    for sx in (-1.0, 1.0):
        cxn = nt[0] + sx * 0.0085
        cyn = nt[1] - 0.0165
        dn2 = (x - cxn) ** 2 / 0.0042 ** 2 + (y - cyn) ** 2 / 0.0030 ** 2
        nos = np.maximum(nos, S01(1.0, 0.4, dn2))
    nos *= S01(-0.35, -0.75, n[..., 1]) * (z < nt[2] - 0.004)
    D[..., 1] = nos * skin
    # ---- scalp (hair-bearing): hairline as a function of the angle round the head
    th = np.degrees(np.arctan2(x, z - lm.zc))
    a = np.abs(th)
    key_a = np.array([0, 22, 45, 62, 78, 92, 105, 130, 160, 180])
    if female:
        key_h = np.array([0.066, 0.066, 0.056, 0.040, 0.010, 0.020, 0.012, -0.030, -0.060, -0.068])
    else:
        key_h = np.array([0.064, 0.068, 0.058, 0.040, 0.004, 0.016, 0.008, -0.036, -0.064, -0.072])
    hl = e[1] + np.interp(a, key_a, key_h)
    ears = np.array([lm.ear_raw[int(s)] for s in src])
    ear_img, _ = RS.rasterise(uv, other_t, ears[:, None], size, size)
    ear_m = S01(0.05, 0.2, ear_img[..., 0] / max(lm.ear_raw.max(), 1e-9))
    scalp = S01(hl - 0.003, hl + 0.007, y) * (1 - ear_m)
    Bm[..., 2] = scalp * skin
    # ---- beard area: below the cheek line, above the neck crease, around the mouth
    # cheek line height by angle: from the sideburn down to the nose wing
    key_a2 = np.array([0, 10, 25, 45, 65, 80, 92])
    key_c = np.array([-0.052, -0.050, -0.046, -0.040, -0.025, -0.005, 0.004]) + (0.0 if not female else -0.004)
    cl = e[1] + np.interp(a, key_a2, key_c)
    below_cheek = S01(cl + 0.004, cl - 0.006, y) * S01(98, 88, a)
    neck_lo = lm.chin[1] - 0.045
    above_neck = S01(neck_lo - 0.01, neck_lo + 0.01, y)
    beard = below_cheek * above_neck * (1 - S01(0.2, 0.5, lip)) * (1 - nos) * (1 - ear_m)
    # keep the very top of the upper-lip area clear of the nostrils
    Bm[..., 1] = beard * skin
    # ---- shade (AO) and warmth
    A[..., 0] = np.clip(0.35 + 0.65 * aov, 0, 1) * np.where(Bm[..., 3] > 0.5, 0.6, 1.0)
    warm = 0.0
    for s in "LR":
        c = lm.eye[s]
        sx = -1 if s == "L" else 1
        warm = warm + gauss((x - (c[0] + sx * 0.01)) ** 2 + (y - (c[1] - 0.032)) ** 2, 0.016)
    warm = warm + 0.8 * gauss((x - nt[0]) ** 2 + (y - nt[1]) ** 2, 0.011) + 0.5 * ear_m + 0.3 * lip
    A[..., 1] = np.clip(warm, 0, 1) * skin
    # the neck seam: no occlusion or flush in the band next to it, so head and body skin meet
    # without a line (the body's shade map does the same)
    band = S01(0.035, 0.005, (p - fr.seam_c) @ fr.seam_n)
    A[..., 0] = A[..., 0] * (1 - band) + band
    A[..., 1] *= 1 - band
    return [RS.to_u8(A), RS.to_u8(Bm), RS.to_u8(Cm), RS.to_u8(D)], ao
