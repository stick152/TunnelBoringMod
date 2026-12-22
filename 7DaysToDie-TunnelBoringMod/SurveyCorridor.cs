using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The ground a survey covers: a corridor along the line from START to END, not the box round them. It is flown in passes: the first goes out
    /// along one side of the line, the second comes back along the other (the two overlap a little at the line), and with more lanes the next pair
    /// does the same one lane further out. Pure arithmetic (no game types), so it is unit-tested.
    /// </summary>
    public sealed class SurveyCorridor : ISurveyArea, ILanedArea
    {
        public const int EndMargin = 40;   // metres the passes run on past START and END
        public const int Overlap = 16;     // metres the two inner lanes overlap at the line

        public readonly double Sx, Sz, Ux, Uz, Length; // START, the unit vector toward END, the distance between them
        public readonly int LaneWidth, SideLanes;
        public readonly bool Single;                   // one pass along the line, the lane centred on it (SideLanes is then 0)
        public readonly double HalfWidth;              // how far either side of the line the corridor reaches
        public readonly double A0, A1;                 // along the line: where the passes begin and end (negative: before START)
        public readonly double[] PX, PZ;               // the flown path: the end points of each pass, in order, in (along, across) terms
        private readonly double[] arcs;                // the path length up to each of those points

        public SurveyCorridor(double sx, double sz, double ex, double ez, int laneWidth, int sideLanes)
        {
            Single = sideLanes <= 0;
            Sx = sx;
            Sz = sz;
            Length = Math.Sqrt((ex - sx) * (ex - sx) + (ez - sz) * (ez - sz));
            Ux = Length > 0 ? (ex - sx) / Length : 0;
            Uz = Length > 0 ? (ez - sz) / Length : 1;
            LaneWidth = Math.Max(2 * Overlap + 1, laneWidth);
            SideLanes = Single ? 0 : sideLanes;
            HalfWidth = Single ? LaneWidth / 2.0 : Center(SideLanes) + LaneWidth / 2.0;
            A0 = -EndMargin;
            A1 = Length + EndMargin;

            var passes = Single ? 1 : 2 * SideLanes;
            PX = new double[passes * 2];
            PZ = new double[passes * 2];
            arcs = new double[passes * 2];
            for (var p = 0; p < passes; p++)
            {
                var offset = Offset(p);
                var forward = p % 2 == 0;
                PX[2 * p] = forward ? A0 : A1;
                PX[2 * p + 1] = forward ? A1 : A0;
                PZ[2 * p] = offset;
                PZ[2 * p + 1] = offset;
            }

            for (var k = 1; k < arcs.Length; k++)
            {
                var da = PX[k] - PX[k - 1];
                var dt = PZ[k] - PZ[k - 1];
                arcs[k] = arcs[k - 1] + Math.Sqrt(da * da + dt * dt);
            }
        }

        /// <summary>How far from the line the middle of lane k (1 is the inner one) is.</summary>
        public double Center(int k)
        {
            return (LaneWidth - Overlap) / 2.0 + (k - 1) * LaneWidth;
        }

        /// <summary>The offset from the line (negative: left of the way to END) that pass p (0 is the way out) flies: the way out and the way back share a lane number, on opposite sides.</summary>
        public double Offset(int p)
        {
            if (Single)
            {
                return 0;
            }

            var pair = p / 2;
            var first = pair % 2 == 0 ? -1 : 1; // each pair starts on the side the last one ended, so the crossing between pairs is short
            var side = p % 2 == 0 ? first : -first;
            return side * Center(pair + 1);
        }

        public double PathLength { get { return arcs[arcs.Length - 1]; } }

        /// <summary>The lanes for several fliers abreast, all beginning at the near (START) end: at least as many as the passes, more where the corridor is wide enough.</summary>
        public System.Collections.Generic.List<LaneLine> Lanes(int atLeast)
        {
            var width = 2 * HalfWidth;
            var count = Math.Max(Single ? 1 : 2 * SideLanes, Math.Min(atLeast, (int)(width / SurveyLanes.Narrowest)));
            var list = new System.Collections.Generic.List<LaneLine>();
            for (var k = 0; k < count; k++)
            {
                var offset = -HalfWidth + (k + 0.5) * width / count;
                var line = new LaneLine();
                ToWorld(A0, offset, out line.X0, out line.Z0);
                ToWorld(A1, offset, out line.X1, out line.Z1);
                list.Add(line);
            }

            return list;
        }

        /// <summary>Along the line and across it (negative on the left) of a world point.</summary>
        public void ToLine(double x, double z, out double along, out double across)
        {
            var dx = x - Sx;
            var dz = z - Sz;
            along = dx * Ux + dz * Uz;
            across = -dx * Uz + dz * Ux;
        }

        public void ToWorld(double along, double across, out double x, out double z)
        {
            x = Sx + along * Ux - across * Uz;
            z = Sz + along * Uz + across * Ux;
        }

        /// <summary>The path after this much of it.</summary>
        public void PathPoint(double arc, out double x, out double z)
        {
            arc = Math.Max(0, Math.Min(arc, PathLength));
            var k = 1;
            while (k < arcs.Length - 1 && arcs[k] < arc)
            {
                k++;
            }

            var span = arcs[k] - arcs[k - 1];
            var f = span > 0 ? (arc - arcs[k - 1]) / span : 0;
            ToWorld(PX[k - 1] + (PX[k] - PX[k - 1]) * f, PZ[k - 1] + (PZ[k] - PZ[k - 1]) * f, out x, out z);
        }

        /// <summary>Is the point inside the corridor (give a metre or two of slack to take in a chunk whose middle is the point).</summary>
        public bool Contains(double x, double z, double slack)
        {
            double a, t;
            ToLine(x, z, out a, out t);
            return a >= A0 - slack && a <= A1 + slack && Math.Abs(t) <= HalfWidth + slack;
        }

        /// <summary>The pass whose lane holds this across-offset: lane 1 reaches to the middle of the next lane's overlap, and the outermost takes the rest. Which pass it is says which way to fly it.</summary>
        public int PassOf(double across)
        {
            if (Single)
            {
                return 0;
            }

            var reach = Center(1) + LaneWidth / 2.0; // where lane 1 ends
            var k = Math.Abs(across) <= reach ? 1 : Math.Min(SideLanes, 1 + (int)Math.Ceiling((Math.Abs(across) - reach) / LaneWidth));
            var pair = k - 1;
            var first = pair % 2 == 0 ? -1 : 1;
            return 2 * pair + (across <= 0 ? (first < 0 ? 0 : 1) : (first > 0 ? 0 : 1));
        }

        /// <summary>How far along the path a point of the corridor is reached (the pass that holds it, from where that pass begins).</summary>
        public double ArcOf(double x, double z)
        {
            double a, t;
            ToLine(x, z, out a, out t);
            var p = PassOf(t);
            var forward = p % 2 == 0;
            a = Math.Max(A0, Math.Min(A1, a));
            return arcs[2 * p] + (forward ? a - A0 : A1 - a);
        }

        /// <summary>The corners of the corridor, as world points, in order round it.</summary>
        public void Corners(double[] xs, double[] zs)
        {
            ToWorld(A0, -HalfWidth, out xs[0], out zs[0]);
            ToWorld(A1, -HalfWidth, out xs[1], out zs[1]);
            ToWorld(A1, HalfWidth, out xs[2], out zs[2]);
            ToWorld(A0, HalfWidth, out xs[3], out zs[3]);
        }
    }
}
