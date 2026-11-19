"""The AOT spike's tables (docs/spikes/browser-aot.md) from the runs' lines.

    python3 spikes/aot/compare.py desktop.txt name=run.txt [name=run.txt ...]

Each run's file holds "bench {json}" lines (several files may be joined for one name with commas: their medians are
taken together). Prints, per case, the median warm evaluate and mesh times; then every result or mesh that differs
from the desktop's.
"""
import json
import statistics
import sys


def load(paths):
    cases = {}
    for path in paths.split(','):
        for line in open(path):
            if line.startswith('bench {'):
                c = json.loads(line[6:])
                entry = cases.setdefault(c['case'], {'results': c['results'], 'mesh': c['mesh'], 'cold': [], 'warm': [], 'mesh_warm': [], 'cold_mesh': []})
                if entry['results'] != c['results'] or entry['mesh'] != c['mesh']:
                    entry.setdefault('unstable', True)
                entry['cold'].append(c['evaluate'][0])
                entry['warm'] += c['evaluate'][1:]
                if c['meshing']:
                    entry['cold_mesh'].append(c['meshing'][0])
                    entry['mesh_warm'] += c['meshing'][1:]
    return cases


def med(xs):
    return statistics.median(xs) if xs else 0.0


desktop = load(sys.argv[1])
runs = [(a.split('=', 1)[0], load(a.split('=', 1)[1])) for a in sys.argv[2:]]
names = ['desktop'] + [n for n, _ in runs]
all_runs = [desktop] + [r for _, r in runs]

print('case | ' + ' | '.join(f'{n} eval+mesh' for n in names))
totals = [0.0] * len(names)
for case in desktop:
    row = []
    for i, r in enumerate(all_runs):
        c = r.get(case)
        if c is None:
            row.append('missing')
            continue
        t = med(c['warm']) + med(c['mesh_warm'])
        totals[i] += t
        row.append(f'{med(c["warm"]):.1f}+{med(c["mesh_warm"]):.1f}')
    if not case.startswith('file/0.2/operations/'):
        print(case + ' | ' + ' | '.join(row))
print('TOTAL (all cases, warm medians) | ' + ' | '.join(f'{t:.0f}' for t in totals))

# The first run of the first case: the cold start of Kerf's code.
for n, r in zip(names, all_runs):
    first = next(iter(r.values()), None)
    if first:
        print(f'cold first case {n}: eval {first["cold"]} mesh {first["cold_mesh"]}')

print('\nDIFFERENCES from the desktop:')
for n, r in runs:
    for case, d in desktop.items():
        c = r.get(case)
        if c is None:
            print(f'{n} {case}: missing')
            continue
        for k, v in d['results'].items():
            if c['results'].get(k) != v:
                print(f'{n} {case} node {k}: desktop {v!r} browser {c["results"].get(k)!r}')
        if c['mesh'] != d['mesh']:
            print(f'{n} {case} mesh: desktop {d["mesh"]} browser {c["mesh"]}')
        if c.get('unstable'):
            print(f'{n} {case}: results changed between runs')
