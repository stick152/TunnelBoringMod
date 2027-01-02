"""Makes Truck4x4Shape.cs from the model. usage: shape_emit.py [--write]   (dump VTruck4x4P first)
Without --write it only says whether the repo's file is what this would make."""
import os, sys

here = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [here, os.path.dirname(here)]
import numpy as np

from emit import finish
from rig import ROLES, m

order=['None']+[r[0].upper()+r[1:] for r in ROLES]
role={i:r[0].upper()+r[1:] for r,p in ROLES.items() for i in p}
rows=[]
for i in range(m['lab'].max()+1):
    p=m['v'][np.unique(m['t'][m['lab']==i])]; lo,hi=p.min(0),p.max(0)
    v=', '.join(f'{x:.3f}f' for x in list(lo)+list(hi))
    rows.append(f"            P(R.{role.get(i,'None')}, {v}),")
cs=f'''namespace TunnelBoringMod
{{
    /// <summary>
    /// Which of the player 4x4's underside pieces is which. The table is every piece of the model's full-detail mesh (low and high
    /// corners, in the model's own space: right, up, forward); a piece of any level of detail is what the piece nearest to it is.
    /// Game-free.
    /// </summary>
    internal static class Truck4x4Shape
    {{
        internal enum Role
        {{
            {', '.join(order)}
        }}

        private struct Piece
        {{
            public Role Role;
            public float[] Box;
        }}

        private const float Near = 0.15f, ShockNear = 0.3f;   // the low-detail shocks are shorter

        /// <summary>What the piece with these corners is.</summary>
        internal static Role Match(float x0, float y0, float z0, float x1, float y1, float z1)
        {{
            var best = float.MaxValue;
            var found = Role.None;
            foreach (var p in Pieces)
            {{
                var b = p.Box;
                var away = Off(x0, x1, b[0], b[3]) + Off(y0, y1, b[1], b[4]) + Off(z0, z1, b[2], b[5]);
                if (away >= best) continue;
                best = away;
                found = p.Role;
            }}

            var shock = found == Role.ShockFL || found == Role.ShockFR || found == Role.ShockRL || found == Role.ShockRR;
            return best < (shock ? ShockNear : Near) ? found : Role.None;
        }}

        // how far apart two spans are: their middles, and their lengths
        private static float Off(float lo, float hi, float otherLo, float otherHi) =>
            System.Math.Abs(lo + hi - otherLo - otherHi) / 2f + System.Math.Abs(hi - lo - (otherHi - otherLo));

        private static Piece P(Role role, float x0, float y0, float z0, float x1, float y1, float z1) =>
            new Piece {{ Role = role, Box = new[] {{ x0, y0, z0, x1, y1, z1 }} }};

        private static readonly Piece[] Pieces =
        {{
            // R is Role
'''
cs=cs.replace('            // R is Role\n','')+'\n'.join(r.replace('R.','Role.') for r in rows)+'''
        };
    }
}
'''
finish('Truck4x4Shape.cs',cs)
print(len(rows))
