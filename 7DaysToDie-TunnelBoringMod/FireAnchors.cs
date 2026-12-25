using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Keeps the ground round burning buildings and vehicles loaded, so that they go on burning and spreading with nobody near. (Trees
    /// need none of this: they are followed in the game's tree list, see TreeFireAway.) Runs on the host.
    /// </summary>
    internal static class FireAnchors
    {
        private const int View = 3;         // chunks either way of a spot kept loaded

        private static readonly Dictionary<(int X, int Z), ChunkManager.ChunkObserver> Held = new Dictionary<(int, int), ChunkManager.ChunkObserver>();
        private static float next;

        public static int Count => Held.Count;

        public static void Tick()
        {
            if (Time.time < next && next - Time.time < 5f)
            {
                return;
            }

            next = Time.time + 1f;
            var fires = new List<Vector3i>();
            BuildingFire.Where(fires);
            VehicleFire.Where(fires);
            var spots = FireAnchorMath.Plan(Held.Keys, fires.Select(p => (p.x, p.z)).ToList());
            foreach (var spot in Held.Keys.Where(s => !spots.Contains(s)).ToList())
            {
                Release(spot);
            }

            foreach (var spot in spots.Where(s => !Held.ContainsKey(s)))
            {
                var at = fires.First(p => p.x == spot.X && p.z == spot.Z);
                Held[spot] = GameManager.Instance.AddChunkObserver(at.ToVector3(), false, View, -1);
                Tbm.Log.Out($"Fire: chunks kept loaded round {at.x}, {at.y}, {at.z} while it burns");
            }
        }

        public static void Clear()
        {
            foreach (var spot in Held.Keys.ToList())
            {
                Release(spot);
            }
        }

        private static void Release((int X, int Z) spot)
        {
            var observer = Held[spot];
            Held.Remove(spot);
            try
            {
                if (GameManager.Instance != null && GameManager.Instance.World != null)
                {
                    GameManager.Instance.RemoveChunkObserver(observer);
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Out($"Fire: a chunk observer was not given back ({e.GetType().Name}); the world is probably closing");
            }
        }
    }
}
