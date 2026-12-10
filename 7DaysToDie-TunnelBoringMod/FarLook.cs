using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Go to a carrier that is too far away to be loaded: a temporary chunk observer at it makes the game load it back, and it is held a while so it can be opened.</summary>
    internal static class FarLook
    {
        private const int View = 3;          // chunks either way
        private const float Hold = 120f;     // seconds the observer stays after the last request
        private static readonly Dictionary<int, ChunkManager.ChunkObserver> Observers = new Dictionary<int, ChunkManager.ChunkObserver>();
        private static readonly Dictionary<int, float> Until = new Dictionary<int, float>();
        private static readonly HashSet<int> Told = new HashSet<int>();

        public static void Request(int carrierId, Vector3 pos)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return;
            }

            Until[carrierId] = Time.time + Hold;
            Told.Remove(carrierId);
            if (!Observers.ContainsKey(carrierId))
            {
                Observers[carrierId] = GameManager.Instance.AddChunkObserver(pos, false, View, -1);
                Tbm.Log.Out($"Loading the ground round unloaded asset {carrierId} at {pos.x:0}, {pos.y:0}, {pos.z:0}");
            }
        }

        /// <summary>Some carrier is being loaded back: the game builds collision meshes only round entities, so the job tick turns that off while this is true (an unloaded carrier is no entity).</summary>
        public static bool AnyPending { get { return Observers.Count > 0; } }

        public static bool Pending(int carrierId)
        {
            return Observers.ContainsKey(carrierId);
        }

        public static void Tick()
        {
            if (Observers.Count == 0)
            {
                return;
            }

            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var done = new List<int>();
            foreach (var id in Observers.Keys)
            {
                if (world == null || Time.time > Until[id])
                {
                    done.Add(id);
                    continue;
                }

                var v = world.GetEntity(id);
                if ((v is EntityVehicle || v is EntityDrone) && !Told.Contains(id))
                {
                    Told.Add(id);
                    var me = world.GetPrimaryPlayer();
                    if (me != null)
                    {
                        GameManager.ShowTooltip(me as EntityPlayerLocal, v is EntityDrone ? "Your drone is loaded. Open the Drones app." : "Carrier " + id + " is loaded. Open it in the Carriers app.");
                    }
                }
            }

            foreach (var id in done)
            {
                try
                {
                    if (GameManager.Instance != null && GameManager.Instance.World != null)
                    {
                        GameManager.Instance.RemoveChunkObserver(Observers[id]);
                    }
                }
                catch (System.Exception e)
                {
                    Tbm.Log.Out($"The look-at observer for carrier {id} was not given back ({e.GetType().Name})");
                }

                Observers.Remove(id);
                Until.Remove(id);
                Told.Remove(id);
            }
        }
    }
}
