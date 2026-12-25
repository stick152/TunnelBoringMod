using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The line radiant heat travels, block by block: what each block in the way lets past, multiplied together. No game types here.
    /// </summary>
    public static class HeatShadeMath
    {
        public const double Glass = 0.4;        // share of a fire's radiation through window glass (assumed)
        public const double OpenWork = 0.7;     // fences, bars, rails, frames (assumed)
        public const double Furniture = 0.8;    // one block of furniture or fittings (assumed)
        public const double Adjacent = 1.5;     // nearer than this there is nothing to stand between
        private const double Dark = 0.02;       // below this nothing worth counting gets through

        /// <summary>What gets from one point to another. The blocks holding the two ends are not counted. <c>cell</c> gives what a block lets
        /// past, 1 for air.</summary>
        public static double Through(double ax, double ay, double az, double bx, double by, double bz, Func<int, int, int, double> cell)
        {
            var dx = bx - ax;
            var dy = by - ay;
            var dz = bz - az;
            if (dx * dx + dy * dy + dz * dz <= Adjacent * Adjacent)
            {
                return 1;
            }

            int x = (int)Math.Floor(ax), y = (int)Math.Floor(ay), z = (int)Math.Floor(az);
            int endX = (int)Math.Floor(bx), endY = (int)Math.Floor(by), endZ = (int)Math.Floor(bz);
            int stepX = Math.Sign(dx), stepY = Math.Sign(dy), stepZ = Math.Sign(dz);
            var nextX = First(ax, dx, x);
            var nextY = First(ay, dy, y);
            var nextZ = First(az, dz, z);
            var passed = 1.0;
            for (var left = Math.Abs(endX - x) + Math.Abs(endY - y) + Math.Abs(endZ - z); left > 1; left--)
            {
                if (nextX <= nextY && nextX <= nextZ)
                {
                    x += stepX;
                    nextX += 1 / Math.Abs(dx);
                }
                else if (nextY <= nextZ)
                {
                    y += stepY;
                    nextY += 1 / Math.Abs(dy);
                }
                else
                {
                    z += stepZ;
                    nextZ += 1 / Math.Abs(dz);
                }

                passed *= cell(x, y, z);
                if (passed < Dark)
                {
                    return 0;
                }
            }

            return passed;
        }

        // How far along the line (0 to 1) it first leaves its block on this axis.
        private static double First(double from, double along, int block)
        {
            if (along == 0)
            {
                return double.PositiveInfinity;
            }

            return ((along > 0 ? block + 1 : block) - from) / along;
        }

        /// <summary>Whether the line from a to b passes through a box: for thin walls and other part blocks.</summary>
        public static bool Crosses(double ax, double ay, double az, double bx, double by, double bz,
            double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
        {
            double enter = 0, leave = 1;
            return Slab(ax, bx - ax, minX, maxX, ref enter, ref leave)
                && Slab(ay, by - ay, minY, maxY, ref enter, ref leave)
                && Slab(az, bz - az, minZ, maxZ, ref enter, ref leave);
        }

        private static bool Slab(double from, double along, double min, double max, ref double enter, ref double leave)
        {
            if (along == 0)
            {
                return from >= min && from <= max;
            }

            var a = (min - from) / along;
            var b = (max - from) / along;
            enter = Math.Max(enter, Math.Min(a, b));
            leave = Math.Min(leave, Math.Max(a, b));
            return enter <= leave;
        }
    }
}
