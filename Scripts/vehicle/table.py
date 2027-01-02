"""The shape table of a new vehicle: no emitter of its own needed.

In Scripts/vehicle/<vehicle>/shape_emit.py, say which shell is which and call write:

    import sys, os
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
    import meshlib as ml, table

    m = ml.mesh(ml.load('excavatorPrefab'), 'excavator_LOD1')
    ROLES = {'Boom': [3, 4, 7], 'Stick': [5]}          # shell numbers, from look.py; the rest are None
    table.write('ExcavatorShape', m, ROLES)            # compares; --write replaces the repo's file

The C# then asks ExcavatorShape.Match(low, high corner) of each shell of any level of detail.
"""
import meshlib as ml
from emit import finish

TEMPLATE = '''namespace TunnelBoringMod
{
    /// <summary>
    /// Which pieces of the model are which. The table is every piece of the model's most detailed mesh (low and high corners, in the model's own
    /// space: right, up, forward); a piece of any level of detail is what the piece nearest to it is. Made by Scripts/vehicle. Game-free.
    /// </summary>
    internal static class NAME
    {
        internal enum Role
        {
            ROLES
        }

        private struct Piece
        {
            public Role Role;
            public float[] Box;
        }

        private const float Near = NEARf;

        /// <summary>What the piece with these corners is.</summary>
        internal static Role Match(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var best = float.MaxValue;
            var found = Role.None;
            foreach (var p in Pieces)
            {
                var b = p.Box;
                var away = Off(x0, x1, b[0], b[3]) + Off(y0, y1, b[1], b[4]) + Off(z0, z1, b[2], b[5]);
                if (away >= best) continue;
                best = away;
                found = p.Role;
            }

            return best < Near ? found : Role.None;
        }

        // how far apart two spans are: their middles, and their lengths
        private static float Off(float lo, float hi, float otherLo, float otherHi) =>
            System.Math.Abs(lo + hi - otherLo - otherHi) / 2f + System.Math.Abs(hi - lo - (otherHi - otherLo));

        private static Piece P(Role role, float x0, float y0, float z0, float x1, float y1, float z1) =>
            new Piece { Role = role, Box = new[] { x0, y0, z0, x1, y1, z1 } };

        private static readonly Piece[] Pieces =
        {
ROWS
        };
    }
}
'''


def write(name, m, roles, near=0.05, offset=(0, 0, 0)):
    """roles: role name -> shell numbers. offset: what to take from model space to get the mesh's own space in game."""
    role = {}
    for r, shells in roles.items():
        for i in shells:
            assert i not in role, 'shell %d is both %s and %s' % (i, role[i], r)
            assert i < ml.count(m), 'no shell %d' % i
            role[i] = r
    rows = []
    for i in range(ml.count(m)):
        lo, hi = ml.box(m, i)
        corners = ', '.join('%.3ff' % (x - o) for x, o in zip(list(lo) + list(hi), list(offset) * 2))
        rows.append('            P(Role.%s, %s),' % (role.get(i, 'None'), corners))
    text = TEMPLATE.replace('NAMEf', 'NAME').replace('NAME', name).replace('ROLES', ', '.join(['None'] + list(roles)))
    finish(name + '.cs', text.replace('NEAR', str(near)).replace('ROWS', '\n'.join(rows)))
