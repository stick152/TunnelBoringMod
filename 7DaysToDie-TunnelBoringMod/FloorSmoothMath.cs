using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Pure arithmetic for smoothing a terrain floor into a ramp (no game types, unit-tested).
    /// The game meshes terrain from a signed density per cell (-128 solid .. +127 air) with Transvoxel: a surface vertex sits
    /// on each cell edge whose ends differ in sign, placed by linear interpolation. Samples sit at cell centres, so a flat floor
    /// (floor cell -128, cell above +127) puts the surface at the floor cell's top face. To raise the surface by s (0..1 block)
    /// only the cell above the floor (A) changes: air with density 1..127 for the lower half of the rise, terrain with density
    /// -127..-1 for the upper half, -128 for a full block (see MeshGeneratorMC2.build and ChunkCluster.SetBlock for the rules).
    /// </summary>
    public static class FloorSmoothMath
    {
        public const sbyte Air = 127;
        public const sbyte Solid = -128;

        /// <summary>Density for the cell above a solid floor cell so the surface lies s blocks above the floor's top face (0..1).
        /// <paramref name="solid"/> is true when that cell must be a terrain block (density below 0), false when it stays air.</summary>
        public static sbyte DensityAbove(double s, out bool solid)
        {
            if (s < 0)
            {
                s = 0;
            }

            if (s > 1)
            {
                s = 1;
            }

            // u = height of the surface above the floor cell's centre, in blocks (0.5 = floor top, 1 = the cell above's centre, 1.5 = its top).
            var u = 0.5 + s;
            if (u <= 1.0)
            {
                // crossing between the floor cell (-128) and A (dA > 0): u = 128 / (128 + dA)
                var d = (int)Math.Round(128.0 / u - 128.0);
                d = Math.Max(1, Math.Min(Air, d));
                solid = false;
                return (sbyte)d;
            }

            // crossing between A (dA < 0) and the air above it (+127), t above A's centre: dA = -127 t / (1 - t)
            var t = u - 1.0;
            if (t >= 0.5)
            {
                solid = true;
                return Solid;
            }

            var da = (int)Math.Round(-127.0 * t / (1.0 - t));
            da = Math.Max(-127, Math.Min(-1, da));
            solid = true;
            return (sbyte)da;
        }

        /// <summary>Surface height above the floor cell's top face for a floor cell of density <paramref name="floor"/> and the cell above
        /// of density <paramref name="above"/> (the cell above that is air): mirrors the integer interpolation of the mesher.</summary>
        public static double SurfaceHeight(sbyte floor, sbyte above)
        {
            if (above == 0)
            {
                above = 1;
            }

            const int air = Air;
            double u; // above the floor cell's centre
            if (floor < 0 && above >= 0)
            {
                u = (double)(-floor) / (above - floor); // zero crossing between the floor cell and A, from the floor cell's centre
                return u - 0.5;
            }

            if (floor < 0 && above < 0)
            {
                var t = (double)(-above) / (air - above); // between A and the air above, from A's centre
                return 1.0 + t - 0.5;
            }

            return double.NaN;
        }

        /// <summary>The mirror image, for a ceiling: density for the first rock cell above the bore so the roof surface lies s blocks higher than the
        /// flat roof (0..1). Terrain with density -127..-1 for the first half block (<paramref name="solid"/> true), air with 1..127 for the second,
        /// the cell above it staying solid.</summary>
        public static sbyte DensityLowered(double s, out bool solid)
        {
            if (s < 0)
            {
                s = 0;
            }

            if (s > 1)
            {
                s = 1;
            }

            if (s <= 0)
            {
                solid = true;
                return Solid;
            }

            if (s <= 0.5)
            {
                var t = 0.5 - s; // the surface above the cell's centre, in blocks
                solid = true;
                var d = (int)Math.Round(-127.0 * t / (1.0 - t));
                return (sbyte)Math.Max(-127, Math.Min(-1, d));
            }

            var u = 1.5 - s; // above the centre of the solid cell under this one
            solid = false;
            var da = (int)Math.Round(128.0 / u - 128.0);
            return (sbyte)Math.Max(1, Math.Min(Air, da));
        }

        /// <summary>How far the surface lies below the top of the cell (a floor cell or the flat roof's rock cell) for density <paramref name="d"/>,
        /// with air on the open side and solid rock beyond the cell: the inverse of <see cref="DensityLowered"/>.</summary>
        public static double SurfaceDrop(sbyte d)
        {
            if (d < 0)
            {
                var t = (double)(-d) / (Air - d);
                return 0.5 - t;
            }

            if (d == 0)
            {
                d = 1;
            }

            return 1.5 - 128.0 / (128 + d);
        }

        /// <summary>Heights (blocks above the original floor) for the columns of a ramp of <paramref name="run"/> columns rising <paramref name="rise"/> blocks (0..1).
        /// Column i ends at (i + 1) / run of the rise, so the last column reaches the full rise.</summary>
        public static double ColumnHeight(int i, int run, double rise)
        {
            return rise * (i + 1) / run;
        }
    }
}
