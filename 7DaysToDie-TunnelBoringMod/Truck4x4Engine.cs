using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Which piece of the 4x4's supercharger model is what, by its bounds in the model's own (right, up, forward) metres. The model is one mesh holding
    /// its own cut-out hood, the engine and the blower. Game-free, unit-tested.
    /// </summary>
    internal static class Truck4x4Engine
    {
        internal enum Piece { Still, Hood, Butterfly, BlowerPulley, BeltAndPulley }

        // the crank-side pulley shares a piece with the belt: what is this close to its middle is the pulley
        internal const float PulleyX = 0.119f, PulleyY = 1.818f, PulleyRadius = 0.0495f;
        internal const float BlowerX = -0.048f, BlowerY = 1.964f;
        internal const float ThrottleY = 2.2515f, ThrottleZ = 1.5119f;

        internal static Piece Match(float loX, float loY, float loZ, float hiX, float hiY, float hiZ)
        {
            float x = (loX + hiX) / 2f, y = (loY + hiY) / 2f, z = (loZ + hiZ) / 2f;
            float wide = hiX - loX;

            // the hood: the panel itself, and the flaps, hinge plates and screws out at its sides
            if (wide > 1f || (Math.Min(Math.Abs(loX), Math.Abs(hiX)) > 0.24f && loY > 1.81f && hiY < 1.96f)) return Piece.Hood;
            // the three throttle plates, their rod and its ends
            if (Math.Abs(y - ThrottleY) < 0.01f && Math.Abs(z - ThrottleZ) < 0.01f) return Piece.Butterfly;
            if (wide > 0.12f && Near(x, y, z, BlowerX, BlowerY, 1.705f)) return Piece.BlowerPulley;
            if (wide > 0.25f && Near(x, y, z, 0.019f, 1.908f, 1.701f)) return Piece.BeltAndPulley;
            return Piece.Still;
        }

        private static bool Near(float x, float y, float z, float atX, float atY, float atZ) =>
            Math.Abs(x - atX) < 0.02f && Math.Abs(y - atY) < 0.02f && Math.Abs(z - atZ) < 0.02f;
    }
}
