using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Survey gates drawn in the world: a floating "!" over a ring on the ground (walk or drive into it), or a ring in the air (fly through it). First slice: placed with the console
    /// (<c>tbm gate</c>), the pass is registered and shown, nothing else uses it yet. The tests are in <see cref="GateMath"/>; this file draws and reads the player's position.
    /// Local to the player: nothing is sent over the network.
    /// </summary>
    internal static class GateMarkers
    {
        private class Placed
        {
            public GateMath.Gate Gate;
            public float PassedAt = -1f;
            public bool Chain, Missed;   // part of a survey lane chain; passed outside the radius
            public int Index;            // place in the chain, from 1
            public float Progress01;       // how far the station in the ring has read, 0 to 1
            public bool Stationed, Reading; // a survey station stands in the marker's ring: not started yet / reading now (the marker stays until the read is finished)
            public double Arc;            // a ring: how far along the survey path it stands
            public bool Settled;         // a marker moved off whatever stood on the spot once its chunks loaded (ClearSpot)
            public bool Spot;            // a runway plan's survey spot: done by standing in the ring for RunwayLayouts.StandSeconds, not by a station
            public string SpotPlan = "";
            public int SpotIndex, SpotCount;
            public string SpotName = "";
            public float Dwell;          // seconds stood in the ring so far
            public int Tries;            // tries at drawing enemies made in this stay (SurveyAmbush.Tries)
        }

        private static readonly List<Placed> Gates = new List<Placed>();

        /// <summary>A gate as another player sees it: where it is, which colour it has in its chain (0 the first, 1 the last, 2 the next, 3 to 5 the ones after) and what has become of it.</summary>
        internal struct SharedGate
        {
            public GateMath.Gate Gate;
            public byte Colour;
            public byte State;     // the flags below
            public byte Progress;  // how far the station's read has got, 0 to 100
        }

        internal const byte Stationed = 1, Reading = 2, Passed = 4, Missed_ = 8, Pattern = 16; // a pattern ring is for the others in the same vehicle only

        private sealed class Others
        {
            public List<SharedGate> Gates;
            public float Until;
        }

        private const float SharedFor = 10f; // seconds without word before another player's gates are taken down
        private static readonly Dictionary<int, Others> others = new Dictionary<int, Others>();

        /// <summary>The chain gates this player sees now, the next one first (with those just done), and the flight training rings on show.</summary>
        internal static List<SharedGate> Snapshot()
        {
            var list = new List<SharedGate>();
            var ahead = 0;
            var active = Active();
            var activeAt = active != null ? Gates.IndexOf(active) : -1;
            for (var i = 0; i < Gates.Count && list.Count < 12; i++)
            {
                var gt = Gates[i];
                if (!gt.Chain)
                {
                    continue;
                }

                var passed = gt.PassedAt >= 0f;
                if (!passed && (activeAt < 0 || i < activeAt || ahead > 3))
                {
                    continue;
                }

                var colour = gt.Index == 1 ? 0 : gt.Index == chainTotal ? 1 : i == activeAt ? 2 : 2 + Mathf.Max(1, ahead);
                ahead += passed ? 0 : 1;
                var state = (passed ? Passed : 0) | (gt.Missed ? Missed_ : 0) | (gt.Stationed ? Stationed : 0) | (gt.Reading ? Reading : 0);
                list.Add(new SharedGate { Gate = gt.Gate, Colour = (byte)colour, State = (byte)state, Progress = (byte)(Mathf.Clamp01(gt.Progress01) * 100f) });
            }

            for (var i = 0; i < PatternRings.Shown.Count; i++)
            {
                list.Add(new SharedGate { Gate = PatternRings.Shown[i], Colour = (byte)(2 + i), State = Pattern });
            }

            return list;
        }

        /// <summary>Another player's gates, as they are now (an empty list takes them down).</summary>
        internal static void Shared(int owner, List<SharedGate> gates)
        {
            if (gates.Count == 0)
            {
                others.Remove(owner);
                return;
            }

            others[owner] = new Others { Gates = gates, Until = Time.time + SharedFor };
            EnsureDrawer();
        }

        internal static void ClearShared()
        {
            others.Clear();
        }

        private static void BuildShared(Vector3 camPos, Vector3 right)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world?.GetPrimaryPlayer();
            foreach (var kv in others)
            {
                var o = kv.Value;
                if (Time.time > o.Until)
                {
                    continue;
                }

                var owner = world?.GetEntity(kv.Key) as EntityPlayer;
                var aboard = me != null && me.AttachedToEntity != null && owner != null && owner.AttachedToEntity == me.AttachedToEntity;
                foreach (var s in o.Gates)
                {
                    if ((s.State & Pattern) != 0 && !aboard)
                    {
                        continue;
                    }

                    var passed = (s.State & Passed) != 0;
                    var reading = !passed && (s.State & Reading) != 0;
                    fade = !passed && s.Colour > 2 ? 0.65f - 0.15f * (s.Colour - 2) : 1f;
                    var col = passed ? ((s.State & Missed_) != 0 ? Missed : Done) : reading ? ReadingCol : (s.State & Stationed) != 0 ? StationCol
                        : s.Colour == 0 ? StartCol : s.Colour == 1 ? EndCol : s.Colour == 2 ? Next : Waiting;
                    DrawGate(s.Gate, col, reading, passed, s.Progress / 100f, camPos, right);
                }
            }

            fade = 1f;
        }

        private static GameObject drawer;
        private static Material mat;
        private static Mesh mesh;
        private static Vector3 eye;
        private static MeshRenderer renderer;
        private static readonly List<Vector3> verts = new List<Vector3>();
        private static readonly List<Color> cols = new List<Color>();
        private static readonly List<int> tris = new List<int>();
        private static Vector3 prev;
        private static bool hasPrev;
        private static readonly HashSet<string> seenCameras = new HashSet<string>();
        private static float missedAt;
        private static int chainTotal, chainHits, chainMisses;
        private static Vector3 chainFirst, chainLast;

        /// <summary>The first and last gate of the chain in the world (x and z; y is 0), for the compass: the survey path runs a little past START and END, so the gates are not on the plan's own points.</summary>
        public static bool ChainEnds(out Vector3 first, out Vector3 last)
        {
            first = chainFirst;
            last = chainLast;
            return Gates.Exists(x => x.Chain);
        }
        private static string chainPlanId = "";
        private static float chainAgl, nextRefresh;
        private static bool chainCruise;   // the rings stand at the survey flight's cruise altitude
        private static float chainOffsets;
        private static float fade = 1f;
        private const float KeepAfterPass = 4f;

        private sealed class Draw : MonoBehaviour
        {
            private void LateUpdate() { GateMarkers.Rebuild(); }
        }

        /// <summary>The runway survey spot the player is standing in, with the seconds left (for the map's read-out); empty when none.</summary>
        public static string SpotStanding = "";

        /// <summary>A survey spot of a runway plan that should be on show.</summary>
        internal sealed class SpotWant
        {
            public string Plan, Name;
            public int Index, Count;
            public float X, Z;
        }

        /// <summary>
        /// The survey chain of a runway plan: its unread spots, made into the same chain of ground markers the survey tool makes for a tunnel plan, nearer end first (first one green, the next blue,
        /// the three after it amber and fainter, the last red, the rest hidden until their turn; only the next one counts). The difference is how a marker is done: by standing in the ring for
        /// <see cref="RunwayLayouts.StandSeconds"/>, not by a station finishing its read. Made when there is none for this plan, and again when the spots left differ from the chain's.
        /// </summary>
        internal static void SyncSpots(IList<SpotWant> wanted, Vector3 from)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            var planId = wanted.Count > 0 ? wanted[0].Plan : "";
            var left = new HashSet<int>();
            foreach (var w in wanted)
            {
                left.Add(w.Index);
            }

            var have = new HashSet<int>();
            var stale = false;
            foreach (var g in Gates)
            {
                if (g.Spot && g.PassedAt < 0f)
                {
                    have.Add(g.SpotIndex);
                    stale |= g.SpotPlan != planId || !left.Contains(g.SpotIndex);
                }
            }

            if (wanted.Count == 0 || Gates.Exists(g => g.Chain && !g.Spot))
            {
                if (have.Count > 0)
                {
                    Gates.RemoveAll(g => g.Spot && g.PassedAt < 0f); // none to read any more, or the survey tool's own chain is on show
                }

                return;
            }

            if (!stale && have.Count == left.Count)
            {
                return;
            }

            // the chain: from the end of the plan nearer the player
            var ordered = new List<SpotWant>(wanted);
            ordered.Sort((x, y) => x.Index.CompareTo(y.Index));
            var first = ordered[0];
            var last = ordered[ordered.Count - 1];
            if ((last.X - from.x) * (last.X - from.x) + (last.Z - from.z) * (last.Z - from.z) < (first.X - from.x) * (first.X - from.x) + (first.Z - from.z) * (first.Z - from.z))
            {
                ordered.Reverse();
            }

            Gates.RemoveAll(g => g.Chain);
            for (var i = 0; i < ordered.Count; i++)
            {
                var w = ordered[i];
                var gate = new GateMath.Gate { X = w.X, Z = w.Z, Y = world.GetHeightAt(w.X, w.Z) + 1f, Radius = 3f };
                Gates.Add(new Placed { Gate = gate, Chain = true, Index = i + 1, Settled = true, Spot = true, SpotPlan = w.Plan, SpotIndex = w.Index, SpotCount = w.Count, SpotName = w.Name });
            }

            chainPlanId = planId;
            chainFirst = new Vector3(ordered[0].X, 0f, ordered[0].Z);
            chainLast = new Vector3(ordered[ordered.Count - 1].X, 0f, ordered[ordered.Count - 1].Z);
            chainTotal = ordered.Count;
            chainHits = 0;
            chainMisses = 0;
            chainOffsets = 0f;
            EnsureDrawer();
            Tbm.Log.Out($"Runway survey chain: {ordered.Count} markers for plan {planId}, from the end nearer the player");
        }

        /// <summary>A survey spot: standing in the ring fills the read; when it is full the spot is done.</summary>
        private static void SpotTick(Placed gt, EntityPlayerLocal me)
        {
            var g = gt.Gate;
            var now = me.position;
            if ((new Vector3(g.X, 0f, g.Z) - new Vector3(now.x, 0f, now.z)).sqrMagnitude < 150f * 150f)
            {
                RaycastHit hit;
                if (Physics.Raycast(new Vector3(g.X, g.Y + 3f, g.Z) - Origin.position, Vector3.down, out hit, 8f))
                {
                    g.Y = hit.point.y + Origin.position.y; // onto the real ground, trees and roofs included
                    gt.Gate = g;
                }
            }

            if (GateMath.InsideGround(g, now.x, now.y, now.z))
            {
                gt.Dwell += Mathf.Min(Time.deltaTime, 0.25f);
                gt.Reading = true;
                gt.Progress01 = Mathf.Clamp01(gt.Dwell / RunwayLayouts.StandSeconds);
                while (gt.Tries < SurveyAmbush.Tries.Length && gt.Progress01 >= SurveyAmbush.Tries[gt.Tries] && gt.Dwell < RunwayLayouts.StandSeconds)
                {
                    SurveyAmbush.Try(me, Instrument.Gpr, "try " + (gt.Tries + 1) + " at spot " + (gt.SpotIndex + 1) + " of " + gt.SpotName); // standing in the ring is quiet work
                    gt.Tries++;
                }

                if (gt.Dwell >= RunwayLayouts.StandSeconds)
                {
                    gt.PassedAt = Time.time;
                    gt.Reading = false;
                    Tbm.Log.Out($"Runway survey spot {gt.SpotIndex + 1} of {gt.SpotCount} read at {g.X:0.0} {g.Z:0.0}");
                    RunwayLayouts.SpotRead(gt.SpotPlan, gt.SpotIndex);
                }
                else
                {
                    SpotStanding = gt.SpotName.ToUpper() + " SPOT " + (gt.SpotIndex + 1) + " OF " + gt.SpotCount + ": STAND STILL, " + Mathf.CeilToInt(RunwayLayouts.StandSeconds - gt.Dwell) + " S";
                }
            }
            else
            {
                gt.Dwell = 0f; // it has to be one stay
                gt.Tries = 0;
                gt.Reading = false;
                gt.Progress01 = 0f;
            }
        }

        public static string Command(List<string> p)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "No player.";
            }

            var what = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (what == "clear")
            {
                Gates.Clear();
                return "Gates cleared.";
            }

            if (what == "auto")
            {
                if (p.Count > 2 && (p[2] == "on" || p[2] == "off"))
                {
                    Auto = p[2] == "on";
                }

                return "Gates are made " + (Auto ? "when a survey is started from the ground or by the gyrocopter" : "only with tbm gate lane") + ". Usage: tbm gate auto on|off.";
            }

            if (what == "skip")
            {
                var next = Active();
                if (next == null)
                {
                    return "No chain under way.";
                }

                next.PassedAt = Time.time;
                next.Missed = true;
                chainMisses++;
                return "Gate " + next.Index + " skipped.";
            }

            if (what == "lane")
            {
                return Lane(me, world, p);
            }

            if (what != "ground" && what != "ring")
            {
                return "Usage: tbm gate lane [spacing m] [height m, default the drone altitude setting] (a chain along the plan's survey path: rings if you ride, markers on foot; only the next one counts), tbm gate skip (give up the next one),  tbm gate ground [metres ahead] (a floating ! to walk into), tbm gate ring [metres ahead] [radius] (a ring in the air, facing the way you look, at your height), tbm gate clear. " + Gates.Count + " placed.";
            }

            float ahead, radius;
            if (!(p.Count > 2 && float.TryParse(p[2], out ahead)))
            {
                ahead = what == "ring" ? 60f : 10f;
            }

            if (!(p.Count > 3 && float.TryParse(p[3], out radius)))
            {
                radius = what == "ring" ? 8f : 2.5f;
            }

            // riding: the vehicle's nose (the player's own rotation is relative to the seat there, which put the first ring to the left and behind); on foot: the way you face
            var ride = me.AttachedToEntity;
            var heading = ride != null ? ride.transform.eulerAngles.y : me.rotation.y;
            float nx, nz;
            GateMath.Facing(heading, out nx, out nz);
            var pos = me.position;
            var g = new GateMath.Gate { X = pos.x + nx * ahead, Y = pos.y, Z = pos.z + nz * ahead, NX = nx, NZ = nz, Radius = Mathf.Max(0.5f, radius), Ring = what == "ring" };
            if (!g.Ring)
            {
                RaycastHit hit;
                if (Physics.Raycast(new Vector3(g.X, g.Y + 40f, g.Z) - Origin.position, Vector3.down, out hit, 80f))
                {
                    g.Y = hit.point.y + Origin.position.y;
                }
            }
            else if (me.AttachedToEntity == null)
            {
                g.Y += 2f; // on foot: the ring's centre at about head height
            }

            Gates.Add(new Placed { Gate = g });
            EnsureDrawer();
            Tbm.Log.Out($"Gate placed: {(g.Ring ? "ring" : "ground")} at {g.X:0.0} {g.Y:0.0} {g.Z:0.0}, radius {g.Radius:0.0}");
            return (g.Ring ? "Ring" : "Marker") + " placed " + ahead.ToString("0") + " m ahead.";
        }

        /// <summary>The next gate of the chain still to pass.</summary>
        /// <summary>
        /// The level the gyrocopter autopilot holds its height over along the path (GyroAuto's cruise): the highest top, trees and buildings included, from 10 m behind to 140 m ahead
        /// of where it is. Seen from a ring, that is the same stretch round the ring, so a ring at this plus the drone height is where the autopilot flies (the first chains put the
        /// rings over the local top only, and the autopilot flew above every one).
        /// </summary>
        private static float RingLevel(World world, float x, float z, float nx, float nz)
        {
            var top = 0f;
            for (var d = -10; d <= 140; d += 15)
            {
                top = Mathf.Max(top, DroneAvoid.Top(world, x + nx * d, z + nz * d));
            }

            return top;
        }

        /// <summary>The chain is made when a survey is started from the ground or by the gyrocopter (tbm gate auto off to stop it).</summary>
        public static bool Auto = true;

        /// <summary>Called when a survey starts: the gates of its lane, for the ones who fly (gyrocopter) or walk and drive (ground) it. Null when none were made.</summary>
        public static string ForSurvey(EntityPlayerLocal me, Plan plan, ISurveyArea path = null, double from = 0, bool cruise = false)
        {
            if (!Auto || me == null || plan == null || !HasPath(me, plan) || GameManager.Instance.World == null)
            {
                return null;
            }

            var text = Lane(me, GameManager.Instance.World, plan, 60f, DroneLane.Clearance, path, from, cruise);
            return text != null && text.StartsWith("No ") ? null : text;
        }

        /// <summary>The flight has jumped on along its path: the rings it leaves behind go.</summary>
        public static void SkipTo(double arc)
        {
            Gates.RemoveAll(x => x.Chain && x.Gate.Ring && x.PassedAt < 0f && x.Arc < arc - 1);
        }

        /// <summary>The plan the markers on the ground belong to ("" when there are none).</summary>
        public static string ChainPlan { get { return chainPlanId; } }

        /// <summary>The station spots of a site as ground markers (the trader's survey job): a ring for each station of the pattern that covers the site.</summary>
        public static int ForSite(World world, Plan site)
        {
            var spots = SurveyStations.SpotsFor(site);
            Gates.RemoveAll(x => x.Chain);
            for (var i = 0; i < spots.Count; i++)
            {
                var sp = spots[i];
                var g = new GateMath.Gate { X = sp.X, Z = sp.Z, NX = sp.NX, NZ = sp.NZ, Ring = false, Radius = 3f };
                g.Y = world.GetHeightAt(sp.X, sp.Z) + 1f;
                var settled = Settle(world, ref g);
                Gates.Add(new Placed { Gate = g, Chain = true, Index = i + 1, Settled = settled });
            }

            chainPlanId = site.Id;
            chainFirst = new Vector3(spots[0].X, 0f, spots[0].Z);
            chainLast = new Vector3(spots[spots.Count - 1].X, 0f, spots[spots.Count - 1].Z);
            chainTotal = spots.Count;
            chainHits = 0;
            chainMisses = 0;
            chainOffsets = 0f;
            EnsureDrawer();
            Tbm.Log.Out($"Gate chain: {spots.Count} markers over {site.Name}, {(site.IsArea ? "an area" : "a " + site.SiteRadius + " m site")} read {SurveyStations.Radius} m round by each station");
            return spots.Count;
        }

        /// <summary>Where the marker for the station spot near (x, z) of this plan's chain stands now (it may have been moved off an obstacle), within <paramref name="within"/> metres of that point.</summary>
        public static bool CenterNear(string planId, float x, float z, float within, out float cx, out float cz)
        {
            cx = x;
            cz = z;
            var tilde = planId.IndexOf('~');
            Others theirs;
            int owner;
            if (planId != chainPlanId && tilde > 0 && int.TryParse(planId.Substring(tilde + 1), out owner) && others.TryGetValue(owner, out theirs))
            {
                var nearest = within;
                var any = false;
                foreach (var g in theirs.Gates)
                {
                    var d = PlacementBonus.Distance(g.Gate.X, g.Gate.Z, x, z);
                    if (!g.Gate.Ring && d <= nearest)
                    {
                        nearest = d;
                        cx = g.Gate.X;
                        cz = g.Gate.Z;
                        any = true;
                    }
                }

                return any;
            }

            if (planId != chainPlanId)
            {
                return false;
            }

            var best = within;
            var found = false;
            foreach (var g in Gates)
            {
                if (!g.Chain || g.Gate.Ring)
                {
                    continue;
                }

                var d = PlacementBonus.Distance(g.Gate.X, g.Gate.Z, x, z);
                if (d <= best)
                {
                    best = d;
                    cx = g.Gate.X;
                    cz = g.Gate.Z;
                    found = true;
                }
            }

            return found;
        }

        private static Placed Active()
        {
            return Gates.Find(x => x.Chain && x.PassedAt < 0f);
        }

        private static string Lane(EntityPlayerLocal me, World world, List<string> p)
        {
            float spacing, agl;
            if (!(p.Count > 2 && float.TryParse(p[2], out spacing)))
            {
                spacing = 60f;
            }

            if (!(p.Count > 3 && float.TryParse(p[3], out agl)))
            {
                agl = DroneLane.Clearance; // the drone settings' height (tbm drone altitude, the laptop setting)
            }

            return Lane(me, world, ProjectRecords.ActivePlan, spacing, agl);
        }

        /// <summary>A plan with a path to put gates on: a START and an END, or for the gyrocopter's rings a survey area (its lanes). An area has no line for station markers.</summary>
        private static bool HasPath(EntityPlayerLocal me, Plan plan)
        {
            return plan.HasEnd || (plan.IsArea && me.AttachedToEntity is EntityVGyroCopter);
        }

        private static string Lane(EntityPlayerLocal me, World world, Plan plan, float spacing, float agl, ISurveyArea path = null, double from = 0, bool cruise = false)
        {
            if (plan == null || !HasPath(me, plan))
            {
                return "No plan with a START and an END: plan a route on the map first.";
            }

            var ring = me.AttachedToEntity is EntityVGyroCopter; // rings for the gyrocopter; markers on foot and for any other vehicle
            var area = path ?? Survey.AreaOf(plan, me.position); // a flight's own path: carried on, it is laid over only what is left
            // markers are where survey stations stand: along the plan's line itself (the tunnel's), as far apart as the stations' radius and overlap allow, from the end nearer the player
            var spots = ring ? GateMath.Chain(area, spacing, from) : StationLane(plan, me.position);
            spacing = ring ? spacing : SurveyStations.Spacing;
            Gates.RemoveAll(x => x.Chain);
            for (var i = 0; i < spots.Count; i++)
            {
                var sp = spots[i];
                var g = new GateMath.Gate { X = sp.X, Z = sp.Z, NX = sp.NX, NZ = sp.NZ, Ring = ring, Radius = ring ? 10f : 3f };
                var settled = false;
                if (ring)
                {
                    g.Y = Mathf.Min((cruise ? SurveyFlight.CruiseFloor : RingLevel(world, sp.X, sp.Z, sp.NX, sp.NZ)) + agl, SurveyFlight.Ceiling);
                }
                else
                {
                    g.Y = world.GetHeightAt(sp.X, sp.Z) + 1f;
                    settled = Settle(world, ref g);
                }

                Gates.Add(new Placed { Gate = g, Chain = true, Index = i + 1, Settled = settled, Arc = ring ? sp.Arc : 0 });
            }

            chainCruise = ring && cruise;
            chainAgl = agl;
            chainPlanId = plan.Id;
            chainFirst = new Vector3(spots[0].X, 0f, spots[0].Z);
            chainLast = new Vector3(spots[spots.Count - 1].X, 0f, spots[spots.Count - 1].Z);
            chainTotal = spots.Count;
            chainHits = 0;
            chainMisses = 0;
            chainOffsets = 0f;
            EnsureDrawer();
            Tbm.Log.Out($"Gate chain: {spots.Count} {(ring ? "rings" : "markers")} along {plan.Name}, every {spacing:0} m, path {area.PathLength:0} m, {(ring ? agl.ToString("0") + " m over the highest ground" : "on the ground")}");
            return spots.Count + (ring ? " rings" : " markers") + " along the survey path of " + plan.Name + (ring ? ". Fly through the first; only the next one counts." : " (station spots " + spacing.ToString("0") + " m apart for a " + SurveyStations.Radius + " m read). Put a survey station in each marker's ring and start it: the marker goes when its read has finished.");
        }

        /// <summary>The station spots along the plan's line, starting at the end nearer the player.</summary>
        private static List<GateMath.Spot> StationLane(Plan plan, Vector3 from)
        {
            Vector3i a = plan.Start, b = plan.End;
            var da = (a.x + 0.5f - from.x) * (a.x + 0.5f - from.x) + (a.z + 0.5f - from.z) * (a.z + 0.5f - from.z);
            var db = (b.x + 0.5f - from.x) * (b.x + 0.5f - from.x) + (b.z + 0.5f - from.z) * (b.z + 0.5f - from.z);
            if (db < da)
            {
                var t = a;
                a = b;
                b = t;
            }

            return GateMath.StationSpots(a.x + 0.5f, a.z + 0.5f, b.x + 0.5f, b.z + 0.5f, SurveyStations.Spacing);
        }

        private static bool Open(World world, int x, int y, int z)
        {
            var b = world.GetBlock(new Vector3i(x, y, z));
            return b.isair || !b.Block.IsCollideMovement;
        }

        /// <summary>
        /// Where a station could stand at or near (x, z): bare terrain with room above it (a station block is a metre cube), not under a roof, and not on or against a pole, tree, wall or
        /// the water. Tries the spot itself and then rings of spots round it out to the reach given (see Reach). False when the chunks are not loaded (nothing is known yet) or nothing clear was found
        /// (the spot is then left where it was).
        /// </summary>
        private static bool ClearSpot(World world, float x, float z, float reach, out float cx, out float cz, out float gy)
        {
            cx = x;
            cz = z;
            gy = 0f;
            if (world.GetChunkFromWorldPos(new Vector3i(Mathf.FloorToInt(x), 64, Mathf.FloorToInt(z))) == null)
            {
                return false;
            }

            for (var ring = 0; ring <= Mathf.CeilToInt(reach / 2f); ring++)
            {
                var n = ring == 0 ? 1 : Mathf.Min(24, 8 * ring);
                for (var k = 0; k < n; k++)
                {
                    var a = k * 2f * Mathf.PI / n;
                    float px = x + Mathf.Cos(a) * ring * 2f, pz = z + Mathf.Sin(a) * ring * 2f;
                    int bx = Mathf.FloorToInt(px), bz = Mathf.FloorToInt(pz);
                    var top = world.GetHeight(bx, bz);
                    var ground = top;
                    while (ground > top - 40 && ground > 0)
                    {
                        var bv = world.GetBlock(new Vector3i(bx, ground, bz));
                        if (!bv.isair && bv.Block.shape != null && bv.Block.shape.IsTerrain())
                        {
                            break;
                        }

                        ground--;
                    }

                    if (top - ground > 3 || world.IsWater(new Vector3i(bx, ground + 1, bz)))
                    {
                        continue; // something tall stands on the terrain here (a pole, a tree, a roof), or it is wet
                    }

                    var clear = true;
                    for (var i = -1; i <= 1 && clear; i++)
                    {
                        for (var j = -1; j <= 1 && clear; j++)
                        {
                            for (var h = 1; h <= 3; h++)
                            {
                                if (!Open(world, bx + i, ground + h, bz + j))
                                {
                                    clear = false;
                                    break;
                                }
                            }
                        }
                    }

                    if (clear)
                    {
                        cx = bx + 0.5f;
                        cz = bz + 0.5f;
                        gy = ground + 1f;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>How far a station may stand off its place on the lane and still read the lane's line with the overlap asked for: the disc's chord at that offset must reach halfway to the next station.</summary>
        private static float Reach()
        {
            var half = SurveyStations.Spacing / 2f;
            var r = (float)SurveyStations.Radius;
            return Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, r * r - half * half)) - 1f, 4f, 16f);
        }

        /// <summary>Moves a ground marker to a clear spot near where it was (once its chunks are loaded). True when it could be judged.</summary>
        private static bool Settle(World world, ref GateMath.Gate g)
        {
            float cx, cz, gy;
            if (world.GetChunkFromWorldPos(new Vector3i(Mathf.FloorToInt(g.X), 64, Mathf.FloorToInt(g.Z))) == null)
            {
                return false;
            }

            if (ClearSpot(world, g.X, g.Z, Reach(), out cx, out cz, out gy))
            {
                g.X = cx;
                g.Z = cz;
                g.Y = gy;
            }
            else
            {
                Tbm.Log.Out($"Gate marker at {g.X:0} {g.Z:0}: no clear ground within {Reach():0} m, left in place");
            }

            return true;
        }

        /// <summary>Called every frame: test the player's move since the last frame against every gate that is waiting.</summary>
        public static void Tick()
        {
            SpotStanding = "";
            if (Gates.Count == 0)
            {
                hasPrev = false;
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return;
            }

            var now = me.position;
            if (Time.time >= nextRefresh && Active() != null)
            {
                // the ground a long way off is not loaded when the chain is made (only the terrain height is known there): the next few rings are worked out again as the trees and buildings
                // come in, until 120 m off, where they are left as they are
                nextRefresh = Time.time + 1f;
                var act = Gates.IndexOf(Active());
                for (var k = act; k < Gates.Count; k++)
                {
                    // ground markers are judged as soon as their chunks are loaded, not only when they are next (a house or a pole is seen from far off)
                    if (Gates[k].Chain && !Gates[k].Gate.Ring && !Gates[k].Settled)
                    {
                        var gm = Gates[k].Gate;
                        Gates[k].Settled = Settle(world, ref gm);
                        Gates[k].Gate = gm;
                    }
                }

                if (chainCruise)
                {
                    foreach (var placed in Gates)
                    {
                        if (placed.Chain && placed.Gate.Ring && placed.PassedAt < 0f)
                        {
                            var ringGate = placed.Gate;
                            ringGate.Y = SurveyFlight.CruiseFloor + chainAgl; // where the autopilot flies
                            placed.Gate = ringGate;
                        }
                    }
                }

                for (var k = act; !chainCruise && k < Gates.Count && k <= act + 3; k++)
                {
                    var gr = Gates[k].Gate;
                    if (Gates[k].Chain && gr.Ring && (new Vector3(gr.X, 0f, gr.Z) - new Vector3(now.x, 0f, now.z)).sqrMagnitude > 120f * 120f)
                    {
                        gr.Y = Mathf.Min(RingLevel(world, gr.X, gr.Z, gr.NX, gr.NZ) + chainAgl, SurveyFlight.Ceiling);
                        Gates[k].Gate = gr;
                    }
                }
            }

            if (hasPrev && (now - prev).sqrMagnitude > 250f * 250f)
            {
                hasPrev = false; // teleport or a world change
            }

            for (var i = Gates.Count - 1; i >= 0; i--)
            {
                var gt = Gates[i];
                if (gt.PassedAt >= 0f)
                {
                    if (Time.time - gt.PassedAt > KeepAfterPass)
                    {
                        Gates.RemoveAt(i);
                    }

                    continue;
                }

                if (gt.Spot)
                {
                    if (gt == Active())
                    {
                        SpotTick(gt, me); // only the next marker of the chain counts
                    }

                    continue;
                }

                if (gt.Chain && !gt.Gate.Ring)
                {
                    // a ground marker is done when a station standing in its ring has finished its read (a station that is picked up, destroyed or runs out of power mid-read never finishes, and the marker waits) (any marker, in any order: stations are placed, not walked to)
                    StationCheck(gt, me);
                    if (gt.PassedAt >= 0f)
                    {
                        continue;
                    }
                }

                if (gt.Chain && gt != Active())
                {
                    continue;
                }

                var g = gt.Gate;
                if (!g.Ring)
                {
                    if (gt.Chain && (new Vector3(g.X, 0f, g.Z) - new Vector3(now.x, 0f, now.z)).sqrMagnitude < 150f * 150f)
                    {
                        // the chunks are loaded this near: move the marker off whatever stands on the spot (a pole, a tree, a wall), then put it on the real ground
                        if (!gt.Settled)
                        {
                            gt.Settled = Settle(world, ref g);
                        }

                        RaycastHit hit;
                        if (Physics.Raycast(new Vector3(g.X, g.Y + 3f, g.Z) - Origin.position, Vector3.down, out hit, 8f))
                        {
                            g.Y = hit.point.y + Origin.position.y;
                        }

                        gt.Gate = g;
                    }

                    if (!gt.Chain && GateMath.InsideGround(g, now.x, now.y, now.z))
                    {
                        gt.PassedAt = Time.time;
                        Tbm.Log.Out($"Gate reached: ground marker at {g.X:0.0} {g.Z:0.0}");
                        GameManager.ShowTooltip(me, gt.Chain ? Progress(gt, true, 0f) : "Marker reached.");
                    }

                    continue;
                }

                if (!hasPrev)
                {
                    continue;
                }

                if (gt.Chain)
                {
                    // flying along the lane toward the ring counts; lining up across its plane from the side does not (the first ring was "passed" by the autopilot while it was still turning
                    // onto the line)
                    var mx = now.x - prev.x;
                    var mz = now.z - prev.z;
                    var mm = Mathf.Sqrt(mx * mx + mz * mz);
                    if (mm < 1e-4f || (mx * g.NX + mz * g.NZ) / mm < 0.5f)
                    {
                        continue;
                    }
                }

                float off;
                bool fwd;
                if (GateMath.CrossedRing(g, prev.x, prev.y, prev.z, now.x, now.y, now.z, out off, out fwd))
                {
                    gt.PassedAt = Time.time;
                    Tbm.Log.Out($"Gate passed: ring at {g.X:0.0} {g.Y:0.0} {g.Z:0.0}, {off:0.0} m from the centre, {(fwd ? "forward" : "backward")}");
                    GameManager.ShowTooltip(me, gt.Chain ? Progress(gt, true, off) : "Ring passed, " + off.ToString("0.0") + " m from the centre" + (fwd ? "." : " (the wrong way)."));
                }
                else
                {
                    var wide = g;
                    wide.Radius = 1e9f;
                    if (GateMath.CrossedRing(wide, prev.x, prev.y, prev.z, now.x, now.y, now.z, out off, out fwd) && Time.time - missedAt > 2f && (!gt.Chain || off <= g.Radius * 2.5f))
                    {
                        missedAt = Time.time;
                        if (gt.Chain)
                        {
                            gt.PassedAt = Time.time;
                            gt.Missed = true;
                            Tbm.Log.Out($"Gate missed: chain ring {gt.Index} of {chainTotal}, {off:0.0} m from the centre (radius {g.Radius:0.0})");
                            GameManager.ShowTooltip(me, Progress(gt, false, off));
                            continue;
                        }

                        Tbm.Log.Out($"Gate missed: ring at {g.X:0.0} {g.Y:0.0} {g.Z:0.0}, {off:0.0} m from the centre (radius {g.Radius:0.0})");
                        GameManager.ShowTooltip(me, "Missed the ring, " + off.ToString("0.0") + " m from the centre.");
                    }
                }
            }

            prev = now;
            hasPrev = true;
        }

        private static void StationCheck(Placed gt, EntityPlayerLocal me)
        {
            var g = gt.Gate;
            gt.Stationed = false;
            gt.Reading = false;
            var reach = (g.Radius + 1f) * (g.Radius + 1f);
            foreach (var s in SurveyStations.List)
            {
                var dx = s.Pos.x + 0.5f - g.X;
                var dz = s.Pos.z + 0.5f - g.Z;
                if (dx * dx + dz * dz > reach)
                {
                    continue;
                }

                var forPlan = s.PlanId == chainPlanId || (s.PlanId.Length == 0 && Survey.PlanId == chainPlanId);
                if ((!s.Reading && s.Done && forPlan) || (!s.Reading && Survey.WasReadAt(s.Pos.x, s.Pos.z)))
                {
                    gt.PassedAt = Time.time;
                    Tbm.Log.Out($"Gate reached: station read finished at {s.Pos.x} {s.Pos.z} for marker {gt.Index} of {chainTotal}");
                    GameManager.ShowTooltip(me, Progress(gt, true, 0f).Replace("Gate ", "Station spot "));
                    return;
                }

                gt.Stationed = true;
                gt.Reading = s.Reading;
                gt.Progress01 = s.Reading ? Mathf.Clamp01(1f - (s.ReadyAt - Time.time) / s.Seconds) : 0f;
            }
        }

        /// <summary>The tooltip for a chain gate just passed (or missed), and a summary after the last one.</summary>
        private static string Progress(Placed gt, bool hit, float off)
        {
            if (hit)
            {
                chainHits++;
                chainOffsets += off;
            }
            else
            {
                chainMisses++;
            }

            var text = (hit ? "Gate " : "Missed gate ") + gt.Index + " of " + chainTotal + (hit && gt.Gate.Ring ? ", " + off.ToString("0.0") + " m off centre" : "") + (hit ? "." : ", " + off.ToString("0.0") + " m off centre.");
            if (gt.Index >= chainTotal)
            {
                var mean = chainHits > 0 ? chainOffsets / chainHits : 0f;
                text += " Chain done: " + chainHits + " passed, " + chainMisses + " missed" + (chainHits > 0 && gt.Gate.Ring ? ", " + mean.ToString("0.0") + " m off centre on average." : ".");
                Tbm.Log.Out("Gate chain finished: " + chainHits + " passed, " + chainMisses + " missed, mean offset " + mean.ToString("0.0") + " m");
            }

            return text;
        }

        internal static void EnsureDrawer()
        {
            if (drawer == null)
            {
                drawer = new GameObject("TbmGates");
                drawer.AddComponent<Draw>();
                mesh = new Mesh { name = "TbmGates" };
                mesh.MarkDynamic();
                drawer.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = drawer.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                UnityEngine.Object.DontDestroyOnLoad(drawer);
            }

            if (mat == null)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null)
                {
                    Tbm.Log.Out("Gates: shader Hidden/Internal-Colored not found, nothing will be drawn");
                    return;
                }

                mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 2999; // before the see-through things: a gyrocopter's windscreen drawn first hid the gates behind it
                renderer.sharedMaterial = mat;
            }
        }

        private static Color Pal(FieldbookCore.Tone t, Color off) { if (!FieldbookCore.Palette.Active) { return off; } var c = FieldbookCore.Palette.Rgb(t, FieldbookCore.Palette.Mode); return new Color(c[0] / 255f, c[1] / 255f, c[2] / 255f); }
        private static Color Slot(int slot, Color off) { var c = FieldbookCore.Palette.Route(slot); return c == null ? off : new Color(c[0] / 255f, c[1] / 255f, c[2] / 255f); }
        private static Color Waiting { get { return Pal(FieldbookCore.Tone.Warn, new Color(1f, 0.7f, 0.1f)); } }   // a lone gate, and the chain gates after the next
        private static Color StartCol { get { return Pal(FieldbookCore.Tone.Good, new Color(0f, 0.8f, 0f)); } }   // the first gate of a chain: the START green of the map (pure channels: the framebuffer's conversion from linear lifts a small channel a lot and washed the first picks out toward white)
        private static Color EndCol { get { return Pal(FieldbookCore.Tone.Bad, new Color(1f, 0f, 0f)); } }   // the last: the END red
        private static Color Next { get { return Slot(3, new Color(0f, 0.15f, 1f)); } }   // the next gate of a chain: the blue of the survey start on the map
        private static Color ReadingCol { get { return Pal(FieldbookCore.Tone.Warn, new Color(1f, 0.75f, 0f)); } }   // a station in the ring is reading now: amber
        private static Color StationCol { get { return Slot(4, new Color(0.67f, 0.35f, 0.9f)); } }   // a station stands in the ring, not started: the station violet of the map
        private static Color Missed { get { return Pal(FieldbookCore.Tone.Bad, new Color(1f, 0f, 0f)); } }
        private static Color Done { get { return Pal(FieldbookCore.Tone.Good, new Color(0f, 0.8f, 0f)); } }

        /// <summary>
        /// Once a frame: rebuild one mesh with every gate in it (a MeshRenderer is drawn by the game's own pipeline for every frame and camera; drawing with GL in OnRenderObject
        /// was skipped on some frames, so the gates flickered). Positions are in the scene's space (world less the floating origin).
        /// </summary>
        private static void Rebuild()
        {
            if (mesh == null)
            {
                return;
            }

            verts.Clear();
            cols.Clear();
            tris.Clear();
            var cam = Camera.main;
            if ((Gates.Count > 0 || PatternRings.Shown.Count > 0 || others.Count > 0) && cam != null)
            {
                Build(cam);
            }

            mesh.Clear();
            if (verts.Count > 0)
            {
                mesh.SetVertices(verts);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
            }

            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200000f);
        }

        private static void Build(Camera cam)
        {
            var camPos = cam.transform.position;
            eye = camPos;
            var right = cam.transform.right;
            right.y = 0f;
            right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            BuildPattern(camPos);
            BuildShared(camPos, right);
            var active = Active();
            var activeAt = active != null ? Gates.IndexOf(active) : -1;
            for (var gi = 0; gi < Gates.Count; gi++)
            {
                var gt = Gates[gi];
                fade = 1f;
                if (gt.Chain && gt.PassedAt < 0f)
                {
                    var after = gi - activeAt;
                    if (after >= 1 && after <= 3)
                    {
                        fade = 0.65f - 0.15f * after;   // the three after the next: amber, fainter the further on
                    }
                    else if (after != 0)
                    {
                        continue;                       // later ones stay hidden
                    }
                }

                var passed = gt.PassedAt >= 0f;
                var col = passed ? (gt.Missed ? Missed : Done) : gt.Reading ? ReadingCol : gt.Stationed ? StationCol : (!gt.Chain ? Waiting : gt.Index == 1 ? StartCol : gt.Index == chainTotal ? EndCol : gi == activeAt ? Next : Waiting);
                DrawGate(gt.Gate, col, gt.Reading && !passed, passed, gt.Progress01, camPos, right);
            }

        }

        private static void DrawGate(GateMath.Gate g, Color col, bool reading, bool passed, float progress, Vector3 camPos, Vector3 right)
        {
            var c = new Vector3(g.X, g.Y, g.Z) - Origin.position;
            var scale = Mathf.Max(1f, (c - camPos).magnitude / 80f);
            if (reading)
            {
                fade = 0.65f + 0.35f * Mathf.Sin(Time.time * 6f); // pulses while its station reads
            }

            if (g.Ring)
            {
                var u = Vector3.Cross(Vector3.up, new Vector3(g.NX, 0f, g.NZ));
                Tube(c, u, Vector3.up, g.Radius, 0.3f * scale, WithAlpha(col, 0.9f));
                DiscFill(c, u, Vector3.up, g.Radius, WithAlpha(col, 0.10f));
                return;
            }

            var bob = Mathf.Sin(Time.time * 2f) * 0.2f;
            var swell = reading ? 1f + 0.15f * Mathf.Sin(Time.time * 6f) : 1f; // the ring and the "!" swell and shrink while the station reads
            var ringAt = c + Vector3.up * 0.1f;
            var ringCol = new Color(col.r * 0.6f, col.g * 0.6f, col.b * 0.6f, 0.16f * fade); // darker, and the same opacity as the upright beam, so it does not outshine the upright
            Tube(ringAt, Vector3.right, Vector3.forward, g.Radius * swell, 0.06f * scale, ringCol, 1);
            // the uprights sink to the ground as the station reads, leaving the ring and the "!" when it is finished
            var rise = passed ? 0f : reading ? 1f - progress : 1f;
            var beam = WithAlpha(col, reading ? 0.3f : 0.16f);
            var bw = Mathf.Min(g.Radius, 0.8f * scale);
            var top = Vector3.up * 10f * scale * rise;
            if (rise > 0.01f)
            {
                Quad(c + Vector3.right * bw, c - Vector3.right * bw, c - Vector3.right * bw + top, c + Vector3.right * bw + top, beam);
                Quad(c + Vector3.forward * bw, c - Vector3.forward * bw, c - Vector3.forward * bw + top, c + Vector3.forward * bw + top, beam);
            }

            // the "!", facing the camera: a bar wide at the top and narrowing to the bottom, over a dot
            var h = 1.5f * scale * swell;
            var w = 0.3f * scale * swell;
            var baseP = c + Vector3.up * (2.4f * scale + bob);
            var solid = WithAlpha(col, 1f);
            var barLow = baseP + Vector3.up * (0.55f * scale);
            var barHigh = barLow + Vector3.up * h;
            Quad(barLow + right * (-w * 0.5f), barLow + right * (w * 0.5f), barHigh + right * w, barHigh + right * -w, solid);
            Quad(baseP + right * (-w * 0.5f), baseP + right * (w * 0.5f), baseP + right * (w * 0.5f) + Vector3.up * (0.4f * scale), baseP + right * (-w * 0.5f) + Vector3.up * (0.4f * scale), solid);
            Tube(ringAt, Vector3.right, Vector3.forward, g.Radius * swell, 0.06f * scale, ringCol, 2);
        }

        /// <summary>The flight training rings: the next in the next gate's colour, the three after it fainter.</summary>
        private static void BuildPattern(Vector3 camPos)
        {
            for (var i = 0; i < PatternRings.Shown.Count; i++)
            {
                var g = PatternRings.Shown[i];
                fade = i == 0 ? 1f : 0.65f - 0.15f * i;
                var c = new Vector3(g.X, g.Y, g.Z) - Origin.position;
                var scale = Mathf.Max(1f, (c - camPos).magnitude / 80f);
                var u = Vector3.Cross(Vector3.up, new Vector3(g.NX, 0f, g.NZ));
                var col = i == 0 ? Next : Waiting;
                Tube(c, u, Vector3.up, g.Radius, 0.3f * scale, WithAlpha(col, 0.9f));
                DiscFill(c, u, Vector3.up, g.Radius, WithAlpha(col, 0.10f));
            }
        }

        private static Color WithAlpha(Color c, float a) { return new Color(c.r, c.g, c.b, a * fade); }

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            var i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        private static void DiscFill(Vector3 c, Vector3 u, Vector3 v, float r, Color col)
        {
            const int N = 32;
            for (var i = 0; i < N; i += 2)
            {
                var a0 = i * 2f * Mathf.PI / N;
                var a1 = (i + 1) * 2f * Mathf.PI / N;
                var a2 = (i + 2) * 2f * Mathf.PI / N;
                Quad(c, c + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * r, c + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * r, c + (u * Mathf.Cos(a2) + v * Mathf.Sin(a2)) * r, col);
            }
        }

        /// <summary>A ring of radius r in the plane of u and v with a square-ish cross-section of half-width t (a band across both faces and the rim).</summary>
        private static void Tube(Vector3 c, Vector3 u, Vector3 v, float r, float t, Color col, int half = 0)
        {
            const int N = 48;
            var nrm = Vector3.Cross(u, v);
            for (var i = 0; i < N; i++)
            {
                var a0 = i * 2f * Mathf.PI / N;
                var a1 = (i + 1) * 2f * Mathf.PI / N;
                if (half != 0)
                {
                    // 1 = only the half of the ring away from the eye, 2 = only the near half: the pieces drawn in between (the upright, the "!") then blend in the right order
                    var am = (a0 + a1) * 0.5f;
                    var near = Vector3.Dot(u * Mathf.Cos(am) + v * Mathf.Sin(am), eye - c) > 0f;
                    if (near != (half == 2))
                    {
                        continue;
                    }
                }

                var d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0);
                var d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                var o0 = c + d0 * (r + t); var o1 = c + d1 * (r + t);
                var i0 = c + d0 * (r - t); var i1 = c + d1 * (r - t);
                Quad(o0 + nrm * t, o1 + nrm * t, i1 + nrm * t, i0 + nrm * t, col);   // the front face
                Quad(o0 - nrm * t, o1 - nrm * t, i1 - nrm * t, i0 - nrm * t, col);   // the back face
                Quad(o0 + nrm * t, o1 + nrm * t, o1 - nrm * t, o0 - nrm * t, col);   // the rim
                Quad(i0 + nrm * t, i1 + nrm * t, i1 - nrm * t, i0 - nrm * t, col);   // the inside
            }
        }
    }
}
