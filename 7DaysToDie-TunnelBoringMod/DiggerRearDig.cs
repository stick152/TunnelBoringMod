using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using P = TunnelBoringMod.RearLinkage.Part;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace TunnelBoringMod
{
    /// <summary>
    /// The backhoe's rear bucket in the ground, as the excavator's is: strokes cut what the cylinders and the machine's footing have the
    /// force for (SoilForce, DiggerTrench), and against what they have not, the bucket stays planted and the machine is lifted or
    /// dragged by it (PlantMath). Forces and times are the Deere 310L's (Hydraulics.Backhoe).
    /// </summary>
    internal partial class DiggerRear
    {
        private static Hydraulics Machine => Hydraulics.Backhoe;
        private const float Ahead = 0.15f;              // seconds looked ahead for what a movement meets
        private const float BucketSide = 0.9f;          // metres of the bucket's side that a swing pushes with

        private readonly List<Vector3> bucketRest = new List<Vector3>();   // the bucket's points as modelled, from the vehicle's origin
        private BucketShape.Sample[] shape;
        private float halfWide;
        private readonly List<Vector3> probes = new List<Vector3>();       // the bucket's outline now, in the body's space
        private readonly List<BucketShape.Sample> probed = new List<BucketShape.Sample>();
        private int touching = -1;
        private Vector3 anchor;
        private float depth;
        private readonly DiggerTrench trench = new DiggerTrench(Hydraulics.Backhoe, "Backhoe");
        private float cutting, wholeUntil, rockUntil, bitUntil, workingUntil, strainLogged, gauged, borne, crushed;
        private bool[] working;
        private float load, swingRate, gave;
        private string strain = "", gauges = "";

        private bool Cutting => Time.time < cutting;

        private static Vector3 Post => new Vector3(0f, 0f, (float)RearLinkage.PostAt);

        private BucketShape.Sample[] Shape()
        {
            if (shape != null || bucketRest.Count == 0) return shape;
            halfWide = (bucketRest.Max(v => v.x) - bucketRest.Min(v => v.x)) / 2f;
            shape = BucketShape.Of(bucketRest.Select(v => new Point(v.z, v.y)), RearLinkage.BucketPin, 0.15);
            Tbm.Log.Out($"Backhoe bucket: {2f * halfWide:F2} m wide; outline " + string.Join("; ", shape.GroupBy(s => s.Face).Select(g =>
                $"{g.Key} {g.Count()} points, {g.Min(s => s.At.Z):F2} to {g.Max(s => s.At.Z):F2} forward, {g.Min(s => s.At.Y):F2} to {g.Max(s => s.At.Y):F2} up")) + ".");
            return shape;
        }

        /// <summary>Where a point of the bucket (as modelled, so far to one side) is with the arm so, in the vehicle's space.</summary>
        private Vector3 BucketAt(RearLinkage.Pose pose, double swung, Point rest, float x)
        {
            var q = RearArm.Carried(pose.Bucket, rest);
            var post = Post;
            return post + Quaternion.AngleAxis(-(float)swung, Vector3.up) * (new Vector3(x, (float)q.Y, (float)q.Z) - post);
        }

        private Vector3 World(RearLinkage.Pose pose, double swung, Point rest, float x) => vehicle.TransformPoint(BucketAt(pose, swung, rest, x));

        private ArmGround.Meeting Against(double toBoom, double toStick, double toBucket)
        {
            if (Shape() == null || !RearLinkage.TryPose(toBoom, toStick, toBucket, out var next) || !RearLinkage.TryPose(boom, stick, bucket, out var now)) return default;
            var turn = Quaternion.AngleAxis(-(float)swing, Vector3.up);
            return ArmGround.Against(shape, halfWide,
                (p, x) => World(now, swing, p, x),
                (p, x) => World(next, swing, p, x),
                out_ =>
                {
                    var o = LoaderLinkage.Turn(out_, default, next.Bucket.Turn);
                    return vehicle.TransformDirection(turn * new Vector3(0f, (float)o.Y, (float)o.Z));
                });
        }

        /// <summary>The ground the bucket's flank would go further into with the house swung to there.</summary>
        private (SoilForce.Soil soil, float buried) Flank(double toSwing)
        {
            if (Shape() == null || !RearLinkage.TryPose(boom, stick, bucket, out var pose)) return (null, 0f);
            SoilForce.Soil worst = null;
            var buried = 0f;
            var most = 0.0;
            foreach (var s in shape)
            {
                for (var k = -1; k <= 1; k += 2)
                {
                    var under = DiggerTrench.Buried(World(pose, toSwing, s.At, k * halfWide) + global::Origin.position, out var soil);
                    if (soil == null || under < 0.1f) continue;
                    if (under < DiggerTrench.Buried(World(pose, swing, s.At, k * halfWide) + global::Origin.position, out _) + 0.02f) continue;
                    var need = SoilForce.Side(soil, under);
                    if (need <= most) continue;
                    (most, worst, buried) = (need, soil, under);
                }
            }

            return (worst, buried);
        }

        private bool PadDown => leftPad?.Touching == true || rightPad?.Touching == true;

        /// <summary>
        /// What the machine can stand behind a push of the teeth that way before it moves itself. With the stabilisers down it tips
        /// about their pads and holds by them; on its tyres alone it rolls, and holds by little more than what the front bucket has.
        /// </summary>
        private double Stands(Point way, double out_, SoilForce.Soil under)
        {
            var aside = Math.Abs(swing) > 45;
            var edge = aside ? (PadDown ? 1.25 : 1.2) : PadDown ? 1.7 : 1.3;
            var grip = leftPad?.Touching == true && rightPad?.Touching == true ? under.Track
                : PadDown ? under.Track / 2
                : frontBucket?.Bearing == true ? frontBucket.Grip / 2   // about half the weight on it
                : 0.05;
            return Machine.Stands(way, Math.Max(edge + 0.1, out_), edge, grip);
        }

        private float Radius()
        {
            if (!RearLinkage.TryPose(boom, stick, bucket, out var pose)) return 3f;
            return Mathf.Abs((float)(pose.Bucket.At.Z - RearLinkage.PostAt));
        }

        /// <summary>One frame of the arm's levers, each -1 to 1: boom lowering, stick reaching out, bucket curling, swing to the left.</summary>
        private void Dig(float t, float swingLeft, float boomDown, float stickOut, float curl)
        {
            var held = (swing, boom, stick, bucket);
            var high = touching >= 0 && touching < probes.Count ? probes[touching].y : float.MaxValue;
            var strayed = Strayed();
            strain = "";
            var slowed = 1f - 0.7f * load;   // the pump slows as the load rises
            load = 0f;
            trench.Scraping = false;
            var give = -1;                    // a held joint the ground is forcing back
            var giveWay = 0f;                 // and which way its figure goes
            var levers = boomDown != 0f || stickOut != 0f || curl != 0f;
            if (levers)
            {
                var soon = Machine.Speeds(boomDown, -stickOut, curl);
                var met = Against(Clamp(boom + soon.boom * Ahead, RearLinkage.BoomHigh, RearLinkage.BoomLow),
                    Clamp(stick + soon.stick * Ahead, RearLinkage.StickOut, RearLinkage.StickIn),
                    Clamp(bucket + soon.tilt * Ahead, RearLinkage.BucketShort, RearLinkage.BucketLong));
                if (met.soil != null && RearArm.TryArm(boom, stick, bucket, met.at, out var arm) && RearArm.TryArm(
                        Clamp(boom + soon.boom * Ahead, RearLinkage.BoomHigh, RearLinkage.BoomLow),
                        Clamp(stick + soon.stick * Ahead, RearLinkage.StickOut, RearLinkage.StickIn),
                        Clamp(bucket + soon.tilt * Ahead, RearLinkage.BucketShort, RearLinkage.BucketLong), met.at, out var next))
                {
                    var way = new Point(next.Tip.Z - arm.Tip.Z, next.Tip.Y - arm.Tip.Y);
                    var far = Math.Sqrt(way.Z * way.Z + way.Y * way.Y);
                    if (far > 0.001)
                    {
                        way = new Point(way.Z / far, way.Y / far);
                        var driving = new[] { boomDown != 0f, stickOut != 0f, curl != 0f };
                        var push = Machine.At(arm, way, driving);
                        (working, workingUntil) = (driving, Time.time + 0.3f);
                        var under = DiggerTrench.Under(vehicle.position + global::Origin.position);
                        var need = ArmGround.Need(met, Machine.BucketWide);
                        var has = Math.Min(push.Has, Stands(way, arm.Tip.Z, under));
                        gauged = Time.time + 1.5f;
                        gauges = "Hydraulics: " + string.Join(", ", Enumerable.Range(0, 3).Select(j => $"{Hydraulics.Names[j]} {Math.Min(999, 100 * need / push.Each[j]):F0}%"));
                        if (need > has && met.soil.Cohesion > 100) rockUntil = Time.time + 0.5f;
                        if (need > has && met.soil == SoilForce.WeakRock && met.face == BucketShape.Face.Teeth &&
                            SoilForce.Cut(met.soil, SoilForce.Shave, Machine.BucketWide) <= has)
                        {
                            trench.Scraping = true;
                            cutting = Time.time + 0.4f;
                            load = 1f;
                            strain = $"SCRAPING {met.soil.Name}: needs {need:F0} kN to cut through, has {has:F0}";
                        }
                        else if (need <= has)
                        {
                            cutting = met.face == BucketShape.Face.Back ? 0f : Time.time + 0.4f;
                            load = Mathf.Clamp01((float)(need / has));
                        }
                        // a held cylinder gives only where it is the weakest: else the machine moves first
                        else if (push.Limit >= 0 && !driving[push.Limit] && push.Has <= Stands(way, arm.Tip.Z, under))
                        {
                            cutting = 0f;
                            give = push.Limit;
                            // the way the ground forces a held joint: raising it, or lengthening the bucket cylinder
                            var raises = -Mathf.Sign((float)push.About[give]);
                            giveWay = give == Hydraulics.Boom ? -raises : give == Hydraulics.Stick ? -raises : raises * Mathf.Sign((float)arm.Lever[give]);
                            strain = $"{Hydraulics.Names[give].ToUpperInvariant()} FORCED BACK in {met.soil.Name} {ArmGround.On(met.face)}: needs {need:F0} kN, holds {push.Has:F0}";
                        }
                        else
                        {
                            cutting = 0f;   // ground that will not cut: the planted bucket lifts or drags the machine, or the arm is held
                        }
                    }
                }
            }

            // the house gathers speed as fast as the swing cylinders can turn it; its inertia, t.m2, is assumed
            var inertia = 0.3 + 0.6 * Math.Pow(0.55 * Radius(), 2);
            swingRate = Mathf.MoveTowards(swingRate, (float)(swingLeft * RearLinkage.SwingSpeed * slowed), (float)(Machine.SwingTorque / inertia * Mathf.Rad2Deg) * t);
            var swingStep = swingRate * t;
            if (swingStep != 0f)
            {
                var met = Flank(swing + Mathf.Sign(swingStep) * 3.0);
                if (met.soil != null)
                {
                    var need = SoilForce.Side(met.soil, met.buried) * BucketSide / SoilForce.BucketSide;
                    var has = Machine.SwingTorque / Math.Max(1, Radius());
                    if (need >= has)
                    {
                        strain = $"SWING STALLED on {met.soil.Name}: needs {need:F0} kN, has {has:F0}";
                        swingStep = swingRate = 0f;
                    }
                    else
                    {
                        load = Mathf.Max(load, (float)(need / has));
                        swingStep *= 1f - 0.8f * (float)(need / has);
                        cutting = wholeUntil = Time.time + 0.4f;
                    }
                }
            }

            swing = Clamp(swing + swingStep, -RearLinkage.SwingMost, RearLinkage.SwingMost);
            var rates = Machine.Speeds(boomDown, -stickOut, curl);
            var toBoom = Clamp(boom + rates.boom * t * slowed, RearLinkage.BoomHigh, RearLinkage.BoomLow);
            var toStick = Clamp(stick + rates.stick * t * slowed, RearLinkage.StickOut, RearLinkage.StickIn);
            var toBucket = Clamp(bucket + rates.tilt * t * slowed, RearLinkage.BucketShort, RearLinkage.BucketLong);
            if (give == Hydraulics.Boom) toBoom = Clamp(boom + Machine.Speeds(giveWay, 0, 0).boom * 0.5f * t, RearLinkage.BoomHigh, RearLinkage.BoomLow);
            if (give == Hydraulics.Stick) toStick = Clamp(stick + Machine.Speeds(0, giveWay, 0).stick * 0.5f * t, RearLinkage.StickOut, RearLinkage.StickIn);
            if (give == Hydraulics.Bucket) toBucket = Clamp(bucket + Machine.Speeds(0, 0, giveWay).tilt * 0.5f * t, RearLinkage.BucketShort, RearLinkage.BucketLong);
            if (RearLinkage.TryPose(toBoom, toStick, toBucket, out _))
            {
                boom = toBoom;
                stick = toStick;
                bucket = toBucket;
            }

            var moved = !shown || held != (swing, boom, stick, bucket);
            if (moved) Show();
            Probe();
            // planted, the arm goes only as far ahead of the machine as this; not planted, only so deep
            var stops = Planted
                ? Strayed() > PlantMath.Lead && Strayed() > strayed + 0.0001f
                : (!Cutting || trench.Scraping) && depth > (Time.time < rockUntil ? 0.15 : ExcavatorLinkage.StallDepth) && Deepest(out _, out _) > depth + 0.002f;
            // raising is never refused: the boom going up, or anything that takes the planted point up on the machine
            var lifting = boomDown < 0f || touching >= 0 && touching < probes.Count && probes[touching].y > high + 0.0001f;

            // one frame can be more than the whole lead: take the part of it that fits
            if (moved && stops && !lifting && Planted)
            {
                var to = (boom, stick, bucket);
                for (var part = 0.5; part > 0.1 && stops; part /= 2)
                {
                    boom = held.boom + (to.boom - held.boom) * part;
                    stick = held.stick + (to.stick - held.stick) * part;
                    bucket = held.bucket + (to.bucket - held.bucket) * part;
                    Show();
                    Probe();
                    stops = Strayed() > PlantMath.Lead && Strayed() > strayed + 0.0001f;
                }
            }

            if (moved && stops && !lifting)
            {
                (swing, boom, stick, bucket) = held;
                if (Planted && strain.Length == 0 && levers) strain = "HELD: the machine has not followed the arm";
                Show();
                Probe();
            }

            GiveWay();
            depth = Deepest(out _, out _);
            if (Cutting) Cut();
            trench.Work();
            if (moved) Crush();

            if (strain.Length > 0 && Time.time > strainLogged)
            {
                strainLogged = Time.time + 1f;
                Tbm.Log.Out($"Backhoe strain: {strain}; reach {Radius():F1} m.");
            }
        }

        /// <summary>The bucket's outline as it stands now, kept in the body's space for the physics.</summary>
        private void Probe()
        {
            probes.Clear();
            probed.Clear();
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null || Shape() == null || !RearLinkage.TryPose(boom, stick, bucket, out var pose)) return;
            foreach (var s in shape)
            {
                for (var k = -1; k <= 1; k++)
                {
                    probes.Add(body.InverseTransformPoint(World(pose, swing, s.At, k * halfWide * 0.9f)));
                    probed.Add(s);
                }
            }
        }

        private float Deepest(out int which, out Vector3 at)
        {
            which = -1;
            at = default;
            var deepest = -0.05f;
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null) return deepest;
            for (var i = 0; i < probes.Count; i++)
            {
                var point = body.TransformPoint(probes[i]);
                var sunk = ArmGround.Sunk(point, vehicle, body);
                if (sunk <= deepest) continue;
                (deepest, which, at) = (sunk, i, point);
            }

            return deepest;
        }

        private float Strayed()
        {
            var body = driven != null ? driven.PhysicsTransform : null;
            if (body == null || touching < 0 || touching >= probes.Count) return 0f;
            var off = body.TransformPoint(probes[touching]) - anchor;
            off.y = Mathf.Min(0f, off.y);
            return off.magnitude;
        }

        private float Down()
        {
            var body = driven != null ? driven.PhysicsTransform : null;
            return body == null || touching < 0 || touching >= probes.Count ? 0f : anchor.y - body.TransformPoint(probes[touching]).y;
        }

        /// <summary>A machine its cylinders cannot hold comes down, and it is the arm that folds: the boom is forced up.</summary>
        private void GiveWay()
        {
            for (var n = 0; n < 12 && Down() > PlantMath.Sag; n++)
            {
                var up = Clamp(boom - 0.5, RearLinkage.BoomHigh, RearLinkage.BoomLow);
                if (up == boom || !RearLinkage.TryPose(up, stick, bucket, out _)) return;
                var held = boom;
                var down = Down();
                boom = up;
                Show();
                Probe();
                if (Down() < down)
                {
                    gave += (float)(held - up);
                    continue;
                }

                boom = held;
                Show();
                Probe();
                return;
            }
        }

        private void Unplant() => touching = -1;

        /// <summary>
        /// The planted bucket holds the ground (PlantMath): the body goes where the linkage puts it, so far as the cylinders and the
        /// ground's grip allow. The tyres and pads carry the weight themselves; they are given to the solver as what the body stands on.
        /// </summary>
        private void BearBucket(Rigidbody body)
        {
            var sunk = Deepest(out var which, out var at);
            if (sunk > 0.02f) inGround = Time.time + 1.5f;
            if (Cutting) { Unplant(); cutSteps++; return; }   // cut ground holds nothing up
            var frame = body.transform;
            if (touching >= 0)
            {
                var was = touching < probes.Count ? ArmGround.Sunk(frame.TransformPoint(probes[touching]), vehicle, frame) : -1f;
                // lifted clear, carried off, or another part has gone well further in
                if (was < -0.05f || touching >= probes.Count || Vector3.Distance(frame.TransformPoint(probes[touching]), anchor) > 1.5f ||
                    which >= 0 && which != touching && sunk > was + 0.2f) Unplant();
            }

            if (touching < 0)
            {
                if (which < 0 || sunk <= 0.02f) return;
                touching = which;
                anchor = at + Vector3.up * (sunk - Mathf.Min(sunk, 0.05f));
            }

            var touch = probed[touching];
            if (!RearArm.TryArm(boom, stick, bucket, touch.At, out var arm)) return;
            var dt = Time.fixedDeltaTime;
            var point = frame.TransformPoint(probes[touching]);
            var in_ = Mathf.Max(0f, ArmGround.Sunk(point, vehicle, frame));
            var wanted = Vector3.ClampMagnitude((anchor - point) * 8f, 2f);
            var newtons = body.mass * Physics.gravity.magnitude / (float)Machine.Weight;   // the game's newtons to one of the real machine's kN
            var soil = DiggerTrench.Under(point + global::Origin.position);
            var face = touch.Face;
            var hooked = face == BucketShape.Face.Teeth && soil.Cohesion >= 1000;
            var bite = face == BucketShape.Face.Teeth && !hooked ? SoilForce.Cut(soil, Mathf.Clamp(in_, 0.1f, 0.5f), Machine.BucketWide) : 0;
            var outward = vehicle.TransformDirection(Quaternion.AngleAxis(-(float)swing, Vector3.up) * Vector3.back);
            var limits = PlantMath.Limits(Machine.Joints(arm, Time.time < workingUntil ? working : new bool[3]), ArmGround.Of(outward), ArmGround.Of(vehicle.up),
                Machine.SwingTorque / Math.Max(1, Radius()), Math.Tan((soil.Wall + (hooked ? 45 : 0)) * Math.PI / 180), bite, newtons, dt);
            if (face == BucketShape.Face.Back) limits.Add(new PlantMath.Limit { Of = new PlantMath.V(0, 1, 0), Most = SoilForce.Bearing(soil, in_, Machine.BucketWide, 0.3) * newtons * dt, Name = "ground" });

            // what it stands on: their grip is theirs (the wheels' own, and the pads' and front bucket's holds), so none of it is ours
            var feet = new List<PlantMath.Foot>();
            foreach (var wheel in frame.GetComponentsInChildren<WheelCollider>())
            {
                if (wheel.GetGroundHit(out var hit)) feet.Add(new PlantMath.Foot { Arm = ArmGround.Of(hit.point - body.worldCenterOfMass) });
            }

            foreach (var support in new[] { leftPad, rightPad, frontBucket })
            {
                if (support != null && support.Bearing) feet.Add(new PlantMath.Foot { Arm = ArmGround.Of(support.Point - body.worldCenterOfMass) });
            }

            var state = new PlantMath.Body { Mass = body.mass, Inverse = ArmGround.Inverse(body), Velocity = ArmGround.Of(body.velocity + Physics.gravity * dt), Spin = ArmGround.Of(body.angularVelocity) };
            var solved = PlantMath.Solve(ref state, ArmGround.Of(point - body.worldCenterOfMass), ArmGround.Of(wanted), limits, feet, 0, 2.9);
            var impulse = ArmGround.Unity(solved.Impulse);
            var x = (double)(anchor.x - point.x);
            var z = (double)(anchor.z - point.z);
            PlantMath.Trail(ref x, ref z);
            anchor.x = point.x + (float)x;
            anchor.z = point.z + (float)z;
            body.WakeUp();
            body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            bucketPush = impulse;

            if (Time.time <= borne) return;
            borne = Time.time + 1f;
            var levers = "";
            for (var j = 0; j < 3; j++) if (Time.time < workingUntil && working[j]) levers += " " + Hydraulics.Names[j];
            Tbm.Log.Out($"Backhoe planted {ArmGround.On(face)} at {Radius():F1} m, working{(levers.Length > 0 ? levers : " nothing")}: {in_:F2} m in, up {impulse.y / dt / newtons:F0} kN, going {new Vector2(body.velocity.x, body.velocity.z).magnitude:F2} m/s" +
                $", along {Math.Sqrt(impulse.x * impulse.x + impulse.z * impulse.z) / dt / newtons:F0} kN, stands on {feet.Count}, off {Strayed():F2} m" +
                $"{(solved.Slid ? ", dragging" : "")}{(solved.Stalled != null ? ", " + solved.Stalled + " at its limit" : "")}{(gave > 0f ? $", boom gave {gave:F0} deg" : "")}; nose up {Mathf.DeltaAngle(vehicle.eulerAngles.x, 0f):F1}.");
            gave = 0f;
        }

        /// <summary>Tells the trench where the bucket is. It digs only behind its teeth, except where its flank sweeps.</summary>
        private void Cut()
        {
            if (Shape() == null || !RearLinkage.TryPose(boom, stick, bucket, out var pose)) return;
            // five across, so no column is missed under the bucket
            var across = new[] { -0.9f, -0.45f, 0f, 0.45f, 0.9f };
            if (shape.Any(s => s.Face == BucketShape.Face.Teeth && across.Any(k => DiggerTrench.Buried(World(pose, swing, s.At, k * halfWide) + global::Origin.position, out _) > 0.01f)))
                bitUntil = Time.time + 0.3f;
            var bitten = Time.time < bitUntil;
            foreach (var s in shape)
            {
                if (!(bitten && s.Face != BucketShape.Face.Back) && Time.time >= wholeUntil) continue;
                foreach (var k in across) trench.Touch(World(pose, swing, s.At, k * halfWide) + global::Origin.position);
            }
        }

        /// <summary>Plants give way to the bucket.</summary>
        private void Crush()
        {
            if (Time.time < crushed || driven == null || driven.PhysicsTransform == null) return;
            crushed = Time.time + 0.1f;
            var id = GameManager.Instance.World.GetPrimaryPlayerId();
            foreach (var probe in probes) DiggerCrush.At(driven.PhysicsTransform.TransformPoint(probe) + global::Origin.position, id);
        }
    }
}
