using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// Mouths of square and unlined tunnels: the same site prep a round bore gets (PortalSite), on a level compass run of a carrier where the tunnel goes into or
    /// comes out of a hillside. A lined tunnel also gets the wall on the face; an unlined one only the apron. (RoundBore finds its own mouths.)
    /// </summary>
    internal static class BoringMouths
    {
        private const int Approach = 16; // a mouth has open ground at about floor height somewhere this near outside it

        private static bool Applies(BoreJob job, Vector3i step)
        {
            return job.CarrierId != 0 && !job.Profile.Round && step.y == 0 && Math.Abs(step.x) + Math.Abs(step.z) == 1;
        }

        /// <summary>
        /// Adds the site prep of any mouth among the slices being dug (cells, moving to <paramref name="next"/> along <paramref name="step"/>) to
        /// <paramref name="site"/>. False when the ground needed is not loaded.
        /// </summary>
        internal static bool Add(World world, BoreJob job, List<Vector3i> cells, Vector3i next, Vector3i step, BlockValue cube, Dictionary<Vector3i, BlockValue> site)
        {
            if (!Applies(job, step))
            {
                return true;
            }

            var floorY = next.y - 1;
            var cover = floorY + TieIns.CoverNeeded(job.Profile);
            var loaded = true;
            var tops = new Dictionary<int, int>();
            int Top(int along)
            {
                if (!tops.TryGetValue(along, out var top))
                {
                    var p = next + step * along;
                    var found = world.GetChunkFromWorldPos(p) == null ? null : TieIns.CoverTop(world, p.x, p.z);
                    loaded &= found.HasValue;
                    tops[along] = top = found ?? 0;
                }

                return top;
            }

            bool Covered(int along) => Top(along) >= cover;

            var slices = new HashSet<int>();
            foreach (var cell in cells)
            {
                slices.Add((cell.x - next.x) * step.x + (cell.z - next.z) * step.z);
            }

            foreach (var along in slices)
            {
                if (!RoundPortal.Inside(Covered, along))
                {
                    continue;
                }

                for (var way = -1; way <= 1; way += 2)
                {
                    if (RoundPortal.Inside(Covered, along + way))
                    {
                        continue;
                    }

                    // shallow ground over a buried run is not a mouth: there has to be open ground to drive up on
                    var open = false;
                    for (var k = 1; k <= Approach && !open; k++)
                    {
                        open = Top(along + way * k) <= floorY + 1;
                    }

                    var face = next + step * along;
                    face.y = floorY;
                    if (open)
                    {
                        Tbm.Log.Out($"Job {job.Id}: {(cube.isair ? "unlined" : "lined")} mouth at {face}, way out {step * way}");
                    }

                    if (open && !PortalSite.Add(world, site, face, step * way, job.Profile.HalfWidth, job.Profile.Height + 1, cube))
                    {
                        return false;
                    }
                }
            }

            return loaded;
        }

        /// <summary>A lining cell beside the bore that stands in the open in front of a mouth: nothing is lined there.</summary>
        internal static bool Open(World world, BoreJob job, Vector3i centre, Vector3i step, Vector3i cell)
        {
            if (!Applies(job, step))
            {
                return false;
            }

            var floorY = centre.y - 1;
            var along = (cell.x - centre.x) * step.x + (cell.z - centre.z) * step.z;
            bool Covered(int a)
            {
                var p = centre + step * a;
                return TieIns.CoverTop(world, p.x, p.z) >= floorY + TieIns.CoverNeeded(job.Profile);
            }

            var here = centre + step * along;
            return !RoundPortal.Inside(Covered, along) && TieIns.CoverTop(world, here.x, here.z) <= floorY;
        }
    }
}
