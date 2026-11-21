"""
Builds people shapes from the CC0 MakeHuman base mesh and targets.

The macro sliders (gender, age, muscle, weight, height, proportions, ancestry blend, breast
size/firmness) are turned into weights on the CC0 macro targets with our own interpolation:
each slider value picks the two neighbouring key targets with linear weights, and combined
targets get the product of their sliders' weights. Detail targets (nose, jaw, ...) are added
on top with plain weights. Everything is in MakeHuman's frame and units until `to_unity`.
"""
import numpy as np

import mhdata as M

BASE = None


def base():
    global BASE
    if BASE is None:
        BASE = M.Obj(M.path("3dobjs", "base.obj"))
    return BASE


def _lin3(v, names):
    """Weights for a 0..1 slider over three keys at 0, 0.5, 1."""
    if v < 0.5:
        return {names[0]: 1 - v / 0.5, names[1]: v / 0.5}
    return {names[1]: (1 - v) / 0.5, names[2]: (v - 0.5) / 0.5}


def age_slider(years):
    """MakeHuman's age convention: 1 y -> 0, 11 y -> 0.1875, 25 y -> 0.5, 90 y -> 1."""
    if years < 11:
        return (years - 1) / 10 * 0.1875
    if years < 25:
        return 0.1875 + (years - 11) / 14 * (0.5 - 0.1875)
    return min(1.0, 0.5 + (years - 25) / 65 * 0.5)


def age_keys(years):
    a = age_slider(years)
    if a < 0.1875:
        return {"baby": 1 - a / 0.1875, "child": a / 0.1875}
    if a < 0.5:
        t = (a - 0.1875) / (0.5 - 0.1875)
        return {"child": 1 - t, "young": t}
    t = (a - 0.5) / 0.5
    return {"young": 1 - t, "old": t}


class Params(dict):
    """gender 0 female .. 1 male, age (years), muscle 0..1, weight 0..1, height 0..1,
    proportions 0..1, race {african, asian, caucasian} summing to 1, cup 0..1, firm 0..1,
    details [(target, weight), ...]."""

    def __init__(self, **kw):
        super().__init__(gender=1.0, age=25.0, muscle=0.5, weight=0.5, height=0.5, proportions=0.5,
                         race=None, cup=0.5, firm=0.5, details=())
        self.update(kw)
        if self["race"] is None:
            self["race"] = {"african": 1 / 3, "asian": 1 / 3, "caucasian": 1 / 3}


def macro_targets(p):
    """[(target path, weight)] for the macro sliders of `p`."""
    out = []
    g = {"female": 1 - p["gender"], "male": p["gender"]}
    ages = age_keys(p["age"])
    mus = _lin3(p["muscle"], ["minmuscle", "averagemuscle", "maxmuscle"])
    wts = _lin3(p["weight"], ["minweight", "averageweight", "maxweight"])
    for gk, gw in g.items():
        if gw <= 0:
            continue
        for ak, aw in ages.items():
            if aw <= 0:
                continue
            for mk, mw in mus.items():
                for wk, ww in wts.items():
                    w = gw * aw * mw * ww
                    if w > 1e-6:
                        out.append((f"macrodetails/universal-{gk}-{ak}-{mk}-{wk}.target", w))
                        # height and proportions ride on the same keys
                        h = p["height"]
                        if h != 0.5:
                            out.append((f"macrodetails/height/{gk}-{ak}-{mk}-{wk}-{'maxheight' if h > 0.5 else 'minheight'}.target", w * abs(h - 0.5) * 2))
                        pr = p["proportions"]
                        if pr != 0.5 and ak != "baby":
                            out.append((f"macrodetails/proportions/{gk}-{ak}-{mk}-{wk}-{'idealproportions' if pr > 0.5 else 'uncommonproportions'}.target", w * abs(pr - 0.5) * 2))
                        if gk == "female" and ak != "baby":
                            cups = _lin3(p["cup"], ["mincup", "averagecup", "maxcup"])
                            firms = _lin3(p["firm"], ["minfirmness", "averagefirmness", "maxfirmness"])
                            for ck, cw in cups.items():
                                for fk, fw in firms.items():
                                    if ck == "averagecup" and fk == "averagefirmness":
                                        continue
                                    if cw * fw > 1e-6:
                                        out.append((f"breast/{gk}-{ak}-{mk}-{wk}-{ck}-{fk}.target", w * cw * fw))
            for race, rw in p["race"].items():
                if rw > 0:
                    out.append((f"macrodetails/{race}-{gk}-{ak}.target", gw * aw * rw))
    return out


def deltas(targets, n=None):
    """Sum of weighted targets as a dense (n, 3) delta array."""
    n = n or len(base().V)
    d = np.zeros((n, 3))
    for t, w in targets:
        if w == 0:
            continue
        i, dd = M.target(t)
        d[i] += dd * w
    return d


def shape(p):
    """Vertex positions (MakeHuman frame) for params p."""
    return base().V + deltas(macro_targets(p) + list(p["details"]))
