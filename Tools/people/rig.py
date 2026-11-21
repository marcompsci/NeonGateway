"""
Skeleton and skin weights for the game, derived from the CC0 MakeHuman default skeleton
(default.mhskel joint definitions) and its CC0 weights (default_weights.mhw).

* `mh_joints` evaluates every MakeHuman bone's head/tail from the (morphed) mesh.
* `repose` re-poses the mesh with our own linear-blend skinning into the bind pose the game's
  animator expects: arms straight, hanging 24 degrees out from the body in the x/y plane with
  the palms facing the thighs and thumbs forward (MakeHuman's own rest pose has the elbows bent
  forward and the arms higher).
* `game_skeleton` maps MakeHuman's 163 bones onto the game's 41 (HumanAnimator's bone names),
  and `game_weights` sums MakeHuman weights into those bones (4 influences per vertex).
"""
import numpy as np

import mhdata as M

GAME_BONES = [
    ("hips", None), ("spine", "hips"), ("chest", "spine"), ("neck", "chest"), ("head", "neck"),
    ("clavL", "chest"), ("upperArmL", "clavL"), ("forearmL", "upperArmL"), ("handL", "forearmL"),
    ("clavR", "chest"), ("upperArmR", "clavR"), ("forearmR", "upperArmR"), ("handR", "forearmR"),
    ("thighL", "hips"), ("shinL", "thighL"), ("footL", "shinL"), ("toeL", "footL"),
    ("thighR", "hips"), ("shinR", "thighR"), ("footR", "shinR"), ("toeR", "footR"),
]
for _s in "LR":
    for _f in ("thumb", "index", "middle", "ring", "pinky"):
        GAME_BONES.append((f"{_f}1{_s}", f"hand{_s}"))
        GAME_BONES.append((f"{_f}2{_s}", f"{_f}1{_s}"))
# keep the exact order of the shipped skeleton: fingers L then R after the legs
_order = ["hips", "spine", "chest", "neck", "head", "clavL", "upperArmL", "forearmL", "handL", "clavR", "upperArmR",
          "forearmR", "handR", "thighL", "shinL", "footL", "toeL", "thighR", "shinR", "footR", "toeR"]
for _s in "LR":
    for _f in ("thumb", "index", "middle", "ring", "pinky"):
        _order += [f"{_f}1{_s}", f"{_f}2{_s}"]
GAME_BONES = sorted(GAME_BONES, key=lambda b: _order.index(b[0]))
GAME_NAMES = [b[0] for b in GAME_BONES]
GAME_INDEX = {n: i for i, n in enumerate(GAME_NAMES)}

# MakeHuman side letter -> game side letter. MakeHuman's ".L" is the character's left, which
# is -x in Unity's frame (we mirror x when converting), the same as the game's "L".
FINGER = {1: "thumb", 2: "index", 3: "middle", 4: "ring", 5: "pinky"}


def mh_to_game(b):
    """Game bone (or [(bone, share)]) receiving a MakeHuman bone's weights."""
    side = ""
    if b.endswith(".L") or b.endswith(".R"):
        side = b[-1]
        b = b[:-2]
    if b in ("root", "spine05") or b.startswith("pelvis"):
        return [("hips", 1.0)]
    if b in ("spine04", "spine03"):
        return [("spine", 1.0)]
    if b in ("spine02", "spine01", "breast"):
        return [("chest", 1.0)]
    if b in ("neck01", "neck02"):
        return [("neck", 1.0)]
    if b == "neck03":
        return [("neck", 0.5), ("head", 0.5)]
    if b == "clavicle":
        return [("clav" + side, 1.0)]
    if b == "shoulder01":
        return [("clav" + side, 0.45), ("upperArm" + side, 0.55)]
    if b.startswith("upperarm"):
        return [("upperArm" + side, 1.0)]
    if b.startswith("lowerarm"):
        return [("forearm" + side, 1.0)]
    if b in ("wrist",) or b.startswith("metacarpal"):
        return [("hand" + side, 1.0)]
    if b.startswith("finger"):
        f, k = b[6:].split("-")
        name = FINGER[int(f)]
        if f == "1":
            return [(("thumb1" if k == "1" else "thumb2") + side, 1.0)]
        return [((name + "1" if k == "1" else name + "2") + side, 1.0)]
    if b.startswith("upperleg"):
        return [("thigh" + side, 1.0)]
    if b.startswith("lowerleg"):
        return [("shin" + side, 1.0)]
    if b == "foot":
        return [("foot" + side, 1.0)]
    if b.startswith("toe"):
        return [("toe" + side, 1.0)]
    return [("head", 1.0)]      # head, jaw, eyes, tongue and the facial bones


class MHSkel:
    def __init__(self):
        s = M.skeleton()
        self.bones = s["bones"]
        self.joints = s["joints"]
        self.names = list(self.bones.keys())
        # parents before children
        order, seen = [], set()

        def visit(n):
            if n in seen:
                return
            p = self.bones[n]["parent"]
            if p:
                visit(p)
            seen.add(n)
            order.append(n)
        for n in self.names:
            visit(n)
        self.order = order
        self.children = {n: [] for n in self.names}
        for n in self.names:
            p = self.bones[n]["parent"]
            if p:
                self.children[p].append(n)

    def descendants(self, n):
        out = [n]
        for c in self.children[n]:
            out += self.descendants(c)
        return out

    def heads_tails(self, P):
        """{bone: (head, tail)} from mesh positions P (any frame)."""
        J = {k: P[v].mean(0) for k, v in self.joints.items()}
        return {b: (J[d["head"]], J[d["tail"]]) for b, d in self.bones.items()}


def rot_between(a, b):
    a = a / np.linalg.norm(a)
    b = b / np.linalg.norm(b)
    v = np.cross(a, b)
    c = float(np.dot(a, b))
    if np.linalg.norm(v) < 1e-9:
        return np.eye(3)
    vx = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + vx + vx @ vx * (1 / (1 + c))


def axis_angle(axis, ang):
    axis = axis / np.linalg.norm(axis)
    K = np.array([[0, -axis[2], axis[1]], [axis[2], 0, -axis[0]], [-axis[1], axis[0], 0]])
    return np.eye(3) + np.sin(ang) * K + (1 - np.cos(ang)) * K @ K


def mh_weight_matrix(n):
    """{mh bone: (vertex ids, weights)}"""
    W = M.weights()
    return {b: (np.array([x[0] for x in lst], np.int64), np.array([x[1] for x in lst])) for b, lst in W.items()}


def repose(P, sk, weights, arm_out_deg=24.0):
    """Re-poses positions P (Unity frame) so both arms hang straight `arm_out_deg` out from
    vertical in the x/y plane, palms facing the body, thumbs forward. Returns (P2, bone_xf)
    where bone_xf maps bone -> (R, t) (world transform applied to that bone's vertices)."""
    ht = sk.heads_tails(P)
    xf = {b: (np.eye(3), np.zeros(3)) for b in sk.names}

    def apply(bones, R, pivot):
        for b in bones:
            R0, t0 = xf[b]
            # new = R (R0 p + t0 - pivot) + pivot
            xf[b] = (R @ R0, R @ (t0 - pivot) + pivot)

    def xp(b, p):
        R0, t0 = xf[b]
        return R0 @ p + t0

    for side, sx in (("L", -1.0), ("R", 1.0)):
        up = f"upperarm01.{side}"
        sh = ht[up][0]
        el = ht[f"lowerarm01.{side}"][0]
        wr = ht[f"wrist.{side}"][0]
        want = np.array([sx * np.sin(np.radians(arm_out_deg)), -np.cos(np.radians(arm_out_deg)), 0.0])
        # 1) whole arm: shoulder->elbow onto the wanted direction (with the shoulder bone half way)
        R1 = rot_between(el - sh, want)
        apply(sk.descendants(up), R1, sh)
        # 2) forearm straight: elbow->wrist onto the same direction
        el2, wr2 = xp(up, el), xp(f"lowerarm01.{side}", wr)
        R2 = rot_between(wr2 - el2, want)
        apply(sk.descendants(f"lowerarm01.{side}"), R2, el2)
        # 3) twist about the forearm so the palm faces the body (+x for the left hand) and
        #    the index knuckle is forward of the little finger's.
        idx = xp(f"finger2-1.{side}", ht[f"finger2-1.{side}"][0])
        pin = xp(f"finger5-1.{side}", ht[f"finger5-1.{side}"][0])
        wr3 = xp(f"wrist.{side}", ht[f"wrist.{side}"][0])
        across = idx - pin
        across -= want * np.dot(across, want)
        target = np.array([0.0, 0.0, 1.0])
        target -= want * np.dot(target, want)
        ang = np.arctan2(np.dot(np.cross(across, target), want), np.dot(across, target))
        # spread the twist: half on the lower forearm, all of it from the wrist on
        apply([b for b in sk.descendants(f"lowerarm02.{side}") if b != f"lowerarm02.{side}"] , axis_angle(want, ang * 0.5), wr3)
        apply(sk.descendants(f"lowerarm02.{side}"), axis_angle(want, ang * 0.5), wr3)
    # linear blend skinning
    n = len(P)
    acc = np.zeros((n, 3))
    wsum = np.zeros(n)
    for b, (vi, w) in weights.items():
        R, t = xf[b]
        if np.allclose(R, np.eye(3)) and np.allclose(t, 0):
            acc[vi] += P[vi] * w[:, None]
        else:
            acc[vi] += (P[vi] @ R.T + t) * w[:, None]
        wsum[vi] += w
    P2 = P.copy()
    m = wsum > 1e-6
    P2[m] = acc[m] / wsum[m][:, None]
    # joints: transform by their own bone
    return P2, xf


def joints_after(ht, xf):
    return {b: (xf[b][0] @ h + xf[b][1], xf[b][0] @ t + xf[b][1]) for b, (h, t) in ht.items()}


def game_skeleton(J):
    """Game bind positions from reposed MakeHuman joints J {bone: (head, tail)}."""
    def H(b):
        return J[b][0]
    pos = {}
    pos["hips"] = H("spine05")
    pos["spine"] = H("spine04")
    pos["chest"] = H("spine02")
    pos["neck"] = H("neck01")
    pos["head"] = H("neck03") * 0.35 + H("head") * 0.65
    for s in "LR":
        pos["clav" + s] = H(f"clavicle.{s}")
        pos["upperArm" + s] = H(f"upperarm01.{s}")
        pos["forearm" + s] = H(f"lowerarm01.{s}")
        pos["hand" + s] = H(f"wrist.{s}")
        pos["thigh" + s] = H(f"upperleg01.{s}")
        pos["shin" + s] = H(f"lowerleg01.{s}")
        pos["foot" + s] = H(f"foot.{s}")
        pos["toe" + s] = np.mean([H(f"toe{k}-1.{s}") for k in range(1, 6)], axis=0)
        for k, f in FINGER.items():
            if k == 1:
                pos["thumb1" + s] = H(f"finger1-1.{s}")
                pos["thumb2" + s] = H(f"finger1-2.{s}")
            else:
                pos[f + "1" + s] = H(f"finger{k}-1.{s}")
                pos[f + "2" + s] = H(f"finger{k}-2.{s}")
    return pos


def game_weights(weights, n, sk_names=None):
    """(n,4) bone indices and (n,4) weights (sum 1) in the game's bones."""
    G = np.zeros((n, len(GAME_NAMES)))
    for b, (vi, w) in weights.items():
        for gb, share in mh_to_game(b):
            np.add.at(G[:, GAME_INDEX[gb]], vi, w * share)
    idx = np.argsort(-G, axis=1)[:, :4]
    wt = np.take_along_axis(G, idx, axis=1)
    s = wt.sum(1, keepdims=True)
    none = s[:, 0] < 1e-6
    wt = np.where(s > 1e-6, wt / np.maximum(s, 1e-9), 0)
    idx[none] = GAME_INDEX["hips"]
    wt[none] = [1, 0, 0, 0]
    return idx, wt, G
