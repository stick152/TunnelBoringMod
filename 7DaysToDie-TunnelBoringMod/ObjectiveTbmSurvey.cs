using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The trader's well-survey job, named in quests.xml as the assembly-qualified type "TunnelBoringMod.TbmSurvey, TunnelBoringMod" (the game adds the prefix "Objective"
    /// to the class name; the 2026-12-13 spike proved that lookup works). It is the game's own go-to objective (a random point a set distance away, with the compass pin and the
    /// distance on the tracker) except that arriving does not finish it: at the point it makes a Site (purpose "well survey") and finishes when the survey holds the site's
    /// ground deep. Host and single player only: the survey and the plan records live on the host, so a client's copy of the job never finishes.
    /// </summary>
    [Preserve]
    public class ObjectiveTbmSurvey : ObjectiveRandomGoto
    {
        /// <summary>Metres round the point that must be read.</summary>
        public const int SiteRadius = 24; // what one station reads at the default radius (SurveyStations.Radius, the stand-in for a tier 1 set): the job needs one station

        /// <summary>The share of the site's ground that must be read deep (the disc is sampled; a station disc cannot tile it exactly).</summary>
        public const double Needed = 0.9;

        private double deepRead;
        private float nextCheck;

        public override bool UpdateUI { get { return ObjectiveState != ObjectiveStates.Failed; } }

        public override string StatusText
        {
            get
            {
                if (OwnerQuest.CurrentState == Quest.QuestState.InProgress)
                {
                    return positionSet ? ValueDisplayFormatters.Distance(distance) + ", " + (int)Math.Round(deepRead * 100) + "% read of the " + SiteRadius + " m round" : "--";
                }

                if (OwnerQuest.CurrentState == Quest.QuestState.NotStarted)
                {
                    return "";
                }

                return ObjectiveState == ObjectiveStates.Failed ? Localization.Get("failed") : Localization.Get("completed");
            }
        }

        /// <summary>The trader only offers a quest when one of its objectives says it found its position (Quest.SetupPosition; the base answer is false). The point itself is picked when the job is accepted.</summary>
        public override bool SetupPosition(EntityNPC ownerNPC = null, EntityPlayer player = null, List<Vector2> usedPOILocations = null, int entityIDforQuests = -1)
        {
            return true;
        }

        public override void SetupObjective()
        {
            base.SetupObjective();
            keyword = "Read the ground at the marked site, deep";
        }

        /// <summary>How far above the ground the compass and screen marker floats (the game puts it at the top block's height, which looks like it is under the ground).</summary>
        private const int MarkerLift = 4;

        private const int Tries = 80;   // candidate points looked at for one job
        private const int Margin = 4;   // clear ground wanted beyond the site's disc, so a station at its edge is not on a road

        /// <summary>
        /// A new point is one the site can really be surveyed on: the whole disc (and a margin) is clear of the world's roads and trails (RoadLayer, which reaches unloaded ground), water and
        /// points of interest, the ground is level, and it is not inside a land claim. Candidates come at the job's distance in random directions; none passing means no point this second and
        /// the job tries again the next. A point already saved with the quest is left alone, and a client keeps the game's own way. The marker is lifted off the ground.
        /// </summary>
        public override Vector3 GetPosition()
        {
            Vector3 saved;
            var had = OwnerQuest.GetPositionData(out saved, Quest.PositionDataTypes.Location);
            if (had || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return base.GetPosition();
            }

            var player = OwnerQuest.OwnerJournal.OwnerPlayer;
            var world = GameManager.Instance.World;
            float near = 250f, far = 600f;
            var text = Value ?? "";
            var dash = text.IndexOf('-');
            if (dash > 0)
            {
                float.TryParse(text.Substring(0, dash), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out near);
                float.TryParse(text.Substring(dash + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out far);
            }

            RoadLayer.Load();
            for (var i = 0; i < Tries; i++)
            {
                var angle = UnityEngine.Random.value * Mathf.PI * 2f;
                var distance = near + UnityEngine.Random.value * Mathf.Max(0f, far - near);
                var x = Mathf.RoundToInt(player.position.x + Mathf.Cos(angle) * distance);
                var z = Mathf.RoundToInt(player.position.z + Mathf.Sin(angle) * distance);
                var y = (int)world.GetHeightAt(x, z);
                if (y > 0 && SiteIsClear(world, x, y, z))
                {
                    distance = new Vector2(x - player.position.x, z - player.position.z).magnitude;
                    this.distance = distance;
                    FinalizePoint(x, y + MarkerLift, z);
                    Tbm.Log.Out($"Well survey job: clear ground found at {x}, {z}, {distance:0} m away, after {i + 1} tries");
                    return position;
                }
            }

            Tbm.Log.Out("Well survey job: no clear ground found in " + Tries + " tries, trying again");
            return Vector3.zero;
        }

        /// <summary>True when a site of SiteRadius round this point has no road, water or point of interest in it, and level ground at its middle.</summary>
        private static bool SiteIsClear(World world, int x, int y, int z)
        {
            var centre = new Vector3(x, y, z);
            if (!world.IsPositionInBounds(centre) || !world.CheckForLevelNearbyHeights(x, z, 5) || !world.CanPlaceBlockAt(new Vector3i(x, y, z), GameManager.Instance.GetPersistentLocalPlayer()))
            {
                return false;
            }

            var reach = SiteRadius + Margin;
            for (var dx = -reach; dx <= reach; dx += 4)
            {
                for (var dz = -reach; dz <= reach; dz += 4)
                {
                    if (dx * dx + dz * dz > reach * reach)
                    {
                        continue;
                    }

                    var wx = x + dx;
                    var wz = z + dz;
                    if (RoadLayer.IsRoad(wx, wz) || world.GetWaterAt(wx, wz) || world.IsPositionWithinPOI(new Vector3(wx, world.GetHeightAt(wx, wz), wz), 3))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public override void SetupDisplay()
        {
            Description = keyword;
        }

        /// <summary>The Site at the job's point, made when there is none (host only).</summary>
        private Plan SiteHere(bool create)
        {
            ProjectRecords.EnsureLoadedPublic();
            var x = (int)Math.Round(position.x);
            var z = (int)Math.Round(position.z);
            var found = ProjectRecords.Plans.Find(p => p.IsSite && p.Purpose == "well survey" && Math.Abs(p.Start.x - x) <= 1 && Math.Abs(p.Start.z - z) <= 1);
            if (found != null || !create)
            {
                return found;
            }

            var previous = ProjectRecords.ActivePlan; // making a site selects it; the player's own selection stays
            var site = ProjectRecords.NewSite(new Vector3i(x, (int)position.y - MarkerLift, z), SiteRadius, "well survey");
            if (previous != null)
            {
                ProjectRecords.SelectPlan(previous);
            }

            Tbm.Log.Out($"Well survey job: {site.Name} made at {x}, {z}, radius {SiteRadius} m");
            GiveKit(site);
            return site;
        }

        /// <summary>The starter kit, handed over when the job is taken: a survey station with a battery fitted for each spot of the site (what the player needs to read it without a laptop).</summary>
        private static void GiveKit(Plan site)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            var station = ItemClass.GetItem("tbmSurveyStation");
            if (player == null || station == null)
            {
                return;
            }

            var count = SurveyStations.SpotsFor(site).Count;
            for (var i = 0; i < count; i++)
            {
                var value = new ItemValue(station.type, 1, 1, true, new[] { EntitySurveyStation.BatteryMod });
                var stack = new ItemStack(value, 1);
                if (!player.bag.AddItem(stack))
                {
                    GameManager.Instance.ItemDropServer(stack, player.position + Vector3.up, new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
                }
            }

            Tbm.Log.Out($"Well survey job: {count} survey stations with batteries handed over");
            GameManager.ShowTooltip(player, "Survey job: " + count + " survey stations with batteries are in your bag. Set one in each marker ring at the site and use it.");
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (!positionSet || CurrentValue >= 3 || UnityEngine.Time.time < nextCheck || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            nextCheck = UnityEngine.Time.time + 1f;
            var site = SiteHere(true);
            var me = GameManager.Instance.World.GetPrimaryPlayer();
            if (me != null && deepRead < Needed && GateMarkers.ChainPlan != site.Id
                && new Vector2(me.position.x - position.x, me.position.z - position.z).magnitude < 120f)
            {
                GateMarkers.ForSite(GameManager.Instance.World, site); // the markers go up when the player is near enough for the ground to be loaded
            }

            double basic, deep;
            Survey.Fractions(site, out basic, out deep);
            deepRead = deep;
            if (deep >= Needed)
            {
                Tbm.Log.Out($"Well survey job: {site.Name} read {Math.Round(deep * 100)}% deep, done");
                CurrentValue = 3;
                Refresh();
            }
        }

        public override BaseObjective Clone()
        {
            var o = new ObjectiveTbmSurvey();
            CopyValues(o);
            o.position = position;
            o.positionSet = positionSet;
            o.completionDistance = completionDistance;
            o.biomeFilter = biomeFilter;
            o.biomeFilterType = biomeFilterType;
            return o;
        }
    }
}
