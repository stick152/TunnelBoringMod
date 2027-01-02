"""How far each steering joint opens over steer and axle travel: should be near nothing. usage: joints.py"""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

from rig import m, posed

def verts(i): return np.unique(m['t'][m['lab']==i])
worst={}
for values in [(0,0,0,0,s) for s in (-32,-15,0,15,32)] + [(0.2,-0.2,0,0,32),(-0.2,0.2,0,0,-32)]:
    v=posed(values)
    for name,rod,end in (('tie L',30,38),('tie R',30,36),('upper L',156,61),('upper R',166,64),('middle L',156,51),('middle R',166,50),('centre L',51,48),('centre R',49,50),('centre',48,125)):
        def gap(w): return np.sqrt(((w[verts(rod)][:,None]-w[verts(end)][None])**2).sum(2).min())
        g=gap(v)-gap(m['v']); worst[name]=max(worst.get(name,0),g)
print({k:f'{v*100:.1f} cm' for k,v in worst.items()})
