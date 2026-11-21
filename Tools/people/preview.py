"""Quick software previews of generated meshes (debugging only; the real check is Unity)."""
import numpy as np

import render as R


def body_items(meshes):
    items = []
    for m in meshes:
        V, T = m["v"], m["f"]
        N = m.get("n")
        if N is None:
            fn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
            N = np.zeros_like(V)
            for k in range(3):
                np.add.at(N, T[:, k], fn)
            N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-12)
        items.append(dict(v=V, f=T, n=N, color=m.get("color", (0.7, 0.6, 0.5)), spec=m.get("spec", 0.1),
                          tex=m.get("tex"), uv=m.get("uv"), col=m.get("col"), twosided=m.get("twosided", False)))
    return items


def shot(meshes, eye, target, path, size=(300, 500), fov=30):
    return R.render(body_items(meshes), eye=eye, target=target, size=size, fov=fov, path=path, ss=1)
