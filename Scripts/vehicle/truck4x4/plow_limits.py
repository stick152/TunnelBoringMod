"""The V-plow: every wing angle and lift tried for parts crossing (truck, bumper, wheels, each other, rams). usage: plow_limits.py
The shape to copy for any new moving attachment: measure its limits here before writing them into the C#."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

import meshlib as ml

allm = ml.load('VTruck4x4P')


def get(name):
    return ml.mesh(allm, name)


def shells(m):
    return m['v'], m['t'], m['lab']


# which plow shell is which, as Truck4x4PlowShape does it
def match(lo,hi):
    right, left = lo[0]>0.01, hi[0]<-0.01
    if not right and not left: return 'frame'
    near, far = (lo[0],hi[0]) if right else (-hi[0],-lo[0])
    if hi[1]-lo[1]<.12 and .45<far-near<.7 and near>.15 and far<.95 and hi[2]<2.8: return 'ram'
    if hi[2]>2.5: return 'R' if right else 'L'
    return 'frame'
def ry(a):
    a=np.radians(a); return np.array([[np.cos(a),0,np.sin(a)],[0,1,0],[-np.sin(a),0,np.cos(a)]])
def rx(a):
    a=np.radians(a); return np.array([[1,0,0],[0,np.cos(a),-np.sin(a)],[0,np.sin(a),np.cos(a)]])
post=np.array([0,0,3.07]); pins=np.array([0,.673,2.196])
def between(a,b):
    a=a/np.linalg.norm(a); b=b/np.linalg.norm(b); k=np.cross(a,b); c=a@b
    K=np.array([[0,-k[2],k[1]],[k[2],0,-k[0]],[-k[1],k[0],0]]); return np.eye(3)+K+K@K/(1+c)
PLATES=[4,5]; BARS=[128,133,134,141,144]; MOUNT=[131,142,143]
def tris(m,keep=None,drop=()):
    v,t,l=shells(m)
    sel=~np.isin(l,list(drop))
    if keep is not None: sel&=np.isin(l,list(keep))
    return v[t[sel]]
body=get('4X4body_LOD0')
truck=np.concatenate([tris(body,drop=PLATES+BARS+MOUNT), tris(get('4X4undercarriage_LOD0'))])
truck=truck[truck[:,:,2].max(1)>1.7]
bumper=tris(body,keep=PLATES+BARS)
# front wheels at full steer and travel
wheels=[]
for k,side in (('Wheel0',-1),('Wheel1',1)):
    w=next(x for x in allm if x['path'].endswith('4X4truckWheels_LOD0') and k in x['path'])
    tv=w['v'][w['t']]; c=(tv.reshape(-1,3).min(0)+tv.reshape(-1,3).max(0))/2
    pin=np.array([np.sign(c[0])*.98,.64,1.43])
    for steer in (-30,0,30):
        for lift in (-.3,0,.45):
            wheels.append((tv-pin)@ry(steer).T+pin+[0,lift,0])
wheels=np.concatenate(wheels); wheels=wheels[wheels[:,:,2].max(1)>2.0]
m=get('Plow/4X4plow_LOD0'); v,t,l=shells(m)
G={'L':[],'R':[],'frame':[]}; rams=[]
for s in range(l.max()+1):
    p=v[t[l==s].ravel()]; k=match(p.min(0),p.max(0))
    if k=='ram': rams.append((s,np.sign(p[:,0].mean()),p[:,1].min()>.6))
    else: G[k].append(s)
G={k:v[t[np.isin(l,a)]] for k,a in G.items()}
def eyes(side,up):
    return (np.array((.25,.858,2.319) if up else (.239,.361,2.441))*[side,1,1], np.array((.861,.906,2.545) if up else (.75,.359,2.723))*[side,1,1])
def wingT(side,a): return ry(25.6-a) if side<0 else ry(a-25.6)
def about(x,R,o): return (x-o)@R.T+o
def ram(s,side,up,a):
    foot,eye=eyes(side,up); now=about(eye,wingT(side,a),post); along=eye-foot; L=np.linalg.norm(along); line=along/L
    R=between(along,now-foot); longer=np.linalg.norm(now-foot)-L
    tv=v[t[l==s]]; u=(tv-foot)@line; near=u.min(1); far=u.max(1)
    out=[]
    for sel,share,slides,thick in ((near<.1,0,False,1),(near>=.1,1,False,1),((near<.1)&(far>.2),1/3,True,.96),((near>.2)&(far<L-.04),2/3,False,.92),((near>.2)&(far<L-.04),1/3,False,.85)):
        on=max(longer,0)*share if slides else (longer*share if longer>=0 else (longer if share>0 else 0))
        p=tv[sel]; mid=foot+((p-foot)@line)[...,None]*line; p=mid+(p-mid)*thick+line*on
        out.append((p.reshape(-1,3)-foot)@R.T+foot)
    return np.concatenate(out).reshape(-1,3,3), np.linalg.norm(now-foot), (foot,now)
def crosses(A,B):
    """points where an edge of A goes through a triangle of B"""
    if len(A)==0 or len(B)==0: return np.zeros((0,3))
    lo=np.maximum(A.reshape(-1,3).min(0),B.reshape(-1,3).min(0)); hi=np.minimum(A.reshape(-1,3).max(0),B.reshape(-1,3).max(0))
    if (lo>hi).any(): return np.zeros((0,3))
    A=A[((A.max(1)>=lo)&(A.min(1)<=hi)).all(1)]; B=B[((B.max(1)>=lo)&(B.min(1)<=hi)).all(1)]
    if len(A)==0 or len(B)==0: return np.zeros((0,3))
    E=np.concatenate([A[:,[0,1]],A[:,[1,2]],A[:,[2,0]]])
    elo,ehi=E.min(1),E.max(1); blo,bhi=B.min(1),B.max(1)
    hits=[]
    for i in range(0,len(E),400):
        over=((elo[i:i+400,None]<=bhi[None])&(ehi[i:i+400,None]>=blo[None])).all(2)
        ei,bi=np.nonzero(over)
        if len(ei)==0: continue
        o=E[i+ei,0]; d=E[i+ei,1]-o; a=B[bi,0]; e1=B[bi,1]-a; e2=B[bi,2]-a
        p=np.cross(d,e2); det=(e1*p).sum(1); ok=np.abs(det)>1e-10; det=np.where(ok,det,1)
        s=o-a; u=(s*p).sum(1)/det; q=np.cross(s,e1); w=(d*q).sum(1)/det; tt=(e2*q).sum(1)/det
        h=ok&(u>=0)&(w>=0)&(u+w<=1)&(tt>=0)&(tt<=1)
        hits.append(o[h]+d[h]*tt[h,None])
    return np.concatenate(hits) if hits else np.zeros((0,3))
def both(A,B): return np.concatenate([crosses(A,B),crosses(B,A)])
def clear_of(p,points,r):
    for c in points:
        if len(p): p=p[np.linalg.norm(p-c,axis=1)>r]
    return p
def clear_post(p,r=.14): return p[np.hypot(p[:,0],p[:,2]-3.07)>r] if len(p) else p

LIFTS=(-12.5,-6,0,4.7); ANG=range(-30,31,5)
frame=G['frame']
print('--- wing against truck (blade: body / bumper / wheels), by lift; number of crossings')
for lift in LIFTS:
    for key,side in (('L',-1),('R',1)):
        row=[]
        for a in ANG:
            B=about(about(G[key],wingT(side,a),post),rx(lift),pins)
            row.append((len(both(B,truck)),len(both(B,bumper)),len(both(B,wheels))))
        print('lift',lift,key,' '.join('%d:%d/%d/%d'%(a,*r) for a,r in zip(ANG,row)))
print('--- push frame against truck and bumper, by lift')
for lift in LIFTS:
    F=about(frame,rx(lift),pins)
    print('lift',lift,'truck',len(clear_of(both(F,truck),[pins+[.19,0,0],pins-[.19,0,0]],.1)),'bumper',len(clear_of(both(F,bumper),[pins+[.19,0,0],pins-[.19,0,0]],.1)),'wheels',len(both(F,wheels)))
print('--- wing against push frame (away from the post)')
for key,side in (('L',-1),('R',1)):
    print(key,' '.join('%d:%d'%(a,len(clear_post(both(about(G[key],wingT(side,a),post),frame)))) for a in ANG))
print('--- wing against wing (away from the post)')
for a,b in ((30,30),(-30,-30),(0,0),(30,-30),(25.6,25.6),(15,15),(-15,-15)):
    print(a,b,len(clear_post(both(about(G['L'],wingT(-1,a),post),about(G['R'],wingT(1,b),post)))))
print('--- rams: length, crossings with frame / own wing / truck / bumper (ends left out)')
for s,side,up in rams:
    if side<0: continue
    for a in ANG:
        T,L,(foot,now)=ram(s,side,up,a)
        W=about(G['R'],wingT(side,a),post)
        c=lambda X: len(clear_of(both(T,X),[foot,now],.11))
        tr=[]; bu=[]
        for lift in LIFTS:
            TT=about(T,rx(lift),pins); f2=about(np.array([foot,now]),rx(lift),pins)
            tr.append(len(clear_of(both(TT,truck),f2,.11))); bu.append(len(clear_of(both(TT,bumper),f2,.11)))
        print('upper' if up else 'lower',a,'len %.2f'%L,'frame',c(frame),'wing',c(W),'truck',tr,'bumper',bu)
