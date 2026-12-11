using System;

namespace TunnelBoringMod
{
    /// <summary>What a survey covers and how it is flown: the ground (a chunk is in it when its middle is) and the path over it. Pure arithmetic, no game types.</summary>
    public interface ISurveyArea
    {
        double PathLength { get; }
        void PathPoint(double arc, out double x, out double z);
        /// <summary>How far along the path the chunk-middle point is reached.</summary>
        double ArcOf(double x, double z);
        bool Contains(double x, double z, double slack);
        /// <summary>The four corners, in order round the area, as world points.</summary>
        void Corners(double[] xs, double[] zs);
    }

    /// <summary>
    /// The box between START and END with a margin all round (whole chunks), flown in lanes along its longer side: one way, then back the other,
    /// beginning at the end of the box nearest START.
    /// </summary>
    public sealed class SurveyBox : ISurveyArea
    {
        public const int Margin = 30;

        private readonly bool alongX, flipAlong, flipAcross;
        private readonly int lo0, lo1, lanes, laneWidth, minX, maxX, minZ, maxZ;
        private readonly double laneLen, across;

        public SurveyBox(int sx, int sz, int ex, int ez, int laneWidth)
        {
            this.laneWidth = Math.Max(1, laneWidth);
            minX = ((Math.Min(sx, ex) - Margin) >> 4) << 4;
            maxX = (((Math.Max(sx, ex) + Margin) >> 4) << 4) + 15;
            minZ = ((Math.Min(sz, ez) - Margin) >> 4) << 4;
            maxZ = (((Math.Max(sz, ez) + Margin) >> 4) << 4) + 15;
            alongX = maxX - minX >= maxZ - minZ;
            lo0 = alongX ? minX : minZ;
            lo1 = alongX ? minZ : minX;
            laneLen = (alongX ? maxX - minX : maxZ - minZ) + 1;
            across = (alongX ? maxZ - minZ : maxX - minX) + 1;
            lanes = Math.Max(1, (int)Math.Ceiling(across / this.laneWidth));
            flipAlong = (alongX ? sx : sz) - lo0 > laneLen / 2;
            flipAcross = (alongX ? sz : sx) - lo1 > across / 2;
        }

        public double PathLength { get { return lanes * (laneLen + laneWidth) - laneWidth; } }

        public void PathPoint(double arc, out double x, out double z)
        {
            arc = Math.Max(0, Math.Min(arc, PathLength));
            var k = (int)Math.Min(lanes - 1, Math.Floor(arc / (laneLen + laneWidth)));
            var t = arc - k * (laneLen + laneWidth);
            var forward = k % 2 == 0;
            double p, q = Math.Min(across, (k + 0.5) * laneWidth);
            if (t <= laneLen)
            {
                p = forward ? t : laneLen - t;
            }
            else
            {
                p = forward ? laneLen : 0;
                q = Math.Min(across, (k + 0.5) * laneWidth + (t - laneLen));
            }

            p = flipAlong ? laneLen - p : p;
            q = flipAcross ? across - q : q;
            if (alongX)
            {
                x = lo0 + p;
                z = lo1 + q;
            }
            else
            {
                x = lo1 + q;
                z = lo0 + p;
            }
        }

        public double ArcOf(double x, double z)
        {
            double p = (alongX ? x : z) - lo0, q = (alongX ? z : x) - lo1;
            p = flipAlong ? laneLen - p : p;
            q = flipAcross ? across - q : q;
            var k = Math.Max(0, Math.Min(lanes - 1, (int)(q / laneWidth)));
            return k * (laneLen + laneWidth) + (k % 2 == 0 ? p : laneLen - p);
        }

        public bool Contains(double x, double z, double slack)
        {
            return x >= minX - slack && x <= maxX + 1 + slack && z >= minZ - slack && z <= maxZ + 1 + slack;
        }

        public void Corners(double[] xs, double[] zs)
        {
            xs[0] = minX; zs[0] = minZ;
            xs[1] = maxX + 1; zs[1] = minZ;
            xs[2] = maxX + 1; zs[2] = maxZ + 1;
            xs[3] = minX; zs[3] = maxZ + 1;
        }
    }
}
