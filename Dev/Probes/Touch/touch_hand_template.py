"""Average the TouchHandSurvey rows of every rig into one hand per gesture, for touch_dent.cginc.

    python -I touch_hand_template.py <dir with <project>.tsv files>

Writes <dir>/summary.md (medians, spread, counts, outliers) and <dir>/touch_hand_template.cginc
(the constants the shader includes). Units are the viewpoint height, as the survey wrote them.
Left and right hands are pooled: both are in the hand's own mirrored frame (t toward the thumb,
p toward the palm). A rig whose hand is far from the rest (more than 1.6x or under 0.6x the median
hand length) is named and left out, so a chibi or a paw does not pull the average.
"""
import csv, glob, os, statistics, sys
from collections import defaultdict

GESTURES = ['-1', '0', '1', '2', '3', '4', '5', '6']
NAMES = {'-1': 'open', '0': 'relaxed', '1': 'fist', '2': 'thumbs up', '3': 'gun', '4': 'point', '5': 'victory', '6': 'rock'}
FINGERS = ['Thumb', 'Index', 'Middle', 'Ring', 'Little']
JOINTS = ['Proximal', 'Intermediate', 'Distal', 'Tip']


def med(v):
    return statistics.median(v) if v else float('nan')


def iqr(v):
    if len(v) < 4:
        return float('nan')
    q = statistics.quantiles(v, n=4)
    return q[2] - q[0]


def main(d):
    # Prefab variants of one rig all measure the same; count each rig once.
    rows, seen = [], set()
    for f in sorted(glob.glob(os.path.join(d, '*.tsv'))):
        with open(f, encoding='utf-8') as fh:
            for r in csv.DictReader(fh, delimiter='\t'):
                k = (r['project'], r['avatar'], r['side'], r['kind'], r['gesture'], r['name'])
                if k not in seen:
                    seen.add(k)
                    rows.append(r)
    num = lambda x: float('nan') if x == 'nan' else float(x)

    # Hand length per rig and side: wrist to the open hand's middle fingertip.
    length = {}
    for r in rows:
        if r['kind'] == 'joint' and r['gesture'] == '-1' and r['name'] == 'MiddleTip':
            length[(r['project'], r['avatar'], r['side'])] = (num(r['f']) ** 2 + num(r['t']) ** 2 + num(r['p']) ** 2) ** 0.5
    typical = med(list(length.values()))
    keep = {k for k, v in length.items() if 0.6 * typical <= v <= 1.6 * typical}
    dropped = sorted({(k[0], k[1]) for k in length if k not in keep})
    rigs = sorted({(k[0], k[1]) for k in keep})

    joint = defaultdict(lambda: ([], [], []))
    tips_from_bone = defaultdict(int)
    tips_total = defaultdict(int)
    thick = defaultdict(list)
    body = defaultdict(lambda: ([], [], []))
    for r in rows:
        if (r['project'], r['avatar'], r['side']) not in keep:
            continue
        if r['kind'] == 'body':
            b = body[r['name']]
            for i, c in enumerate('ftp'):
                b[i].append(num(r[c]))
            continue
        if r['kind'] == 'joint':
            j = joint[(r['gesture'], r['name'])]
            for i, c in enumerate('ftp'):
                j[i].append(num(r[c]))
            if r['name'].endswith('Tip'):
                tips_total[r['name']] += 1
                if r['extra'] == 'bone':
                    tips_from_bone[r['name']] += 1
        elif r['kind'] == 'thick':
            thick[r['name']].append(r)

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
    out.append('\n## Thickness, open hand: fingers p50 p25 p75 of the radius, palm p10 p50 p90\n')
    for name in sorted(thick):
        vals = [num(r['f']) for r in thick[name] if r['f'] != 'nan']
        lo = [num(r['t']) for r in thick[name] if r['t'] != 'nan']
        hi = [num(r['p']) for r in thick[name] if r['p'] != 'nan']
        out.append(f'- {name}: {med(vals):.4f} {med(lo):.4f} {med(hi):.4f}, n={len(vals)}\n')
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

    # The shader's table: 8 gestures x 5 fingers x 4 joints, then radii.
    def tv(name, i):
        v = [num(r['f' if i == 0 else 't' if i == 1 else 'p']) for r in thick.get(name, []) if r['f'] != 'nan']
        return med(v)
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
                lines.append(f'    float3({med(f):.5f}, {med(t):.5f}, {med(p):.5f}),  // {NAMES[g]} {fi}{jn}\n')
    lines.append('};\n')
    # A distal bone without a tip bone is measured from a point, so its skin reads as long as the
    # fingertip; the intermediate radius stands in for it.
    lines.append('// Skin radius round each finger segment (proximal, intermediate, distal), thumb to little.\n')
    lines.append('static const float3 TouchFingerRadius[5] = {\n')
    for fi in FINGERS:
        mid = tv(fi + "Intermediate", 0)
        lines.append(f'    float3({tv(fi + "Proximal", 0):.5f}, {mid:.5f}, {mid:.5f}),\n')
    lines.append('};\n')
    # Palm: the skin the hand bone owns, 10th to 90th percentile along p. x: its middle, y: half its thickness.
    pp = [med([num(r[c]) for r in thick.get('PalmP', [])]) for c in 'ftp']
    lines.append('// Palm skin across p: x its middle, y half its thickness.\n')
    lines.append(f'static const float2 TouchPalm = float2({(pp[0] + pp[2]) / 2:.5f}, {(pp[2] - pp[0]) / 2:.5f});\n')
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
