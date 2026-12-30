using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Planned roads, tunnels and runways as worksites. A plan is a chain of legs and a worksite is one leg: a road or runway leg is built by the drones section by section; a tunnel leg is bored by the
    /// carrier, so its worksite is the ground at its two portals (trees, stumps and boulders, by the drones) and shows how far the carrier has dug.
    /// </summary>
    internal static partial class Worksites
    {
        /// <summary>One leg of a plan that can be staked.</summary>
        internal struct LegRef
        {
            public Plan Plan;
            public int Leg;
        }

        private const string TunnelMark = "tunnel:";   // what the via text of a saved tunnel worksite starts with

        private static string pickPlan;
        private static int pickLeg;

        private static List<LegRef> Legs()
        {
            var list = new List<LegRef>();
            foreach (var p in ProjectRecords.AllPlans)
            {
                if (p.IsSite || p.IsArea || !p.HasEnd)
                {
                    continue;
                }

                for (var i = 0; i < p.LegCount; i++)
                {
                    list.Add(new LegRef { Plan = p, Leg = i });
                }
            }

            return list;
        }

        /// <summary>The place in the list of the picked leg: what was last picked, else the staked leg, else the current leg of the plan the map is on, else the last; -1 with no plans.</summary>
        private static int PickedIndex(List<LegRef> legs)
        {
            var at = legs.FindIndex(l => l.Plan.Id == pickPlan && l.Leg == pickLeg);
            if (at < 0 && current != null)
            {
                at = legs.FindIndex(l => l.Plan.Id == current.PlanId && l.Leg == LegOf(l.Plan, current));
            }

            var active = ProjectRecords.ActivePlan;
            if (at < 0 && active != null)
            {
                at = legs.FindIndex(l => l.Plan == active && l.Leg == active.CurrentLegIndex);
            }

            return at < 0 ? legs.Count - 1 : at;
        }

        public static void StepPick(int by)
        {
            var legs = Legs();
            if (legs.Count == 0)
            {
                return;
            }

            var i = (PickedIndex(legs) + by + legs.Count) % legs.Count;
            pickPlan = legs[i].Plan.Id;
            pickLeg = legs[i].Leg;
        }

        public static string PickText()
        {
            var staked = Tbm.Joined ? WorksiteNet.Stub : current;
            var legs = Legs();
            var i = PickedIndex(legs);
            if (i < 0)
            {
                return "No plan with a start and an end yet (make one on the map).";
            }

            var p = legs[i].Plan;
            var leg = p.Chain.Legs[legs[i].Leg];
            var a = p.Chain.NodeById(leg.From).At;
            var b = p.Chain.NodeById(leg.To).At;
            var metres = Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Z - a.Z) * (b.Z - a.Z));
            var state = leg.IsBuilt ? (leg.Mode == ChainLeg.Tunnel ? "dug" : "built") : staked != null && staked.PlanId == p.Id && LegOf(p, staked) == legs[i].Leg ? "[ffc828]staked[-]" : "not built";
            return p.Name + ", leg " + (legs[i].Leg + 1) + " of " + p.LegCount + ": " + leg.Mode + " " + metres.ToString("0") + " m, " + state;
        }

        public static string StakePicked()
        {
            var legs = Legs();
            var i = PickedIndex(legs);
            if (i < 0)
            {
                return "No plan with a start and an end yet (make one on the map).";
            }

            pickPlan = legs[i].Plan.Id;
            pickLeg = legs[i].Leg;
            return Show(legs[i].Plan, legs[i].Leg);
        }

        /// <summary>Stakes one leg of a plan. The plan's current leg (the one the map works on) is left as it was.</summary>
        public static string Show(Plan plan, int leg)
        {
            if (plan == null || !plan.HasEnd || plan.IsSite || plan.IsArea || leg < 0 || leg >= plan.LegCount)
            {
                return "Pick a plan leg with a start and an end first.";
            }

            return WithLeg(plan, leg, () =>
            {
                if (plan.Status == "built")
                {
                    return plan.Name + " leg " + (leg + 1) + (plan.Kind == ChainLeg.Tunnel ? " is dug already." : " is built already.");
                }

                if (plan.Kind == ChainLeg.Tunnel)
                {
                    var pts = new List<RoadPoint> { new RoadPoint(plan.Start.x, 0, plan.Start.z) };
                    var vias = new List<string>();
                    foreach (var v in plan.LegVias)
                    {
                        pts.Add(new RoadPoint(v.x, 0, v.z));
                        vias.Add(v.x + "," + v.z);
                    }

                    pts.Add(new RoadPoint(plan.End.x, 0, plan.End.z));
                    return ShowTunnel(plan.Id, plan.Name, pts, string.Join(";", vias.ToArray()));
                }

                if (plan.Kind == ChainLeg.Road && RoadBuild.Partial(plan))
                {
                    return plan.Name + " leg " + (leg + 1) + " is part built by the one-press build: undo that part first (tbm plan roadundo).";
                }

                Survey.Follow(plan);   // the design heights of ground that is not loaded come from the survey
                return ShowCurrent(plan);
            });
        }

        private static string WithLeg(Plan plan, int leg, Func<string> act)
        {
            var was = plan.CurrentLeg;
            plan.CurrentLeg = leg;
            try
            {
                return act();
            }
            finally
            {
                plan.CurrentLeg = was;
            }
        }

        /// <summary>A bent line as words for the server: id, name, width, via text, then x and z of each point.</summary>
        private static string[] LineWords(string id, string name, float width, string via, List<RoadPoint> line)
        {
            var words = new List<string> { id, name, WorksiteNet.F(width), via ?? "" };
            foreach (var p in line)
            {
                words.Add(WorksiteNet.F((float)p.X));
                words.Add(WorksiteNet.F((float)p.Z));
            }

            return words.ToArray();
        }

        /// <summary>Which of the plan's legs the worksite was staked on (by its end points, so it holds after a reload), or -1 when the plan was changed since.</summary>
        private static int LegOf(Plan plan, Worksite ws)
        {
            if (plan == null || ws.Src == null || plan.Id != ws.PlanId)
            {
                return -1;
            }

            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var want = new float[4];
            for (var k = 0; k < 4; k++)
            {
                if (!float.TryParse(ws.Src[2 + k], System.Globalization.NumberStyles.Float, ci, out want[k]))
                {
                    return -1;
                }
            }

            for (var i = 0; i < plan.LegCount; i++)
            {
                var a = plan.Chain.NodeById(plan.Chain.Legs[i].From).At;
                var b = plan.Chain.NodeById(plan.Chain.Legs[i].To).At;
                if (a.X == (int)want[0] && a.Z == (int)want[1] && b.X == (int)want[2] && b.Z == (int)want[3])
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Stakes a tunnel leg: one box on the ground at each portal, to be cleared of trees, stumps and boulders. Nothing is levelled or paved.</summary>
        internal static string ShowTunnel(string id, string name, List<RoadPoint> line, string via)
        {
            if (line.Count < 2)
            {
                return "The tunnel has no ends.";
            }

            if (Tbm.Joined)
            {
                return WorksiteNet.Send(WorksiteNet.Op.StakeTunnel, LineWords(id, name, 0f, via, line), null);
            }

            Teardown("worksite removed");
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var first = line[0];
            var last = line[line.Count - 1];
            var ws = new Worksite
            {
                PlanId = id, Name = name, Tunnel = true, DesignReady = true, Width = WorksiteMath.PortalWidth, Key = id + ":tunnel:" + (int)first.X + ":" + (int)first.Z + ":" + (int)last.X + ":" + (int)last.Z,
                Frame = SiteMath.MakeFrame((float)first.X, (float)first.Z, (float)last.X, (float)last.Z, WorksiteMath.PortalWidth)
            };
            ws.Src = new[] { Num(id), Num(name), ((float)first.X).ToString("R", ci), ((float)first.Z).ToString("R", ci), ((float)last.X).ToString("R", ci), ((float)last.Z).ToString("R", ci), "0", TunnelMark + via };
            var ends = new[] { new[] { first, line[1] }, new[] { last, line[line.Count - 2] } };
            for (var i = 0; i < ends.Length; i++)
            {
                float x0, z0, x1, z1;
                WorksiteMath.PortalBox((float)ends[i][0].X, (float)ends[i][0].Z, (float)ends[i][1].X, (float)ends[i][1].Z, out x0, out z0, out x1, out z1);
                var fr = SiteMath.MakeFrame(x0, z0, x1, z1, WorksiteMath.PortalWidth);
                var sec = new WorksiteSection
                {
                    Index = i, Along0 = 0f, Along1 = fr.Length, Centre = new Vector3((x0 + x1) / 2f, 0f, (z0 + z1) / 2f), Yaw = fr.Heading, Length = fr.Length, Width = WorksiteMath.PortalWidth,
                    OwnFrame = true, Fr = fr, LevelDone = true, ShoulderDone = true, SurfaceDone = true
                };
                sec.Cols = RunwayMath.Footprint(fr.X0, fr.Z0, fr.Heading, fr.Length, WorksiteMath.PortalWidth).FindAll(c => c.OnStrip);
                ws.Sections.Add(sec);
            }

            current = ws;
            reading = -1;
            nextSection = 0;
            Draw();
            Camp.Staked(ws);
            Tbm.Log.Out($"Worksite {name}: tunnel portals at {first.X:0}, {first.Z:0} and {last.X:0}, {last.Z:0}");
            return "Staked the two portals of " + name + ". Drones clear them; the carrier bores the tunnel.";
        }

        /// <summary>How far the carrier has got with a staked tunnel, or what has to be done to start it.</summary>
        private static string DigStatus(Worksite ws)
        {
            var plan = ProjectRecords.AllPlans.Find(p => p.Id == ws.PlanId);
            var leg = LegOf(plan, ws);
            if (leg < 0)
            {
                return "The plan was changed: stake it again.";
            }

            if (plan.Chain.Legs[leg].IsBuilt)
            {
                return "Tunnel: dug.";
            }

            return WithLeg(plan, leg, () =>
            {
                var dug = PlanActions.DigText(plan);
                if (dug.Length > 0)
                {
                    return "Tunnel: " + dug.ToLowerInvariant() + ".";
                }

                return string.IsNullOrEmpty(plan.Route) ? "Tunnel: no route yet (select this leg on the map, PLAN ROUTE, then USE ROUTE)." : "Tunnel: route chosen, start the carrier at the START.";
            });
        }
    }
}
