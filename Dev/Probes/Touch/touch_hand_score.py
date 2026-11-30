"""Score the Touch hand template against the real hands TouchHandSurvey sampled.

    python touch_hand_score.py <survey dir> [template.cginc] [--ceiling]

Each real hand (its posed skin as voxels, <project>.skin.bin) and the template's capsules for the
same gesture are pressed into the same surface from the same side, in the same hand frame. Two
scores. Reach: how far apart the two first contacts are, in mm along the press (positive: the
template touches first). Shape: each pressed 10 mm past its own first contact, their prints
compared by overlap (shared footprint over the combined one, footprint = deeper than 1 mm) and the
median depth difference over the combined footprint. Scoring both at one placement mixes the two:
avatar hands differ in thickness by more than the press, so even two real hands barely overlap.
Millimetres are for a 1.55 m eye height. Prints the median over hands for every gesture, press and
surface. --ceiling also scores real hands against each other: the best a single fixed hand can do.
"""
import os
import re
import sys
import glob

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from touch_hand_template import VOX, load, load_hands  # noqa: E402

MM = 1550.0             # eye heights to mm at 1.55 m
DEPTH = 10 / MM         # press depth
FOOT = 1 / MM           # footprint threshold
NAMES = {-1: 'open', 0: 'relaxed', 1: 'fist', 2: 'thumbs up', 3: 'gun', 4: 'point', 5: 'victory', 6: 'rock'}

# Presses: palm first (along p) or fingers first (along f). Each has two in-plane axes.
PRESSES = {
    'palm': (np.array([0, 0, 1.0]), np.array([1, 0, 0.0]), np.array([0, 1, 0.0])),
    'front': (np.array([1, 0, 0.0]), np.array([0, 1, 0.0]), np.array([0, 0, 1.0])),
}
# Surfaces: a flat plate, a 30 cm ball (a chest or belly), a 9 cm cylinder across the hand (an
# arm), the 18 cm test ball.
SURFACES = {'plate': None, 'ball30': ('ball', 150 / MM), 'arm9': ('arm', 45 / MM), 'ball18': ('ball', 90 / MM)}


def load_template(path):
    text = open(path).read()
    v = [[float(x) for x in m.split(',')] for m in re.findall(r'float[234]\(([^)]*)\)', text)]
    T = {'J': np.array(v[:160]).reshape(8, 5, 4, 3), 'R': np.array(v[160:165])}
    if 'TouchPalmRadius' in text:
        T['palm4'], T['palmR'] = np.array(v[165:169]), np.array(v[169])
    else:
        T['palm'] = v[165]          # the first template: two capsules, middle and half thickness
    return T


def capsules(T, gesture):
    """The shader's capsules (touch_dent.cginc, TouchHand) in the hand frame, eye heights."""
    if 'caps' in T:
        return T['caps'](gesture)
    J, R = T['J'][gesture + 1], T['R']
    if 'palmR' in T:
        caps = [(np.array([c[0], c[2], c[3]]), np.array([c[1], c[2], c[3]]), r) for c, r in zip(T['palm4'], T['palmR'])]
    else:
        px, pr = T['palm']
        a, pd = np.array([1, 0, 0.0]), np.array([0, 0, 1.0])
        index, little = J[1, 0], J[4, 0]
        lift = pd * px
        heel = a * pr + lift
        caps = [(heel + index * 0.4, index + lift, pr), (heel + little * 0.4, little + lift, pr)]
    for f in range(5):
        j0, j1, j2, j3 = J[f]
        r = R[f]
        tip = j3 - j2
        j3 = j3 - tip * (r[2] / max(np.linalg.norm(tip), r[2] * 1.5))
        caps += [(j0, j1, r[0]), (j1, j2, r[1]), (j2, j3, r[2])]
    return caps


def voxelize(caps):
    """Capsule skins on the survey's voxel grid, a shell like the sampled skin: a solid cloud would
    put its 99.9th percentile deeper inside than a shell does. The half voxel matches how a skin
    voxel is kept."""
    cells = []
    for a, b, r in caps:
        a, b = np.asarray(a, float), np.asarray(b, float)
        lo = np.floor((np.minimum(a, b) - r) / VOX) - 1
        hi = np.ceil((np.maximum(a, b) + r) / VOX) + 1
        g = np.stack(np.meshgrid(*[np.arange(lo[i], hi[i] + 1) for i in range(3)], indexing='ij'), -1).reshape(-1, 3) * VOX
        ab = b - a
        u = np.clip((g - a) @ ab / max(ab @ ab, 1e-12), 0, 1)
        dist = np.linalg.norm(g - (a + u[:, None] * ab), axis=1)
        cells.append(g[(dist <= r + 0.5 * VOX) & (dist >= r - VOX)])
    return np.unique(np.round(np.concatenate(cells) / VOX).astype(np.int32), axis=0) * VOX


def pressed(P, press, surface, s):
    """Lateral position on the surface and depth into it for each point, surface placed at s."""
    d, e1, e2 = PRESSES[press]
    if SURFACES[surface] is None:
        return np.stack([P @ e1, P @ e2], 1), P @ d - s
    kind, R = SURFACES[surface]
    w = P - d * s
    if kind == 'ball':
        near = np.maximum(-(w @ d), 1e-6)
        return R * np.stack([w @ e1, w @ e2], 1) / near[:, None], R - np.linalg.norm(w, axis=1)
    axis = np.array([0, 1, 0.0])           # across the hand, along t
    other = e1 if not np.allclose(e1, axis) else e2
    radial = w - np.outer(w @ axis, axis)
    return np.stack([w @ axis, R * np.arctan2(radial @ other, -(radial @ d))], 1), R - np.linalg.norm(radial, axis=1)


def deepest(x):
    # The 99.9th percentile, so a stray voxel does not decide where a hand first touches.
    return np.partition(x, int(len(x) * 0.999))[int(len(x) * 0.999)]


def place(P, press, surface):
    """Where the surface goes for the hand's deepest point to sit DEPTH into it."""
    d = PRESSES[press][0]
    top = deepest(P @ d)
    if SURFACES[surface] is None:
        return top - DEPTH
    R = SURFACES[surface][1]
    lo, hi = top + R - DEPTH - 0.05, top + R + 0.01
    for _ in range(40):
        mid = (lo + hi) / 2
        if deepest(pressed(P, press, surface, mid)[1]) > DEPTH:
            lo = mid
        else:
            hi = mid
    return (lo + hi) / 2


def depth_map(lat, depth):
    m = depth > 0
    if not m.any():
        return np.zeros(0, np.int64), np.zeros(0)
    k = np.floor(lat[m] / VOX).astype(np.int64)
    key = (k[:, 0] + 100000) * 200001 + (k[:, 1] + 100000)
    order = np.argsort(key)
    key, dep = key[order], depth[m][order]
    uniq, start = np.unique(key, return_index=True)
    return uniq, np.maximum.reduceat(dep, start)


def compare(real, model, press, surface):
    sr, sm = place(real, press, surface), place(model, press, surface)
    kr, dr = depth_map(*pressed(real, press, surface, sr))
    km, dm = depth_map(*pressed(model, press, surface, sm))
    keys = np.union1d(kr, km)
    vr = np.zeros(len(keys))
    vm = np.zeros(len(keys))
    vr[np.searchsorted(keys, kr)] = dr
    vm[np.searchsorted(keys, km)] = dm
    fr, fm = vr > FOOT, vm > FOOT
    union = fr | fm
    reach = (sm - sr) * MM
    if not union.any():
        return float('nan'), float('nan'), reach
    return (fr & fm).sum() / union.sum(), float(np.median(np.abs(vr - vm)[union])) * MM, reach


def score(hands, T, configs=None):
    """Median overlap and depth error per (gesture, press, surface), and per hand for the fit."""
    configs = configs or [(p, s) for p in PRESSES for s in SURFACES]
    models = {}
    per = {}
    for k, gesture, pts, _ in hands:
        if gesture not in models:
            models[gesture] = voxelize(capsules(T, gesture))
        for press, surface in configs:
            per.setdefault((gesture, press, surface), []).append(compare(pts, models[gesture], press, surface))
    return per


def table(per):
    lines = [f'{"gesture":10} {"press":6} {"surface":7} {"overlap":>8} {"depth mm":>9} {"reach mm":>9} {"|reach|":>8} {"hands":>6}']
    for (g, press, surface), v in sorted(per.items()):
        a = np.array(v, float)
        lines.append(f'{NAMES[g]:10} {press:6} {surface:7} {np.nanmedian(a[:, 0]):8.2f} {np.nanmedian(a[:, 1]):9.1f} '
                     f'{np.nanmedian(a[:, 2]):+9.1f} {np.nanmedian(np.abs(a[:, 2])):8.1f} {len(a):6d}')
    return '\n'.join(lines)


def ceiling(hands, configs, sample=40):
    """Every one of `sample` real hands as the fixed template for the others; the best one's score."""
    rng = np.random.default_rng(7)
    out = {}
    for g in sorted({h[1] for h in hands}):
        group = [h for h in hands if h[1] == g]
        if len(group) > sample:
            group = [group[i] for i in rng.choice(len(group), sample, replace=False)]
        for press, surface in configs:
            best = None
            for cand in group:
                res = np.array([compare(h[2], cand[2], press, surface) for h in group if h is not cand], float)
                m = (np.nanmedian(res[:, 0]), np.nanmedian(res[:, 1]), np.nanmedian(np.abs(res[:, 2])))
                if best is None or m[0] > best[0]:
                    best = m
            out[(g, press, surface)] = best
    return out


if __name__ == '__main__':
    d = sys.argv[1]
    tpl = next((a for a in sys.argv[2:] if a.endswith('.cginc')), os.path.join(d, 'touch_hand_template.cginc'))
    hands = load_hands(d)
    print(f'{len(hands)} hand poses from {len({h[0] for h in hands})} hands')
    per = score(hands, load_template(tpl))
    print(table(per))
    if '--ceiling' in sys.argv:
        heads = [('palm', 'plate'), ('front', 'plate')]
        for (g, press, surface), (o, e, r) in sorted(ceiling(hands, heads).items()):
            print(f'ceiling {NAMES[g]:10} {press:6} {surface:7} {o:8.2f} {e:9.1f} {"":9} {r:8.1f}')
