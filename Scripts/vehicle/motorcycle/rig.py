"""Which shells of the motorcycle move, and how: the shared facts of shape_emit.py and pose.py."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

import meshlib as ml

ALL=ml.load('VMotorcycleP')
def mesh(n): return ml.mesh(ALL,n)
M=mesh('bike_LOD0')
def pts(m,i): return m['v'][np.unique(m['t'][m['lab']==i])]
P={i:pts(M,i) for i in range(M['lab'].max()+1)}
BOX={i:(p.min(0),p.max(0)) for i,p in P.items()}
CRANK=np.array([0.5937,0.1761])
TUBES=[276,278,279,280,281,283,284,285,286,287,288,290,291,292,294,297]
RODS=[]   # (middle of the tube, its axis outward)
for i in TUBES:
    p=P[i]; c=(BOX[i][0]+BOX[i][1])/2
    ax=np.linalg.svd(p-p.mean(0),full_matrices=False)[2][0]; ax/=np.linalg.norm(ax)
    if np.dot(ax[1:],c[1:]-CRANK)<0: ax=-ax
    RODS.append((c,ax))
def rod_of(i):
    lo,hi=BOX[i]; c=(lo+hi)/2
    if (hi-lo).max()>0.2: return -1
    for k,(m,a) in enumerate(RODS):
        along=(c-m)@a; side=np.linalg.norm(c-m-a*along)
        if side<0.012 and -0.16<along<0.125: return k
    return -1
