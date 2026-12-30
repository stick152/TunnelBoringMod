using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The game side of <see cref="TieIn"/>: finds the tunnel legs a road runs into, where their faces are and how high their floors lie, and gives a plan's
    /// tunnel build (size, lining, frames, torches) to the carrier.
    /// </summary>
    internal static class TieIns
    {
        private const double Meets = 8;   // a road end this near a tunnel leg's end runs into it
        private const int FaceSearch = 40;

        /// <summary>The leg's own tunnel build, else the defaults on the Settings page.</summary>
        internal static TunnelSpec SpecOf(ChainLeg leg)
        {
            TunnelSpec spec;
            if (leg != null && TunnelSpec.TryParse(leg.Build, out spec))
            {
                return spec;
            }

            GlobalSettings.EnsureLoaded();
            var d = GlobalSettings.Defaults;
            return new TunnelSpec { Size = d[0], Lining = d[1], Frame = d[2], Support = d[4], Torch = d[5] };
        }

        internal static string Describe(TunnelSpec s)
        {
            return BoreProfile.SizeName(s.Size) + ", " + (s.Lining == 0 ? "unlined" : s.Lining == 1 ? "cobblestone" : "concrete");
        }

        /// <summary>Ground layers over the floor cell that put a slice under ground (the same cover for a road's face and the carrier's mouth).</summary>
        internal static int CoverNeeded(BoreProfile p)
        {
            return p.Round ? RoundPortal.MinCover + p.Height : RoundPortal.MinCover + p.Height + 1;
        }

        /// <summary>Puts the plan's tunnel build on the carrier. A leg with none takes the carrier's own, so that the plan's roads are cut to fit.</summary>
        internal static void LoadInto(int carrierId, Plan plan)
        {
            var at = plan.CurrentLegIndex;
            if (at < 0 || plan.Kind != ChainLeg.Tunnel)
            {
                return;
            }

            var leg = plan.Chain.Legs[at];
            var v = MachineSettings.ForCarrier(carrierId);
            TunnelSpec spec;
            if (!TunnelSpec.TryParse(leg.Build, out spec))
            {
                ProjectRecords.SetLegBuild(plan, at, new TunnelSpec { Size = v[0], Lining = v[1], Frame = v[2], Support = v[4], Torch = v[5] });
                return;
            }

            v[0] = spec.Size;
            v[1] = spec.Lining;
            v[2] = spec.Frame;
            v[4] = spec.Support;
            v[5] = spec.Torch;
            MachineSettings.SetForCarrier(carrierId, v);
            Tbm.Log.Out($"{plan.Name}: tunnel build {Describe(spec)} loaded to carrier {carrierId}");
        }

        private static int? Ground(World world, int x, int z)
        {
            var s = Runway.SurfaceOf(world, x, z, out var top);
            if (s >= 0)
            {
                // a mouth's lined floor lies over the ground it replaced: the floor is the lining
                if (BoringJobs.IsLiningBlock(world.GetBlock(x, s + 1, z)) && !BoringJobs.IsLiningBlock(world.GetBlock(x, s + 2, z)))
                {
                    return s + 1;
                }

                return (int)Math.Floor(Runway.NaturalHeight(world, x, z, s) + 0.5f);
            }

            return Survey.GroundAt(x, z, out var surveyed) ? surveyed : (int?)null;
        }

        /// <summary>The top of the ground or of a mouth's wall: what counts as cover.</summary>
        internal static int? CoverTop(World world, int x, int z)
        {
            var s = Runway.SurfaceOf(world, x, z, out var top);
            if (s < 0)
            {
                return Ground(world, x, z);
            }

            for (var y = top; y > s; y--)
            {
                if (BoringJobs.IsLiningBlock(world.GetBlock(x, y, z)))
                {
                    return y;
                }
            }

            return s;
        }

        /// <summary>The tie-ins of a road along <paramref name="line"/>: one for each end that meets a tunnel leg of this plan (or of another).</summary>
        internal static List<TieIn> For(World world, Plan plan, List<RoadPoint> line, double roadHalfWidth)
        {
            var ties = new List<TieIn>();
            if (world == null || line == null || line.Count < 2)
            {
                return ties;
            }

            for (var end = 0; end < 2; end++)
            {
                var p = end == 0 ? line[0] : line[line.Count - 1];
                Plan owner = null;
                var leg = -1;
                var atFrom = false;
                var near = Meets;
                var plans = new List<Plan>(ProjectRecords.AllPlans);
                if (plan != null && plans.Remove(plan))
                {
                    plans.Insert(0, plan);
                }

                foreach (var other in plans)
                {
                    for (var i = 0; i < other.LegCount; i++)
                    {
                        var l = other.Chain.Legs[i];
                        if (l.Mode != ChainLeg.Tunnel)
                        {
                            continue;
                        }

                        for (var side = 0; side < 2; side++)
                        {
                            var at = other.Chain.NodeById(side == 0 ? l.From : l.To).At;
                            var away = Math.Sqrt((at.X - p.X) * (at.X - p.X) + (at.Z - p.Z) * (at.Z - p.Z));
                            if (away < near || owner == null && away <= near)
                            {
                                near = away;
                                owner = other;
                                leg = i;
                                atFrom = side == 0;
                            }
                        }
                    }
                }

                if (owner != null)
                {
                    var tie = Make(world, owner, leg, atFrom, (int)Math.Floor(p.X), (int)Math.Floor(p.Z), roadHalfWidth);
                    if (tie != null)
                    {
                        tie.AtEnd = end == 1;
                        ties.Add(tie);
                        Tbm.Log.Out($"Road tie-in with {owner.Name} leg {leg + 1}: face {tie.FaceX}, {tie.FaceZ}, floor y {tie.Floor}, pad {tie.Length} m");
                    }
                }
            }

            return ties;
        }

        private static TieIn Make(World world, Plan plan, int index, bool atFrom, int px, int pz, double roadHalfWidth)
        {
            var leg = plan.Chain.Legs[index];
            var from = plan.Chain.NodeById(leg.From).At;
            var to = plan.Chain.NodeById(leg.To).At;
            var node = atFrom ? from : to;
            var spec = SpecOf(leg);
            var profile = BoreProfile.ForSize(spec.Size);

            // the way into the tunnel, and (at its far end) how far the floor has risen: from the chosen route, else the bearing to the next point
            int ix = 0, iz = 0, climbed = 0;
            var walked = false;
            BoreProgram program;
            if (!string.IsNullOrEmpty(leg.Route) && BoreProgram.TryParse(leg.Route, out program, out _))
            {
                var walker = new PathWalker(program, new Cell(from.X, 0, from.Z), 0);
                var last = new Cell(from.X, 0, from.Z);
                Cell next;
                for (var n = 0; n < 5000 && walker.TryNext(out next); n++)
                {
                    int dx = Math.Sign(next.X - last.X), dz = Math.Sign(next.Z - last.Z);
                    if (dx != 0 || dz != 0)
                    {
                        if (atFrom && !walked)
                        {
                            ix = dx;
                            iz = dz;
                        }
                        else if (!atFrom)
                        {
                            ix = -dx;
                            iz = -dz;
                        }

                        walked = true;
                    }

                    last = next;
                }

                climbed = last.Y;
            }

            if (!walked || ix != 0 && iz != 0)
            {
                var toward = leg.Vias.Count > 0 ? leg.Vias[atFrom ? 0 : leg.Vias.Count - 1] : atFrom ? to : from;
                double bx = toward.X - node.X, bz = toward.Z - node.Z;
                ix = Math.Abs(bx) >= Math.Abs(bz) ? Math.Sign(bx) : 0;
                iz = ix == 0 ? Math.Sign(bz) : 0;
                if (ix == 0 && iz == 0)
                {
                    return null;
                }
            }

            var floor = Ground(world, node.X, node.Z);
            if (!atFrom && walked && Ground(world, from.X, from.Z) is int start)
            {
                floor = start + climbed; // the far mouth is where the route comes out
            }

            if (floor == null)
            {
                Tbm.Log.Out($"Road tie-in with {plan.Name} leg {index + 1}: the ground at {node.X}, {node.Z} is not known (survey it or stand near it)");
                return null;
            }

            var cover = floor.Value + CoverNeeded(profile);
            bool Covered(int s) => CoverTop(world, node.X + ix * s, node.Z + iz * s) >= cover;
            var face = 0;
            if (Covered(-TieIn.Back))
            {
                for (face = -TieIn.Back; face > -FaceSearch - TieIn.Back && Covered(face - 1); face--)
                {
                }
            }
            else
            {
                for (var s = -TieIn.Back + 1; s <= FaceSearch; s++)
                {
                    if (Covered(s))
                    {
                        face = s;
                        break;
                    }
                }
            }

            var tie = new TieIn
            {
                FaceX = node.X + ix * face, FaceZ = node.Z + iz * face, OutX = -ix, OutZ = -iz, Floor = floor.Value,
                HalfWidth = Math.Max(profile.HalfWidth, (int)Math.Ceiling(roadHalfWidth)), Length = Math.Max(RoundPortal.Apron, face + 4)
            };
            tie.NodeD = (px - tie.FaceX) * tie.OutX + (pz - tie.FaceZ) * tie.OutZ;
            return tie;
        }

        /// <summary>Something the tunnel built stands in this column at a mouth (wall, porch, floor, fence): the road leaves the column as it is.</summary>
        internal static bool TunnelStands(World world, IList<TieIn> ties, int x, int z)
        {
            var near = false;
            for (var i = 0; ties != null && i < ties.Count && !near; i++)
            {
                near = ties[i].Near(x, z);
            }

            if (!near)
            {
                return false;
            }

            var s = Runway.SurfaceOf(world, x, z, out var top);
            for (var y = Math.Max(1, s); s >= 0 && y <= top; y++)
            {
                var bv = world.GetBlock(x, y, z);
                if (bv.isair)
                {
                    continue;
                }

                var name = bv.Block.GetBlockName();
                if (BoringJobs.IsLiningBlock(bv) || name.StartsWith("chainlinkFence") || name.StartsWith("barbedWire") || name == RoundBore.TorchName)
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool Inside(IList<TieIn> ties, int x, int z)
        {
            for (var i = 0; ties != null && i < ties.Count; i++)
            {
                if (ties[i].Inside(x, z))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool Target(IList<TieIn> ties, int x, int z, float ground, out float target, out bool paved)
        {
            for (var i = 0; ties != null && i < ties.Count; i++)
            {
                if (ties[i].Target(x, z, ground, out target, out paved))
                {
                    return true;
                }
            }

            target = ground;
            paved = false;
            return false;
        }
    }
}
