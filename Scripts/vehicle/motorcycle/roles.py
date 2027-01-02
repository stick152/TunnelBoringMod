"""What each shell of bike_LOD0 does. `role` maps shell number to the C# expression for its MotoShape role (none: stays still)."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

from part_map import moto_main
from rig import BOX, P, rod_of

OFF=np.array([0.0,0.042,0.462])   # the mesh's own space is the model's less this
rules=moto_main()
TAPPETS=[70,71,67,79,64,68,69,78,66,65,77,72,74,75,73,76]
role={}
for i,p in P.items():
    c=(BOX[i][0]+BOX[i][1])/2; s=BOX[i][1]-BOX[i][0]
    for name,rule in rules:
        if rule is None or (i in rule if isinstance(rule,list) else rule(c,s)): break
    if name.startswith('radial'): role[i]='Engine'
    k=rod_of(i)
    if k>=0: role[i]='Rod + %d'%k
for k,i in enumerate(TAPPETS): role[i]='Tappet + %d'%k
for i in P:
    c=(BOX[i][0]+BOX[i][1])/2
    if c[2]<-0.86 and c[1]<0.92: role[i]='Arm'
for i in (12,30,33,13,474,475,601,32,18,205,230,231,596,597,41): role[i]='Arm'
for i in (3,56): role[i]='Shock'
# the two folded passenger pegs (ribbed grip, yoke, pin): rigid on the arm, which their hinges are on (first taken for side shocks)
for i in (277,299,391,392,457,460): role[i]='Arm'
role[0]='ChainRear'; role[1]='ChainPrimary'; role[2]='Sprocket'; 
# caught by the engine's box, but bolted to the frame: footpegs and their mounts, the clamps and pads on the guard ring, bolts
for i in (295,298,418,453,274,300,410,417,275,282,128,325,489,525,317,337,
          14,15,19,20,113,31):   # bent tubes in the frame's paint, and the fitting the top one holds
    assert role.get(i)=='Engine',(i,role.get(i))
    del role[i]
role[9]='Engine'   # the ring on the left, carried by the engine with its clamps and stubs
