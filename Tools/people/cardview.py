"""Offline preview of heads with strand cards (debugging only; Unity is the real check):
opaque meshes through render.py's z-buffer, cards splatted back to front as thin
semi-transparent strands (a few lines per card along its v direction), occluded by the
opaque depth at their centre."""
import numpy as np
from PIL import Image, ImageDraw

import render as R


def zrender(items, eye, target, size, fov):
    """render.R.render plus the depth buffer (re-implemented thinly: one pass per item)."""
    W, H = size
    img = np.asarray(R.render(items, eye, target, size=size, fov=fov, ss=1), float) / 255
    # depth: re-rasterise cheaply (vertex splats are enough for occlusion tests)
    e, Rr, U, F = R.look(eye, target)
    s = 1 / np.tan(np.radians(fov) / 2)
    zb = np.full((H, W), np.inf)
    for it in items:
        P = np.asarray(it["v"], float)
        T = np.asarray(it["f"])
        k = 10
        bc = np.array([(i / k, j / k, 1 - i / k - j / k) for i in range(k + 1) for j in range(k + 1 - i)])
        pts = np.einsum("bk,tkc->tbc", bc, P[T]).reshape(-1, 3)
        rel = pts - e
        cz = rel @ F
        sx = np.round(W / 2 + (rel @ Rr) / cz * s * H / 2 - 0.5).astype(int)
        sy = np.round(H / 2 - (rel @ U) / cz * s * H / 2 - 0.5).astype(int)
        ok = (sx >= 0) & (sx < W) & (sy >= 0) & (sy < H) & (cz > 0.05)
        for dx, dy in ((0, 0), (1, 0), (0, 1), (1, 1)):
            xx = np.clip(sx[ok] + dx, 0, W - 1); yy = np.clip(sy[ok] + dy, 0, H - 1)
            np.minimum.at(zb, (yy, xx), cz[ok])
    return img, zb


def cards(img, zb, V, N, UV, T, eye, target, fov, colour, lines=3, alpha=0.55, rng=None):
    rng = rng or np.random.default_rng(0)
    H, W = zb.shape
    e, Rr, U, F = R.look(eye, target)
    s = 1 / np.tan(np.radians(fov) / 2)
    rel = V - e
    cz = rel @ F
    sx = W / 2 + (rel @ Rr) / cz * s * H / 2
    sy = H / 2 - (rel @ U) / cz * s * H / 2
    key = np.array([-0.45, 0.75, 0.6]); key /= np.linalg.norm(key)
    base = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).convert("RGBA")
    over = Image.new("RGBA", base.size, (0, 0, 0, 0))
    dr = ImageDraw.Draw(over, "RGBA")
    # quads: each card is a strip; draw strand lines between the strip's two rails
    order = np.argsort(-cz[T].mean(1))
    col = np.asarray(colour, float)
    for t in order:
        a, b, c = T[t]
        zc = cz[[a, b, c]].mean()
        cxp = int(sx[[a, b, c]].mean()); cyp = int(sy[[a, b, c]].mean())
        if not (0 <= cxp < W and 0 <= cyp < H):
            continue
        if zc > zb[cyp, cxp] + 0.004:
            continue
        n = N[a]
        lit = 0.35 + 0.65 * max(0.0, float(n @ key))
        tone = 0.75 + 0.5 * ((UV[a, 0] * 7.3) % 1.0)
        layer = int(np.floor(UV[a, 0])) - 16
        lit *= (0.75 + 0.12 * max(layer, 0))
        rgb = tuple(int(min(255, max(0, v * lit * tone * 255))) for v in col)
        vv = UV[[a, b, c], 1].mean()
        al = int(255 * alpha * (1 - 0.6 * vv))
        dr.polygon([(sx[a], sy[a]), (sx[b], sy[b]), (sx[c], sy[c])], fill=rgb + (al,))
    return Image.alpha_composite(base, over).convert("RGB")
