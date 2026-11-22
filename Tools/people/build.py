#!/usr/bin/env python3
"""
Builds the people assets (Assets/Resources/People/*.bytes) from the CC0 MakeHuman data.

    python3 Tools/people/build.py            # everything (about a few minutes)
    python3 Tools/people/build.py --quick    # build 1 only per frame (for iterating)

Needs numpy, scipy and pillow, and a checkout of the MakeHuman repository's data folder
(CC0 assets only are read) at $MH_SRC (default /home/claude/mh-src/makehuman/makehuman/data):
    git clone --depth 1 https://github.com/makehumancommunity/makehuman.git
See README.md and THIRD_PARTY.md.
"""
import os
import sys
import time

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import body as B          # noqa: E402
import clothes as CL      # noqa: E402
import face as FA         # noqa: E402
import garments as G      # noqa: E402
import hair as HR         # noqa: E402
import masks as MK        # noqa: E402
import meshops as O       # noqa: E402
import mhdata as M        # noqa: E402
import ngp                # noqa: E402
import raster as RS       # noqa: E402
import rig                # noqa: E402
import shoes as SH        # noqa: E402
import strands as STR     # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Resources", "People")
LODS = ("hi", "mid", "lo")
BODY_BUDGET = {"hi": 5200, "mid": 1300, "lo": 950}     # round 5: crowd (mid) trimmed to ~3k a person
CLOTH_KINDS = ["tee", "longsleeve", "shirt", "tank", "hoodie", "jacket", "dress", "trousers", "shorts", "skirt", "boardshorts", "vest", "puffer"]
SHOE_KINDS = ["sneaker", "boot", "dress", "heel"]
HAIR_STYLES = ["buzz", "crop", "fade", "afro", "curlytop", "braids", "locs", "ponytail", "bob", "long", "bun", "cornrows"]
BEARDS = ["short", "full", "goatee", "moustache"]
BEARD_CARDS = ["short", "full", "goatee", "moustache"]     # stubble is shading (face texture)
BROW_THICK = (0.8, 1.0, 1.25)        # thin, medium, thick card brows

t0 = time.time()


def log(*a):
    print(f"[{time.time() - t0:7.1f}s]", *a, flush=True)


def top4(W):
    idx = np.argsort(-W, axis=1)[:, :4]
    return idx, np.take_along_axis(W, idx, axis=1)


def smooth_values(a, T, n, iters):
    """Averages a per-vertex value over mesh neighbours (removes sampling noise)."""
    A = O.adjacency(T, n)
    deg = np.maximum(np.asarray(A.sum(1)).ravel(), 1)
    for _ in range(iters):
        a = 0.5 * a + 0.5 * (A @ a) / deg
    return a


def shade_png(UV, T, values, W, H, blur=1.0):
    img, _ = RS.rasterise(UV, T, values, W, H)
    if blur:
        img = RS.blur(img, blur)
    a = RS.to_u8(img)
    if a.shape[2] == 1:
        a = np.repeat(a, 3, axis=2)
    elif a.shape[2] == 2:
        a = np.concatenate([a, np.zeros_like(a[..., :1])], axis=2)
    return ngp.png_bytes(a)


# ---------------------------------------------------------------- bodies


def wrist_weights(Gw, F):
    """Round 6: the palm near the wrist follows the hand, not the fingers. MakeHuman gives palm vertices a few
    centimetres from the wrist sizeable finger weights; a curled grip (hands on the steering wheel) then swung them
    round the knuckles into spikes of skin at the wrist. The finger share fades in from 2.5 cm past the wrist to
    9.5 cm (the knuckles are about 10-12 cm out) and what is taken goes to the hand bone."""
    import rig
    names = rig.GAME_NAMES
    Gw = Gw.copy()
    for s in ("L", "R"):
        fing = [i for i, n in enumerate(names) if n.endswith(s) and n[:-2] in ("thumb", "index", "middle", "ring", "pinky")]
        hand = names.index("hand" + s)
        side = F.fr.P1[:, 0] < 0 if s == "L" else F.fr.P1[:, 0] >= 0
        k = np.where(side & (F.arm > 0.3), B.smooth01(F.wrist_a + 0.03, F.wrist_a + 0.095, F.a), 1.0)
        # the thumb's own base (metacarpal) sits near the wrist: keep more of it
        for i in fing:
            kk = np.maximum(k, 0.5) if names[i].startswith("thumb1") else k
            moved = Gw[:, i] * (1 - kk)
            Gw[:, i] -= moved
            Gw[:, hand] += moved
    return Gw



WRIST_CUT = 0.045      # round 7: the hand skin group starts this far up the forearm from the wrist joint


def wrist_cut_labels(F, labels):
    """Round 7: the wrist spikes in the cockpit view were not skinning. Every sleeved top hides the forearm skin
    group (HumanView.Hides), and the forearm/hand boundary followed the dominant bone weight, which zigzags 3.4 cm up
    the arm and 4.4 cm into the hand on the decimated mesh: long slivers of hand skin with holes between them where
    the hidden forearm group was cut out - spikes once the cuff rides up on the wheel. The skin's hand group now starts
    on a straight ring WRIST_CUT up the forearm (under every cuff, which end within 1.2 cm of the wrist), and the
    decimator keeps that ring fine. Returns (per-vertex skin labels, the vertices of the band round the cut)."""
    lab = labels.copy()
    band = np.zeros(len(lab), bool)
    for s in ("L", "R"):
        fore, hand = B.PART["forearm" + s], B.PART["hand" + s]
        side = (labels == fore) | (labels == hand)
        cut = F.wrist_a - WRIST_CUT
        lab[side & (F.a >= cut)] = hand
        lab[side & (F.a < cut)] = fore
        band |= side & (np.abs(F.a - cut) < 0.022)
    return lab, band


def wrist_face_parts(T, skin_labels, F):
    """Face part = the majority of its corners' labels, except across the wrist cut, where the face's centre decides
    (a straight edge at triangle resolution, not a majority-vote zigzag)."""
    lab = skin_labels[T]
    fp = np.array([np.bincount(r).argmax() for r in lab])
    for s in ("L", "R"):
        fore, hand = B.PART["forearm" + s], B.PART["hand" + s]
        both = np.isin(lab, [fore, hand]).all(1)
        mixed = both & ~(lab == lab[:, :1]).all(1)
        ca = F.a[T].mean(1)
        fp[mixed] = np.where(ca[mixed] >= F.wrist_a - WRIST_CUT, hand, fore)
        # smooth the edge: a hand face held by one hand neighbour (a sliver sticking up the arm) goes to the forearm,
        # a forearm face with two or three hand neighbours (a notch) to the hand
        arm = np.where(both)[0]
        if len(arm):
            edges = {}
            for fi in arm:
                a, b, c = T[fi]
                for e in ((a, b), (b, c), (c, a)):
                    edges.setdefault((min(e), max(e)), []).append(fi)
            nb = {fi: [] for fi in arm}
            for fs in edges.values():
                if len(fs) == 2:
                    nb[fs[0]].append(fs[1]); nb[fs[1]].append(fs[0])
            for _ in range(4):
                changed = 0
                for fi in arm:
                    k = sum(fp[j] == hand for j in nb[fi])
                    if fp[fi] == hand and k <= 1 and abs(ca[fi] - (F.wrist_a - WRIST_CUT)) < 0.04:
                        fp[fi] = fore; changed += 1
                    elif fp[fi] == fore and k >= 2:
                        fp[fi] = hand; changed += 1
                if not changed:
                    break
    return fp


def build_frame_bodies(f, quick=False):
    fr = B.Frame(f)
    F = G.Fields(fr)
    labels = G.part_labels(F)
    log(f"frame {f}: fields and labels")
    skin_labels, cut_band = wrist_cut_labels(F, labels)
    builds = {}
    for b in ([1] if quick else range(4)):
        Pb, Jb = (fr.P1, fr.J1) if b == 1 else fr.build(b)
        builds[b] = (Pb, Jb, O.vertex_normals(Pb, fr.T, len(Pb)))
    log(f"frame {f}: builds composed")
    # body decimation (shared by the builds)
    Tb = fr.T[~fr.head_tri]
    imp = np.ones(len(fr.P1))
    PART = B.PART
    for name, k in (("feet", 0.06), ("handL", 1.4), ("handR", 1.4), ("chest", 0.55), ("belly", 0.4), ("pelvis", 0.3),
                    ("hipL", 0.5), ("hipR", 0.5), ("neck", 2.0), ("collar", 1.5), ("shoulderL", 0.7), ("shoulderR", 0.7)):
        imp[labels == PART[name]] = k
    dec = O.decimate(fr.P1, Tb, [BODY_BUDGET[l] for l in LODS], importance=imp, normals=builds[1][2])
    # round 7: the close-up level keeps the source mesh's vertices in a band round the wrist cut (they are never
    # collapsed), so the hand group's edge there is as fine as the original mesh (~1 cm), not a zigzag of slivers
    dec[0] = O.decimate(fr.P1, Tb, [BODY_BUDGET[LODS[0]]], importance=imp, locked=cut_band, normals=builds[1][2])[0]
    # the crowd's level keeps one ring of them (the far level is too coarse to spare any)
    ring = cut_band & (np.abs(F.a - (F.wrist_a - WRIST_CUT)) < 0.008)
    dec[1] = O.decimate(fr.P1, Tb, [BODY_BUDGET[LODS[1]]], importance=imp, locked=ring, normals=builds[1][2])[0]
    body_T = dict(zip(LODS, dec))
    log(f"frame {f}: body decimated {[len(x) for x in dec]}")
    G_full = wrist_weights(fr.game_w[2], F)
    files = {}
    for b, (Pb, Jb, Nb) in builds.items():
        c = ngp.Container()
        names, parents, pos, arm, leg = B.game_skeleton(fr, Jb)
        c.skeleton("skel", names, parents, pos, arm, leg)
        g = rig.game_skeleton(Jb)
        for lod in LODS:
            T = body_T[lod]
            fp = wrist_face_parts(T, skin_labels, F)
            cu = B.atlas_uv_for(T, Pb, fp, g)
            src, T2, uv = B.weld_uv(T, cu, len(Pb))
            idx, w = top4(G_full[src])
            groups = [(pid, T2[fp == pid]) for pid in range(len(B.PARTS)) if (fp == pid).any()]
            c.mesh("body_" + lod, Pb[src], Nb[src], uv, groups, (idx, w))
            if lod == "hi":
                # skin shade: ambient occlusion (R) and warmth (G: hands, knees, elbows, feet)
                Vh, Nh = Pb[src], Nb[src]
                ao = O.ambient_occlusion(Vh, Nh, T2, samples=40, radius=0.08)
                ao = smooth_values(ao, T2, len(Vh), 4)
                lab = labels[src]
                warm = np.isin(lab, [PART[n] for n in ("handL", "handR", "feet", "kneeL", "kneeR", "elbowL", "elbowR")]).astype(float) * 0.6
                band = B.smooth01(-0.035, -0.005, fr.seam_s[src])        # next to the neck seam: plain
                aov = (0.25 + 0.75 * ao) * (1 - band) + band
                c.png("skin_shade", shade_png(uv, T2, np.stack([aov, warm * (1 - band)], 1), 512, 256, 1.2))
        files[b] = c
    log(f"frame {f}: bodies written")
    # clothes
    sp = CL.specs(F, f == 1)
    for kind in CLOTH_KINDS:
        res = CL.garment_lods(fr, F, labels, sp[kind], builds, f == 1)
        for b in builds:
            c = files[b]
            for lod in LODS:
                m = res[lod][b]
                c.mesh(f"cloth_{kind}_{lod}", m["V"], m["N"], m["UV"], [(0, m["T"])], (m["idx"], m["w"]))
            m = res["hi"][b]
            # fabric shade: occlusion against itself and the body under it
            Pb, Jb, Nb = builds[b]
            Tbody = body_T["mid"]
            ao = O.ambient_occlusion(m["V"], m["N"], m["T"], samples=40, radius=0.07, extra=[(Pb, Tbody)])
            ao = smooth_values(ao, m["T"], len(m["V"]), 6)
            # round 5: the garment's shape for the fold maps - G looseness (gap to the body,
            # 0 snug .. 1 at 4 cm or more), B concavity (0.5 flat, > 0.5 hollows where cloth bunches)
            from scipy.spatial import cKDTree
            bt = cKDTree(Pb[np.unique(Tbody)])
            gap, _ = bt.query(m["V"])
            loose = np.clip(smooth_values(gap, m["T"], len(m["V"]), 4) / 0.04, 0, 1)
            A = O.adjacency(m["T"], len(m["V"]))
            deg = np.maximum(np.asarray(A.sum(1)).ravel(), 1)
            lap = (A @ m["V"]) / deg[:, None] - m["V"]
            conc = np.einsum("ij,ij->i", lap, m["N"]) / 0.004
            conc = np.clip(0.5 + 0.5 * smooth_values(conc, m["T"], len(m["V"]), 3), 0, 1)
            vals = np.stack([0.45 + 0.55 * ao, loose, conc], 1)
            c.png(f"cloth_{kind}_shade", shade_png(m["UV"], m["T"], vals, 256, 128, 2.0))
        log(f"frame {f}: {kind}")
    for kind in SHOE_KINDS:
        res = SH.shoe_lods(fr, F, kind, builds)
        for b in builds:
            for lod in LODS:
                m = res[lod][b]
                files[b].mesh(f"shoe_{kind}_{lod}", m["V"], m["N"], m["UV"], m["groups"], (m["idx"], m["w"]))
        log(f"frame {f}: shoe {kind}")
    for b, c in files.items():
        c.save(os.path.join(OUT, f"people_b{b}_f{f}.bytes"))
    return fr, F


# ---------------------------------------------------------------- heads


def shape_normals(P, T, d, Nbase):
    return O.vertex_normals(P + d, T, len(P)) - Nbase


def build_heads(frames):
    c = ngp.Container()
    iris_deg0 = 30.5
    for f, (fr, F) in frames.items():
        head = FA.Head(fr)
        log(f"heads f{f}: head decimated {[len(head.lod_skin[l]) for l in LODS]}")
        o = fr.o
        tri = lambda g: O.tris_from_faces([o.faces[i] for i in o.group_faces(g)])
        T_all = np.concatenate([fr.T, head.teeth, head.eyes])
        P = fr.P1
        Nbase = O.vertex_normals(P, T_all, len(P))
        head.N_full = Nbase
        shapes = {}
        for k in FA.EXPR_ORDER:
            d = head.expr[k]
            shapes[k] = (d, shape_normals(P, T_all, d, Nbase))
        for k, d in head.ident.items():
            shapes[k] = (d, shape_normals(P, T_all, d, Nbase))
        G_full = fr.game_w[2]
        female = f == 1

        def shape_list(Wmap, eps=6e-5):
            """Shapes for vertices that blend source vertices (Wmap: sparse rows or index array)."""
            out = []
            for name in list(FA.EXPR_ORDER) + list(head.ident.keys()):
                d, dn = shapes[name]
                dd = Wmap @ d if hasattr(Wmap, "shape") and len(Wmap.shape) == 2 else d[Wmap]
                dnn = Wmap @ dn if hasattr(Wmap, "shape") and len(Wmap.shape) == 2 else dn[Wmap]
                nz = np.where(np.abs(dd).max(1) > eps)[0]
                # expression shapes are always written (same blend shape order on every level
                # of detail, so the runtime can swap meshes without re-indexing)
                if len(nz) or name in FA.EXPRESSIONS:
                    out.append((name, nz, dd[nz], dnn[nz]))
            return out

        hi_src = None
        for lod in LODS:
            src, T2, uv, kind = head.mesh(lod)
            idx, w = top4(G_full[src])
            sh = shape_list(src)
            c.mesh(f"head_f{f}_{lod}", P[src], Nbase[src], uv, [(0, T2)], (idx, w), sh)
            if lod == "hi":
                hi_src, hi_T, hi_uv, hi_kind = src, T2, uv, kind
        # masks from the close-up head plus the simple eyeballs (the crowd heads show them)
        m_src, m_T, m_uv, m_kind = head.mesh("hi", eyes=True)
        imgs, _ = MK.face_masks(head, m_src, m_T, m_uv, m_kind, 512, female)
        for k, im in zip("ABCD", imgs):
            c.png(f"face_f{f}_{k}", ngp.png_bytes(im))
        log(f"heads f{f}: heads and masks")
        # anchors: eye centres, crown, ear lobes, eye radius and iris angle scale, hairline front
        lm = head.lm
        iris_deg = float(np.degrees(np.arcsin(min(0.0059 / lm.eye_r, 0.99))))
        if f == 0:
            iris_deg0 = iris_deg
        # landmarks on the face surface for the runtime painter (positions + their face UVs)
        hvP = P[lm.head_verts]

        def on_face(x, y):
            d = (hvP[:, 0] - x) ** 2 + (hvP[:, 1] - y) ** 2
            near = d < np.sort(d)[min(12, len(d) - 1)] + 1e-12
            return hvP[near][np.argmax(hvP[near][:, 2])]
        brows = []
        for s_, sx in (("L", -1.0), ("R", 1.0)):
            ce = lm.eye[s_]
            brows.append(on_face(ce[0] - sx * 0.017, ce[1] + 0.0165))
            brows.append(on_face(ce[0] + sx * 0.031, ce[1] + 0.0125))
        nostril = on_face(0.0, lm.nose_tip[1] - 0.016)
        corner = on_face(lm.mouth_w, lm.mouth[1])
        A = np.array([lm.eye["L"], lm.eye["R"], lm.crown, lm.lobe["L"], lm.lobe["R"],
                      [lm.eye_r, iris_deg, 0.0], lm.eye_mid, lm.top, lm.mouth, lm.nose_tip,
                      brows[0], brows[1], brows[2], brows[3], corner, nostril, lm.eye_front["L"], lm.eye_front["R"]])
        AU = FA.head_uv(A, lm, np.zeros(len(A), np.int64))
        AU[0], AU[1] = AU[16], AU[17]          # eye centres: where the eyes show on the face
        AU[8] = FA.head_uv(on_face(0.0, lm.mouth[1])[None], lm, np.zeros(1, np.int64))[0]
        c.mesh(f"anchors_f{f}", A, np.zeros_like(A), AU, [])
        # lashes
        V, T, UV, srcv = HR.lashes(head, female)
        idx, w = top4(G_full[srcv])
        # lash normals face forward and a little up (a flat up-normal caught the rim light)
        c.mesh(f"lashes_f{f}_hi", V, np.tile([0, 0.35, 0.94], (len(V), 1)), UV, [(0, T)], (idx, w), shape_list(srcv))
        # hair
        coll = HR.body_collider(fr)
        for style in HAIR_STYLES:
            V, T, hang = HR.hair_style(head, style, female, coll)
            N = O.vertex_normals(V, T, len(V))
            res = [T] + O.decimate(V, T, [max(60, int(len(T) * 0.45)), max(40, int(len(T) * 0.2))], normals=N)
            for lod, Tl in zip(LODS, res):
                used = np.unique(Tl)
                remap = -np.ones(len(V), np.int64)
                remap[used] = np.arange(len(used))
                Vl = V[used]
                if lod == "hi" and style in ("braids", "locs", "cornrows"):
                    # close-ups: the scalp plus real braided / twisted / row geometry
                    scalp = ~hang[used]
                    Ts = remap[Tl][scalp[remap[Tl]].all(1)]
                    us = np.unique(Ts)
                    rm = -np.ones(len(Vl), np.int64)
                    rm[us] = np.arange(len(us))
                    parts = [(Vl[us], N[used][us], HR.hair_uv(Vl[us], head), rm[Ts])]
                    parts += STR.braided_shell(head, style, female, coll) if style != "cornrows" else STR.cornrow_rows(head, female)
                    Vb, Nb, Ub, Tb = STR.merge(parts)
                    c.mesh(f"hair_{style}_f{f}_{lod}", Vb, Nb, Ub, [(0, Tb)])
                    continue
                c.mesh(f"hair_{style}_f{f}_{lod}", Vl, N[used], HR.hair_uv(Vl, head, hang[used]), [(0, remap[Tl])])
            # strand cards (close-ups)
            Vc, Nc, Uc, Tc = STR.style_cards(head, style, female)
            if len(Tc):
                c.mesh(f"hairc_{style}_f{f}_hi", Vc, Nc, Uc, [(0, Tc)])
        log(f"heads f{f}: hair")
        # Beard and brow cards: one root per card on the face; the runtime copies the skin
        # weights and blend shapes of that root from head_f{f}_hi (entry "<name>_src" holds, per
        # card vertex, the index of its root vertex in head_f{f}_hi, as x).
        from scipy.spatial import cKDTree
        hi_of = -np.ones(len(P), np.int64)
        hi_of[hi_src] = np.arange(len(hi_src))
        hi_tree = cKDTree(P[hi_src])

        def roots_in_hi(srcv):
            r = hi_of[srcv]
            miss = r < 0
            if miss.any():
                r[miss] = hi_tree.query(P[srcv[miss]])[1]
            return r

        def card_entry(name, V, N, UV, T, srcv):
            c.mesh(name, V, N, UV, [(0, T)])
            r = roots_in_hi(srcv).astype(float)
            c.mesh(name + "_src", np.stack([r, np.zeros_like(r), np.zeros_like(r)], 1), np.zeros((len(r), 3)), np.zeros((len(r), 2)), [])

        for style in BEARD_CARDS:
            card_entry(f"beardc_{style}_f{f}_hi", *STR.beard_cards(head, style, female))
        for k, th in enumerate(BROW_THICK):
            card_entry(f"brows_{k}_f{f}_hi", *STR.brow_cards(head, female, th))
        log(f"heads f{f}: beard and brow cards")
        for style in BEARDS:
            pc = HR.beard_piece(head, style, female)
            S = HR.beard_shell(head, pc, style)
            N = O.vertex_normals(S, pc.T, len(S))
            res = O.decimate(S, pc.T, [min(700, max(60, int(len(pc.T) * 0.5))), min(320, max(40, int(len(pc.T) * 0.22))), min(150, max(30, int(len(pc.T) * 0.1)))], normals=N)
            Wsrc = pc.W
            for lod, Tl in zip(LODS, res):
                used = np.unique(Tl)
                remap = -np.ones(len(S), np.int64)
                remap[used] = np.arange(len(used))
                Wl = Wsrc[used]
                idx, w = top4(Wl @ G_full)
                uv = FA.head_uv(S[used], lm, np.zeros(len(used), np.int64))
                # shapes: positions follow the face; normals approximately
                c.mesh(f"beard_{style}_f{f}_{lod}", S[used], N[used], uv, [(0, remap[Tl])], (idx, w), shape_list(Wl))
        log(f"heads f{f}: beards")
        for name, fn in (("beanie", HR.beanie), ("cap", HR.cap), ("bucket", lambda h, fe: HR.brimmed(h, fe, False)), ("sunhat", lambda h, fe: HR.brimmed(h, fe, True))):
            V, T = fn(head, female)
            N = O.vertex_normals(V, T, len(V))
            res = [T] + O.decimate(V, T, [max(60, int(len(T) * 0.45)), max(40, int(len(T) * 0.2))], normals=N)
            for lod, Tl in zip(LODS, res):
                used = np.unique(Tl)
                remap = -np.ones(len(V), np.int64)
                remap[used] = np.arange(len(used))
                c.mesh(f"hat_{name}_f{f}_{lod}", V[used], N[used], HR.hair_uv(V[used], head), [(0, remap[Tl])])
        for name, sun in (("clear", False), ("sun", True)):
            (V, T), lens = HR.glasses(head, sun)
            N = O.vertex_normals(V, T, len(V))
            groups = [(0, T)]
            Vs, Ns = [V], [N]
            if lens is not None:
                Vl, Tl = lens
                groups.append((1, Tl + len(V)))
                Vs.append(Vl)
                Ns.append(np.tile([0, 0, 1.0], (len(Vl), 1)))
            Va, Na = np.concatenate(Vs), np.concatenate(Ns)
            for lod in LODS:
                c.mesh(f"glasses_{name}_f{f}_{lod}", Va, Na, np.zeros((len(Va), 2)), groups)
        log(f"heads f{f}: hats and glasses")
    # one eyeball for both frames: texture angles scaled so the painted iris (30.5 degrees in
    # the eye texture) is a real 11.8 mm iris on this head's eyeball
    V, N, UV, T = HR.eyeball(iris_scale=30.5 / iris_deg0)
    c.mesh("eye", V, N, UV, [(0, T)])
    c.save(os.path.join(OUT, "people_heads.bytes"))


def main():
    quick = "--quick" in sys.argv
    os.makedirs(OUT, exist_ok=True)
    frames = {}
    if "--heads" in sys.argv:
        # heads only (the body files are left as they are)
        for f in (0, 1):
            frames[f] = (B.Frame(f), None)
        build_heads(frames)
        log("done (heads)")
        return
    for f in (0, 1):
        frames[f] = build_frame_bodies(f, quick)
    build_heads(frames)
    write_third_party()
    log("done")


def write_third_party():
    lines = ["# Third-party assets used by the people pipeline", "",
             "Every file below is read from the MakeHuman repository (github.com/makehumancommunity/makehuman,",
             "folder makehuman/data). The MakeHuman *application code* is AGPL-3 and is **not** used or copied;",
             "only these data files are read, each of which carries a CC0 1.0 notice (checked by",
             "`mhdata.license_ok` before use - a non-CC0 file stops the build).", "",
             "| File | Licence |", "|---|---|"]
    for k in sorted(M.USED):
        lines.append(f"| `{k}` | {M.USED[k]} |")
    import subprocess
    try:
        rev = subprocess.run(["git", "-C", M.MH_ROOT, "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()
    except Exception:
        rev = ""
    lines += ["", f"{len(M.USED)} files, all CC0 1.0 Universal (public domain dedication)."
              + (f" Source revision `{rev}`." if rev else ""), "",
              "The repository's LICENSE.ASSETS.md is the CC0 1.0 text; each file's header (or the json",
              "\"license\" field) states the CC0 release. Names of the source project are used here only",
              "to credit the data; nothing in the game is named after it or any other product.", "",
              "No third-party textures are shipped: all skin, cloth, hair and eye textures are painted at",
              "runtime by the game's own code (HumanTextures/HumanDetail) from masks this pipeline bakes.", "",
              "Round 5 (hair/beard/brow cards, braids, shoes' soles and laces, new garments and hats, fold",
              "maps) adds no third-party files: everything is generated by our own code (strands.py,",
              "shoes.py, clothes.py, hair.py) from the same CC0 head and body surfaces listed above."]
    with open(os.path.join(os.path.dirname(__file__), "THIRD_PARTY.md"), "w") as fh:
        fh.write("\n".join(lines) + "\n")


if __name__ == "__main__":
    main()
