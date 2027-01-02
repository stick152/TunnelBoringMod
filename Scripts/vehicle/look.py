"""A close look at some of a mesh's shells, numbered: what is that piece?

usage: look.py <PrefabName> <mesh> [--view left|right|front|back|top|q] [--ids 1,2,3] [--highlight 4,5]
               [--x lo,hi] [--y lo,hi] [--z lo,hi] [--max-size m] [--label-over m] [--texture] [-o name.png]
--ids shows only those; --x/--y/--z only shells whose centre is inside; --highlight paints those bright on grey.
"""
import argparse, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np

import meshlib as ml

numbers = lambda s: [int(x) for x in s.replace(',', ' ').split()]
span = lambda s: [float(x) for x in s.split(',')]
p = argparse.ArgumentParser()
p.add_argument('prefab')
p.add_argument('mesh')
p.add_argument('--view', default='left', choices=sorted(ml.VIEWS))
p.add_argument('--ids', type=numbers)
p.add_argument('--highlight', type=numbers)
p.add_argument('--x', type=span)
p.add_argument('--y', type=span)
p.add_argument('--z', type=span)
p.add_argument('--max-size', type=float, default=1e9)
p.add_argument('--label-over', type=float, default=0.03)
p.add_argument('--texture', action='store_true')
p.add_argument('-o', default='look.png')
a = p.parse_args()

m = ml.mesh(ml.load(a.prefab), a.mesh)
kept, labels = [], []
for i in range(ml.count(m)):
    lo, hi = ml.box(m, i)
    c, s = (lo + hi) / 2, hi - lo
    if a.ids is not None and i not in a.ids:
        continue
    if s.max() > a.max_size or any(r and not r[0] <= c[k] <= r[1] for k, r in enumerate((a.x, a.y, a.z))):
        continue
    kept.append(i)
    if s.max() >= a.label_over or a.ids is not None:
        labels.append((i, c))
if not kept:
    sys.exit('no shells left to draw')

sel = np.isin(m['lab'], kept)
col = m['col'] if a.texture else ml.colours(m['lab'])
if a.highlight:
    col = np.tile((170.0, 170.0, 170.0), (len(m['t']), 1))
    for k, i in enumerate(a.highlight):
        col[m['lab'] == i] = ((220, 40, 40), (40, 90, 220), (40, 160, 60), (220, 140, 30), (200, 30, 200))[k % 5]
out = ml.work(a.prefab, a.o)
ml.draw(m['v'], m['t'][sel], col[sel], a.view, (1800, 1300), () if a.texture else labels, f'{a.mesh} {a.view}').save(out)
print(len(kept), 'shells ->', out)
for i in (a.highlight or a.ids or []):
    lo, hi = ml.box(m, i)
    print(i, 'centre', np.round((lo + hi) / 2, 3).tolist(), 'size', np.round(hi - lo, 3).tolist(),
          'colour', np.round(m['col'][m['lab'] == i].mean(0)).astype(int).tolist())
