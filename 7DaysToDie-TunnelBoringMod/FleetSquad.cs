using FieldbookCore;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Spike: send every drone of the player's to one point and back (<c>tbm fleetspike goto [metres]</c>, <c>tbm fleetspike stop</c>). Each drone flies as a lane flight does
    /// (sentry point a short step ahead, its own <see cref="DroneAvoid"/> and <see cref="Cruise"/>, its own chunk observer) but several at once, at heights 3 m apart,
    /// each to its own spot on a ring round the point. Throwaway: it answers whether eight drones can share a destination, how they behave together, and what it costs,
    /// before the fleet refactor (Documentation/FleetRefactor.md) decides the shape of a job.
    /// </summary>
    internal static class FleetSquad
    {
        private enum Phase { Out, At, Back, Done }

        private sealed class Mate
        {
            public EntityDrone D;
            public DroneAvoid Avoid = new DroneAvoid();
            public Cruise Cruise = new Cruise();
            public ChunkManager.ChunkObserver Obs;
            public Vector3 Slot;          // offset from the point, on a ring, with a height step
            public Phase Phase;
            public float Boost, CheckAt, Stalled, Held, LeftAt, ArrivedAt, BackAt, DoneAt, MaxFromPlayer;
            public Vector3 CheckedFrom;
        }

        private const float Speed = 12f, Reach = 3.5f, Dwell = 5f;
        private const int ViewDim = 3;

        private static readonly List<Mate> Mates = new List<Mate>();
        private static Vector3 point;
        private static EntityPlayerLocal player;
        private static float startedAt, nextLog, minSep = float.MaxValue, frameSum, worstFrame;
        private static int frames;
        public static bool Active { get { return Mates.Count > 0; } }

        public static string Goto(EntityPlayerLocal me, float metres)
        {
            if (Active)
            {
                return "A squad flight is running (tbm fleetspike stop).";
            }

            var forward = me.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude < 1e-4f ? Vector3.forward : forward.normalized;
            point = me.position + forward * Mathf.Max(30f, metres);
            player = me;
            var world = GameManager.Instance.World;
            var list = new List<EntityDrone>();
            foreach (var e in world.Entities.list)
            {
                var d = e as EntityDrone;
                if (d != null && !d.IsDead() && d.belongsToPlayerId(me.entityId))
                {
                    list.Add(d);
                }
            }

            if (list.Count == 0)
            {
                return "No drones of yours in the world.";
            }

            for (var i = 0; i < list.Count; i++)
            {
                var d = list[i];
                var a = i * Mathf.PI * 2f / list.Count;
                var m = new Mate { D = d, Slot = new Vector3(Mathf.Cos(a) * 6f, i * 3f, Mathf.Sin(a) * 6f), Phase = Phase.Out, LeftAt = Time.time, CheckedFrom = d.position, CheckAt = Time.time + 1f };
                d.SentryMode();
                d.SpeedFlying = Speed;
                m.Obs = GameManager.Instance.AddChunkObserver(d.position, false, ViewDim, -1);
                Mates.Add(m);
            }

            startedAt = Time.time;
            nextLog = Time.time + 5f;
            minSep = float.MaxValue;
            frameSum = worstFrame = 0f;
            frames = 0;
            Tbm.Log.Out("Squad: " + Mates.Count + " drones to " + point + " (" + (point - me.position).magnitude.ToString("0") + " m), ring 6 m, heights 3 m apart, observers dim " + ViewDim);
            return Mates.Count + " drones sent " + (point - me.position).magnitude.ToString("0") + " m ahead. They hold there " + Dwell + " s, then come back and follow you.";
        }

        public static string Stop(string why)
        {
            var n = Mates.Count;
            foreach (var m in Mates)
            {
                Finish(m);
            }

            Mates.Clear();
            if (n > 0)
            {
                Tbm.Log.Out("Squad ended (" + why + ")");
            }

            return n + " drone(s) released to follow.";
        }

        private static void Finish(Mate m)
        {
            if (m.Obs != null)
            {
                GameManager.Instance.RemoveChunkObserver(m.Obs);
                m.Obs = null;
            }

            if (m.D != null && !m.D.IsDead())
            {
                DroneLane.Release(m.D);
                m.D.FollowMode();
            }
        }

        public static void Tick()
        {
            if (Mates.Count == 0)
            {
                return;
            }

            var world = GameManager.Instance.World;
            if (world == null || player == null)
            {
                Mates.Clear();
                return;
            }

            if (TbmKey.BackspacePressed())
            {
                Stop("stopped by the player");
                return;
            }

            frameSum += Time.unscaledDeltaTime;
            worstFrame = Mathf.Max(worstFrame, Time.unscaledDeltaTime);
            frames++;
            var done = 0;
            foreach (var m in Mates)
            {
                Step(m, world);
                if (m.Phase == Phase.Done)
                {
                    done++;
                }
            }

            for (var i = 0; i < Mates.Count; i++)
            {
                for (var j = i + 1; j < Mates.Count; j++)
                {
                    if (Mates[i].Phase != Phase.Done && Mates[j].Phase != Phase.Done && (Mates[i].D.position - player.position).magnitude > 25f && (Mates[j].D.position - player.position).magnitude > 25f)
                    {
                        minSep = Mathf.Min(minSep, (Mates[i].D.position - Mates[j].D.position).magnitude);
                    }
                }
            }

            if (Time.time >= nextLog)
            {
                nextLog = Time.time + 5f;
                var sb = new StringBuilder("Squad t+" + (Time.time - startedAt).ToString("0") + " s:");
                foreach (var m in Mates)
                {
                    sb.Append(" [").Append(m.D.entityId).Append(' ').Append(m.Phase).Append(' ').Append(m.D.IsDead() ? "DEAD" : (m.D.position - Target(m)).magnitude.ToString("0") + "m").Append(']');
                }

                sb.Append(" closest pair so far ").Append(minSep.ToString("0.0")).Append(" m, mean frame ").Append((frameSum / Mathf.Max(1, frames) * 1000f).ToString("0.0")).Append(" ms");
                Tbm.Log.Out(sb.ToString());
            }

            if (done == Mates.Count)
            {
                var sb = new StringBuilder("Squad done in " + (Time.time - startedAt).ToString("0") + " s.");
                foreach (var m in Mates)
                {
                    sb.Append(" drone ").Append(m.D.entityId).Append(": out ").Append((m.ArrivedAt - m.LeftAt).ToString("0")).Append(" s, back ").Append((m.DoneAt - m.BackAt).ToString("0")).Append(" s, held ").Append(m.Held.ToString("0")).Append(" s, stalled ").Append(m.Stalled.ToString("0")).Append(" s, furthest from you ").Append(m.MaxFromPlayer.ToString("0")).Append(" m;");
                }

                sb.Append(" closest pair ").Append(minSep.ToString("0.0")).Append(" m, mean frame ").Append((frameSum / Mathf.Max(1, frames) * 1000f).ToString("0.00")).Append(" ms, worst ").Append((worstFrame * 1000f).ToString("0")).Append(" ms");
                Tbm.Log.Out(sb.ToString());
                foreach (var m in Mates)
                {
                    Finish(m);
                }

                Mates.Clear();
            }
        }

        private static Vector3 Target(Mate m)
        {
            return (m.Phase == Phase.Back || m.Phase == Phase.Done ? player.position : point) + new Vector3(m.Slot.x, 0f, m.Slot.z);
        }

        private static void Step(Mate m, World world)
        {
            var d = m.D;
            if (m.Phase == Phase.Done)
            {
                return;
            }

            if (d == null || d.IsDead() || d.GetState() == EntityDrone.State.Shutdown)
            {
                Tbm.Log.Out("Squad: drone " + (d != null ? d.entityId.ToString() : "?") + " is gone or shut down");
                m.Phase = Phase.Done;
                m.DoneAt = m.BackAt = m.ArrivedAt = Time.time;
                return;
            }

            var pos = d.position;
            m.MaxFromPlayer = Mathf.Max(m.MaxFromPlayer, (pos - player.position).magnitude);
            if (m.Obs != null)
            {
                m.Obs.SetPosition(pos);
            }

            var tgt = Target(m);
            var flat = new Vector3(tgt.x - pos.x, 0f, tgt.z - pos.z);
            var dist = flat.magnitude;
            if (m.Phase == Phase.Out && dist < 4f)
            {
                m.Phase = Phase.At;
                m.ArrivedAt = Time.time;
            }

            if (m.Phase == Phase.At && Time.time - m.ArrivedAt >= Dwell)
            {
                m.Phase = Phase.Back;
                m.BackAt = Time.time;
                tgt = Target(m);
                flat = new Vector3(tgt.x - pos.x, 0f, tgt.z - pos.z);
                dist = flat.magnitude;
            }

            if (m.Phase == Phase.Back && dist < 6f)
            {
                m.Phase = Phase.Done;
                m.DoneAt = Time.time;
                return;
            }

            if (m.Phase == Phase.At)
            {
                d.SentryPos = pos;
                return;
            }

            if (LaptopDevices.Link(pos) <= 0f)
            {
                m.Held += Time.deltaTime;
                d.SentryPos = pos;
                return;
            }

            var dir = dist > 0.01f ? flat / dist : Vector3.forward;
            var ahead = pos + dir * Mathf.Min(dist, Reach * 4f);
            var loaded = world.GetChunkFromWorldPos(new Vector3i((int)ahead.x, 64, (int)ahead.z)) != null;
            var y = pos.y;
            if (loaded)
            {
                var required = -1f;
                if (m.Cruise.Due())
                {
                    var top = DroneAvoid.Top(world, pos.x, pos.z);
                    for (var k = -Cruise.Behind; k <= Cruise.Ahead; k += Cruise.Step)
                    {
                        var at = pos + dir * k;
                        top = Mathf.Max(top, DroneAvoid.Top(world, at.x, at.z));
                    }

                    required = top;
                }

                y = m.Cruise.Update(required, DroneLane.Clearance) + m.Slot.y + m.Boost;
            }
            else
            {
                m.Stalled += Time.deltaTime;
            }

            if (Time.time >= m.CheckAt)
            {
                var moved = (pos - m.CheckedFrom).magnitude;
                m.Boost = moved < Speed * 0.25f && loaded ? Mathf.Min(m.Boost + 6f, 40f) : Mathf.Max(0f, m.Boost - 2f);
                m.CheckedFrom = pos;
                m.CheckAt = Time.time + 1f;
            }

            var step = new Vector3(ahead.x, y, ahead.z) - pos;
            if (step.magnitude > Reach)
            {
                step = step.normalized * Reach;
            }

            d.SentryPos = m.Avoid.Steer(d, pos + step, loaded);
            d.currentSpeedFlying = Speed;
        }
    }
}
