using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A building drone (slice W3 of Documentation/Worksites.md): takes a few columns at a time of a worksite section that is cleared, flies over them, levels them (cut and fill to the design height) or paves them,
    /// and goes on. The surface stage uses concrete mix, taken from the base crate. Which columns need work is read from the world (<see cref="WorksiteBuild"/>), never counted, so what several drones do
    /// adds up by itself and a column that was done wrong is done again. With no section given the drone picks the one with the fewest drones on it, and when nothing is ready it waits for the clearing to finish.
    /// </summary>
    public sealed class SiteJob : DroneJob
    {
        private enum Phase { Seek, ToSite, Work, ToBase, Load }

        /// <summary>Shovel strokes a column of cut or fill costs (a guess: the game has no such number); each stroke wears the shovel by the item's own wear a use.</summary>
        public const float StrokesPerColumn = 0.25f;

        private const float Lead = 14f;
        private const float Reach = 3.5f;
        private const float Speed = 10f;
        private const int ViewDim = 3;
        private const float Hover = 7f;       // metres over the ground the drone works from
        private const int MixLoad = 40;       // concrete mix a drone takes at the base

        /// <summary>Columns a second a tier 1 drone works, and what each further tier adds (guesses until play-tested).</summary>
        public static float BaseRate = 3f, PerTier = 1f;

        private readonly WorksiteSection only;
        private WorksiteSection section;
        private Phase phase = Phase.Seek;
        private ChunkManager.ChunkObserver observer;
        private DroneAvoid avoid;
        private Cruise cruise;
        private Vector3 checkedFrom, hover;
        private float boost, checkAt, nextSeek, workUntil, startedAt, nextLog;
        private List<RunwayMath.Column> batch = new List<RunwayMath.Column>();
        private int stage;   // what the batch is: 0 level, 1 surface, 2 shoulder, 3 guard rails, 4 boulders and stumps (run in the order 4, 0, 2, 1, 3)
        private int columns, levelled, paved, graded, railed, cleared, mixUsed, trips;
        private bool fetchTool;       // the trip to the base is for a digging tool or gas, not for mix
        private bool fuelTried;       // the base was visited for gas and the auger is still short: use what it has, then the shovel
        private bool augerOn;         // the auger's sound sequence is playing
        private float nextSwing, nextHeat, augerUntil;

        /// <summary>How much faster an auger digs than a shovel, and the gas it burns a column (rounds). Guesses: the game has no such numbers.</summary>
        public const float AugerSpeed = 2f, AugerFuelPerColumn = 0.5f;
        private const float HeatEvery = 8f;
        private const string AugerSound = "Auger_Fire_Start";

        internal SiteJob(EntityPlayer who, EntityDrone drone, WorksiteSection only)
        {
            Owner = who;
            Drone = drone;
            this.only = only;
        }

        internal WorksiteSection Section { get { return section; } }

        internal WorksiteSection Only { get { return only; } }

        public override string Kind { get { return "build"; } }

        public override string Status
        {
            get
            {
                var at = section != null ? " on section " + (section.Index + 1) + " (" + section.Stage.ToString().ToLowerInvariant() + ")" : "";
                return "build, " + phase.ToString().ToLowerInvariant() + at + ", " + columns + " columns, " + mixUsed + " mix, " + trips + " trips, " + DroneTools.ToolText(Drone, ToolFamily.Digging);
            }
        }

        public override string Start()
        {
            Drone.SentryMode();
            Drone.SpeedFlying = Speed;
            observer = GameManager.Instance.AddChunkObserver(Drone.position, false, ViewDim, -1);
            avoid = new DroneAvoid();
            cruise = new Cruise();
            boost = 0f;
            checkedFrom = Drone.position;
            checkAt = Time.time + 1f;
            startedAt = Time.time;
            nextLog = Time.time + 5f;
            Link.Reset();
            Tbm.Log.Out($"Worksite build: drone {Drone.entityId} (tier {DroneTools.Tier(Drone)}) starts{(only != null ? " on section " + (only.Index + 1) : "")}");
            return null;
        }

        protected override void OnStop(string why)
        {
            StopAuger();
            if (observer != null)
            {
                GameManager.Instance.RemoveChunkObserver(observer);
                observer = null;
            }

            if (Drone != null && !Drone.IsDead())
            {
                Drone.SentryPos = Drone.position;
                if (!why.StartsWith("stopped") && !why.StartsWith("the drone is gone"))
                {
                    DroneLane.Release(Drone);
                    Drone.FollowMode();
                }
            }

            if (Drone != null)
            {
                Lumber.Ended[Drone.entityId] = new KeyValuePair<string, float>("build, " + why + ": " + columns + " columns, " + mixUsed + " mix", Time.time);
            }

            Tbm.Log.Out($"Worksite build ended ({why}): drone {(Drone != null ? Drone.entityId : 0)}, {cleared} obstacle columns cleared, {levelled} columns levelled, {paved} paved, {graded} shoulder columns graded, {railed} rail columns, {mixUsed} mix, {trips} trips, {Time.time - startedAt:0} s");
        }

        private static ItemValue Mix { get { return ItemClass.GetItem("resourceConcreteMix"); } }

        private int MixHave()
        {
            var m = Mix;
            return m != null && m.type != 0 ? Drone.bag.GetItemCount(m) : 0;
        }

        private float Rate()
        {
            return WorksiteMath.ColumnsPerSecond(DroneTools.Tier(Drone), BaseRate, PerTier) * (Digs(stage) && DigClass() == ToolClass.Auger ? AugerSpeed : 1f);
        }

        /// <summary>The slot of the digging tool the drone would use now (an auger with no gas is passed over), or -1.</summary>
        private int DigSlot()
        {
            return DroneTools.Best(Drone.bag.ItemGrid, Drone, ToolFamily.Digging, true);
        }

        private ToolClass DigClass()
        {
            var s = DigSlot();
            return s < 0 ? ToolClass.None : DroneTools.ClassOf(Drone.bag.ItemGrid[s]);
        }

        public override void Tick()
        {
            var world = GameManager.Instance.World;
            if (world == null || Drone == null || Drone.IsDead() || Drone.GetState() == EntityDrone.State.Shutdown)
            {
                Stop("the drone is gone or shut down");
                return;
            }

            if (Owner is EntityPlayerLocal && TbmKey.BackspacePressed())
            {
                Stop("stopped");
                return;
            }

            if (Worksites.Current == null)
            {
                Stop("worksite removed");
                return;
            }

            var pos = Drone.position;
            observer.SetPosition(pos);
            if (augerOn && Time.time > augerUntil)
            {
                StopAuger();
            }

            if (Owner is EntityPlayerLocal && Link.Lost(pos))
            {
                Drone.SentryPos = pos;
                checkedFrom = pos;
                checkAt = Time.time + 1f;
                return;
            }

            switch (phase)
            {
                case Phase.Seek:
                    Seek(world, pos);
                    break;
                case Phase.ToSite:
                    ToSite(world, pos);
                    break;
                case Phase.Work:
                    Drone.SentryPos = hover;
                    Swing();
                    if (Time.time >= workUntil)
                    {
                        phase = Phase.Seek;
                    }

                    break;
                case Phase.ToBase:
                    ToBase(world, pos);
                    break;
                case Phase.Load:
                    Load(world);
                    break;
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 5f;
                Tbm.Log.Out($"Worksite build: drone {Drone.entityId} {Status}, mix {MixHave()}, at {pos.x:0} {pos.y:0} {pos.z:0}, hover {hover.x:0} {hover.y:0} {hover.z:0}, state {Drone.GetState()}");
            }
        }

        private bool AnyClearing()
        {
            foreach (var j in Fleet.Jobs())
            {
                if (j is LumberJob && !j.Finished && ((LumberJob)j).Section != null)
                {
                    return true;
                }
            }

            return false;
        }

        private void Seek(World world, Vector3 pos)
        {
            Drone.SentryPos = pos;
            if (Time.time < nextSeek)
            {
                return;
            }

            var ws = Worksites.Current;
            var sec = Worksites.NextBuild(only);
            if (sec == null)
            {
                if (ws.Problem != null)
                {
                    Stop(ws.Problem);
                }
                else if (!Worksites.BuildWorkLeft())
                {
                    Stop("done");
                }
                else if (!AnyClearing())
                {
                    Stop(only != null ? "that section is not ready (clear it first)" : "nothing is ready: sections still need clearing");
                }
                else
                {
                    nextSeek = Time.time + 2f;   // the clearing is still going on
                }

                return;
            }

            if (sec != section)
            {
                section = sec;
                Worksites.Attach(sec);
            }

            if (!ws.DesignReady)
            {
                // this section's ground has not been read for the design yet: be there (the chunks load round the drone) and wait for the read
                batch.Clear();
                hover = new Vector3(sec.Centre.x, Over(world, sec.Centre.x, sec.Centre.z), sec.Centre.z);
                phase = Phase.ToSite;
                return;
            }

            stage = !sec.ObstaclesDone ? 4 : !sec.LevelDone ? 0 : !sec.ShoulderDone ? 2 : !sec.SurfaceDone ? 1 : 3;   // the order of a real site: boulders and stumps, level, shoulders, surface last
            var n = Mathf.Clamp(Mathf.CeilToInt(Rate() * 1.5f), 2, 16);
            if (Digs(stage))
            {
                DroneTools.RepairWorn(Drone);
                var dig = DigSlot();
                var any = DroneTools.Best(Drone.bag.ItemGrid, Drone, ToolFamily.Digging) >= 0;   // an auger with no gas still counts: it goes for gas
                var dry = dig >= 0 && DroneTools.ClassOf(Drone.bag.ItemGrid[dig]) == ToolClass.Auger && Drone.bag.ItemGrid[dig].itemValue.Meta < Mathf.CeilToInt(n * AugerFuelPerColumn);
                var wantsGas = (dig < 0 && any) || dry;
                if (!wantsGas)
                {
                    fuelTried = false;
                }

                if (dig < 0 && !any || wantsGas && !fuelTried)
                {
                    if (!Lumber.HasBase)
                    {
                        if (dig < 0)
                        {
                            Stop("the drone has no shovel or auger and no base crate is set: put a shovel in a crate, stand by it and press SET BASE (WORKSITES tab)");
                            return;
                        }
                    }
                    else
                    {
                        fetchTool = true;
                        phase = Phase.ToBase;
                        return;
                    }
                }

                if (DigSlot() < 0)
                {
                    Stop("the auger is out of gas and the drone has no shovel: put gas cans or a shovel in the base crate");
                    return;
                }
            }

            if (stage == 1 && WorksiteBuild.ColumnsPerMix > 0 && MixHave() < WorksiteMath.MixFor(n, WorksiteBuild.ColumnsPerMix))
            {
                if (!Lumber.HasBase)
                {
                    Stop("no base crate is set for the concrete mix: stand by the crate and press SET BASE (WORKSITES tab)");
                    return;
                }

                phase = Phase.ToBase;
                return;
            }

            batch = WorksiteBuild.TakeBatch(world, ws, sec, stage, n);
            if (batch.Count == 0)
            {
                nextSeek = Time.time + 0.2f;   // the stage was just found done, the rest is not loaded yet, or the look at the columns ran out of its budget
                return;
            }

            float cx = 0f, cz = 0f;
            foreach (var c in batch)
            {
                cx += c.X + 0.5f;
                cz += c.Z + 0.5f;
            }

            cx /= batch.Count;
            cz /= batch.Count;
            hover = new Vector3(cx, Over(world, cx, cz), cz);
            phase = Phase.ToSite;
        }

        /// <summary>The working height over a spot: Hover metres over the ground, and well over anything standing there (a roof, a pole).</summary>
        private static float Over(World world, float x, float z)
        {
            return Mathf.Max(world.GetHeightAt(x, z) + Hover, DroneAvoid.Top(world, x, z) + 4f);
        }

        private void ToSite(World world, Vector3 pos)
        {
            var hd = new Vector2(hover.x - pos.x, hover.z - pos.z).magnitude;
            if (hd > 8f)
            {
                Fly(world, hover);
                return;
            }

            // the last stretch, in steps the drone will fly to (a sentry point more than about 5 m away is ignored)
            var flat = new Vector3(hover.x - pos.x, 0f, hover.z - pos.z);
            if (flat.magnitude > Reach)
            {
                flat = flat.normalized * Reach;
            }

            var y = Mathf.Max(hover.y, pos.y - Reach);
            Drone.SentryPos = new Vector3(pos.x + flat.x, y, pos.z + flat.z);
            Drone.currentSpeedFlying = Speed;
            if (pos.y - hover.y > 4f)
            {
                return;   // still coming down to the working height
            }

            if (batch.Count == 0)
            {
                // waiting for the design: the section's ground is read in full by the worksite's own read
                if (Worksites.Current.DesignReady || (section != null && section.Sampled))
                {
                    phase = Phase.Seek;
                }

                return;
            }

            string problem;
            var ws = Worksites.Current;
            var cells = WorksiteBuild.Cells(world, Owner, ws, batch, stage, out problem);
            if (cells == null)
            {
                ws.Problem = problem;
                Stop(problem);
                return;
            }

            WorksiteBuild.Apply(world, ws, cells, "worksite " + ws.Name);
            if (stage == 4)
            {
                cleared += batch.Count;
            }
            else if (stage == 3)
            {
                railed += batch.Count;
            }
            else if (stage == 2)
            {
                graded += batch.Count;
            }
            else if (stage == 1)
            {
                paved += batch.Count;
                var need = WorksiteMath.MixFor(batch.Count, WorksiteBuild.ColumnsPerMix);
                Spend(need);
            }
            else
            {
                levelled += batch.Count;
            }

            if (Digs(stage))
            {
                WearTool(batch.Count);
            }

            columns += batch.Count;
            workUntil = Time.time + batch.Count / Rate();
            batch.Clear();
            phase = Phase.Work;
        }

        /// <summary>Cut and fill (levelling, the shoulder grading) is done with a shovel from the drone's own storage.</summary>
        private static bool Digs(int stage)
        {
            return stage == 0 || stage == 2 || stage == 4;
        }

        /// <summary>
        /// While the drone works a digging stage: a shovel's stroke sound (no heat, a shovel is as quiet to the heat map as an axe), or the auger's own looping sound with the heat the
        /// game's noise table gives its start sound (1.0, again every few seconds of a long job).
        /// </summary>
        private void Swing()
        {
            if (!Digs(stage))
            {
                return;
            }

            if (DigClass() == ToolClass.Auger && Time.time < workUntil)
            {
                if (!augerOn)
                {
                    Audio.Manager.PlaySequence(Drone, AugerSound);
                    augerOn = true;
                }

                augerUntil = workUntil + 2.5f;   // it keeps running between batches, and stops when no batch follows

                if (Time.time >= nextHeat)
                {
                    MakeNoise(AugerSound);
                    nextHeat = Time.time + HeatEvery;
                }

                return;
            }

            if (Time.time < nextSwing || augerOn)
            {
                return;
            }

            nextSwing = Time.time + 0.8f;
            WorksiteNet.Sound(Drone, "axe_fire_swinglight");
        }

        private void StopAuger()
        {
            if (augerOn && Drone != null)
            {
                Audio.Manager.StopSequence(Drone, AugerSound);
            }

            augerOn = false;
        }

        /// <summary>Tells the game's AI director about a sound the drone makes, as the game does for a player's tool (the table in sounds.xml gives the heat; none for a clip without it).</summary>
        private void MakeNoise(string clip)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            AIDirectorData.Noise noise;
            if (world == null || world.aiDirector == null || Drone == null || !AIDirectorData.FindNoise(clip, out noise) || noise.heatMapStrength <= 0f)
            {
                return;
            }

            var before = Lumber.HeatNow();
            world.aiDirector.NotifyNoise(null, Drone.position, clip, 1f);
            Tbm.Log.Out($"Worksite build: drone {Drone.entityId} made noise '{clip}' (heat map strength {noise.heatMapStrength}): activity {before:0.00} -> {Lumber.HeatNow():0.00} ({Lumber.HeatState()})");
        }

        /// <summary>The wear of the tool for the columns just dug: the item's own wear a use, StrokesPerColumn uses a column; an auger also burns gas.</summary>
        private void WearTool(int cols)
        {
            var slot = DigSlot();
            if (slot < 0)
            {
                return;
            }

            var tool = Drone.bag.ItemGrid[slot].itemValue;
            var wear = EffectManager.GetValue(PassiveEffects.DegradationPerUse, tool, 1f, Owner, null, tool.ItemClass.ItemTags) * ItemAction.ItemDegradationModifier;
            tool.UseTimes += cols * StrokesPerColumn * wear;
            if (DroneTools.ClassOf(Drone.bag.ItemGrid[slot]) == ToolClass.Auger)
            {
                tool.Meta = Mathf.Max(0, tool.Meta - Mathf.CeilToInt(cols * AugerFuelPerColumn));
            }

            Drone.bag.SetSlot(slot, Drone.bag.ItemGrid[slot]);
        }

        private void Spend(int n)
        {
            var m = Mix;
            if (m == null || m.type == 0 || n <= 0)
            {
                return;
            }

            var grid = Drone.bag.ItemGrid;
            for (var i = 0; i < grid.Length && n > 0; i++)
            {
                var s = grid[i];
                if (s == null || s.IsEmpty() || s.itemValue.type != m.type)
                {
                    continue;
                }

                var t = Mathf.Min(s.count, n);
                s.count -= t;
                n -= t;
                mixUsed += t;
                Drone.bag.SetSlot(i, s.count <= 0 ? ItemStack.Empty.Clone() : s);
            }
        }

        private void ToBase(World world, Vector3 pos)
        {
            var target = Lumber.BasePoint;
            var hd = new Vector2(target.x - pos.x, target.z - pos.z).magnitude;
            if (hd > 2f)
            {
                Fly(world, target);
                return;
            }

            var y = Mathf.Max(target.y, pos.y - Reach);
            Drone.SentryPos = new Vector3(target.x, y, target.z);
            Drone.currentSpeedFlying = Speed;
            if (pos.y - target.y < 1.5f)
            {
                phase = Phase.Load;
            }
        }

        private void Load(World world)
        {
            Drone.SentryPos = Lumber.BasePoint;
            var storage = Tender.StorageAt(world, Lumber.BaseCrate);
            if (storage == null)
            {
                Stop("the base crate is gone");
                return;
            }

            if (storage.Parent.IsUserAccessing())
            {
                return;
            }

            if (fetchTool)
            {
                fetchTool = false;
                var traded = DroneTools.Restock(Drone, storage.ItemGrid, ToolFamily.Digging);
                storage.Parent.SetModified();
                storage.Parent.NotifyListeners();
                trips++;
                var best = DroneTools.Best(Drone.bag.ItemGrid, Drone, ToolFamily.Digging);
                var gas = best >= 0 && DroneTools.ClassOf(Drone.bag.ItemGrid[best]) == ToolClass.Auger ? DroneTools.Refuel(Drone, Owner, best, storage) : 0;
                fuelTried = true;
                Tbm.Log.Out($"Worksite build: drone {Drone.entityId} at the base for a digging tool:{(traded != null ? traded : " nothing changed")}{(gas > 0 ? ", " + gas + " gas cans" : "")}");
                if (best < 0)
                {
                    Stop("no shovel or auger in the base crate: put one in it");
                    return;
                }

                phase = Phase.Seek;
                return;
            }

            var m = Mix;
            var want = MixLoad - MixHave();
            var took = want > 0 ? Lumber.TakeFrom(storage.ItemGrid, m, want) : 0;
            if (took > 0)
            {
                Drone.bag.AddItem(new ItemStack(m, took));
                storage.Parent.SetModified();
                storage.Parent.NotifyListeners();
                Tbm.Log.Out($"Worksite build: drone {Drone.entityId} took {took} concrete mix from the base crate");
            }

            trips++;
            if (MixHave() < WorksiteMath.MixFor(2, WorksiteBuild.ColumnsPerMix))
            {
                Stop("the base crate has no concrete mix");
                return;
            }

            phase = Phase.Seek;
        }

        /// <summary>A cruise leg: at a steady height over everything between here and the target, steered round obstacles (the same flight as the lumberjack's).</summary>
        private void Fly(World world, Vector3 target)
        {
            var pos = Drone.position;
            var to = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
            var dist = to.magnitude;
            var dir = dist > 0.01f ? to / dist : Vector3.forward;
            var ahead = pos + dir * Mathf.Min(Lead, dist);
            var loaded = world.GetChunkFromWorldPos(new Vector3i((int)ahead.x, 64, (int)ahead.z)) != null;
            var y = pos.y;
            if (loaded)
            {
                var required = -1f;
                if (cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    for (var k = Cruise.Step; k <= Mathf.Min(dist + 8f, Cruise.Ahead); k += Cruise.Step)
                    {
                        var at = pos + dir * k;
                        top = Mathf.Max(top, DroneAvoid.Top(world, at.x, at.z));
                    }

                    required = top;
                }

                y = cruise.Update(required, Lumber.Clearance) + boost;
            }

            if (Time.time >= checkAt)
            {
                var moved = (pos - checkedFrom).magnitude;
                boost = moved < Speed * 0.25f && loaded ? Mathf.Min(boost + 6f, 40f) : Mathf.Max(0f, boost - 2f);
                checkedFrom = pos;
                checkAt = Time.time + 1f;
            }

            var step = new Vector3(ahead.x, y, ahead.z) - pos;
            if (step.magnitude > Reach)
            {
                step = step.normalized * Reach;
            }

            var want = avoid.Steer(Drone, Fleet.Apart(Drone, pos + step), loaded) - pos;
            Drone.SentryPos = pos + (want.magnitude > Reach ? want.normalized * Reach : want);
            Drone.currentSpeedFlying = Speed;
        }
    }
}
