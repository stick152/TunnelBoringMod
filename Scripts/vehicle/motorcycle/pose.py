"""Poses the motorcycle's suspension offline: a picture at both ends of travel, then what would pass through what.
usage: pose.py   (dump VMotorcycleP first). Do this, and read it, before asking anyone to look in game."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np
from PIL import Image, ImageDraw

import meshlib as ml
from rig import BOX, M, P, mesh
from roles import role

OFF=np.array([0,.042,.462])
piv=np.array([0,.208,-.40])
def arm_y(travel): return travel/( -0.40+1.132)
def rot(p,a):
    q=p-piv; c,s=np.cos(a),np.sin(a)
    out=p.copy(); out[:,1]=piv[1]+q[:,1]*c-q[:,2]*s; out[:,2]=piv[2]+q[:,1]*s+q[:,2]*c
    return out
G=np.array([.2965,-.3345]); A0=np.array([.383,-1.132])
def chain(p,a):
    A=rot(np.array([[0,*A0]]),a)[0,1:]
    w=A0-G; n=A-G; d0=np.linalg.norm(w); d=np.linalg.norm(n)
    q=p[:,1:]-G
    along=q@w/d0; across=(q[:,0]*w[1]-q[:,1]*w[0])/d0
    along=along+(d-d0)*np.clip(along/d0,0,1)
    out=p.copy()
    out[:,1]=G[0]+(along*n[0]+across*n[1])/d; out[:,2]=G[1]+(along*n[1]-across*n[0])/d
    return out
def shock(p,a,kind):
    p=p.copy()
    tops=[(0,np.array([0,.71,-.32]),np.array([0,.535,-.55]),np.ones(len(p),bool))]
    for s,top,foot,sel in tops:
        now=rot(foot[None],a)[0]
        u=(foot-top)/np.linalg.norm(foot-top); v=(now-top)/np.linalg.norm(now-top)
        ax=np.cross(u,v); sn=np.linalg.norm(ax); cs=u@v
        K=np.array([[0,-ax[2],ax[1]],[ax[2],0,-ax[0]],[-ax[1],ax[0],0]])
        R=np.eye(3)+K+K@K*(1/(1+cs))
        q=p[sel]
        al=(q-top)@u; cr=q-top-np.outer(al,u)
        p[sel]=top+(np.outer(al*np.linalg.norm(now-top)/np.linalg.norm(foot-top),u)+cr)@R.T
    return p
def posed(travel):
    v=M['v'].copy(); a=arm_y(travel)
    for i in P:
        r=role.get(i,'None'); u=np.unique(M['t'][M['lab']==i])
        if r=='Arm': v[u]=rot(M['v'][u],a)
        elif r=='ChainRear': v[u]=chain(M['v'][u],a)
        elif r=='Shock': v[u]=shock(M['v'][u],a,r)
    return v
fm=mesh('frontFork_LOD0'); R=fm['m'][:3,:3]; T=fm['m'][:3,3]
def forkposed(d):
    loc=(fm['v']-T)@R
    new=loc.copy()
    for i in range(fm['lab'].max()+1):
        u=np.unique(fm['t'][fm['lab']==i]); lo,hi=loc[u,1].min(),loc[u,1].max()
        if hi<-.45: new[u,1]+=d
        elif lo<-.6: new[u[loc[u,1]<-.6],1]+=d
        elif lo<-.45 and hi<-.25: new[u[loc[u,1]<-.42],1]+=d
    return new@R.T+T
def wheels(travel,d):
    fw=mesh('frontWheel_LOD0'); rw_=mesh('rearWheel_LOD0')
    A=rot(np.array([[0,*A0]]),arm_y(travel))[0]
    return (fw['v']+R@np.array([0,d,0]), fw['t']), (rw_['v']+np.array([0,A[1]-A0[0],A[2]-A0[1]]), rw_['t'])

def scene(travel,d):
    parts=[(posed(travel),M['t'],np.array([150,150,160.])),(forkposed(d),fm['t'],np.array([90,150,220.]))]
    for (v,t) in wheels(travel,d): parts.append((v,t,np.array([60,60,60.])))
    V_,T_,C_=[],[],[]; base=0
    for v,t,c in parts:
        V_.append(v); T_.append(t+base); base+=len(v)
        col=np.tile(c,(len(t),1))
        if t is M['t']:
            for i in P:
                r=role.get(i,'None')
                col[M['lab']==i]={'Arm':(220,120,40),'Shock':(220,40,40),'ChainRear':(40,90,220)}.get(r,(150,150,160))
        C_.append(col)
    return np.vstack(V_),np.vstack(T_),np.vstack(C_)
sheet=Image.new('RGB',(3600,1300),'white')
for k,(travel,d,name) in enumerate([(-.07,-.05,'hanging'),(0,0,'as made'),(.06,.06,'fully up')]):
    v,t,c=scene(travel,d)
    sheet.paste(ml.draw(v,t,c,'left',(1200,750)),(k*1200,0))
    sheet.paste(ml.draw(v,t,c,'right',(1200,550)),(k*1200,750))
    ImageDraw.Draw(sheet).text((k*1200+5,5),name,fill='black')
sheet.save(ml.work('VMotorcycleP','suspension.png'))


def crossings():
    cell=0.005
    moving=[i for i in P if role.get(i,'None') in ('Arm','ChainRear','Shock')]
    static=[i for i in P if i not in moving]
    def pts_of(v,i): return ml.samples(v,M['t'][M['lab']==i])
    occ={}
    for i in static:
        if BOX[i][0][2]<0.0 and BOX[i][0][1]<0.95:
            for c in set(map(tuple,np.floor(pts_of(M['v'],i)/cell).astype(int))): occ.setdefault(c,set()).add(i)
    def overlap(v):
        h={}
        for i in moving:
            for c in set(map(tuple,np.floor(pts_of(v,i)/cell).astype(int))):
                for s in occ.get(c,()): h[(i,s)]=h.get((i,s),0)+1
        return h
    rest=overlap(M['v'])
    for travel in (-0.07,0.06):
        h=overlap(posed(travel))
        new=sorted([(n-rest.get(k,0),k) for k,n in h.items() if n-rest.get(k,0)>12],reverse=True)
        print('travel',travel,'(cells, (moving, still)):',new[:14])
        for n,(a,s) in new[:8]: print('   still',s,np.round((BOX[s][0]+BOX[s][1])/2,2),np.round(BOX[s][1]-BOX[s][0],2))
    print('--- sweep')
    for travel in (-0.06,-0.045,-0.03,0.01,0.02,0.03,0.04):
        h=overlap(posed(travel))
        d={k:n-rest.get(k,0) for k,n in h.items() if n-rest.get(k,0)>12}
        saddle=sum(n for (a,s),n in d.items() if s in (5,7,164,165,432,426)); box=sum(n for (a,s),n in d.items() if s in (21,8))
        print(travel,'saddle',saddle,'gearbox',box,'others',{k:n for k,n in d.items() if k[1] not in (5,7,164,165,432,426,21,8)})

if __name__ == '__main__':
    crossings()
