"""Makes MotoShape.cs from the model. usage: shape_emit.py [--write]   (dump VMotorcycleP first)
Without --write it only says whether the repo's file is what this would make."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

from emit import finish
from rig import BOX, CRANK, P, RODS, mesh, pts
from roles import OFF, TAPPETS, role

rows=[]
for i in sorted(P):
    lo,hi=BOX[i][0]-OFF,BOX[i][1]-OFF
    rows.append('            P(%s, %s),'%(role.get(i,'None'),', '.join('%.3ff'%x for x in list(lo)+list(hi))))
# the valve gear: middle and axis of each rod, and which cylinder and valve it is
ang=[np.degrees(np.arctan2(a[1],a[2]))%360 for m,a in RODS]
cyl=[int(round(((x-ang[0])%360)/45))%8 for x in ang]
valve=[]
for k,(m,a) in enumerate(RODS):
    o=[j for j in range(16) if cyl[j]==cyl[k] and j!=k]
    assert len(o)==1,(k,o)
    r=m[1:]-CRANK; d=a[1:]/np.linalg.norm(a[1:])
    valve.append(0 if r[0]*d[1]-r[1]*d[0]>RODS[o[0]][0][1:].__sub__(CRANK)[0]*d[1]-(RODS[o[0]][0][1:]-CRANK)[1]*d[0] else 1)
def v(x): return 'new[] { %s }'%', '.join('%.4ff'%q for q in x)
axes=',\n'.join('            '+v(a) for m,a in RODS)
# each tappet's own axis and the point its neck starts at
tap=[]
for i in TAPPETS:
    p=P[i]; c=p.mean(0); ax=np.linalg.svd(p-c,full_matrices=False)[2][0]
    if np.dot(ax[1:],c[1:]-CRANK)<0: ax=-ax
    t=(p-c)@ax; lv=np.unique(np.round(t,3))
    base=p[t<t.min()+0.002].mean(0)
    at=(p-base)@ax
    neck=base+ax*0.027
    print(i,np.round(ax,3),'length',round(float(at.max()-at.min()),3),'neck verts',int((at>0.027).sum()),'of',len(p))
    tap.append((neck-OFF,ax))
necks=',\n'.join('            '+v(list(n)+list(a)) for n,a in tap)
cs='''namespace TunnelBoringMod
{
    /// <summary>
    /// Which of the player motorcycle's pieces is which. The table is every piece of the model's full-detail main mesh (low and high corners, in the
    /// mesh's own space: right, up, forward); a piece of any level of detail is what the piece nearest to it is. Made from the game's model by
    /// measuring it. Game-free, unit-tested.
    /// </summary>
    internal static class MotoShape
    {
        internal const int None = 0, Engine = 1, ChainRear = 3, ChainPrimary = 4, Sprocket = 5;
        internal const int Arm = 6, Shock = 7;   // the rear end
        internal const int Rods = 16, Rod = 100, Tappet = 200;   // Rod + k and Tappet + k: one valve's gear

        private struct Piece
        {
            public int Role;
            public float[] Box;
        }

        private const float Near = 0.04f;

        /// <summary>What the piece with these corners is.</summary>
        internal static int Match(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var best = float.MaxValue;
            var found = None;
            foreach (var p in Pieces)
            {
                var b = p.Box;
                var away = Off(x0, x1, b[0], b[3]) + Off(y0, y1, b[1], b[4]) + Off(z0, z1, b[2], b[5]);
                if (away >= best) continue;
                best = away;
                found = p.Role;
            }

            return best < Near ? found : None;
        }

        // how far apart two spans are: their middles, and their lengths
        private static float Off(float lo, float hi, float otherLo, float otherHi) =>
            System.Math.Abs(lo + hi - otherLo - otherHi) / 2f + System.Math.Abs(hi - lo - (otherHi - otherLo));

        // which of the eight cylinders, going round the crank, and which of its two valves
        internal static readonly int[] Cylinder = { CYL };
        internal static readonly int[] Valve = { VALVE };

        /// <summary>Each rod's axis, pointing away from the crank.</summary>
        internal static readonly float[][] RodAxis =
        {
AXES
        };

        /// <summary>Each tappet: a point where its neck starts (x y z) and its axis (x y z).</summary>
        internal static readonly float[][] TappetNeck =
        {
NECKS
        };

        private static Piece P(int role, float x0, float y0, float z0, float x1, float y1, float z1) =>
            new Piece { Role = role, Box = new[] { x0, y0, z0, x1, y1, z1 } };

        private static readonly Piece[] Pieces =
        {
ROWS
        };
    }
}
'''
cs=cs.replace('CYL',', '.join(map(str,cyl))).replace('VALVE',', '.join(map(str,valve))).replace('AXES',axes).replace('NECKS',necks).replace('ROWS','\n'.join(rows))
finish('MotoShape.cs',cs)
print('cyl',cyl,'valve',valve)
from collections import Counter
def match(lo,hi):
    best,f=9,'None'
    for i in P:
        a=BOX[i][0]-OFF; b=BOX[i][1]-OFF
        d=sum(abs(lo[k]+hi[k]-a[k]-b[k])/2+abs(hi[k]-lo[k]-(b[k]-a[k])) for k in range(3))
        if d<best: best,f=d,role.get(i,'None')
    return f if best<0.04 else 'None'
for name in ['bike_LOD0','bike_LOD1','bike_LOD2']:
    m=mesh(name); n=Counter()
    for i in range(m['lab'].max()+1):
        p=pts(m,i)-OFF; r=match(p.min(0),p.max(0)); n['Rod' if r.startswith('Rod') else 'Tappet' if r.startswith('Tappet') else r]+=1
    print(name,dict(n))
# kickstand pivot: the middle of its upper end
p=P[180]; top=p[p[:,2]>p[:,2].max()-0.025]; print('kick pivot (mesh)',np.round(top.mean(0)-OFF,3),'foot',np.round(p[p[:,2]<p[:,2].min()+0.025].mean(0)-OFF,3))
print('crank',CRANK-OFF[1:])
