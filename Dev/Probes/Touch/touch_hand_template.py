"""Average the TouchHandSurvey rows of every rig into one hand per gesture, for touch_dent.cginc.

    python -I touch_hand_template.py <dir with <project>.tsv files>

Writes <dir>/summary.md (medians, spread, counts, outliers) and <dir>/touch_hand_template.cginc
(the constants the shader includes). Units are the viewpoint height, as the survey wrote them.
Joints come from the bones; fingertip ends, finger thickness and the palm from the sampled skin
(<project>.skin.bin), since a bone sits inside the skin and a tip bone stops short of it.
Left and right hands are pooled: both are in the hand's own mirrored frame (t toward the thumb,
p toward the palm). A rig whose hand is far from the rest (more than 1.6x or under 0.6x the median
hand length) is named and left out, so a chibi or a paw does not pull the average.
"""
import csv, glob, os, statistics, struct, sys
from collections import defaultdict

import numpy as np

GESTURES = ['-1', '0', '1', '2', '3', '4', '5', '6']
NAMES = {'-1': 'open', '0': 'relaxed', '1': 'fist', '2': 'thumbs up', '3': 'gun', '4': 'point', '5': 'victory', '6': 'rock'}
FINGERS = ['Thumb', 'Index', 'Middle', 'Ring', 'Little']
JOINTS = ['Proximal', 'Intermediate', 'Distal', 'Tip']
VOX = 0.0015            # the survey's voxel, in eye heights


def med(v):
    return statistics.median(v) if v else float('nan')


def iqr(v):
    if len(v) < 4:
        return float('nan')
    q = statistics.quantiles(v, n=4)
    return q[2] - q[0]


def num(x):
    return float('nan') if x == 'nan' else float(x)


def load(d):
    """The survey rows, each rig once, and the hands kept: those whose open hand, wrist to middle
    fingertip, is within 0.6x to 1.6x the median. Returns rows, keep, median length, dropped rigs."""
    # Prefab variants of one rig all measure the same; count each rig once.
    rows, seen = [], set()
    for f in sorted(glob.glob(os.path.join(d, '*.tsv'))):
        with open(f, encoding='utf-8') as fh:
            for r in csv.DictReader(fh, delimiter='\t'):
                k = (r['project'], r['avatar'], r['side'], r['kind'], r['gesture'], r['name'])
                if k not in seen:
                    seen.add(k)
                    rows.append(r)
    length = {}
    for r in rows:
        if r['kind'] == 'joint' and r['gesture'] == '-1' and r['name'] == 'MiddleTip':
            length[(r['project'], r['avatar'], r['side'])] = (num(r['f']) ** 2 + num(r['t']) ** 2 + num(r['p']) ** 2) ** 0.5
    typical = med(list(length.values()))
    keep = {k for k, v in length.items() if 0.6 * typical <= v <= 1.6 * typical}
    dropped = sorted({(k[0], k[1]) for k in length if k not in keep})
    return rows, keep, typical, dropped


def read_skin(path):
    data = open(path, 'rb').read()
    rec_t = np.dtype([('x', '<i2'), ('y', '<i2'), ('z', '<i2'), ('c', 'i1')])
    out, i = [], 0
    while i < len(data):
        n = shift = 0
        while True:
            b = data[i]
            i += 1
            n |= (b & 0x7f) << shift
            shift += 7
            if b < 0x80:
                break
        name = data[i:i + n].decode('utf-8')
        i += n
        side = 'R' if data[i] else 'L'
        gesture = struct.unpack_from('b', data, i + 1)[0]
        view, count = struct.unpack_from('<fi', data, i + 2)
        i += 10
        rec = np.frombuffer(data, dtype=rec_t, count=count, offset=i)
        i += 7 * count
        pts = np.stack([rec['x'], rec['y'], rec['z']], 1).astype(np.float64) * VOX
        out.append((name, side, gesture, pts, rec['c'].astype(np.int8)))
    return out


def load_hands(d, keep=None):
    if keep is None:
        keep = load(d)[1]
    hands, seen = [], set()
    for path in sorted(glob.glob(os.path.join(d, '*.skin.bin'))):
        project = os.path.basename(path)[:-len('.skin.bin')]
        for name, side, gesture, pts, code in read_skin(path):
            k = (project, name, side)
            if k not in keep or (k, gesture) in seen or len(pts) < 50:
                continue
            seen.add((k, gesture))
            hands.append((k, gesture, pts, code))
    return hands


def skin_fit(d, keep, joints):
    """From the sampled skin, per hand pose: where each fingertip's skin ends, each finger segment's
    skin radius, and in the open hand the palm as one capsule under each metacarpal, index to
    little (heel f, knuckle f, t, p, radius). joints[(hand, gesture, name)] are the bone points."""
    tips, radius, palm = defaultdict(list), defaultdict(list), defaultdict(list)
    for k, g, pts, code in load_hands(d, keep):
        for f, fi in enumerate(FINGERS):
            js = [joints.get((k, g, fi + jn)) for jn in JOINTS]
            if any(j is None for j in js):
                continue
            for s in range(3):
                a, b = js[s], js[s + 1]
                P = pts[code == 1 + 3 * f + s] - a
                L = np.linalg.norm(b - a)
                if len(P) < 10 or L < 1e-5:
                    continue
                u = (b - a) / L
                along = P @ u
                # The distal's far half is the fingertip's cap, not its girth.
                m = (along >= 0) & (along <= (L if s < 2 else 0.5 * L))
                if m.sum() >= 10:
                    radius[(f, s)].append(np.median(np.linalg.norm(P[m] - np.outer(along[m], u), axis=1)))
            # The tip: toward the farthest skin past the last knuckle, as far as the skin goes. Many
            # rigs weight the fingertip to the middle bone, so both bones' skin counts.
            a, u = js[2], js[3] - js[2]
            P = pts[(code == 2 + 3 * f) | (code == 3 + 3 * f)] - a
            P = P[P @ u > 0]
            if len(P) >= 10:
                dist = np.linalg.norm(P, axis=1)
                to = P[dist >= np.percentile(dist, 97)].mean(0)
                to /= np.linalg.norm(to)
                tips[(g, f)].append(a + to * np.percentile(P @ to, 98))
        if g != -1:
            continue
        Q = pts[code == 0]
        knuckles = [joints.get((k, g, fi + 'Proximal')) for fi in FINGERS[1:]]
        if len(Q) < 50 or any(x is None for x in knuckles):
            continue
        kt = np.array([x[1] for x in knuckles])
        band = np.argmin(np.abs(Q[:, 1:2] - kt[None, :]), axis=1)
        for i in range(4):
            B = Q[band == i]
            if len(B) < 20:
                continue
            p5, p95 = np.percentile(B[:, 2], [5, 95])
            r = (p95 - p5) / 2
            palm[i].append((np.percentile(B[:, 0], 2) + r, knuckles[i][0], kt[i], (p5 + p95) / 2, r))
    return tips, radius, palm


def main(d):
    rows, keep, typical, dropped = load(d)
    rigs = sorted({(k[0], k[1]) for k in keep})

    joint = defaultdict(lambda: ([], [], []))
    tips_from_bone = defaultdict(int)
    tips_total = defaultdict(int)
    body = defaultdict(lambda: ([], [], []))
    hand_joint = {}
    for r in rows:
        if (r['project'], r['avatar'], r['side']) not in keep:
            continue
        if r['kind'] == 'body':
            b = body[r['name']]
            for i, c in enumerate('ftp'):
                b[i].append(num(r[c]))
            continue
        if r['kind'] == 'joint':
            hand_joint[((r['project'], r['avatar'], r['side']), int(r['gesture']), r['name'])] = np.array(
                [num(r['f']), num(r['t']), num(r['p'])])
            j = joint[(r['gesture'], r['name'])]
            for i, c in enumerate('ftp'):
                j[i].append(num(r[c]))
            if r['name'].endswith('Tip'):
                tips_total[r['name']] += 1
                if r['extra'] == 'bone':
                    tips_from_bone[r['name']] += 1

    tips, radius, palm = skin_fit(d, keep, hand_joint)
    tip = {key: np.median(np.array(v), axis=0) for key, v in tips.items()}
    seg_r = {key: float(np.median(v)) for key, v in radius.items()}
    palm_m = [np.median(np.array(palm[i]), axis=0) for i in range(4)]

    out = []
    out.append('# Touch hand survey\n')
    out.append(f'{len(rigs)} rigs ({len(keep)} hands) from {len({r[0] for r in rigs})} projects. '
               f'Median wrist to middle fingertip, open: {typical:.4f} of the viewpoint height.\n')
    if dropped:
        out.append('Left out, hand far from the median: ' + ', '.join(f'{a} ({p})' for p, a in dropped) + '\n')
    out.append('\n## Shoulder from the chest bones (up, out), viewpoint heights\n')
    for name, (u, l, h) in sorted(body.items()):
        out.append(f'- {name}: up {med(u):.4f} (IQR {iqr(u):.4f}), out {med(l):.4f} (IQR {iqr(l):.4f}), '
                   f'chest to head {med(h):.4f}, n={len(u)}\n')
    out.append('\n## From the skin\n')
    for (f, s), v in sorted(radius.items()):
        out.append(f'- {FINGERS[f]} segment {s} radius {med(v):.4f} (IQR {iqr(v):.4f}), n={len(v)}\n')
    for i, fi in enumerate(FINGERS[1:]):
        out.append(f'- palm under {fi}: heel f {palm_m[i][0]:.4f}, knuckle f {palm_m[i][1]:.4f}, t {palm_m[i][2]:.4f}, '
                   f'p {palm_m[i][3]:.4f}, radius {palm_m[i][4]:.4f}, n={len(palm[i])}\n')
    for (g, f), v in sorted(tip.items()):
        out.append(f'- {NAMES[str(g)]} {FINGERS[f]} tip from skin {v[0]:.4f} {v[1]:.4f} {v[2]:.4f}, n={len(tips[(g, f)])}\n')
    out.append('\n## Tips from an end bone, not extrapolated\n')
    for name in sorted(tips_total):
        out.append(f'- {name}: {tips_from_bone[name]} of {tips_total[name]}\n')
    out.append('\n## Joints per gesture: median f, t, p (IQR)\n')
    for g in GESTURES:
        out.append(f'\n### {NAMES[g]} ({g})\n')
        for fi in FINGERS:
            for jn in JOINTS:
                f, t, p = joint[(g, fi + jn)]
                out.append(f'- {fi}{jn}: {med(f):.4f} {med(t):.4f} {med(p):.4f} '
                           f'({iqr(f):.4f} {iqr(t):.4f} {iqr(p):.4f}) n={len(f)}\n')
    with open(os.path.join(d, 'summary.md'), 'w', encoding='utf-8') as fh:
        fh.writelines(out)

    # The shader's table: 8 gestures x 5 fingers x 4 joints (the tips where the skin ends), then radii.
    lines = ['// Generated by Dev/Probes/Touch/touch_hand_template.py from the TouchHandSurvey of '
             f'{len(rigs)} rigs. Do not edit by hand.\n',
             '// Joint positions in the hand frame (f along the hand, t toward the thumb, p toward the palm),\n',
             '// in viewpoint heights. Gestures in the order -1 open, 0 relaxed, 1 fist, 2 thumbs up, 3 gun,\n',
             '// 4 point, 5 victory, 6 rock; fingers thumb to little; joints proximal, intermediate, distal, tip.\n',
             'static const float3 TouchHandJoint[160] = {\n']
    for g in GESTURES:
        for fi in FINGERS:
            for jn in JOINTS:
                f, t, p = joint[(g, fi + jn)]
                v = tip.get((int(g), FINGERS.index(fi))) if jn == 'Tip' else None
                f, t, p = (v[0], v[1], v[2]) if v is not None else (med(f), med(t), med(p))
                lines.append(f'    float3({f:.5f}, {t:.5f}, {p:.5f}),  // {NAMES[g]} {fi}{jn}\n')
    lines.append('};\n')
    lines.append('// Skin radius round each finger segment (proximal, intermediate, distal), thumb to little.\n')
    lines.append('static const float3 TouchFingerRadius[5] = {\n')
    for f in range(5):
        lines.append(f'    float3({seg_r[(f, 0)]:.5f}, {seg_r[(f, 1)]:.5f}, {seg_r[(f, 2)]:.5f}),\n')
    lines.append('};\n')
    lines.append('// The palm: one capsule under each metacarpal, index to little: heel f, knuckle f, t, p; then radii.\n')
    lines.append('static const float4 TouchPalm[4] = {\n')
    for i in range(4):
        lines.append(f'    float4({palm_m[i][0]:.5f}, {palm_m[i][1]:.5f}, {palm_m[i][2]:.5f}, {palm_m[i][3]:.5f}),\n')
    lines.append('};\n')
    lines.append('static const float4 TouchPalmRadius = float4(' + ', '.join(f'{palm_m[i][4]:.5f}' for i in range(4)) + ');\n')
    su = body.get('shoulder_from_chest', ([], [], []))
    lines.append('// The upper arm from the Chest bone: up along chest to head, then out to the side.\n')
    lines.append(f'static const float2 TouchShoulder = float2({med(su[0]):.5f}, {med(su[1]):.5f});\n')
    # HLSL refuses a comma before an initializer's closing brace.
    for i in range(1, len(lines)):
        if lines[i] == '};\n':
            lines[i - 1] = lines[i - 1].replace('),', ')', 1)
    with open(os.path.join(d, 'touch_hand_template.cginc'), 'w', encoding='utf-8', newline='\n') as fh:
        fh.writelines(lines)
    print(f'{len(rigs)} rigs, {len(keep)} hands, {len(dropped)} rigs left out; median hand {typical:.4f}')


if __name__ == '__main__':
    main(sys.argv[1])
