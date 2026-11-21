"""UV-space rasterisation of per-vertex values (shade maps, face masks) and a few image helpers."""
import numpy as np
from scipy import ndimage


def rasterise(UV, T, values, W, H, fill=None):
    """
    Interpolates per-vertex `values` (n, c) over triangles T in UV space into an (H, W, c)
    float image with row 0 at v = 1 (PNG order). Returns (image, coverage mask). Uncovered
    texels are filled from the nearest covered texel (so bilinear lookups at island edges and
    mip levels don't pull in black).
    """
    values = np.asarray(values, float)
    if values.ndim == 1:
        values = values[:, None]
    c = values.shape[1]
    img = np.zeros((H, W, c))
    cov = np.zeros((H, W), bool)
    X = UV[:, 0] * W
    Y = (1 - UV[:, 1]) * H
    for t in T:
        a, b, cc = t
        xs = X[[a, b, cc]]
        ys = Y[[a, b, cc]]
        x0, x1 = int(max(0, np.floor(xs.min()))), int(min(W - 1, np.ceil(xs.max())))
        y0, y1 = int(max(0, np.floor(ys.min()))), int(min(H - 1, np.ceil(ys.max())))
        if x1 < x0 or y1 < y0:
            continue
        area = (xs[1] - xs[0]) * (ys[2] - ys[0]) - (xs[2] - xs[0]) * (ys[1] - ys[0])
        if abs(area) < 1e-12:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        w0 = ((xs[1] - gx) * (ys[2] - gy) - (xs[2] - gx) * (ys[1] - gy)) / area
        w1 = ((xs[2] - gx) * (ys[0] - gy) - (xs[0] - gx) * (ys[2] - gy)) / area
        w2 = 1 - w0 - w1
        e = -0.01
        ins = (w0 >= e) & (w1 >= e) & (w2 >= e)
        if not ins.any():
            continue
        val = w0[..., None] * values[a] + w1[..., None] * values[b] + w2[..., None] * values[cc]
        sub = img[y0:y1 + 1, x0:x1 + 1]
        sub[ins] = val[ins]
        cov[y0:y1 + 1, x0:x1 + 1] |= ins
    if fill is None and cov.any():
        _, (iy, ix) = ndimage.distance_transform_edt(~cov, return_indices=True)
        img = img[iy, ix]
    return img, cov


def to_u8(img):
    return np.clip(np.round(np.asarray(img) * 255), 0, 255).astype(np.uint8)


def blur(img, sigma):
    if img.ndim == 3:
        return np.stack([ndimage.gaussian_filter(img[..., k], sigma) for k in range(img.shape[2])], -1)
    return ndimage.gaussian_filter(img, sigma)
