using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// A survey area drawn as a polygon (a box is the four-cornered one): the ground inside the outline, flown in lanes across it, one way and back the other, beginning at the corner of its
    /// bounding box nearest the start point. From outside the box the lanes run away from the start point (an area to the north is flown north and south, from its south side). Each lane runs from where it enters the outline to where it leaves it last (a notch in a concave outline is flown across). Pure arithmetic, no game types.
    /// </summary>
    public sealed class SurveyPolygon : ISurveyArea, ILanedArea
    {
        private struct Lane
        {
            public double Q, P0, P1, StartArc;
        }

        private readonly double[] xs, zs;
        private readonly double minX, maxX, minZ, maxZ, laneWidth, along, across;
        private readonly bool alongX, flipAlong, flipAcross;
        private readonly List<Lane> lanes = new List<Lane>();
        private readonly List<double> pathP = new List<double>(), pathQ = new List<double>(), pathArc = new List<double>();

        /// <summary>The outline in order round it (at least three corners), the lane width, and the point the flier starts from.</summary>
        public SurveyPolygon(IList<double> cornerX, IList<double> cornerZ, int laneWidth, double startX, double startZ)
        {
            var n = cornerX.Count;
            xs = new double[n];
            zs = new double[n];
            minX = minZ = double.MaxValue;
            maxX = maxZ = double.MinValue;
            for (var i = 0; i < n; i++)
            {
                xs[i] = cornerX[i];
                zs[i] = cornerZ[i];
                minX = Math.Min(minX, xs[i]);
                maxX = Math.Max(maxX, xs[i]);
                minZ = Math.Min(minZ, zs[i]);
                maxZ = Math.Max(maxZ, zs[i]);
            }

            this.laneWidth = Math.Max(1, laneWidth);
            // lanes run away from a flier outside the box, so that it records from the moment it arrives; on an exact tie (or inside) along the longer side
            var gapX = Math.Max(0, Math.Max(minX - startX, startX - maxX));
            var gapZ = Math.Max(0, Math.Max(minZ - startZ, startZ - maxZ));
            alongX = gapX > gapZ || (gapX == gapZ && maxX - minX >= maxZ - minZ);
            along = Math.Max(1, alongX ? maxX - minX : maxZ - minZ);
            across = Math.Max(1, alongX ? maxZ - minZ : maxX - minX);
            flipAlong = (alongX ? startX - minX : startZ - minZ) > along / 2;
            flipAcross = (alongX ? startZ - minZ : startX - minX) > across / 2;
            BuildLanes();
        }

        private void ToLocal(double x, double z, out double p, out double q)
        {
            p = alongX ? x - minX : z - minZ;
            q = alongX ? z - minZ : x - minX;
            if (flipAlong)
            {
                p = along - p;
            }

            if (flipAcross)
            {
                q = across - q;
            }
        }

        private void ToWorld(double p, double q, out double x, out double z)
        {
            if (flipAlong)
            {
                p = along - p;
            }

            if (flipAcross)
            {
                q = across - q;
            }

            x = alongX ? minX + p : minX + q;
            z = alongX ? minZ + q : minZ + p;
        }

        /// <summary>The same area cut down to a box (the ground still to read), its lanes laid afresh over that for a flier at this point; this area when nothing of the outline is in the box.</summary>
        public SurveyPolygon Within(double boxMinX, double boxMinZ, double boxMaxX, double boxMaxZ, double fromX, double fromZ)
        {
            List<double> cutX, cutZ;
            SurveyClip.ToBox(xs, zs, boxMinX, boxMinZ, boxMaxX, boxMaxZ, out cutX, out cutZ);
            return cutX.Count < 3 ? this : new SurveyPolygon(cutX, cutZ, (int)laneWidth, fromX, fromZ);
        }

        /// <summary>Where lane line q enters and leaves the outline (p, along the lanes); false when it misses.</summary>
        private bool Cut(double[] lp, double[] lq, double q, out double p0, out double p1)
        {
            var hits = new List<double>();
            for (var i = 0; i < lp.Length; i++)
            {
                var j = (i + 1) % lp.Length;
                double q0 = lq[i], q1 = lq[j];
                if ((q0 <= q && q < q1) || (q1 <= q && q < q0))
                {
                    hits.Add(lp[i] + (q - q0) / (q1 - q0) * (lp[j] - lp[i]));
                }
            }

            p0 = p1 = 0;
            if (hits.Count < 2)
            {
                return false;
            }

            hits.Sort();
            p0 = Math.Max(0, hits[0]);
            p1 = Math.Min(along, hits[hits.Count - 1]);
            return true;
        }

        /// <summary>The lanes for several fliers abreast: at least this many where the area is wide enough, each from the near side to the far, in order across from the near side.</summary>
        public List<LaneLine> Lanes(int atLeast)
        {
            var n = xs.Length;
            var lp = new double[n];
            var lq = new double[n];
            for (var i = 0; i < n; i++)
            {
                ToLocal(xs[i], zs[i], out lp[i], out lq[i]);
            }

            var count = Math.Max(1, Math.Max((int)Math.Ceiling(across / laneWidth), Math.Min(atLeast, (int)(across / SurveyLanes.Narrowest))));
            var list = new List<LaneLine>();
            for (var k = 0; k < count; k++)
            {
                var q = (k + 0.5) * across / count;
                double p0, p1;
                if (Cut(lp, lq, q, out p0, out p1))
                {
                    var line = new LaneLine();
                    ToWorld(p0, q, out line.X0, out line.Z0);
                    ToWorld(p1, q, out line.X1, out line.Z1);
                    list.Add(line);
                }
            }

            return list;
        }

        private void BuildLanes()
        {
            var n = xs.Length;
            var lp = new double[n];
            var lq = new double[n];
            for (var i = 0; i < n; i++)
            {
                ToLocal(xs[i], zs[i], out lp[i], out lq[i]);
            }

            var count = Math.Max(1, (int)Math.Ceiling(across / laneWidth));
            for (var k = 0; k < count; k++)
            {
                var q = Math.Min(across, (k + 0.5) * laneWidth);
                double p0, p1;
                if (Cut(lp, lq, q, out p0, out p1))
                {
                    lanes.Add(new Lane { Q = q, P0 = p0, P1 = p1 });
                }
            }

            if (lanes.Count == 0)
            {
                lanes.Add(new Lane { Q = across / 2, P0 = 0, P1 = along }); // a sliver thinner than a lane: one pass down its middle
            }

            double arc = 0, cp = 0, cq = 0;
            for (var i = 0; i < lanes.Count; i++)
            {
                var lane = lanes[i];
                var forward = i % 2 == 0;
                double sp = forward ? lane.P0 : lane.P1, ep = forward ? lane.P1 : lane.P0;
                if (i > 0)
                {
                    arc += Math.Sqrt((sp - cp) * (sp - cp) + (lane.Q - cq) * (lane.Q - cq)); // the connector to the next lane
                }

                lane.StartArc = arc;
                lanes[i] = lane;
                pathP.Add(sp);
                pathQ.Add(lane.Q);
                pathArc.Add(arc);
                arc += Math.Abs(ep - sp);
                cp = ep;
                cq = lane.Q;
                pathP.Add(ep);
                pathQ.Add(lane.Q);
                pathArc.Add(arc);
            }
        }

        public double PathLength { get { return pathArc[pathArc.Count - 1]; } }

        public void PathPoint(double arc, out double x, out double z)
        {
            arc = Math.Max(0, Math.Min(arc, PathLength));
            var i = 1;
            while (i < pathArc.Count - 1 && pathArc[i] < arc)
            {
                i++;
            }

            var span = pathArc[i] - pathArc[i - 1];
            var t = span <= 1e-9 ? 0 : (arc - pathArc[i - 1]) / span;
            ToWorld(pathP[i - 1] + (pathP[i] - pathP[i - 1]) * t, pathQ[i - 1] + (pathQ[i] - pathQ[i - 1]) * t, out x, out z);
        }

        public double ArcOf(double x, double z)
        {
            double p, q;
            ToLocal(x, z, out p, out q);
            var best = 0;
            for (var i = 1; i < lanes.Count; i++)
            {
                if (Math.Abs(lanes[i].Q - q) < Math.Abs(lanes[best].Q - q))
                {
                    best = i;
                }
            }

            var lane = lanes[best];
            var from = best % 2 == 0 ? lane.P0 : lane.P1;
            return lane.StartArc + Math.Min(Math.Abs(lane.P1 - lane.P0), Math.Abs(p - from));
        }

        public bool Contains(double x, double z, double slack)
        {
            return Inside(xs, zs, x, z) || DistanceToEdge(xs, zs, x, z) <= slack;
        }

        /// <summary>The bounding box's four corners (the flight and the chunk range work from it).</summary>
        public void Corners(double[] cx, double[] cz)
        {
            cx[0] = minX; cz[0] = minZ;
            cx[1] = maxX; cz[1] = minZ;
            cx[2] = maxX; cz[2] = maxZ;
            cx[3] = minX; cz[3] = maxZ;
        }

        /// <summary>The point is inside the outline (even-odd rule).</summary>
        public static bool Inside(IList<double> px, IList<double> pz, double x, double z)
        {
            var inside = false;
            for (int i = 0, j = px.Count - 1; i < px.Count; j = i++)
            {
                if ((pz[i] > z) != (pz[j] > z) && x < (px[j] - px[i]) * (z - pz[i]) / (pz[j] - pz[i]) + px[i])
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>The distance from the point to the nearest edge of the outline.</summary>
        public static double DistanceToEdge(IList<double> px, IList<double> pz, double x, double z)
        {
            var best = double.MaxValue;
            for (int i = 0, j = px.Count - 1; i < px.Count; j = i++)
            {
                double ax = px[j], az = pz[j], bx = px[i], bz = pz[i];
                double dx = bx - ax, dz = bz - az;
                var len2 = dx * dx + dz * dz;
                var t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((x - ax) * dx + (z - az) * dz) / len2));
                var ex = ax + t * dx - x;
                var ez = az + t * dz - z;
                best = Math.Min(best, Math.Sqrt(ex * ex + ez * ez));
            }

            return best;
        }
    }
}
