using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Zombies and animals that are on fire, however they caught: what they touch takes their flames (<see cref="HeatMath.BodyFlux"/>), and so
    /// does anyone pressed up against them. Players on fire do not pass it on. Runs on the host.
    /// </summary>
    internal static class BurningBodies
    {
        private const float Every = 0.5f;
        private const int LooksToCatch = 4;      // looks in a row touching before the other catches: 2 s (assumed)

        private static readonly List<Vector3> Feet = new List<Vector3>();
        private static readonly Dictionary<int, int> Touched = new Dictionary<int, int>();
        private static readonly HashSet<int> Spent = new HashSet<int>();     // has burned: another body cannot light it again
        private static readonly List<EntityAlive> Burning = new List<EntityAlive>();
        private static readonly List<EntityAlive> Others = new List<EntityAlive>();
        private static float next;

        /// <summary>What burning bodies have been against since the last one went out: each logged once.</summary>
        public static readonly HashSet<string> Noted = new HashSet<string>();

        public static int Count => Feet.Count;

        public static void Clear()
        {
            Feet.Clear();
            Touched.Clear();
            Spent.Clear();
            Noted.Clear();
            next = 0;
        }

        /// <summary>Where the burning ones are, looked up twice a second.</summary>
        public static List<Vector3> Where(World world)
        {
            if (Time.time < next && next - Time.time <= Every)
            {
                return Feet;
            }

            next = Time.time + Every;
            Feet.Clear();
            Burning.Clear();
            Others.Clear();
            var entities = world.Entities.list;
            for (var i = 0; i < entities.Count; i++)
            {
                if (!(entities[i] is EntityAlive alive) || alive.IsDead() || alive is EntityPlayer || alive is EntityVehicle || alive is EntityDrone
                    || alive is EntityTrader || (World.SandboxUseTraderArea == TraderAreaStates.Default && world.IsWithinTraderArea(World.worldToBlockPos(alive.position))))
                {
                    continue;
                }

                if (alive.Buffs.HasBuff("buffIsOnFire"))
                {
                    Burning.Add(alive);
                    Feet.Add(alive.position);
                    if (Spent.Add(alive.entityId))
                    {
                        Tbm.Log.Out($"Fire: burning {alive.EntityName} at {alive.position.x:0}, {alive.position.y:0}, {alive.position.z:0}");
                    }
                }
                else
                {
                    Others.Add(alive);
                }
            }

            if (Burning.Count == 0)
            {
                Touched.Clear();
                Spent.Clear();
                Noted.Clear();
                return Feet;
            }

            Press();
            return Feet;
        }

        private static void Press()
        {
            foreach (var other in Others)
            {
                if (Spent.Contains(other.entityId) || !Against(other.position))
                {
                    Touched.Remove(other.entityId);
                    continue;
                }

                Touched.TryGetValue(other.entityId, out var looks);
                if (++looks >= LooksToCatch)
                {
                    other.Buffs.AddBuff("buffBurningElement");
                    Touched.Remove(other.entityId);
                }
                else
                {
                    Touched[other.entityId] = looks;
                }
            }
        }

        private static bool Against(Vector3 at)
        {
            foreach (var feet in Feet)
            {
                var away = at - feet;
                if (away.x * away.x + away.z * away.z <= 1f && Mathf.Abs(away.y) <= 1.5f)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
