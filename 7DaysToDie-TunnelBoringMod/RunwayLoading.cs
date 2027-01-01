using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A runway can only be built on ground the game holds in memory, which by itself is only what is near the player. A longer one
    /// has its ground loaded first and is built when it is all there. (The planned layouts do their own waiting.)
    /// </summary>
    internal static class RunwayLoading
    {
        private const float Step = 80f;      // m between the spots held loaded along the strip
        private const int View = 4;          // chunks either way of a spot: 144 m, past the widest falloff
        private const float Patience = 60f;  // s to wait for the ground
        private const float Linger = 20f;    // s it stays loaded afterwards, while the new blocks are drawn

        private static readonly List<ChunkManager.ChunkObserver> Held = new List<ChunkManager.ChunkObserver>();
        private static Func<string> build;
        private static World holding;
        private static float giveUp, next, release;

        /// <summary>Runs <paramref name="make"/> now, or, if it finds ground that is not loaded, loads along the strip and runs it again.</summary>
        internal static string Build(float sx, float sz, float heading, float length, Func<string> make)
        {
            if (build != null) return "Still loading the ground for the last runway.";
            var made = make();
            if (!Unloaded(made)) return made;

            Release();
            holding = GameManager.Instance.World;
            var r = heading * Mathf.Deg2Rad;
            var spots = Mathf.CeilToInt(length / Step) + 1;
            for (var i = 0; i < spots; i++)
            {
                var along = length * i / (spots - 1);
                Held.Add(GameManager.Instance.AddChunkObserver(new Vector3(sx + Mathf.Sin(r) * along, 64f, sz + Mathf.Cos(r) * along), false, View, -1));
            }

            build = make;
            giveUp = Time.time + Patience;
            next = Time.time + 1f;
            return $"Loading the ground for {length:0} m of runway; it is built as soon as it is all there.";
        }

        internal static void Tick()
        {
            if (Held.Count == 0) return;
            // another world, or none: what was held went with it
            if (GameManager.Instance == null || GameManager.Instance.World != holding)
            {
                Held.Clear();
                build = null;
                return;
            }

            if (build == null)
            {
                if (Time.time > release) Release();
                return;
            }

            if (Time.time < next) return;
            next = Time.time + 1f;
            var made = build();
            if (Unloaded(made) && Time.time < giveUp) return;

            build = null;
            release = Time.time + Linger;
            Tbm.Log.Out("Runway: " + made);
            var me = holding.GetPrimaryPlayer() as EntityPlayerLocal;
            if (me != null) GameManager.ShowTooltip(me, made);
        }

        private static bool Unloaded(string made) => made.Contains("not loaded");

        private static void Release()
        {
            foreach (var one in Held) GameManager.Instance.RemoveChunkObserver(one);
            Held.Clear();
        }
    }
}
