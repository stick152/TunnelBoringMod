using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Which pieces of the 4x4's V-plow move how, and the poses it takes. A wing's angle is how far its tip is swept back from straight across,
    /// in degrees; below zero it is forward. The model is built in the V, both wings at 25.6, which is the real Western MVP 3's: 7'8" wide in
    /// the V against 8'6" straight. The travel is what this model's parts allow, checked offline pose by pose: 30 back; 20 forward, as far as
    /// the rams can open; and never both forward, where the wings' inner ends would run into each other (so no scoop). Game-free.
    /// </summary>
    internal static class Truck4x4PlowShape
    {
        internal enum Piece { Frame, LeftBlade, RightBlade, Ram }

        internal const float Modelled = 25.6f, Swept = 30f, Angled = 20f;
        // the post both wings swing on stands on the truck's middle, this far forward
        internal const float PostZ = 3.07f;

        /// <summary>A piece of the plow's mesh, by the box round it (right, up, forward).</summary>
        internal static Piece Match(float lx, float ly, float lz, float hx, float hy, float hz)
        {
            bool right = lx > 0.01f, left = hx < -0.01f;
            if (!right && !left) return Piece.Frame;
            float near = right ? lx : -hx, far = right ? hx : -lx;
            // a ram lies level and aslant between the frame and a wing's back
            if (hy - ly < 0.12f && far - near > 0.45f && far - near < 0.7f && near > 0.15f && far < 0.95f && hz < 2.8f) return Piece.Ram;
            // the rest that keeps to one side and reaches forward of the frame is the wing's
            if (hz > 2.5f) return right ? Piece.RightBlade : Piece.LeftBlade;
            return Piece.Frame;
        }

        /// <summary>
        /// A piece of the truck's body that is its push bumper, by the box round it: the two side plates and the crossbars between them, which the
        /// plow's frame and rams would pass through. The bar the plow hangs on, low and further back, is not one of them.
        /// </summary>
        internal static bool Bumper(float lx, float ly, float lz, float hx, float hy, float hz) =>
            lx > -0.48f && hx < 0.48f && ly > 0.55f && hy < 1.35f && lz >= 2f && hz > 2.3f;

        /// <summary>
        /// A point of a wing (right, forward) drawn back to its own side if it would be over the middle with the blade straight: the model's
        /// inner corners reach 4 cm across there.
        /// </summary>
        internal static (float x, float z) Mitre(bool right, float x, float z)
        {
            const float gap = 0.004f;
            var side = right ? 1f : -1f;
            var a = (Modelled - 0f) * Math.PI / 180;
            double own = x * side, ahead = z - PostZ;
            double straightX = own * Math.Cos(a) - ahead * Math.Sin(a), straightZ = ahead * Math.Cos(a) + own * Math.Sin(a);
            if (straightX >= gap) return (x, z);
            var backX = gap * Math.Cos(a) + straightZ * Math.Sin(a);
            var backZ = straightZ * Math.Cos(a) - gap * Math.Sin(a);
            return ((float)(backX * side), (float)(backZ + PostZ));
        }

        /// <summary>The eyes of a ram, as modelled, on the right side (the left is its mirror): on the frame, then on the wing.</summary>
        internal static (float x, float y, float z) Foot(bool upper) => upper ? (0.25f, 0.858f, 2.319f) : (0.239f, 0.361f, 2.441f);

        internal static (float x, float y, float z) Eye(bool upper) => upper ? (0.861f, 0.906f, 2.545f) : (0.75f, 0.359f, 2.723f);

        /// <summary>The wings' angles a word asks for, left and right; none for a word that is no pose.</summary>
        internal static (float left, float right)? Wings(string word)
        {
            switch (word)
            {
                case "straight": return (0f, 0f);
                case "v": return (Swept, Swept);
                // angled, as a real V-plow does it: the wing on the side it throws to stays back as in the V, the other goes forward
                case "left": return (Swept, -Angled);
                case "right": return (-Angled, Swept);
                default: return null;
            }
        }

        /// <summary>
        /// The two ends of a wing's cutting edge (right, forward), by the post and at the tip, with the wing at an angle. As modelled the edge
        /// is 10 cm off the ground; the plow down puts it on.
        /// </summary>
        internal static ((float x, float z) inner, (float x, float z) tip) Edge(bool right, float wing) =>
            (Swung(right, 0.1f, 3.38f, wing), Swung(right, 1.53f, 2.7f, wing));

        /// <summary>A point modelled on the right wing, with that wing (or its mirror) at an angle.</summary>
        private static (float x, float z) Swung(bool right, float x, float z, float wing)
        {
            var a = (Modelled - wing) * Math.PI / 180;
            double ahead = z - PostZ, nowX = x * Math.Cos(a) - ahead * Math.Sin(a), nowZ = ahead * Math.Cos(a) + x * Math.Sin(a) + PostZ;
            return ((float)(right ? nowX : -nowX), (float)nowZ);
        }

        /// <summary>
        /// Where what the blade has gathered leaves it: -1 off the left end, 1 off the right, 2 off both; 0 when it holds it (a straight blade
        /// carries its load ahead).
        /// </summary>
        internal static int Throws(float left, float right)
        {
            if (left > right + 5f) return -1;
            if (right > left + 5f) return 1;
            return left > 5f ? 2 : 0;
        }

        /// <summary>How long a ram is, eye to eye, with its wing at an angle.</summary>
        internal static float RamLength(bool upper, float wing)
        {
            var foot = Foot(upper);
            var eye = Eye(upper);
            // the wing's eye swung about the post: forward of the model by what the wing is short of it
            var a = (Modelled - wing) * Math.PI / 180;
            double x = eye.x, z = eye.z - PostZ;
            double nowX = x * Math.Cos(a) - z * Math.Sin(a), nowZ = z * Math.Cos(a) + x * Math.Sin(a) + PostZ;
            double dx = nowX - foot.x, dy = eye.y - foot.y, dz = nowZ - foot.z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
