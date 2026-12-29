using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Placed survey stations (a stand-in seismic set): each is a deployed entity (EntitySurveyStation) that reads a disc round itself into the survey of the plan it stands by, after a read
    /// time. Kept in memory and registered as the entities load; what a station has read is in the survey file, not here. Server only; the timer runs in real seconds and a read in progress
    /// is lost on a reload. Power: a read runs on the battery mod (modFbBattery) fitted to the station's item; it takes ReadCost of the charge, drained as the read runs, and a read that
    /// finds the battery flat, or whose station is picked up or destroyed, is cancelled. Not done: a record that lets the map show where stations stand, tiers of set (radius, GPR or
    /// seismic), other players, a station that tells clients its state.
    /// </summary>
    public static class SurveyStations
    {
        private static int radius = 24;
        private static float overlap = 0.25f;

        /// <summary>Metres a station reads round itself (a stand-in for the tier of the set; the settings change it, 4 to 64).</summary>
        public static int Radius { get { return radius; } set { radius = Mathf.Clamp(value, 4, 64); } }

        /// <summary>The fraction of a disc's diameter that neighbouring discs along the lane read twice (0 to 0.9).</summary>
        public static float Overlap { get { return overlap; } set { overlap = Mathf.Clamp(value, 0f, 0.9f); } }

        /// <summary>Metres between the stations of a lane at the radius and overlap now set.</summary>
        public static float Spacing { get { return GateMath.StationSpacing(radius, overlap); } }

        private static int cachePercent = 10;
        private static float cacheTolerance = 1f;

        /// <summary>Chance (percent, 0 to 100) of a buried cache under a spot whose station was placed within <see cref="CacheTolerance"/> of the marker's centre.</summary>
        public static int CachePercent { get { return cachePercent; } set { cachePercent = Mathf.Clamp(value, 0, 100); } }

        /// <summary>Metres from the marker's centre that count as a perfect placement (0.2 to 5).</summary>
        public static float CacheTolerance { get { return cacheTolerance; } set { cacheTolerance = Mathf.Clamp(value, 0.2f, 5f); } }

        public const string CacheBlock = "cntBuriedLootStashChestInsecure"; // the game's buried treasure chest, unlocked, loot list buriedTreasure

        public const float PlanReach = 200f; // a station reads for the nearest plan lane within this many metres

        public sealed class Station
        {
            public int EntityId;
            public Vector3i Pos;
            public bool Reading;
            public bool Done;
            public float ReadyAt;
            public float Seconds = 20f; // how long this read takes (from the station's quality)
            public string PlanId = "";
            public float LastDrain; // when the battery was last drained during the read
            public int Tries;       // how many of SurveyAmbush.Tries this read has made
            public bool Mirrored;   // a party member's or ally's read, shown here and run elsewhere
        }

        private static readonly List<Station> All = new List<Station>();

        public static IList<Station> List { get { return All; } }

        public static Station ByEntity(int entityId)
        {
            return All.Find(s => s.EntityId == entityId);
        }

        public static Vector3i BlockOf(Vector3 p)
        {
            return new Vector3i(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), Mathf.FloorToInt(p.z));
        }

        /// <summary>A station entity was added to the world or loaded (server only).</summary>
        public static Station Register(EntitySurveyStation e)
        {
            var s = ByEntity(e.entityId);
            if (s == null)
            {
                s = new Station { EntityId = e.entityId };
                All.Add(s);
                Tbm.Log.Out($"Survey station {e.entityId} registered at {BlockOf(e.position)}");
            }

            s.Pos = BlockOf(e.position);
            return s;
        }

        /// <summary>The station was picked up, destroyed or unloaded: a read in progress goes with it.</summary>
        public static void Unregister(int entityId)
        {
            All.RemoveAll(s => s.EntityId == entityId);
        }

        /// <summary>The plan whose START-END line passes nearest to the point, within PlanReach, else the active plan.</summary>
        public static Plan PlanNear(Vector3 p)
        {
            Plan best = null;
            var bestD = PlanReach;
            foreach (var plan in ProjectRecords.Plans)
            {
                if (plan.IsArea)
                {
                    var corners = plan.Outline;
                    var cx = new List<double>();
                    var cz = new List<double>();
                    foreach (var c in corners)
                    {
                        cx.Add(c.x + 0.5);
                        cz.Add(c.z + 0.5);
                    }

                    var ad = SurveyPolygon.Inside(cx, cz, p.x, p.z) ? 0.0 : SurveyPolygon.DistanceToEdge(cx, cz, p.x, p.z);
                    if (ad <= Radius && ad < bestD)
                    {
                        bestD = (float)ad; // a station in or beside an area belongs to it
                        best = plan;
                    }

                    continue;
                }

                if (plan.IsSite)
                {
                    var sd = Mathf.Sqrt((p.x - plan.Start.x - 0.5f) * (p.x - plan.Start.x - 0.5f) + (p.z - plan.Start.z - 0.5f) * (p.z - plan.Start.z - 0.5f));
                    if (sd <= plan.SiteRadius + Radius && sd < bestD)
                    {
                        bestD = sd; // a station standing in or beside a site belongs to that site, whichever plan is selected
                        best = plan;
                    }

                    continue;
                }

                if (!plan.HasEnd)
                {
                    continue;
                }

                var d = DistanceToLine(p, plan.Start, plan.End);
                if (d < bestD)
                {
                    bestD = d;
                    best = plan;
                }
            }

            return best ?? ProjectRecords.ActivePlan;
        }

        private static float DistanceToLine(Vector3 p, Vector3i a, Vector3i b)
        {
            var ax = (float)a.x;
            var az = (float)a.z;
            var dx = b.x - ax;
            var dz = b.z - az;
            var len2 = dx * dx + dz * dz;
            var t = len2 <= 0f ? 0f : Mathf.Clamp01(((p.x - ax) * dx + (p.z - az) * dz) / len2);
            var cx = ax + t * dx - p.x;
            var cz = az + t * dz - p.z;
            return Mathf.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>Why the station's battery will not do for a read, or null.</summary>
        internal static string BatteryRefusal(EntitySurveyStation e)
        {
            var battery = e.Battery();
            if (battery == null)
            {
                return "The station has no battery: pick it up and fit a battery mod in its mod slots.";
            }

            var capacity = StationMath.Capacity(Mathf.Max(1, (int)battery.Quality));
            if (!StationMath.CanStart(battery.UseTimes, capacity))
            {
                return "The station's battery is too low (" + Mathf.RoundToInt(StationMath.Level(battery.UseTimes, capacity) * 100f) + "%): a read takes about "
                    + Mathf.CeilToInt(StationMath.ReadCost / capacity * 100f) + "%. Swap in a charged battery.";
            }

            return null;
        }

        internal static float SecondsFor(EntitySurveyStation e)
        {
            return StationMath.ReadSeconds(Mathf.Max(1, (int)(e.OriginalItemValue?.Quality ?? 1)));
        }

        private static int askedEntity; // a joined player's read waiting for the server's answer
        private static float askedAt = -100f;

        /// <summary>The player used the station: start its read (paying the survey charge when that is on). Returns what to tell the player.</summary>
        public static string Start(EntitySurveyStation e, EntityPlayerLocal player)
        {
            var s = Register(e);
            if (s.Reading)
            {
                return "The station is reading: " + Mathf.Max(0, Mathf.CeilToInt(s.ReadyAt - Time.time)) + " s left.";
            }

            ProjectRecords.EnsureLoadedPublic();
            var plan = PlanNear(e.position);
            if (plan == null)
            {
                return "No plan near this station: make one on the map first.";
            }

            var refusal = BatteryRefusal(e);
            if (refusal != null)
            {
                return refusal;
            }

            if (!Survey.CanAfford(player, 0, 1))
            {
                return "The station needs " + Survey.CostText(0, 1) + " for its charge.";
            }

            if (Tbm.Joined)
            {
                askedEntity = e.entityId;
                askedAt = Time.time;
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmStation>().Setup(e.entityId, Radius));
                return "Starting the station for " + plan.Name + "...";
            }

            return Begin(s, e, plan, player, SecondsFor(e));
        }

        /// <summary>The charge is paid and the read is on: the timer and what the player is told.</summary>
        private static string Begin(Station s, EntitySurveyStation e, Plan plan, EntityPlayerLocal player, float seconds)
        {
            Survey.Pay(player, 0, 1);
            s.Reading = true;
            s.Done = false;
            s.Tries = 0;
            s.PlanId = plan.Id;
            s.Seconds = seconds;
            s.ReadyAt = Time.time + s.Seconds;
            s.LastDrain = Time.time;
            s.Mirrored = false;
            PlanShare.StationState(e.entityId, PlanShare.Station.Reading, seconds, seconds, plan.Id);
            var placed = PlacementText(e.position);
            double basicRead, deepRead;
            Survey.Fractions(plan, out basicRead, out deepRead);
            var siteText = plan.IsArea ? " " + plan.Name + " is " + Mathf.RoundToInt((float)deepRead * 100f) + "% read deep: set stations on its markers until it is covered."
                : plan.IsSite ? " The site is " + plan.SiteRadius + " m round and " + Mathf.RoundToInt((float)deepRead * 100f) + "% is read deep: set stations until it is covered." : "";
            return "Station reading for " + plan.Name + ": " + Mathf.RoundToInt(s.Seconds) + " s, " + Radius + " m round." + (placed.Length > 0 ? " Placement: " + placed + "." : "") + siteText;
        }

        // ---- a joined player's reads: the server runs them, this is what it sends back ----

        private sealed class Waiting
        {
            public string PlanId;
            public Vector3 At, Entity;
            public Vector3i Pos;
            public int Radius;
        }

        private static readonly Dictionary<int, Waiting> waiting = new Dictionary<int, Waiting>(); // kept apart from the list: the station may unload here while it reads

        internal static void RemoteStarted(int entityId, float seconds, string refusal)
        {
            var world = GameManager.Instance.World;
            var player = world.GetPrimaryPlayer();
            var e = world.GetEntity(entityId) as EntitySurveyStation;
            if (player == null || entityId != askedEntity || Time.time - askedAt > 30f)
            {
                return;
            }

            askedEntity = 0;
            var plan = e != null ? PlanNear(e.position) : null;
            if (refusal.Length > 0 || plan == null)
            {
                GameManager.ShowTooltip(player, refusal.Length > 0 ? refusal : "No plan near this station.");
                return;
            }

            var s = Register(e);
            var text = Begin(s, e, plan, player, seconds);
            waiting[entityId] = new Waiting
            {
                PlanId = plan.Id, Entity = e.position, Pos = s.Pos, Radius = Radius, At = s.Pos.ToVector3() + new Vector3(0.5f, 0f, 0.5f)
            };
            GameManager.ShowTooltip(player, text);
        }

        internal static void RemoteDone(int entityId, string cancelled, List<StationChunk> chunks)
        {
            var player = GameManager.Instance.World.GetPrimaryPlayer();
            Waiting w;
            if (!waiting.TryGetValue(entityId, out w))
            {
                return;
            }

            waiting.Remove(entityId);
            var s = ByEntity(entityId);
            if (s != null)
            {
                s.Reading = false;
                s.Done = cancelled.Length == 0;
            }

            PlanShare.StationState(entityId, cancelled.Length == 0 ? PlanShare.Station.Done : PlanShare.Station.Off, 0f, 0f, w.PlanId);

            var plan = ProjectRecords.Plans.Find(p => p.Id == w.PlanId);
            var where = "Station at " + w.Pos.x + ", " + w.Pos.z;
            var text = cancelled.Length > 0 ? where + ": read cancelled, " + cancelled + "."
                : plan == null ? "The plan this station read for is gone."
                : where + " (" + plan.Name + "): " + Survey.TakeDisc(plan, w.At, w.Radius, chunks) + PlacementBonusFor(plan, w.Entity);
            Tbm.Log.Out(text);
            if (player != null)
            {
                GameManager.ShowTooltip(player, text);
            }
        }

        /// <summary>A party member or ally has started, finished or stopped a read: show it on our station and markers.</summary>
        internal static void Mirror(int from, int entityId, PlanShare.Station state, float left, float seconds, string planId)
        {
            var world = GameManager.Instance.World;
            var e = world.GetEntity(entityId) as EntitySurveyStation;
            var s = e != null ? Register(e) : ByEntity(entityId);
            var me = world.GetPrimaryPlayer();
            if (s == null || me == null)
            {
                return;
            }

            // our own plan comes back under the name they know it by
            var ours = "~" + me.entityId;
            s.PlanId = planId.EndsWith(ours) ? planId.Substring(0, planId.Length - ours.Length)
                : ProjectRecords.Plans.Exists(p => p.Id == planId + "~" + from) ? planId + "~" + from : planId; // theirs is under their name here
            s.Mirrored = true;
            s.Reading = state == PlanShare.Station.Reading;
            s.Done = state == PlanShare.Station.Done;
            s.Seconds = Mathf.Max(0.1f, seconds);
            s.ReadyAt = Time.time + left;
        }

        /// <summary>The world is closing: nothing here carries over.</summary>
        public static void Clear()
        {
            All.Clear();
            waiting.Clear();
            askedEntity = 0;
        }

        /// <summary>Server side: put the cache under a column; the depth it went to, or -1.</summary>
        internal static int BuryCache(World world, int x, int z)
        {
            var y = world.GetTerrainHeight(x, z) - PlacementBonus.Depth;
            var block = Block.GetBlockValue(CacheBlock);
            if (block.isair || world.GetChunkFromWorldPos(new Vector3i(x, y, z)) == null)
            {
                Tbm.Log.Out($"Placement bonus hit at {x}, {z} but the cache could not be placed (block {CacheBlock} {(block.isair ? "missing" : "ok")})");
                return -1;
            }

            world.SetBlockRPC(new Vector3i(x, y, z), block, sbyte.MaxValue);
            Tbm.Log.Out($"Placement bonus: buried cache at {x}, {y}, {z}");
            return y;
        }

        private static void Cancel(Station s, string why)
        {
            s.Reading = false;
            s.Done = false;
            PlanShare.StationState(s.EntityId, PlanShare.Station.Off, 0f, 0f, s.PlanId);
            Tbm.Log.Out($"Survey station {s.EntityId} at {s.Pos}: read cancelled, {why}");
            var local = GameManager.Instance?.World?.GetPrimaryPlayer();
            if (local != null)
            {
                GameManager.ShowTooltip(local, "Station at " + s.Pos.x + ", " + s.Pos.z + ": read cancelled, " + why + ".");
            }
        }

        /// <summary>
        /// The placement bonus: a finished read whose station stands within the tolerance of the centre of its marker spot gets one roll, per spot of the plan, for a buried cache. Returns what to add
        /// to the read's message ("" when the station is not at a spot or the bonus is off). A placement outside the tolerance is told how far out and does not use up the spot's roll.
        /// </summary>
        /// <summary>Where the stations of a plan stand: along its line, or for a site over its disc.</summary>
        internal static List<GateMath.Spot> SpotsFor(Plan plan)
        {
            if (plan.IsArea)
            {
                var xs = new List<double>();
                var zs = new List<double>();
                foreach (var c in plan.Outline)
                {
                    xs.Add(c.x + 0.5);
                    zs.Add(c.z + 0.5);
                }

                return GateMath.AreaSpots(xs, zs, Radius);
            }

            return plan.IsSite
                ? GateMath.SiteSpots(plan.Start.x + 0.5f, plan.Start.z + 0.5f, plan.SiteRadius, Radius)
                : GateMath.StationSpots(plan.Start.x + 0.5f, plan.Start.z + 0.5f, plan.End.x + 0.5f, plan.End.z + 0.5f, Spacing);
        }

        /// <summary>The marker spot a station at this position belongs to: its number, and the distance from the spot's centre (where the marker stands now, else the spot on the line). -1 when no spot is near.</summary>
        internal static int SpotAt(Plan plan, Vector3 at, out float cx, out float cz, out float off, out IList<GateMath.Spot> spots, bool anyDistance = false)
        {
            spots = SpotsFor(plan);
            float d;
            var index = PlacementBonus.Nearest(spots, at.x, at.z, anyDistance ? float.MaxValue : Mathf.Max(Spacing / 2f, 4f), out d);
            cx = cz = off = 0f;
            if (index < 0)
            {
                return -1;
            }

            GateMarkers.CenterNear(plan.Id, spots[index].X, spots[index].Z, 20f, out cx, out cz);
            off = PlacementBonus.Distance(at.x, at.z, cx, cz);
            return index;
        }

        /// <summary>How well a station stands at this position, for its prompt and the read's start: the distance from the marker's centre and whether that is a perfect placement. "" when no plan or spot is near or the bonus is off.</summary>
        public static string PlacementText(Vector3 at)
        {
            if (CachePercent <= 0)
            {
                return "";
            }

            var plan = PlanNear(at);
            if (plan == null)
            {
                return "";
            }

            float cx, cz, off;
            IList<GateMath.Spot> spots;
            var index = SpotAt(plan, at, out cx, out cz, out off, out spots);
            if (index < 0)
            {
                return "";
            }

            if (Survey.Rolled.Contains(PlacementBonus.Key(plan.Id, index)))
            {
                return "this spot's placement bonus is already used";
            }

            return off <= CacheTolerance
                ? off.ToString("0.0") + " m from the marker's centre: perfect placement"
                : off.ToString("0.0") + " m from the marker's centre (within " + CacheTolerance.ToString("0.0") + " m is perfect)";
        }

        private static string PlacementBonusFor(Plan plan, Vector3 at)
        {
            var world = GameManager.Instance?.World;
            if (world == null || CachePercent <= 0)
            {
                return "";
            }

            float cx, cz, off;
            IList<GateMath.Spot> spots;
            var index = SpotAt(plan, at, out cx, out cz, out off, out spots);
            if (index < 0)
            {
                return "";
            }

            var key = PlacementBonus.Key(plan.Id, index);
            if (Survey.Rolled.Contains(key))
            {
                return "";
            }

            if (off > CacheTolerance)
            {
                return " Placed " + off.ToString("0.0") + " m from the marker's centre; within " + CacheTolerance.ToString("0.0") + " m is a perfect placement.";
            }

            Survey.Rolled.Add(key);
            Survey.Save();
            if (!PlacementBonus.Hit(key, world.Seed, CachePercent))
            {
                return " Perfect placement.";
            }

            var x = Mathf.FloorToInt(cx);
            var z = Mathf.FloorToInt(cz);
            var found = " Perfect placement: the read shows something solid buried " + PlacementBonus.Depth + " m down under the marker.";
            if (Tbm.Joined)
            {
                // the server buries it and says where; it goes on the map then
                SingletonMonoBehaviour<ConnectionManager>.Instance.SendToServer(NetPackageManager.GetPackage<NetPackageTbmStation>().Setup(0, 0, x, z));
                return found;
            }

            var y = BuryCache(world, x, z);
            if (y < 0)
            {
                return " Perfect placement.";
            }

            Survey.Caches.Add(new Vector3i(x, y, z));
            Survey.Save();
            return found;
        }

        /// <summary>What a placed station reads with: the surface, and seismic for what lies under it.</summary>
        internal const Instrument StationInstruments = Instrument.Surface | Instrument.Seismic;

        public static void Tick()
        {
            SurveyAmbush.Tick();
            foreach (var s in All)
            {
                if (s.Mirrored && s.Reading && Time.time > s.ReadyAt + 10f)
                {
                    s.Reading = false; // no word of its end: whoever ran it has gone
                }
            }

            if (All.Count == 0 || Tbm.Joined) // a joined player's reads are run by the server
            {
                return;
            }

            foreach (var s in All)
            {
                if (!s.Reading || s.Mirrored)
                {
                    continue;
                }

                var entity = GameManager.Instance?.World?.GetEntity(s.EntityId) as EntitySurveyStation;
                var battery = entity?.Battery();
                if (entity == null || battery == null)
                {
                    Cancel(s, entity == null ? "the station is gone" : "no battery");
                    continue;
                }

                var capacity = StationMath.Capacity(Mathf.Max(1, (int)battery.Quality));
                battery.UseTimes = StationMath.Drain(battery.UseTimes, capacity, Time.time - s.LastDrain, s.Seconds);
                s.LastDrain = Time.time;
                if (StationMath.Flat(battery.UseTimes, capacity) && Time.time < s.ReadyAt)
                {
                    Cancel(s, "the battery ran flat");
                    continue;
                }

                // the tries at drawing enemies: at the start and at 25, 50 and 75% of the read, none at its end
                var done = Mathf.Clamp01(1f - (s.ReadyAt - Time.time) / Mathf.Max(0.1f, s.Seconds));
                while (s.Tries < SurveyAmbush.Tries.Length && done >= SurveyAmbush.Tries[s.Tries] && Time.time < s.ReadyAt)
                {
                    SurveyAmbush.Try(GameManager.Instance?.World?.GetPrimaryPlayer(), StationInstruments, "try " + (s.Tries + 1) + " of a station read");
                    s.Tries++;
                }

                if (Time.time < s.ReadyAt)
                {
                    continue;
                }

                s.Reading = false;
                var plan = ProjectRecords.Plans.Find(p => p.Id == s.PlanId);
                PlanShare.StationState(s.EntityId, plan != null ? PlanShare.Station.Done : PlanShare.Station.Off, 0f, 0f, s.PlanId);
                var player = GameManager.Instance?.World?.GetPrimaryPlayer();
                string text;
                if (plan == null)
                {
                    text = "The plan this station read for is gone.";
                }
                else
                {
                    text = "Station at " + s.Pos.x + ", " + s.Pos.z + " (" + plan.Name + "): " + Survey.ReadDisc(plan, s.Pos.ToVector3() + new Vector3(0.5f, 0f, 0.5f), Radius, 2, Instrument.Surface | Instrument.Seismic);
                    s.Done = true;
                    text += PlacementBonusFor(plan, entity.position);
                }

                if (player != null)
                {
                    GameManager.ShowTooltip(player, text);
                }
            }
        }
    }
}
