using System;
using System.Collections.Generic;
using Platform;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A route chosen with USE ROUTE while no carrier stands at the plan's START waits on the plan (<see cref="Plan.Program"/>). Its START gets a waypoint of the game's own
    /// (named "TBM START ...", so it shows on the compass and the game map and CLEAR PINS takes it too). The first carrier placed within 6 m of the START takes the route,
    /// the plan is chosen, and the marker goes.
    /// </summary>
    internal static class StartMarker
    {
        private const string Prefix = "TBM START ";
        private const double Reach = 6.0;
        private static float nextAt;

        private static bool IsMarker(Waypoint w)
        {
            return w.name != null && w.name.Text != null && w.name.Text.StartsWith(Prefix);
        }

        /// <summary>Called every frame: twice a second, give the carriers placed at a waiting plan's START their route, and keep the markers matching the waiting plans.</summary>
        public static void Tick()
        {
            if (Time.time < nextAt)
            {
                return;
            }

            nextAt = Time.time + 0.5f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null || NavObjectManager.Instance == null)
            {
                return;
            }

            foreach (var plan in ProjectRecords.Plans.FindAll(p => !string.IsNullOrEmpty(p.Program)))
            {
                var carrier = CarrierAt(world, plan);
                if (carrier != null && !BoringJobs.CarrierHasJob(carrier.entityId))
                {
                    var program = plan.Program;
                    plan.Program = "";
                    ProjectRecords.ChoosePlan(plan);
                    XUiC_TbmWindow.QueueProgram(carrier.entityId, program);
                    RoutePreview.Set(carrier.entityId, program);
                    RouteMap.Invalidate();
                    Log.Out($"[{TunnelBoringModApi.ModId}] {plan.Name} waiting at its START went to carrier {carrier.entityId}");
                    GameManager.ShowTooltip(me, plan.Name + " is on the queue of the carrier at its START. Open the TBM window at the carrier to check and start it.");
                }
            }

            Sync(me);
        }

        /// <summary>The TBM carrier within reach of the plan's START, if any.</summary>
        private static EntityVehicle CarrierAt(World world, Plan plan)
        {
            foreach (var e in world.Entities.list)
            {
                var v = e as EntityVehicle;
                if (v != null && CarrierInfo.IsCarrier(v)
                    && Math.Sqrt(Math.Pow(v.position.x - (plan.Start.x + 0.5), 2) + Math.Pow(v.position.z - (plan.Start.z + 0.5), 2)) <= Reach)
                {
                    return v;
                }
            }

            return null;
        }

        /// <summary>Make the waypoints match the plans that are waiting for a carrier: one for each, none for a plan that has gone or been sent.</summary>
        public static void Sync(EntityPlayerLocal me)
        {
            if (me == null || NavObjectManager.Instance == null)
            {
                return;
            }

            var wanted = new Dictionary<string, Plan>();
            var wantedPlans = new List<Plan>();
            foreach (var p in ProjectRecords.Plans)
            {
                if (!string.IsNullOrEmpty(p.Program))
                {
                    wanted[Prefix + p.Name] = p;
                    wantedPlans.Add(p);
                }
            }

            var collection = me.Waypoints.Collection;
            foreach (var w in collection.list.FindAll(IsMarker))
            {
                Plan plan;
                if (!wanted.TryGetValue(w.name.Text, out plan) || w.pos.x != plan.Start.x || w.pos.z != plan.Start.z)
                {
                    collection.Remove(w);
                    if (w.navObject != null)
                    {
                        NavObjectManager.Instance.UnRegisterNavObject(w.navObject);
                    }
                }
                else
                {
                    wanted.Remove(w.name.Text);
                    if (w.navObject == null)
                    {
                        Register(w);
                    }
                }
            }

            SyncFlags(wantedPlans);

            foreach (var kv in wanted)
            {
                var w = new Waypoint { pos = kv.Value.Start, icon = "ui_game_symbol_map_waypoint_set" };
                w.name.Update(kv.Key, PlatformManager.MultiPlatform.User.PlatformUserId);
                collection.Add(w);
                Register(w);
                Log.Out($"[{TunnelBoringModApi.ModId}] Marked the START of {kv.Value.Name} for its waiting route.");
            }
        }

        private const string FlagBlock = "questRallyMarker";   // the pole a quest start is marked with
        private const string OldFlagBlock = "flagPoleTrader";  // an earlier build raised this one: still taken down
        private const string FlagName = "questRallyMarkerFetch"; // which of the marker's flags is raised (the quest kinds have one each)
        private static readonly HashSet<string> flagTried = new HashSet<string>();
        private static readonly HashSet<string> flagRaised = new HashSet<string>();

        /// <summary>The trader's flag pole at the START of each waiting plan (a real block, seen from far); taken down when the plan has gone, moved or been sent.</summary>
        private static void SyncFlags(List<Plan> waiting)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            var flagType = Block.GetBlockByName(FlagBlock, true);
            if (flagType == null)
            {
                return;
            }

            foreach (var kv in new List<KeyValuePair<string, Vector3i>>(ProjectRecords.Flags))
            {
                var plan = waiting.Find(p => p.Id == kv.Key);
                if (plan != null && plan.Start.x == kv.Value.x && plan.Start.z == kv.Value.z)
                {
                    continue;
                }

                if (world.GetChunkFromWorldPos(kv.Value) == null)
                {
                    continue; // taken down when its ground is loaded
                }

                var there = world.GetBlock(kv.Value).type;
                var old = Block.GetBlockByName(OldFlagBlock, true);
                if (there == flagType.blockID || old != null && there == old.blockID)
                {
                    GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(kv.Value, BlockValue.Air, MarchingCubes.DensityAir) });
                }

                ProjectRecords.DropFlag(kv.Key);
                flagTried.Remove(kv.Key);
                flagRaised.Remove(kv.Key);
            }

            // the rally marker shows nothing until a flag is added to its model (the game does this when a quest uses it)
            foreach (var kv in ProjectRecords.Flags)
            {
                if (flagRaised.Contains(kv.Key))
                {
                    continue;
                }

                var chunk = world.GetChunkFromWorldPos(kv.Value) as Chunk;
                var data = chunk != null ? chunk.GetBlockEntity(kv.Value) : null;
                var model = data != null && data.transform != null ? data.transform.GetComponentInChildren<ObjectiveRallyPointData>(true) : null;
                if (model == null)
                {
                    continue;
                }

                try
                {
                    model.AddFlag(FlagName, false);
                    model.UpdateAllFlags();
                    flagRaised.Add(kv.Key);
                    Log.Out($"[{TunnelBoringModApi.ModId}] Flag {FlagName} raised on the marker at {kv.Value}.");
                }
                catch (Exception e)
                {
                    // the model has not started yet: try again at the next tick
                    if (flagTried.Add("flag@" + kv.Key + e.GetType().Name))
                    {
                        Log.Out($"[{TunnelBoringModApi.ModId}] The marker at {kv.Value} is not ready for its flag yet ({e.GetType().Name}).");
                    }
                }
            }

            foreach (var plan in waiting)
            {
                if (ProjectRecords.Flags.ContainsKey(plan.Id) || world.GetChunkFromWorldPos(plan.Start) == null)
                {
                    continue;
                }

                var x = plan.Start.x;
                var z = plan.Start.z;
                var at = new Vector3i(x, world.GetTerrainHeight(x, z) + 1, z);
                var bv = Block.GetBlockValue(FlagBlock);
                var clear = true;
                for (var dy = 0; dy < flagType.multiBlockPos.dim.y && clear; dy++)
                {
                    var t = world.GetBlock(at + new Vector3i(0, dy, 0)).type;
                    clear = t == 0 || Block.list[t].CanBlocksReplaceOrGroundCover();
                }

                if (!clear)
                {
                    if (flagTried.Add(plan.Id + "@" + at))
                    {
                        Log.Out($"[{TunnelBoringModApi.ModId}] No room for the flag pole at the START of {plan.Name} ({at}); the waypoint marks it.");
                    }

                    continue;
                }

                GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(at, bv, MarchingCubes.DensityAir) });
                ProjectRecords.SetFlag(plan.Id, at);
                Log.Out($"[{TunnelBoringModApi.ModId}] Raised a flag pole at the START of {plan.Name} ({at}).");
            }
        }

        private static void Register(Waypoint w)
        {
            w.navObject = NavObjectManager.Instance.RegisterNavObject("waypoint", w.pos.ToVector3(), w.icon);
            w.navObject.name = w.name.Text;
            w.navObject.IsActive = true; // on the compass, not only on the map
            w.bTracked = true;
        }
    }
}
