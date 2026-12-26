using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// A survey path with its turns rounded so the gyrocopter can fly them: each point is the average of the path a stretch behind and ahead of it, which leaves a straight alone and turns a
    /// square corner into a curve of about 0.7 of that stretch in radius. Distances along the path are those of the path underneath. No game types.
    /// </summary>
    public sealed class RoundedPath : ISurveyArea
    {
        /// <summary>The stretch each way: a square corner becomes a curve of 32 m radius (the gyrocopter turns in about 26).</summary>
        public const double Reach = 45.0;

        private const int Half = 9;
        private readonly ISurveyArea path;

        public RoundedPath(ISurveyArea path)
        {
            this.path = path;
        }

        public double PathLength { get { return path.PathLength; } }

        public void PathPoint(double arc, out double x, out double z)
        {
            arc = Math.Max(0.0, Math.Min(path.PathLength, arc));
            var reach = Math.Min(Reach, Math.Min(arc, path.PathLength - arc)); // the ends stay where they are
            double sx = 0, sz = 0;
            for (var i = -Half; i <= Half; i++)
            {
                double px, pz;
                path.PathPoint(arc + reach * i / Half, out px, out pz);
                var w = Math.Abs(i) == Half ? 0.5 : 1.0;
                sx += px * w;
                sz += pz * w;
            }

            x = sx / (2 * Half);
            z = sz / (2 * Half);
        }

        public double ArcOf(double x, double z) { return path.ArcOf(x, z); }

        public bool Contains(double x, double z, double slack) { return path.Contains(x, z, slack); }

        public void Corners(double[] xs, double[] zs) { path.Corners(xs, zs); }
    }
}
