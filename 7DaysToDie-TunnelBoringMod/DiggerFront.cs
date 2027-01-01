using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The backhoe's front bucket in the ground, driving: its lip cuts what the loader or the tyres have the force for, and stops
    /// against what they have not. Resting on the ground without moving into it, it bears as before (<see cref="GroundContact"/>).
    /// </summary>
    internal partial class DiggerRear
    {
        private const float Lip = 0.3f;   // metres from the bucket's front and floor that are its lip
        private const float Heaved = 0.2f;   // metres under before a lip coming up takes ground with it
        private const float Crawl = 1.5f;    // metres a second driving a bucket that cuts next to nothing

        private readonly DiggerTrench scoop = new DiggerTrench(Hydraulics.Loader, "Loader");
        private float frontCutting, frontStalled, frontPace, frontLogged;

        private bool FrontCutting => Time.time < frontCutting;

        private void FrontDig(Rigidbody body, bool aboard)
        {
            scoop.Work();
            var shape = rods == null ? null : rods.Shape;
            if (shape == null || !aboard || Here || !rods.Poses(Ahead, out var now, out var next)) return;

            var forward = vehicle.forward;
            var speed = Vector3.Dot(body.velocity, forward);
            var throttle = driven.movementInput != null && driven.movementInput.moveForward > 0f;
            // held against a bank the truck has no speed, but the lip is still being pushed in
            var driving = throttle ? Mathf.Max(speed, 0.5f) : speed;
            var joy = rods.Joy;
            if (joy == Vector2.zero && Mathf.Abs(driving) < 0.2f) return;

            var level = (float)LoaderLinkage.CutFloor(Grade(), next.Bucket);   // the world's height it may cut to
            var front = shape.Max(s => s.At.Z) - Lip;
            var floor = shape.Min(s => s.At.Y) + Lip;
            SoilForce.Soil met = null;
            var buried = 0f;
            foreach (var s in shape.Where(s => s.At.Z >= front && s.At.Y <= floor))
            {
                // where this point of the lip will be: the loader's movement and the machine's, a moment on
                var a = LoaderLinkage.Turn(new LoaderLinkage.Point(s.At.Z - LoaderLinkage.BucketPin.Z, s.At.Y - LoaderLinkage.BucketPin.Y), default, now.Bucket);
                var b = LoaderLinkage.Turn(new LoaderLinkage.Point(s.At.Z - LoaderLinkage.BucketPin.Z, s.At.Y - LoaderLinkage.BucketPin.Y), default, next.Bucket);
                var moved = vehicle.TransformDirection(new Vector3(0f, (float)(next.Bucketed.Y + b.Y - now.Bucketed.Y - a.Y), (float)(next.Bucketed.Z + b.Z - now.Bucketed.Z - a.Z)))
                    + forward * (driving * Ahead);
                if (moved.sqrMagnitude < 1e-4f) continue;
                var o = LoaderLinkage.Turn(new LoaderLinkage.Point(1, 0), default, next.Bucket);
                var lips = vehicle.TransformDirection(new Vector3(0f, (float)o.Y, (float)o.Z));
                var way = moved.normalized;
                // edge first, or heaved up through what is over it: lifting off a bucket that only rested there takes nothing
                var edge = Vector3.Dot(way, lips) >= 0.25f;
                if (!edge && Vector3.Dot(way, vehicle.up) < 0.3f) continue;
                for (var k = -1; k <= 1; k++)
                {
                    var there = rods.World(s.At, k * rods.HalfWide * 0.9f) + moved + global::Origin.position;
                    // only what is above the floor counts
                    var under = DiggerTrench.Buried(there, out var soil) - Mathf.Max(0f, level - there.y);
                    if (soil == null || under < (edge ? 0.03f : Heaved)) continue;
                    if (met == null || soil.Cohesion > met.Cohesion || soil.Cohesion == met.Cohesion && under > buried) (met, buried) = (soil, under);
                }
            }

            if (met == null) return;
            var need = SoilForce.Cut(met, Mathf.Min(buried, 1f), 2f * rods.HalfWide);
            var tyres = DiggerTrench.Under(vehicle.position + global::Origin.position).Tyre;
            var has = LoaderLinkage.Has(joy.x > 0.1f || joy.y < -0.1f, joy.y > 0.1f, driving > 0.2f, tyres, Hydraulics.Loader.Weight);
            var said = "";
            if (need <= has && SoilForce.Cuts(met, Hydraulics.Loader.BucketForce, Hydraulics.Loader.BucketWide))
            {
                frontCutting = Time.time + 0.3f;
                frontPace = Mathf.Max(0.2f, Crawl * (1f - (float)(need / has)));
                foreach (var s in shape)
                {
                    // seven across, so no column is missed under the wide bucket
                    for (var k = -3; k <= 3; k++)
                    {
                        var at = rods.World(s.At, k * rods.HalfWide / 3f) + global::Origin.position;
                        at.y = Mathf.Max(at.y, level);
                        scoop.Touch(at);
                    }
                }
            }
            else
            {
                said = $"LOADER STALLED on {met.Name}: needs {need:F0} kN, has {has:F0}";
                if (joy.y <= 0.1f) frontStalled = Time.time + 0.3f;   // pressing down, the truck is lifted instead
            }

            if (Time.time < frontLogged) return;
            frontLogged = Time.time + 1f;
            Tbm.Log.Out(said.Length > 0 ? said + "." : $"Loader cutting {met.Name}, {buried:F2} m in: needs {need:F0} kN, has {has:F0}; going {speed:F2} m/s.");
        }

        /// <summary>The height (the world's) the back wheels stand at, or the machine's own with them in the air.</summary>
        private float Grade()
        {
            var sum = 0f;
            var count = 0;
            foreach (var wheel in driven.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                if (vehicle.InverseTransformPoint(wheel.transform.position).z > 0f || !wheel.GetGroundHit(out var hit)) continue;
                sum += hit.point.y;
                count++;
            }

            return (count > 0 ? sum / count : vehicle.position.y) + global::Origin.position.y;
        }

        /// <summary>In the ground the truck goes only as fast as the load lets it; against what will not cut, no further in.</summary>
        private void FrontResist(Rigidbody body)
        {
            var forward = vehicle.forward;
            var speed = Vector3.Dot(body.velocity, forward);
            var most = Time.time < frontStalled ? 0f : FrontCutting ? frontPace : float.MaxValue;
            if (speed > most) body.AddForce(-forward * (speed - most), ForceMode.VelocityChange);
            // backing out of a cut is no faster
            else if (FrontCutting && speed < -Crawl) body.AddForce(-forward * (speed + Crawl), ForceMode.VelocityChange);
        }
    }
}
