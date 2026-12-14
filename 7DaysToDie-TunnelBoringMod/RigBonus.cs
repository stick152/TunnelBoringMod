using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The placement bonus of a deployable shaft digger. The spots are the survey markers' (as for the survey station): when the centre of the rig's shaft (RigShaftOffset cells in front of it)
    /// is within the tolerance of a marker's centre, the job is a perfect placement: it digs faster (SpeedPercent), and the spot gets one roll for a buried cache (the same chance and tolerance
    /// as the station). The roll uses its own key (the spot's with an "r"), so a station and a rig each have one per spot. There is no chest to dig up: when the drill head reaches the cache's
    /// depth the loot of the game's buried treasure list is rolled and handed to the owner (backpack, the rest dropped beside the rig).
    /// </summary>
    internal static class RigBonus
    {
        public const string CacheList = "buriedTreasure";
        private static int speedPercent = 25;

        /// <summary>How much faster a perfectly placed rig digs, in percent (0 to 200).</summary>
        public static int SpeedPercent { get { return speedPercent; } set { speedPercent = Mathf.Clamp(value, 0, 200); } }

        private static string Key(Plan plan, int spot)
        {
            return PlacementBonus.Key(plan.Id, spot) + "r";
        }

        /// <summary>Where a rig standing here would dig (the cell sx, sz) and, when a marker spot is near, that marker's centre, the distance to it and whether the spot's bonus is already used (for the ground preview).</summary>
        public static bool Locate(Vector3 rigPos, float rotY, out int sx, out int sz, out float cx, out float cz, out float off, out bool used)
        {
            int side;
            BoringJobs.ShaftCentre(rigPos, rotY, out sx, out sz, out side);
            var aimed = BoringJobs.ShaftAim(rigPos, rotY);
            cx = cz = off = 0f;
            used = false;
            if (SurveyStations.CachePercent <= 0)
            {
                return false;
            }

            var at = new Vector3(aimed.x, rigPos.y, aimed.y);
            var plan = SurveyStations.PlanNear(at);
            if (plan == null)
            {
                return false;
            }

            IList<GateMath.Spot> spots;
            var index = SurveyStations.SpotAt(plan, at, out cx, out cz, out off, out spots, true);
            if (index < 0)
            {
                return false;
            }

            used =Survey.Rolled.Contains(Key(plan, index));
            return true;
        }

        /// <summary>How well a rig standing here and facing this way is placed, for its prompt and the start message; "" when the bonus is off or no marker spot is near.</summary>
        public static string Text(Vector3 rigPos, float rotY)
        {
            if (SurveyStations.CachePercent <= 0)
            {
                return "";
            }

            int sx, sz, side;
            BoringJobs.ShaftCentre(rigPos, rotY, out sx, out sz, out side);
            var aimedAt = BoringJobs.ShaftAim(rigPos, rotY);
            var at = new Vector3(aimedAt.x, rigPos.y, aimedAt.y);
            var plan = SurveyStations.PlanNear(at);
            if (plan == null)
            {
                return "";
            }

            float cx, cz, off;
            IList<GateMath.Spot> spots;
            var index = SurveyStations.SpotAt(plan, at, out cx, out cz, out off, out spots);
            if (index < 0)
            {
                return "";
            }

            if (Survey.Rolled.Contains(Key(plan, index)))
            {
                return "this spot's rig bonus is already used";
            }

            return off <= SurveyStations.CacheTolerance
                ? "shaft " + off.ToString("0.0") + " m from the marker's centre: perfect placement"
                : "shaft " + off.ToString("0.0") + " m from the marker's centre (within " + SurveyStations.CacheTolerance.ToString("0.0") + " m is perfect)";
        }

        /// <summary>At the start of a rig job: decide the bonus. Returns what to add to the start message.</summary>
        public static string Roll(World world, BoreJob job, Vector2 aim)
        {
            job.CacheY = int.MinValue;
            job.Perfect = false;
            if (SurveyStations.CachePercent <= 0)
            {
                return "";
            }

            var at = new Vector3(aim.x, job.StartPos.y, aim.y);
            var plan = SurveyStations.PlanNear(at);
            if (plan == null)
            {
                return "";
            }

            float cx, cz, off;
            IList<GateMath.Spot> spots;
            var index = SurveyStations.SpotAt(plan, at, out cx, out cz, out off, out spots);
            if (index < 0)
            {
                return "";
            }

            var key = Key(plan, index);
            if (Survey.Rolled.Contains(key))
            {
                return " The rig bonus of this marker spot is already used.";
            }

            if (off > SurveyStations.CacheTolerance)
            {
                return " Shaft " + off.ToString("0.0") + " m from the marker's centre; within " + SurveyStations.CacheTolerance.ToString("0.0") + " m is a perfect placement.";
            }

            Survey.Rolled.Add(key);
            job.Perfect = true;
            var text = " Perfect placement" + (SpeedPercent > 0 ? ": it digs " + SpeedPercent + "% faster." : ".");
            if (PlacementBonus.Hit(key, world.Seed, SurveyStations.CachePercent))
            {
                job.CacheY = world.GetTerrainHeight(job.StartPos.x, job.StartPos.z) - PlacementBonus.Depth;
                Survey.Caches.Add(new Vector3i(job.StartPos.x, job.CacheY, job.StartPos.z));
                text += " The read shows something solid buried " + PlacementBonus.Depth + " m down under the shaft.";
                Tbm.Log.Out($"Rig bonus: buried cache at {job.StartPos.x}, {job.CacheY}, {job.StartPos.z} (plan {plan.Name}, spot {index}, {off:0.0} m off centre)");
            }

            Survey.Save();
            return text;
        }

        /// <summary>Each step of a rig job: when the head has reached the cache's depth, roll its loot and hand it over.</summary>
        public static void Reached(World world, BoreJob job)
        {
            if (job.CacheY == int.MinValue || job.ConsolePos.y > job.CacheY)
            {
                return;
            }

            var owner = world.GetEntity(job.OwnerEntityId) as EntityPlayer;
            var rig = world.GetEntity(job.MachineEntityId);
            var container = LootContainer.GetLootContainer(CacheList);
            if (owner == null || rig == null || container == null)
            {
                if (container == null)
                {
                    Tbm.Log.Warning($"Rig bonus: loot list {CacheList} not found; the cache is dropped");
                    job.CacheY = int.MinValue;
                }

                return; // the owner is not here: it waits for the next step
            }

            var stage = owner.GetHighestPartyLootStage(0f, 0f);
            var stacks = container.Spawn(world.GetGameRandom(), container.size.x * container.size.y, stage, 0f, owner, FastTags<TagGroup.Global>.none, container.UniqueItems, container.IgnoreLootProb, false);
            var local = owner as EntityPlayerLocal;
            var stored = 0;
            var bagged = 0;
            var dropped = 0;
            foreach (var stack in stacks)
            {
                if (stack == null || stack.IsEmpty())
                {
                    continue;
                }

                if (rig.bag != null && rig.bag.AddItem(stack.Clone()))
                {
                    stored++;
                }
                else if (local != null && local.bag.AddItem(stack.Clone()))
                {
                    bagged++;
                }
                else
                {
                    GameManager.Instance.ItemDropServer(stack.Clone(), rig.position + new Vector3(0f, 1f, 0f), new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
                    dropped++;
                }
            }

            Survey.Caches.Remove(new Vector3i(job.StartPos.x, job.CacheY, job.StartPos.z));
            Survey.Save();
            job.CacheY = int.MinValue;
            Tbm.Log.Out($"Rig bonus: cache opened by job {job.Id}: {stored} stack(s) to the rig's storage, {bagged} to the backpack, {dropped} dropped beside the rig");
            BoringJobs.NotifyInfo(job.OwnerEntityId, "The drill broke into a buried cache: " + stored + " stack(s) in the rig's storage" + (bagged > 0 ? ", " + bagged + " in your backpack (the storage is full)" : "") + (dropped > 0 ? ", " + dropped + " dropped beside the rig (both full)" : "") + ".");
        }
    }
}
