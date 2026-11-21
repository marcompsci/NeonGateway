"""
Writer for the NGP1 container read by Assets/Game/People/HumanLibrary.cs.

Layout: "NGP1", int32 entry count, then per entry: byte type, byte key length, ASCII key,
int32 payload size, payload. Types: 1 mesh, 2 PNG image, 3 skeleton. Little endian.

Mesh payload: int32 nv, int32 flags (1 = skin weights, 2 = blend shapes), float32 positions,
normals (3 each), uvs (2 each); if skinned nv*4 bone index bytes then nv*4 weight bytes
(0..255, summing to 255); byte group count, per group byte id, int32 index count, uint16
indices (clockwise front faces); if shapes: byte count, per shape byte name length, name,
int32 n, uint16 vertex ids, float32 position deltas, float32 normal deltas.
Skeleton payload: byte bone count, per bone byte name length, name, sbyte parent, 3 float32
bind position; then float32 arm spread and leg spread (radians) of the bind pose.
"""
import io
import struct

import numpy as np


class Container:
    def __init__(self):
        self.entries = []

    def add(self, key, typ, payload):
        assert len(key) < 256
        self.entries.append((key, typ, payload))

    def mesh(self, key, V, N, UV, groups, weights=None, shapes=None):
        V = np.asarray(V, np.float32).reshape(-1, 3)
        N = np.asarray(N, np.float32).reshape(-1, 3)
        UV = np.asarray(UV, np.float32).reshape(-1, 2)
        nv = len(V)
        assert nv < 65536, (key, nv)
        assert len(N) == nv and len(UV) == nv, key
        flags = (1 if weights is not None else 0) | (2 if shapes else 0)
        b = io.BytesIO()
        b.write(struct.pack("<ii", nv, flags))
        b.write(V.tobytes())
        b.write(N.tobytes())
        b.write(UV.tobytes())
        if weights is not None:
            idx, w = weights
            idx = np.asarray(idx, np.uint8).reshape(nv, 4)
            q = quantise_weights(np.asarray(w, np.float64).reshape(nv, 4))
            b.write(idx.tobytes())
            b.write(q.tobytes())
        b.write(struct.pack("<B", len(groups)))
        for gid, tris in groups:
            t = np.asarray(tris, np.uint16).ravel()
            assert t.size % 3 == 0
            b.write(struct.pack("<Bi", gid, t.size))
            b.write(t.tobytes())
        if shapes:
            assert len(shapes) < 256
            b.write(struct.pack("<B", len(shapes)))
            for name, idx, dp, dn in shapes:
                nm = name.encode("ascii")
                b.write(struct.pack("<B", len(nm)))
                b.write(nm)
                idx = np.asarray(idx, np.uint16)
                b.write(struct.pack("<i", len(idx)))
                b.write(idx.tobytes())
                b.write(np.asarray(dp, np.float32).reshape(-1, 3).tobytes())
                b.write(np.asarray(dn, np.float32).reshape(-1, 3).tobytes())
        self.add(key, 1, b.getvalue())

    def png(self, key, data):
        self.add(key, 2, data)

    def skeleton(self, key, names, parents, pos, arm_out, leg_out):
        b = io.BytesIO()
        b.write(struct.pack("<B", len(names)))
        for n, p, x in zip(names, parents, pos):
            nm = n.encode("ascii")
            b.write(struct.pack("<B", len(nm)))
            b.write(nm)
            b.write(struct.pack("<b", p))
            b.write(struct.pack("<fff", *[float(v) for v in x]))
        b.write(struct.pack("<ff", arm_out, leg_out))
        self.add(key, 3, b.getvalue())

    def save(self, fn):
        with open(fn, "wb") as f:
            f.write(b"NGP1")
            f.write(struct.pack("<i", len(self.entries)))
            for key, typ, payload in self.entries:
                k = key.encode("ascii")
                f.write(struct.pack("<BB", typ, len(k)))
                f.write(k)
                f.write(struct.pack("<i", len(payload)))
                f.write(payload)


def quantise_weights(w):
    """Weights (rows sum to 1) -> bytes summing exactly to 255 per row."""
    w = np.clip(w, 0, None)
    s = w.sum(1, keepdims=True)
    w = np.where(s > 0, w / np.maximum(s, 1e-12), np.array([[1.0, 0, 0, 0]]))
    q = np.floor(w * 255).astype(np.int64)
    rem = 255 - q.sum(1)
    frac = w * 255 - q
    order = np.argsort(-frac, axis=1)
    for k in range(4):
        add = rem > k
        q[np.arange(len(q))[add], order[add, k]] += 1
    return q.astype(np.uint8)


def png_bytes(arr):
    """uint8 HxWx(3|4) array (row 0 = top, as images are stored) -> PNG bytes."""
    from PIL import Image
    im = Image.fromarray(np.asarray(arr, np.uint8))
    b = io.BytesIO()
    im.save(b, format="PNG", optimize=True)
    return b.getvalue()
