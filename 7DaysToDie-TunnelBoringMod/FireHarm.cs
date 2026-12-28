using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What a fire does to anything alive: the heat reaching each player, person and animal hurts by the burn-injury figures in
    /// <see cref="HeatMath"/>, sets them alight when strong enough, and makes the player feel hot to the game's temperature survival. Runs on the
    /// host. Walls, floors and hills shade from it (<see cref="HeatShade"/>).
    /// </summary>
    internal static class FireHarm
    {
        /// <summary>One burning thing: flames from <c>From</c> to <c>To</c> above its foot, touching out to <c>Radius</c>.</summary>
        internal struct Source
        {
            public Vector3 Foot;
            public float From, To, Radius;
            public double Kw, Touch;

            public Source(Vector3 foot, float from, float to, double kw, float radius, double touch)
            {
                Foot = foot;
                From = from;
                To = to;
                Kw = kw;
                Radius = radius;
                Touch = touch;
            }
        }

        private const float Every = 1f;

        private static readonly List<Source> Fires = new List<Source>();
        private static readonly Dictionary<int, double> Owed = new Dictionary<int, double>();   // damage not yet a whole point
        private static float wait;
        private static float felt;        // degrees on the local player
        private static int hurt, died;

        public static void Clear()
        {
            Fires.Clear();
            Owed.Clear();
            felt = 0;
            FireBlasts.Clear();
            HeatShade.Clear();
        }

        public static string Status(World world)
        {
            var player = world.GetPrimaryPlayer();
            return $"Harm: {(player == null ? 0 : FluxAt(world, player.position + Vector3.up)):0.0} kW/m2 on you, {felt:0} degrees hotter; {hurt} hurts dealt, {died} killed. " + FireBlasts.Status();
        }

        public static void Tick(World world)
        {
            wait -= Time.deltaTime;
            if (wait > 0 || FirePerf.Frozen)
            {
                return;
            }

            wait = Every;
            Fires.Clear();
            TreeFire.Sources(Fires);
            BuildingFire.Sources(Fires);
            VehicleFire.AddSources(Fires);
            FireBlasts.Step(world, Fires, Every);

            var player = world.GetPrimaryPlayer();
            felt = player == null ? 0 : (float)HeatMath.FeltHeat(FluxAt(world, player.position + Vector3.up));

            var entities = world.Entities.list;
            for (var i = entities.Count - 1; i >= 0; i--)
            {
                // Vehicles and drones wait for burning machines; traders cannot be hurt in this game.
                if (!(entities[i] is EntityAlive alive) || alive.IsDead() || alive is EntityVehicle || alive is EntityDrone || alive is EntityTrader
                    || (World.SandboxUseTraderArea == TraderAreaStates.Default && world.IsWithinTraderArea(World.worldToBlockPos(alive.position))))
                {
                    continue;
                }

                Burn(alive, FluxAt(world, alive.position + Vector3.up));
            }
        }

        /// <summary>Joined player's side: the heat on the player from the copies of the server's fires, for the temperature reading.</summary>
        public static void FeelOnly(World world)
        {
            wait -= Time.deltaTime;
            if (wait > 0)
            {
                return;
            }

            wait = Every;
            Fires.Clear();
            TreeFire.Sources(Fires);
            BuildingFire.Sources(Fires);
            VehicleFire.AddSources(Fires);
            var player = world.GetPrimaryPlayer();
            felt = player == null || Fires.Count == 0 ? 0 : (float)HeatMath.FeltHeat(FluxAt(world, player.position + Vector3.up));
        }

        private static void Burn(EntityAlive alive, double flux)
        {
            var share = HeatMath.Harm(flux, Every);
            if (share <= 0)
            {
                Owed.Remove(alive.entityId);
                return;
            }

            if (flux >= HeatMath.SetsAlight && !alive.Buffs.HasBuff("buffBurningElement"))
            {
                alive.Buffs.AddBuff("buffBurningElement");
            }

            Owed.TryGetValue(alive.entityId, out var owed);
            owed += share * alive.GetMaxHealth();
            var whole = (int)owed;
            Owed[alive.entityId] = owed - whole;
            if (whole <= 0)
            {
                return;
            }

            if (alive.DamageEntity(new DamageSource(EnumDamageSource.External, EnumDamageTypes.Heat), whole, false) >= 0)
            {
                hurt++;
            }

            if (alive.IsDead())
            {
                died++;
                Owed.Remove(alive.entityId);
            }
        }

        private static double FluxAt(World world, Vector3 at)
        {
            // Unshaded first: looking for walls is only worth it where the heat could matter.
            var open = FluxAt(world, at, false);
            return open < 0.3 ? open : FluxAt(world, at, true);
        }

        private static double FluxAt(World world, Vector3 at, bool walls)
        {
            double radiant = 0, touch = 0;
            foreach (var f in Fires)
            {
                var dx = at.x - f.Foot.x;
                var dz = at.z - f.Foot.z;
                var flat = Math.Sqrt(dx * dx + dz * dz);
                var above = at.y - f.Foot.y;
                var off = above < f.From ? f.From - above : above > f.To ? above - f.To : 0;
                var distance = Math.Sqrt(flat * flat + off * off);
                // From the flames' edge outward the whole fire counts; a person is not at its middle.
                var one = HeatMath.Flux(f.Kw, Math.Max(distance, f.Radius + 1));
                var passes = walls && (one >= 0.01 || distance <= f.Radius) ? HeatShade.From(world, f, at) : 1;
                if (distance <= f.Radius && passes > 0.5)
                {
                    touch = Math.Max(touch, f.Touch);
                }

                radiant += one * passes;
            }

            return Math.Min(HeatMath.MostFlux, radiant + touch);
        }

        /// <summary>The fire's heat on top of the weather, for the game's temperature survival.</summary>
        [HarmonyPatch(typeof(PlayerEntityStats), nameof(PlayerEntityStats.GetOutsideTemperature))]
        private static class Sweltering
        {
            private static void Postfix(ref float __result)
            {
                __result += felt;
            }
        }
    }
}
