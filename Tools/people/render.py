"""A small numpy z-buffer rasteriser for previewing the people meshes (smooth normals, textures,
per-vertex colours, a key/fill/rim light rig). Unity frame: y up, +z forward."""
import numpy as np
from PIL import Image


def look(eye, target):
    eye = np.asarray(eye, float); target = np.asarray(target, float)
    f = target - eye; f /= np.linalg.norm(f)
    r = np.cross([0, 1, 0], f); r /= np.linalg.norm(r)      # camera right (left-handed: up x fwd)
    u = np.cross(f, r)
    return eye, r, u, f


def sample(tex, uv):
    H, W = tex.shape[:2]
    x = np.clip((uv[:, 0] % 1.0) * W - 0.5, 0, W - 1.001)
    y = np.clip((1 - np.clip(uv[:, 1], 0, 1)) * H - 0.5, 0, H - 1.001)
    x0 = np.floor(x).astype(int); y0 = np.floor(y).astype(int)
    fx = (x - x0)[:, None]; fy = (y - y0)[:, None]
    x1 = np.minimum(x0 + 1, W - 1); y1 = np.minimum(y0 + 1, H - 1)
    a = tex[y0, x0] * (1 - fx) + tex[y0, x1] * fx
    b = tex[y1, x0] * (1 - fx) + tex[y1, x1] * fx
    return a * (1 - fy) + b * fy


def render(items, eye, target, size=(400, 600), fov=30, bg=None, ss=2, path=None):
    W, H = size[0] * ss, size[1] * ss
    eye, R, U, F = look(eye, target)
    s = 1 / np.tan(np.radians(fov) / 2)
    img = np.zeros((H, W, 3))
    if bg is None:
        grad = np.linspace(0, 1, H)[:, None]
        img[:] = (np.array([0.80, 0.83, 0.87]) * (1 - grad) + np.array([0.62, 0.64, 0.67]) * grad)[:, None, :] if False else 0
        top = np.array([0.82, 0.85, 0.89]); bot = np.array([0.60, 0.62, 0.66])
        img[:] = (top * (1 - grad) + bot * grad)[:, None, :]
    else:
        img[:] = bg
    zb = np.full((H, W), np.inf)
    key = np.array([-0.45, 0.75, 0.6]); key /= np.linalg.norm(key)
    fill = np.array([0.7, 0.2, 0.5]); fill /= np.linalg.norm(fill)
    rim = np.array([0.2, 0.5, -0.9]); rim /= np.linalg.norm(rim)
    for it in items:
        P = np.asarray(it["v"], float); Fc = np.asarray(it["f"]); N = np.asarray(it["n"], float)
        rel = P - eye
        cx, cy, cz = rel @ R, rel @ U, rel @ F
        sx = W / 2 + cx / np.maximum(cz, 1e-3) * s * H / 2
        sy = H / 2 - cy / np.maximum(cz, 1e-3) * s * H / 2
        tex = it.get("tex"); uv = it.get("uv"); col = it.get("col")
        base_col = np.asarray(it.get("color", (0.7, 0.7, 0.7)), float)
        spec_k = it.get("spec", 0.15); shin = it.get("shin", 24)
        # Back-face cull in screen space: our front faces are clockwise in a left-handed view,
        # which in this y-down screen space has positive signed area.
        for t in range(len(Fc)):
            a, b, c = Fc[t]
            if min(cz[a], cz[b], cz[c]) < 0.05:
                continue
            xs = np.array([sx[a], sx[b], sx[c]]); ys = np.array([sy[a], sy[b], sy[c]])
            area = (xs[1] - xs[0]) * (ys[2] - ys[0]) - (xs[2] - xs[0]) * (ys[1] - ys[0])
            if area <= 1e-9 and not it.get("twosided"):
                continue
            if abs(area) < 1e-9:
                continue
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
            z = w0 * cz[a] + w1 * cz[b] + w2 * cz[c]
            sub = zb[y0:y1 + 1, x0:x1 + 1]
            upd = inside & (z < sub)
            if not upd.any():
                continue
            sub[upd] = z[upd]
            W0, W1, W2 = w0[upd][:, None], w1[upd][:, None], w2[upd][:, None]
            n = W0 * N[a] + W1 * N[b] + W2 * N[c]
            n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
            pos = W0 * P[a] + W1 * P[b] + W2 * P[c]
            if tex is not None:
                uvp = W0 * uv[a] + W1 * uv[b] + W2 * uv[c]
                alb = sample(tex, uvp)
            elif col is not None:
                alb = W0 * col[a] + W1 * col[b] + W2 * col[c]
            else:
                alb = np.broadcast_to(base_col, (len(n), 3))
            view = eye - pos
            view /= np.linalg.norm(view, axis=1, keepdims=True)
            dk = np.clip(n @ key, 0, 1)[:, None]
            df = np.clip(n @ fill, 0, 1)[:, None]
            dr = np.clip(n @ rim, 0, 1)[:, None]
            hv = key + view; hv /= np.linalg.norm(hv, axis=1, keepdims=True)
            sp = np.clip(np.einsum("ij,ij->i", n, hv), 0, 1)[:, None] ** shin
            sky = 0.5 + 0.5 * n[:, 1:2]
            light = 0.22 + 0.16 * sky + 0.78 * dk * np.array([1.0, 0.97, 0.92]) + 0.22 * df * np.array([0.85, 0.9, 1.0]) \
                + 0.18 * dr
            shade = alb * light + spec_k * sp
            img[y0:y1 + 1, x0:x1 + 1][upd] = np.clip(shade, 0, 1)
    out = img.reshape(size[1], ss, size[0], ss, 3).mean(axis=(1, 3))
    out = np.clip(out, 0, 1) ** (1 / 1.0)
    im = Image.fromarray((out * 255).astype(np.uint8))
    if path:
        im.save(path)
    return im
