using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE (not the real feature): driving the construction site's machines. One of these per vehicle: hides the vehicle's body and hangs a
    /// vanilla block's model on it, so the 4x4's physics, controls and seats do the driving. Our own vehicles (see <see cref="Own"/>) are
    /// dressed as they appear; <c>tbm digger backhoe</c> and the like dress any other vehicle until it unloads.
    /// </summary>
    internal sealed class DiggerSpike
    {
        /// <summary>What one machine needs: all from the vehicle's origin (right, up, forward), found in the cab eye view.</summary>
        private sealed class Machine
        {
            public Machine Copy() => (Machine)MemberwiseClone();

            public string Block;
            public Vector3 Seat, HandL, HandR;
            public float HandTurn;         // how far round the wheel from 9 and 3 o'clock the hands rest, downward
            public Vector3 Stack;          // the exhaust stack's mouth
            public Vector3 Engine;         // where damage smoke and fire come from
            public float ModelUp;          // raises the model so it stands on the ground
            public float HalfTrack, FrontAxle, RearAxle, Travel, Spring, Damper, CentreUp;
            public float? Axle;            // how high the collision wheels hang, where the truck's height leaves the tyres sunk
            public bool RearSteer;         // turns by its back wheels, as a forklift does
            public float? Nose;            // nothing of the truck's body collides ahead of here
            public float Speed, Back, Turbo;
            public Vector3[] Wheels;       // a point inside each tyre, where the model has wheels to spin
            public Bounds? Swivel;         // the seat's pieces, where the model has it facing the wrong way
            public float SwivelAxis;       // how far forward its pedestal stands
            public Bounds? Helm;           // the steering wheel's pieces, where the model has one
            public Vector3 HelmCentre, HelmColumn;   // its centre, and the column it turns on, pointing at the driver
            public bool Loader;            // the model has a front loader to move
            public Vector3 LeverFoot, LeverWrist;   // the loader joystick's foot, and the right wrist from it
            public bool Rear;              // the model has a rear arm and stabilisers to work
            public bool Cab;               // the farm and army trucks' doors, wipers and pedals
            public bool Canvas;            // a canvas cover over the bed, and the bed's sides kept: no flatbed
            public bool Excavator, Claw;   // a house that swings, with an arm on it, over tracks; with a grapple for a bucket
            public float Yaw = 90f;        // turns the model to lie along the vehicle: the diggers' models lie across it as built
            public Vector3 Offset;         // and moves it sideways or along (ModelUp raises it)
            public bool RearPipe;          // the exhaust blows backward, as the truck's does, not up a stack
            public Vector2 Camera = new Vector2(13f, 16f);   // the truck's 5.5 to 7 m is inside a digger
            public Bounds? Forks;          // the fork carriage's piece
            public Bounds? Brake, Gas;     // pedals that go down with the throttle, on a machine without a cab
            public bool Farm;              // the farm tractor's axle, drive shaft, engine, seat, levers and hood
            public bool Bus;               // the school bus's door, stop arm, lamps, windows, wipers, hatches, hood and flaps
        }

        private static readonly Machine Excavator = Tracked("excavatorWhite", false);
        private static readonly Machine ClawExcavator = Tracked("excavatorClawWhite", true);

        /// <summary>The two excavators differ only in what hangs from the arm.</summary>
        private static Machine Tracked(string block, bool claw) => new Machine
        {
            Block = block,
            Excavator = true,
            Claw = claw,
            ModelUp = 0.5f,
            Seat = new Vector3(-1.32f, 2.1f, 1.35f), HandL = new Vector3(-1.64f, 3.11f, 1.6f), HandR = new Vector3(-1f, 3.11f, 1.6f),
            Stack = new Vector3(0.75f, 4.3f, -1.2f), Engine = new Vector3(0.5f, 3.1f, -2f),
            HalfTrack = 1.9f, FrontAxle = 2.8f, RearAxle = -2.4f, Travel = 0.25f, Spring = 45000f, Damper = 6000f, CentreUp = -0.2f,
            Speed = (float)ExcavatorLinkage.TravelSpeed, Back = (float)ExcavatorLinkage.TravelSpeed, Turbo = (float)ExcavatorLinkage.TravelSpeed,
            Camera = new Vector2(15f, 19f),
        };

        private static readonly Machine Backhoe = new Machine
        {
            Block = "backhoeWhite",
            ModelUp = 0.6f,
            // the wrists, at 8 and 4 o'clock on the steering wheel and just short of it: the fingers reach the rest
            Seat = new Vector3(0f, 0.4f, -0.5f), HandL = new Vector3(-0.175f, 1.73f, -0.29f), HandR = new Vector3(0.175f, 1.73f, -0.29f), HandTurn = 30f,
            Stack = new Vector3(0.4f, 2.6f, 0.45f), Engine = new Vector3(0f, 2.1f, 1.5f),
            HalfTrack = 1.2f, FrontAxle = 1.6f, RearAxle = -1.3f, Travel = 0.3f, Spring = 30000f, Damper = 4000f, CentreUp = -0.1f,
            // the Deere 310L's: third gear 20.4 km/h, fourth 37.1, and 12.5 backing
            Speed = (float)(20.4 / 3.6), Back = (float)(12.5 / 3.6), Turbo = (float)(37.1 / 3.6),
            Wheels = new[] { new Vector3(-1.1f, 0.65f, -0.77f), new Vector3(1.1f, 0.65f, -0.77f), new Vector3(-0.74f, 0.52f, 1.17f), new Vector3(0.74f, 0.52f, 1.17f) },
            // pedestal, cushion, back and headrest (not the steering wheel), turned from the digging position to the driving one
            Swivel = new Bounds(new Vector3(0f, 1.5f, -0.69f), new Vector3(0.5f, 1f, 0.62f)), SwivelAxis = -0.755f,
            // the ring and its two spokes, tipped back about 30 degrees (measured from the model's pieces)
            Helm = new Bounds(new Vector3(0f, 1.735f, -0.165f), new Vector3(0.4f, 0.23f, 0.37f)),
            HelmCentre = new Vector3(0f, 1.725f, -0.17f), HelmColumn = new Vector3(0f, 0.862f, -0.507f),
            // beside the seat on the right, within the right arm's reach
            Loader = true, Rear = true, LeverFoot = new Vector3(0.33f, 1.38f, -0.33f), LeverWrist = new Vector3(0.04f, 0.28f, -0.07f),
        };

        // where the forklift's and the farm truck's models go: their numbers below are the model's own, moved by these
        private static readonly Vector3 ForkAt = new Vector3(0f, 0.5f, 1.44f), TruckAt = new Vector3(0f, 0.09f, -0.7f);

        private static readonly Machine Forklift = new Machine
        {
            Block = "forkliftWhite",
            Yaw = 0f, Offset = new Vector3(0f, 0f, ForkAt.z), ModelUp = ForkAt.y,
            Seat = ForkAt + new Vector3(-0.12f, 0f, -1.46f), HandL = ForkAt + new Vector3(-0.27f, 1.2f, -1.15f), HandR = ForkAt + new Vector3(0.02f, 1.2f, -1.15f), HandTurn = 30f,
            Stack = ForkAt + new Vector3(0.3f, 0.35f, -2.5f), Engine = ForkAt + new Vector3(0f, 1f, -2f), RearPipe = true,
            // next to no give, as a forklift has none; the weight at axle height (below ground it swung like a pendulum)
            HalfTrack = 0.62f, FrontAxle = 0.73f, RearAxle = -0.74f, Travel = 0.06f, Spring = 120000f, Damper = 12000f, CentreUp = 0.3f,
            Axle = 0.66f, RearSteer = true,   // the 4x4's 0.63 m tyre and half the travel: the model's tyres on the ground
            Speed = 5f, Back = 4f, Turbo = 6f, Camera = new Vector2(7f, 9f),
            // low in each tyre, under the body's own outline
            Wheels = new[] { ForkAt + new Vector3(-0.48f, 0.05f, -0.705f), ForkAt + new Vector3(0.48f, 0.05f, -0.705f), ForkAt + new Vector3(-0.49f, 0.05f, -2.18f), ForkAt + new Vector3(0.49f, 0.05f, -2.18f) },
            Helm = new Bounds(ForkAt + new Vector3(-0.125f, 1.22f, -1.1f), new Vector3(0.34f, 0.33f, 0.33f)),
            HelmCentre = ForkAt + new Vector3(-0.125f, 1.22f, -1.1f), HelmColumn = new Vector3(0f, 0.71f, -0.71f),
            Forks = new Bounds(ForkAt + new Vector3(0f, 0.55f, 0.32f), new Vector3(1.34f, 1.14f, 1.12f)),
            Nose = 1.35f,   // the body ends at the carriage, so the tines can go into things
        };

        private static readonly Machine FarmTruck = new Machine
        {
            Block = "cntFarmTruckClosed",
            Yaw = 0f, Offset = new Vector3(0f, 0f, TruckAt.z), ModelUp = TruckAt.y,
            Seat = TruckAt + new Vector3(-0.3f, 0.3f, 1.08f), HandL = TruckAt + new Vector3(-0.465f, 1.568f, 1.342f), HandR = TruckAt + new Vector3(-0.135f, 1.568f, 1.342f),
            Stack = TruckAt + new Vector3(0.75f, 2.35f, 1.86f), Engine = TruckAt + new Vector3(0f, 1.6f, 2.3f),
            HalfTrack = 0.95f, FrontAxle = 1.72f, RearAxle = -1.73f, Travel = 0.3f, Spring = 30000f, Damper = 4000f, CentreUp = -0.1f,
            Speed = 10f, Back = 6f, Turbo = 14f, Camera = new Vector2(10f, 13f),
            // two front tyres and a tandem of doubled ones behind; each point low in its tyre, clear of the rim
            Wheels = new[]
            {
                TruckAt + new Vector3(-0.77f, 0.08f, 2.445f), TruckAt + new Vector3(0.77f, 0.08f, 2.445f),
                TruckAt + new Vector3(-0.62f, 0.08f, -0.475f), TruckAt + new Vector3(0.62f, 0.08f, -0.475f), TruckAt + new Vector3(-0.94f, 0.08f, -0.475f), TruckAt + new Vector3(0.94f, 0.08f, -0.475f),
                TruckAt + new Vector3(-0.62f, 0.08f, -1.56f), TruckAt + new Vector3(0.62f, 0.08f, -1.56f), TruckAt + new Vector3(-0.94f, 0.08f, -1.56f), TruckAt + new Vector3(0.94f, 0.08f, -1.56f),
            },
            Helm = new Bounds(TruckAt + new Vector3(-0.3f, 1.488f, 1.48f), new Vector3(0.44f, 0.424f, 0.42f)),
            HelmCentre = TruckAt + new Vector3(-0.3f, 1.575f, 1.457f), HelmColumn = new Vector3(0f, 0.79f, -0.61f),
            Cab = true, HandTurn = 30f,
        };

        /// <summary>The army truck has the farm truck's chassis and cab, piece for piece, with side boards and a canvas cover on the bed.</summary>
        private static readonly Machine ArmyTruck = Covered(FarmTruck);

        private static Machine Covered(Machine truck)
        {
            var it = truck.Copy();
            it.Block = "cntArmyTruckClosed";
            it.Canvas = true;
            return it;
        }

        private static readonly Vector3 TractorAt = new Vector3(0f, 0.51f, 0f);

        /// <summary>The farm tractor: open seat, small front wheels that steer, big back ones that drive. The figures are the model's own.</summary>
        private static readonly Machine Tractor = new Machine
        {
            Block = "tractorWhite",
            Farm = true,
            Yaw = 0f, ModelUp = TractorAt.y,
            // the wrists just short of the rim, below 9 and 3 o'clock
            Seat = TractorAt + new Vector3(0f, -0.11f, -0.72f), HandL = TractorAt + new Vector3(-0.155f, 1.16f, -0.47f), HandR = TractorAt + new Vector3(0.145f, 1.16f, -0.47f), HandTurn = 30f,
            Stack = TractorAt + new Vector3(0.47f, 1.85f, 0.48f), Engine = TractorAt + new Vector3(0f, 0.64f, 0.5f),
            HalfTrack = 0.82f, FrontAxle = 1.47f, RearAxle = -1.27f, Travel = 0.2f, Spring = 45000f, Damper = 5000f, CentreUp = -0.1f,
            // a small farm tractor's road speed is about 30 km/h
            Speed = 6f, Back = 3f, Turbo = 8.3f, Camera = new Vector2(8f, 10f),
            // low in each tyre, under the body's own outline
            Wheels = new[] { TractorAt + new Vector3(-0.82f, -0.3f, 1.47f), TractorAt + new Vector3(0.82f, -0.3f, 1.47f), TractorAt + new Vector3(-0.77f, -0.3f, -1.27f), TractorAt + new Vector3(0.77f, -0.3f, -1.27f) },
            // the ring and its column, tipped 13 degrees toward the driver
            Helm = new Bounds(TractorAt + new Vector3(-0.005f, 1.158f, -0.24f), new Vector3(0.36f, 0.35f, 0.39f)),
            HelmCentre = TractorAt + new Vector3(-0.005f, 1.158f, -0.368f), HelmColumn = new Vector3(0f, 0.233f, -0.973f),
            Brake = new Bounds(TractorAt + new Vector3(-0.152f, 0.668f, 0.019f), new Vector3(0.08f, 0.23f, 0.2f)),
            Gas = new Bounds(TractorAt + new Vector3(0.15f, 0.671f, 0.033f), new Vector3(0.17f, 0.23f, 0.17f)),
        };

        private static readonly Vector3 BusAt = new Vector3(0.5f, 0.5f, 0f);

        /// <summary>The long school bus: 11 m, the model's own numbers moved to stand on the centre line.</summary>
        private static readonly Machine SchoolBus = new Machine
        {
            Block = "cntBusSchool",
            Bus = true,
            Yaw = 0f, Offset = new Vector3(BusAt.x, 0f, 0f), ModelUp = BusAt.y,
            Seat = BusAt + new Vector3(-1.21f, 0.1f, 2.25f), HandL = BusAt + new Vector3(-1.36f, 1.33f, 2.58f), HandR = BusAt + new Vector3(-1.06f, 1.33f, 2.58f), HandTurn = 30f,
            Stack = BusAt + new Vector3(-1.23f, 0.06f, -5.9f), Engine = BusAt + new Vector3(-0.5f, 0.8f, 4f), RearPipe = true,
            HalfTrack = 1.22f, FrontAxle = 3.82f, RearAxle = -3.82f, Travel = 0.3f, Spring = BusStability.Spring, Damper = BusStability.Damper, CentreUp = BusStability.CentreUp,
            Speed = BusStability.Top, Back = BusStability.Reverse, Turbo = BusStability.Top, Camera = new Vector2(14f, 18f),
            Wheels = new[]
            {
                BusAt + new Vector3(-1.72f, -0.3f, 3.82f), BusAt + new Vector3(0.72f, -0.3f, 3.82f),
                BusAt + new Vector3(-1.72f, -0.3f, -3.82f), BusAt + new Vector3(0.72f, -0.3f, -3.82f),
            },
            // the steering wheel is a flat card
            Helm = new Bounds(BusAt + new Vector3(-1.21f, 1.37f, 2.68f), new Vector3(0.64f, 0.46f, 0.5f)),
            HelmCentre = BusAt + new Vector3(-1.21f, 1.37f, 2.68f), HelmColumn = new Vector3(0f, 0.74f, -0.67f),
            Brake = new Bounds(BusAt + new Vector3(-1.195f, 0.825f, 2.89f), new Vector3(0.24f, 0.34f, 0.36f)),
            Gas = new Bounds(BusAt + new Vector3(-1.02f, 0.825f, 2.89f), new Vector3(0.17f, 0.34f, 0.36f)),
        };

        /// <summary>Our own vehicles (entity class names), which wear their machine as they appear.</summary>
        private static readonly Dictionary<string, Machine> Own = new Dictionary<string, Machine>
        {
            { "vehicleTbmForklift", Forklift }, { "vehicleTbmFarmTruck", FarmTruck }, { "vehicleTbmArmyTruck", ArmyTruck }, { "vehicleTbmTractor", Tractor }, { "vehicleTbmSchoolBus", SchoolBus }, { "vehicleTbmBackhoe", Backhoe }, { "vehicleTbmExcavator", Excavator }, { "vehicleTbmClawExcavator", ClawExcavator },
        };

        private static readonly Dictionary<EntityVehicle, DiggerSpike> worn = new Dictionary<EntityVehicle, DiggerSpike>();

        /// <summary>The one whose operator has turned to its rear arm, if any.</summary>
        internal static DiggerSpike Digger;

        private EntityVehicle target;
        private Transform model;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly List<System.Action> restore = new List<System.Action>();   // puts the truck back
        private Transform handL, handR, rim, smoke;   // rim: turns with the steering wheel, holding the hands
        private Transform worked;           // the right hand, where it has a joystick to go to
        private DiggerLoader loader;
        private DiggerForks forks;
        private DiggerTruck truck;
        private DiggerTractor tractor;
        private DiggerBus bus;
        private DiggerArm arm;
        private Vector3 driving, digging;   // the two places of the seat
        internal Vector3? Seat;   // where the driver sits, from the vehicle's origin; null: the truck's own seat

        private static Material ghost;

        /// <summary>
        /// The placing preview is built from the item's mesh, which is the 4x4: hide that and hang our machine's shape on it, turned and placed
        /// as on the vehicle, standing on the ground. The block models' paint takes no tint, so a plain material that the game can turn green or red.
        /// </summary>
        internal static void Preview(ItemActionSpawnVehicle.ItemActionDataSpawnVehicle data)
        {
            var root = data.VehiclePreviewT;
            var item = data.invData.item?.Name;
            if (root == null || item == null || !item.EndsWith("Placeable") || !Own.TryGetValue(item.Substring(0, item.Length - "Placeable".Length), out var machine)) return;

            var block = Block.GetBlockByName(machine.Block);
            var prefab = block != null ? DataLoader.LoadAsset<Transform>(block.Properties.GetString("Model")) : null;
            var shader = Shader.Find("Standard");
            if (prefab == null || shader == null) return;
            if (ghost == null) ghost = new Material(shader);

            foreach (var own in root.GetComponentsInChildren<Renderer>(true))
            {
                own.enabled = false;
            }

            var shape = Object.Instantiate(prefab);
            foreach (var c in shape.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            Utils.SetLayerRecursively(shape.gameObject, root.gameObject.layer);
            shape.SetParent(root, false);
            shape.localPosition = machine.Offset;
            shape.localRotation = Quaternion.Euler(0f, machine.Yaw, 0f);
            var lowest = float.MaxValue;
            foreach (var filter in shape.GetComponentsInChildren<MeshFilter>(true))
            {
                var box = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    lowest = Mathf.Min(lowest, root.InverseTransformPoint(filter.transform.TransformPoint(corner)).y);
                }
            }

            if (lowest < float.MaxValue) shape.localPosition += Vector3.down * lowest;
            var renderers = shape.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                var plain = new Material[r.sharedMaterials.Length];
                for (var i = 0; i < plain.Length; i++) plain[i] = ghost;
                r.sharedMaterials = plain;
                r.material.color = data.ValidPosition ? new Color(0.25f, 2f, 0.25f) : new Color(2f, 0.25f, 0.25f);
            }

            shape.gameObject.AddComponent<DiggerGhost>();

            data.PreviewRenderers = renderers;   // what the game recolours from here on
        }

        private DiggerSpike(EntityVehicle vehicle)
        {
            target = vehicle;
        }

        internal EntityVehicle Vehicle => target;

        internal DiggerForks Forks => forks;

        internal DiggerTruck Truck => truck;

        /// <summary>The farm trucks about, whose beds a forklift can load.</summary>
        internal static IEnumerable<DiggerTruck> Trucks => worn.Values.Select(w => w.truck).Where(t => t != null);

        private DiggerHitch hitch;

        /// <summary>The farm tractor's weight, drive and chain; null on every other machine.</summary>
        internal DiggerHitch Hitch => hitch;

        private DiggerCoach coach;

        /// <summary>The school bus's weight, drive and steering; null on every other machine.</summary>
        internal DiggerCoach Coach => coach;

        private bool rearSteer;

        internal bool RearSteer => rearSteer;

        /// <summary>The operator has turned about to work an arm behind them.</summary>
        internal DiggerArm Arm => arm;
        internal DiggerLoader Loader => loader;

        internal bool SeatTurned => Digger == this && arm != null && arm.TurnsSeat;

        internal static DiggerSpike Of(EntityVehicle v)
        {
            return v != null && worn.TryGetValue(v, out var it) ? it : null;
        }

        /// <summary>The dressed vehicle the player sits in, else the nearest one within 12 m.</summary>
        private static DiggerSpike Near(EntityPlayerLocal player)
        {
            var sat = Of(player.AttachedToEntity as EntityVehicle);
            if (sat != null) return sat;
            var best = 12f;
            foreach (var it in worn.Values)
            {
                var away = Vector3.Distance(it.target.position, player.position);
                if (away < best)
                {
                    best = away;
                    sat = it;
                }
            }

            return sat;
        }

        /// <summary>A vehicle has appeared: if it is one of ours, it puts its machine on.</summary>
        internal static void Appeared(EntityVehicle vehicle)
        {
            if (GameManager.IsDedicatedServer || !Own.TryGetValue(EntityClass.list[vehicle.entityClass].entityClassName, out var machine)) return;
            try
            {
                Tbm.Log.Out(new DiggerSpike(vehicle).Dress(GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal, machine));
            }
            catch (System.Exception e)
            {
                Tbm.Log.Out($"Digger spike: {vehicle.EntityName} could not be dressed: {e}");
            }
        }

        internal static string Command(List<string> p)
        {
            var sub = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null)
            {
                return "Run this in the game, as a player.";
            }

            switch (sub)
            {
                case "excavator": return Wear(player, Excavator);
                case "claw": return Wear(player, ClawExcavator);
                case "backhoe": return Wear(player, Backhoe);
                case "forklift": return Wear(player, Forklift);
                case "farmtruck": return Wear(player, FarmTruck);
                case "armytruck": return Wear(player, ArmyTruck);
                case "tractor": return Wear(player, Tractor);
                case "bus": return Wear(player, SchoolBus);
                case "off": OffAll(); return "The vehicles are themselves again.";
                default: return (Near(player) ?? new DiggerSpike(null)).Do(player, sub, p);
            }
        }

        private string Do(EntityPlayerLocal player, string sub, List<string> p)
        {
            switch (sub)
            {
                case "sit":
                    if (target == null) return "Put a model on a vehicle first.";
                    player.StartAttachToEntity(target, 0);
                    return "Seated.";
                case "parts": return Parts();
                case "pieces":
                    if (p.Count > 2) return Look(p[2]);
                    return model == null ? "Put a model on a vehicle first, or name a block." : Pieces(model, target.transform);
                case "turn":
                    var box = new float[7];
                    for (var i = 0; i < 7; i++)
                    {
                        if (p.Count != 9 || !Num(p[i + 2], out box[i])) return "tbm digger turn <x y z> <x y z> <axis forward>";
                    }

                    if (target == null) return "Put a model on a vehicle first.";
                    var limit = new Bounds();
                    limit.SetMinMax(new Vector3(box[0], box[1], box[2]), new Vector3(box[3], box[4], box[5]));
                    return DiggerWheels.Turn(model, target.transform, limit, box[6]);
                case "physics": return Physics();
                case "load": return forks == null ? "This model has no forks." : forks.Load;
                case "lineup":
                    float ahead = 3f;
                    if (p.Count > 2 && p[2] == "bed")
                    {
                        float row = -1.3f;
                        if (p.Count < 4 || p.Count > 5 || (p[3] != "left" && p[3] != "right" && p[3] != "rear") || (p.Count > 4 && !Num(p[4], out row)))
                            return "tbm digger lineup bed left|right|rear [metres forward or back on the bed]";
                        return AtBed(p[3], row);
                    }

                    if (p.Count > 2 && !Num(p[2], out ahead)) return "tbm digger lineup [metres to the pallet's middle] | bed left|right|rear [row]";
                    return LineUp(ahead);
                case "park":
                    float px, pz, heading;
                    if (target == null) return "Put a model on a vehicle first.";
                    if (p.Count != 5 || !Num(p[2], out px) || !Num(p[3], out pz) || !Num(p[4], out heading)) return "tbm digger park <east> <north> <heading>";
                    Stand(new Vector3(px, GameManager.Instance.World.GetHeight(Mathf.FloorToInt(px), Mathf.FloorToInt(pz)) + 1.5f, pz), heading);
                    return "Parked.";
                case "pallet": return Pallet(p.Count > 2 ? p[2] : "palletBagConcreteBaseFull");
                case "tilt":
                    float seconds;
                    if (target == null) return "Put a model on a vehicle first.";
                    if (p.Count != 3 || !Num(p[2], out seconds) || seconds <= 0f) return "tbm digger tilt <seconds>";
                    DiggerTilt.Watch(target, seconds);
                    return "Watching the body for " + seconds + " s; the figures go to the log.";
                case "centre":
                    float centreUp;
                    if (target == null) return "Put a model on a vehicle first.";
                    if (p.Count != 3 || !Num(p[2], out centreUp)) return "tbm digger centre <up>";
                    var rigid = target.PhysicsTransform.GetComponent<Rigidbody>();
                    rigid.centerOfMass = new Vector3(rigid.centerOfMass.x, centreUp, rigid.centerOfMass.z);
                    return "Centre of mass moved.";
                case "chain":
                    if (hitch == null) return "Only the farm tractor takes a chain.";
                    var where = p.Count > 2 ? p[2].ToLowerInvariant() : "";
                    if (where == "low" || where == "high") return hitch.Chain(where == "high");
                    return where == "off" ? hitch.Unchain() : "tbm digger chain low|high|off";
                case "right":
                    return hitch == null && coach == null ? "Only the farm tractor and the school bus, for now." : DiggerHitch.StandUp(target, hitch);
                case "pattern":
                    var which = p.Count > 2 ? p[2].ToLowerInvariant() : "";
                    if (which == "iso" || which == "backhoe") RearControls.Iso = which == "iso";
                    else if (p.Count > 2) return "tbm digger pattern backhoe|iso";
                    return "Rear arm controls: " + (RearControls.Iso ? "excavator (ISO) pattern." : "backhoe (SAE) pattern.");
                case "mouse":
                    float travel;
                    if (p.Count == 3 && Num(p[2], out travel) && travel > 0f) RearControls.MouseTravel = travel;
                    else if (p.Count > 2) return "tbm digger mouse <travel for a full lever>";
                    return "Mouse travel for a full lever: " + RearControls.MouseTravel;
                case "loader":
                    float up, length;
                    if (p.Count != 4 || !Num(p[2], out up) || !Num(p[3], out length)) return "tbm digger loader <arm degrees> <bucket cylinder metres>";
                    return loader == null ? "This model has no loader." : loader.Set(up, length);
                case "dig":
                    if (arm == null || player.AttachedToEntity != target) return "Sit in a machine with an arm first.";
                    if (!arm.TurnsSeat) return "An excavator's levers are always live.";
                    Dig(Digger != this);
                    return Digger == this ? "Working the arm." : "Driving.";
                case "arm":
                    var excavator = arm as DiggerExcavator;
                    if (p.Count == 2) return excavator == null ? "This model has no excavator arm." : excavator.Where();
                    var q = new float[6];
                    for (var i = 0; i < 6; i++)
                    {
                        if (p.Count > i + 2 ? !Num(p[i + 2], out q[i]) : i < 4) return "tbm digger arm <swing> <boom> <stick> <bucket cylinder metres> [claw turn] [jaws]";
                    }

                    return excavator == null ? "This model has no excavator arm." : excavator.Set(q[0], q[1], q[2], q[3], q[4], q[5]);
                case "rear":
                    var rear = arm as DiggerRear;
                    if (p.Count == 2) return rear == null ? "This model has no rear arm." : rear.Where();
                    var r = new float[5];
                    for (var i = 0; i < 5; i++)
                    {
                        if (p.Count != 7 || !Num(p[i + 2], out r[i])) return "tbm digger rear <swing> <boom> <stick> <bucket cylinder metres> <stabilisers degrees>";
                    }

                    return rear == null ? "This model has no rear arm." : rear.Set(r[0], r[1], r[2], r[3], r[4]);
                case "palm":
                    var h = new float[6];
                    for (var i = 0; i < 6; i++)
                    {
                        if (p.Count != 9 || !Num(p[i + 3], out h[i])) return "tbm digger palm l|r <x y z from the knob> <rx ry rz>";
                    }

                    var levers = arm as DiggerRear;
                    if (levers == null) return "This model has no rear levers.";
                    levers.Grip(p[2].ToLowerInvariant() == "l" ? 0 : 1, new Vector3(h[0], h[1], h[2]), new Vector3(h[3], h[4], h[5]));
                    return "Palm moved.";
                case "doors":
                    if (bus != null && p.Count == 3 && p[2] == "warn") return bus.Warn();
                    if (p.Count != 3 || (p[2] != "open" && p[2] != "shut")) return "tbm digger doors open|shut|warn";
                    if (bus != null) return bus.Doors(p[2] == "open");
                    return truck == null ? "This model has no doors." : truck.Doors(p[2] == "open");
                case "wipers":
                    if (p.Count != 3 || (p[2] != "on" && p[2] != "off" && p[2] != "rain")) return "tbm digger wipers on|off|rain";
                    if (bus != null)
                    {
                        bus.Wipers = p[2] == "rain" ? (bool?)null : p[2] == "on";
                        return "Wipers: " + p[2] + ".";
                    }

                    if (truck == null) return "This model has no wipers.";
                    truck.Wipers = p[2] == "rain" ? (bool?)null : p[2] == "on";
                    return "Wipers: " + p[2] + ".";
                case "hood":
                    if (p.Count != 3 || (p[2] != "open" && p[2] != "shut")) return "tbm digger hood open|shut";
                    if (bus != null)
                    {
                        bus.HoodOpen = p[2] == "open";
                        return bus.HoodOpen ? "Hood tilted forward." : "Hood shut.";
                    }

                    if (tractor == null) return "This model has no hood.";
                    tractor.Open = p[2] == "open";
                    return tractor.Open ? "Hood open." : "Hood shut.";
                case "windows":
                case "hatches":
                    if (p.Count != 3 || (p[2] != "open" && p[2] != "shut")) return "tbm digger " + sub + " open|shut";
                    if (bus == null) return "Only the school bus, for now.";
                    if (sub == "windows") bus.WindowsOpen = p[2] == "open";
                    else bus.HatchesOpen = p[2] == "open";
                    return (sub == "windows" ? "Windows " : "Roof hatches ") + p[2] + ".";
                case "cover":
                    if (p.Count != 3 || (p[2] != "on" && p[2] != "off")) return "tbm digger cover on|off";
                    return truck == null ? "This model has no cover." : truck.Cover(p[2] == "on");
                case "forks":
                    float height, tipped = 0f, wide = 0f;
                    if (p.Count < 3 || p.Count > 5 || !Num(p[2], out height) || (p.Count > 3 && !Num(p[3], out tipped)) || (p.Count > 4 && !Num(p[4], out wide)))
                        return "tbm digger forks <metres up> [mast degrees] [metres between the tines]";
                    return forks == null ? "This model has no forks." : forks.Set(height, tipped, p.Count > 4 ? wide : (float?)null);
                case "grip":
                    var g = new float[6];
                    for (var i = 0; i < 6; i++)
                    {
                        if (p.Count != 8 || !Num(p[i + 2], out g[i])) return "tbm digger grip <x y z from the lever's foot> <rx ry rz>";
                    }

                    if (loader == null || loader.Grip == null) return "This model has no joystick.";
                    loader.Grip.localPosition = new Vector3(g[0], g[1], g[2]);
                    loader.Grip.localEulerAngles = new Vector3(g[3], g[4], g[5]);
                    return "Grip moved.";
                case "hand":
                case "smoke":
                case "wheels":
                case "susp":
                    return target == null ? "Put a model on a vehicle first." : Tune(sub, p);
                case "seat":
                case "model":
                    float x, y, z, yaw = 0f;
                    if (p.Count < 5 || !Num(p[2], out x) || !Num(p[3], out y) || !Num(p[4], out z) || (p.Count > 5 && !Num(p[5], out yaw)))
                    {
                        return "tbm digger seat|model <right> <up> <forward> [turn]";
                    }

                    if (target == null) return "Put a model on a vehicle first.";
                    if (sub == "model")
                    {
                        model.localPosition = new Vector3(x, y, z);
                        model.localEulerAngles = new Vector3(0f, yaw, 0f);
                        return "Model moved.";
                    }

                    Seat = new Vector3(x, y, z);
                    if (player.AttachedToEntity == target)
                    {
                        player.ModelTransform.localPosition = Seat.Value;
                    }

                    return "Seat moved.";
                default:
                    return "tbm digger excavator|claw|backhoe|forklift|farmtruck|armytruck|tractor|bus|off|sit|parts|pieces|turn|physics|park|lineup|pallet|load|loader|forks|doors|windows|hatches|wipers|cover|hood|grip|dig|arm|rear|palm|seat <x y z>|model <x y z> [turn]|hand l|r <x y z> [rx ry rz]|smoke <x y z>|wheels <half width> <front> <rear>|susp <travel> <spring> <damper>";
            }
        }

        private string Tune(string sub, List<string> p)
        {
            var first = sub == "hand" ? 3 : 2;
            var n = new float[6];
            var count = p.Count - first;
            if (count != 3 && !(sub == "hand" && count == 6))
            {
                return "tbm digger hand l|r <x y z> [rx ry rz] | smoke <x y z> | wheels <half width> <front> <rear> | susp <travel> <spring> <damper>";
            }

            for (var i = 0; i < count; i++)
            {
                if (!Num(p[first + i], out n[i])) return "Not a number: " + p[first + i];
            }

            var at = new Vector3(n[0], n[1], n[2]);
            if (sub == "hand")
            {
                var hand = p[2].ToLowerInvariant() == "l" ? handL : handR;
                if (hand == null) return "This vehicle has no hand targets.";
                // from the vehicle's origin, with the steering straight
                hand.localPosition = hand.parent == rim && rim != null ? at - rim.localPosition : at;
                if (count == 6) hand.localEulerAngles = new Vector3(n[3], n[4], n[5]);
            }
            else if (sub == "smoke")
            {
                if (smoke == null) return "This vehicle has no exhaust smoke.";
                smoke.position = target.transform.TransformPoint(at);
            }
            else if (sub == "wheels")
            {
                Wheels(n[0], n[1], n[2]);
            }
            else
            {
                Suspension(n[0], n[1], n[2]);
            }

            return "Changed.";
        }

        private void Wheels(float halfWidth, float front, float rear)
        {
            foreach (var w in target.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                var at = target.transform.InverseTransformPoint(w.transform.position);
                at.x = at.x < 0f ? -halfWidth : halfWidth;
                at.z = at.z > (front + rear) / 2f ? front : rear;
                w.transform.position = target.transform.TransformPoint(at);
            }
        }

        private void Suspension(float travel, float spring, float damper)
        {
            foreach (var w in target.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                w.suspensionDistance = travel;
                var s = w.suspensionSpring;
                s.spring = spring;
                s.damper = damper;
                w.suspensionSpring = s;
            }
        }

        /// <summary>
        /// Hangs each wheel where its tyre just reaches down to the vehicle's origin: the ground the model is stood on. Unity's
        /// springs carry the weight at their rest point, so the load takes nothing off (measured in game: allowing for a sag left the
        /// bus riding 0.1 m high). Left at the truck's height the bus rode on its stops, its tyres 0.14 m into the road.
        /// </summary>
        private void Level(Rigidbody body)
        {
            var wheels = target.PhysicsTransform.GetComponentsInChildren<WheelCollider>();
            foreach (var wheel in wheels)
            {
                var spring = wheel.suspensionSpring;
                var hang = spring.targetPosition * wheel.suspensionDistance;
                var at = target.transform.InverseTransformPoint(wheel.transform.position);
                at.y = wheel.radius + hang;
                wheel.transform.position = target.transform.TransformPoint(at);
                Tbm.Log.Out($"Digger spike bus ride: {wheel.name} mass {body.mass:0}, radius {wheel.radius:0.00}, rest {spring.targetPosition:0.00}, hangs {hang:0.000}, set at {at.y:0.000}");
            }
        }

        /// <summary>Puts the machine's wheels, springs, weight and speeds on the truck, and remembers the truck's own.</summary>
        private void Running(Machine m)
        {
            foreach (var wheel in target.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                var w = wheel;
                var at = w.transform.localPosition;
                var travel = w.suspensionDistance;
                var spring = w.suspensionSpring;
                restore.Add(() =>
                {
                    w.transform.localPosition = at;
                    w.suspensionDistance = travel;
                    w.suspensionSpring = spring;
                });
            }

            var v = target.GetVehicle();
            var body = target.PhysicsTransform.GetComponent<Rigidbody>();
            var centre = body.centerOfMass;
            var camera = v.cameraDistance;
            float fwd = v.VelocityMaxForward, back = v.VelocityMaxBackward, turbo = v.VelocityMaxTurboForward, turboBack = v.VelocityMaxTurboBackward;
            restore.Add(() =>
            {
                body.centerOfMass = centre;
                v.cameraDistance = camera;
                v.VelocityMaxForward = fwd;
                v.VelocityMaxBackward = back;
                v.VelocityMaxTurboForward = turbo;
                v.VelocityMaxTurboBackward = turboBack;
            });

            Wheels(m.HalfTrack, m.FrontAxle, m.RearAxle);
            if (m.Axle.HasValue)
            {
                foreach (var wheel in target.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
                {
                    var at = target.transform.InverseTransformPoint(wheel.transform.position);
                    at.y = m.Axle.Value;
                    wheel.transform.position = target.transform.TransformPoint(at);
                }
            }

            if (m.Nose.HasValue) Shorten(body, m.Nose.Value);
            // the army truck's canvas stands to 2.5 m, and out wider than a flatbed's walls
            if (m.Cab) Bed(body, m.Canvas ? 2.5f : 1.15f, m.Canvas ? 1.2f : 1.05f);
            if (m.Bus)
            {
                var weighed = coach = DiggerCoach.Weigh(target);
                restore.Add(() =>
                {
                    weighed.Restore();
                    coach = null;
                });
                BusBody(body);
            }

            rearSteer = m.RearSteer;
            restore.Add(() => rearSteer = false);
            Suspension(m.Travel, m.Spring, m.Damper);
            if (m.Bus) Level(body);
            body.centerOfMass = new Vector3(centre.x, m.CentreUp, centre.z);
            coach?.Balance();
            v.cameraDistance = m.Camera;
            v.VelocityMaxForward = m.Speed;
            v.VelocityMaxBackward = m.Back;
            v.VelocityMaxTurboForward = m.Turbo;
            v.VelocityMaxTurboBackward = m.Back;
            if (m.Farm)
            {
                var fitted = hitch = DiggerHitch.Fit(target);
                restore.Add(() =>
                {
                    Object.Destroy(fitted);
                    hitch = null;
                });
            }
        }

        /// <summary>
        /// The 4x4's collision stands most of a metre above the farm truck's bed and out past its side, so a forklift could not get its
        /// tines over it: behind the cab it becomes one box up to <paramref name="top"/> (the floor of a flatbed, the top of a canvas
        /// cover), <paramref name="half"/> to each side. Weight and balance stay as they were.
        /// </summary>
        private void Bed(Rigidbody body, float top, float half)
        {
            const float front = 0.05f, tail = -3.4f, low = 0.5f;   // from the vehicle's origin
            var frame = target.PhysicsTransform;
            var inertia = body.inertiaTensor;
            var leaning = body.inertiaTensorRotation;
            BoxCollider like = null;
            foreach (var one in frame.GetComponentsInChildren<Collider>())
            {
                if (one is MeshCollider mesh && mesh.enabled && frame.InverseTransformPoint(mesh.bounds.center).z < front)
                {
                    // the back wheels' guards, wider than the truck
                    mesh.enabled = false;
                    restore.Add(() => mesh.enabled = true);
                }
                else if (one is BoxCollider box && box.enabled)
                {
                    var along = box.transform.InverseTransformDirection(frame.forward);
                    var axis = Mathf.Abs(along.x) > 0.7f ? 0 : Mathf.Abs(along.y) > 0.7f ? 1 : 2;
                    var scale = Mathf.Abs(box.transform.lossyScale[axis]);
                    var middle = frame.InverseTransformPoint(box.transform.TransformPoint(box.center)).z;
                    var reach = box.size[axis] * scale / 2f;
                    var behind = front - (middle - reach);
                    if (behind <= 0f) continue;
                    like = box;
                    var was = box.size;
                    var centre = box.center;
                    restore.Add(() =>
                    {
                        box.size = was;
                        box.center = centre;
                        box.enabled = true;
                    });
                    if (middle + reach <= front)
                    {
                        box.enabled = false;
                        continue;
                    }

                    var size = was;
                    size[axis] -= behind / scale;
                    box.size = size;
                    var shifted = centre;
                    shifted[axis] += Mathf.Sign(along[axis]) * behind / 2f / scale;
                    box.center = shifted;
                }
            }

            if (like != null)
            {
                var bed = new GameObject("tbmBedCollider") { layer = like.gameObject.layer, tag = like.gameObject.tag };
                bed.transform.SetParent(like.transform.parent, false);
                bed.transform.position = frame.TransformPoint(new Vector3(0f, (low + top) / 2f, (front + tail) / 2f));
                bed.transform.rotation = frame.rotation;
                var made = bed.AddComponent<BoxCollider>();
                made.sharedMaterial = like.sharedMaterial;
                var scale = bed.transform.lossyScale;
                made.size = new Vector3(2f * half / scale.x, (top - low) / scale.y, (front - tail) / scale.z);
                restore.Add(() => Object.Destroy(bed));
            }

            body.inertiaTensor = inertia;
            body.inertiaTensorRotation = leaning;
        }

        /// <summary>
        /// The 4x4's collision is less than half the bus's length: it goes, for a box round the body and one round the hood, and the
        /// body turns as an 11 m one does. The mass stays the truck's.
        /// </summary>
        private void BusBody(Rigidbody body)
        {
            var frame = target.PhysicsTransform;
            BoxCollider like = null;
            foreach (var one in frame.GetComponentsInChildren<Collider>())
            {
                if (one is WheelCollider || one.isTrigger || !one.enabled) continue;
                if (like == null) like = one as BoxCollider;
                var off = one;
                off.enabled = false;
                restore.Add(() => off.enabled = true);
            }

            if (like == null)
            {
                Tbm.Log.Out("Digger spike bus: no box collider to copy; it has no collision");
                return;
            }

            var inertia = body.inertiaTensor;
            var leaning = body.inertiaTensorRotation;
            restore.Add(() =>
            {
                body.inertiaTensor = inertia;
                body.inertiaTensorRotation = leaning;
            });
            foreach (var (name, centre, size) in new[]
            {
                ("tbmBusBody", new Vector3(0f, 2.1f, -1.3f), new Vector3(2.9f, 2.8f, 8.9f)),
                ("tbmBusHood", new Vector3(0f, 1.4f, 4.05f), new Vector3(2.6f, 1.3f, 1.9f)),
                // the tyres, clear of the road: on its side the bus lies on these, and does not roll back up off its floor's edge
                ("tbmBusFrontTyres", new Vector3(0f, 0.7f, 3.82f), new Vector3(2.9f, 0.7f, 0.9f)),
                ("tbmBusRearTyres", new Vector3(0f, 0.7f, -3.82f), new Vector3(2.9f, 0.7f, 0.9f)),
            })
            {
                var box = new GameObject(name) { layer = like.gameObject.layer, tag = like.gameObject.tag };
                box.transform.SetParent(like.transform.parent, false);
                box.transform.position = target.transform.TransformPoint(centre);
                box.transform.rotation = target.transform.rotation;
                var made = box.AddComponent<BoxCollider>();
                made.sharedMaterial = like.sharedMaterial;
                var scale = box.transform.lossyScale;
                made.size = new Vector3(size.x / scale.x, size.y / scale.y, size.z / scale.z);
                restore.Add(() => Object.Destroy(box));
            }

            // a solid block 2.9 wide, 2.8 high and 11 long of the body's mass
            body.inertiaTensorRotation = Quaternion.identity;
            body.inertiaTensor = body.mass / 12f * new Vector3(7.84f + 121f, 8.41f + 121f, 8.41f + 7.84f);
        }

        /// <summary>Cuts the truck's collision back so nothing of it reaches ahead of <paramref name="nose"/>. Weight and balance stay as they were.</summary>
        private void Shorten(Rigidbody body, float nose)
        {
            var frame = target.PhysicsTransform;
            var inertia = body.inertiaTensor;
            var leaning = body.inertiaTensorRotation;
            foreach (var one in frame.GetComponentsInChildren<Collider>())
            {
                if (one is CapsuleCollider capsule)
                {
                    // the two on the truck's bonnet
                    if (!capsule.enabled || frame.InverseTransformPoint(capsule.transform.TransformPoint(capsule.center)).z <= nose) continue;
                    capsule.enabled = false;
                    restore.Add(() => capsule.enabled = true);
                }
                else if (one is BoxCollider box && box.enabled)
                {
                    var along = box.transform.InverseTransformDirection(frame.forward);
                    var axis = Mathf.Abs(along.x) > 0.7f ? 0 : Mathf.Abs(along.y) > 0.7f ? 1 : 2;
                    var scale = Mathf.Abs(box.transform.lossyScale[axis]);
                    var middle = frame.InverseTransformPoint(box.transform.TransformPoint(box.center)).z;
                    var half = box.size[axis] * scale / 2f;
                    var over = middle + half - nose;
                    if (over <= 0f) continue;
                    var was = box.size;
                    var centre = box.center;
                    restore.Add(() =>
                    {
                        box.size = was;
                        box.center = centre;
                        box.enabled = true;
                    });
                    if (middle - half >= nose)
                    {
                        box.enabled = false;
                        continue;
                    }

                    var size = was;
                    size[axis] -= over / scale;
                    var moved = centre;
                    moved[axis] -= Mathf.Sign(along[axis]) * over / 2f / scale;
                    box.size = size;
                    box.center = moved;
                }
            }

            body.inertiaTensor = inertia;
            body.inertiaTensorRotation = leaning;
        }

        /// <summary>Puts a test pallet on the ground ahead of the forks.</summary>
        private string Pallet(string name)
        {
            if (forks == null) return "This model has no forks.";
            var block = Block.GetBlockByName(name);
            if (block == null || !ForkliftLinkage.IsLoadedPallet(block.GetBlockName())) return name + " is not a loaded pallet.";
            var world = GameManager.Instance.World;
            var ahead = target.transform.position + target.transform.forward * 3.4f + Origin.position;
            var cell = new Vector3i(Mathf.FloorToInt(ahead.x), Mathf.FloorToInt(ahead.y + 1.5f), Mathf.FloorToInt(ahead.z));
            for (var i = 0; i < 5 && !world.GetBlock(cell + new Vector3i(0, -1, 0)).Block.IsCollideMovement; i++) cell.y--;
            GameManager.Instance.SetBlocksRPC(new List<BlockChangeInfo> { new BlockChangeInfo(cell, block.ToBlockValue()) });
            return "A " + name + " at " + cell + ".";
        }

        /// <summary>Test helper: stands the machine square to the nearest loaded pallet, its middle <paramref name="ahead"/> metres ahead.</summary>
        private string LineUp(float ahead)
        {
            if (forks == null) return "This model has no forks.";
            var world = GameManager.Instance.World;
            var from = World.worldToBlockPos(target.transform.position + Origin.position);
            Vector3i? nearest = null;
            var away = float.MaxValue;
            for (var x = -10; x <= 10; x++)
            for (var y = -2; y <= 2; y++)
            for (var z = -10; z <= 10; z++)
            {
                var c = from + new Vector3i(x, y, z);
                var b = world.GetBlock(c);
                if (b.isair || !ForkliftLinkage.IsLoadedPallet(b.Block.GetBlockName()) || x * x + z * z >= away) continue;
                away = x * x + z * z;
                nearest = c;
            }

            if (nearest == null) return "No loaded pallet within 10 m.";
            var to = nearest.Value.ToVector3() + new Vector3(0.5f, 0f, 0.5f) - Origin.position - target.transform.position;
            var yaw = Mathf.Round(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg / 90f) * 90f;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var at = nearest.Value.ToVector3() + new Vector3(0.5f, 0f, 0.5f) - turn * Vector3.forward * ahead;
            at.y = target.transform.position.y + Origin.position.y + 0.05f;
            Stand(at, yaw);
            return "Lined up on " + nearest.Value + ", heading " + yaw + ".";
        }

        /// <summary>Test helper: stands the forklift square to the nearest truck's bed, its tines' load just short of the place.</summary>
        private string AtBed(string side, float row)
        {
            if (forks == null) return "This model has no forks.";
            var truck = Trucks.OrderBy(t => Vector3.Distance(t.transform.position, target.transform.position)).FirstOrDefault();
            if (truck == null) return "No farm truck about.";
            var bed = truck.transform;
            // toward the bed, in the truck's own directions; the pallet's middle rides about 1.9 m ahead of the forklift's
            var toward = side == "left" ? Vector3.right : side == "right" ? Vector3.left : Vector3.forward;
            var place = side == "rear" ? new Vector3(row > -0.5f && row < 0.5f ? row : 0f, 0f, (float)TruckBed.MinZ) : new Vector3(side == "left" ? -0.45f : 0.45f, 0f, row);
            var yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(bed.TransformDirection(toward), Vector3.up)).eulerAngles.y;
            var at = bed.TransformPoint(place) - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 1.9f + Origin.position;
            at.y = target.transform.position.y + Origin.position.y + 0.05f;
            Stand(at, yaw);
            return "At the bed's " + side + ".";
        }

        /// <summary>Test helper: puts the machine down at a place (in the world), facing a heading, at rest.</summary>
        private void Stand(Vector3 at, float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var body = target.PhysicsTransform.GetComponent<Rigidbody>();
            target.PhysicsTransform.SetPositionAndRotation(at - Origin.position, turn);
            body.position = at - Origin.position;
            body.rotation = turn;
            body.velocity = body.angularVelocity = Vector3.zero;
            target.SetPosition(at, false);
            target.SetRotation(new Vector3(0f, yaw, 0f));
        }

        /// <summary>Moves one of the truck's particle groups, with its parts brought to one point if asked.</summary>
        private Transform Move(string path, Vector3 to, bool gather, bool up = true)
        {
            var mesh = target.GetVehicle().GetMeshTransform();
            var t = mesh != null ? mesh.Find(path) : null;
            if (t == null) return null;
            var one = false;
            foreach (Transform child in t)
            {
                var c = child;
                var own = c.localPosition;
                var ownTurn = c.localRotation;
                restore.Add(() => c.SetLocalPositionAndRotation(own, ownTurn));
                if (gather && one && c.gameObject.activeSelf)
                {
                    // the truck has two pipes, a digger has one stack: one emitter
                    c.gameObject.SetActive(false);
                    restore.Add(() => c.gameObject.SetActive(true));
                }
                else if (gather && !up)
                {
                    one = true;
                    c.localPosition = Vector3.zero;
                }
                else if (gather)
                {
                    one = true;
                    // the truck's pipes blow backwards; the stack blows up
                    c.localPosition = Vector3.zero;
                    c.rotation = target.transform.rotation * Quaternion.Euler(90f, 0f, 0f);   // they blow along their own backward
                    Diesel(c.GetComponent<ParticleSystem>());
                }
            }

            var at = t.localPosition;
            restore.Add(() => t.localPosition = at);
            t.position = target.transform.TransformPoint(to);
            return t;
        }

        /// <summary>Thicker and darker than the truck's petrol exhaust.</summary>
        private void Diesel(ParticleSystem smokes)
        {
            if (smokes == null) return;
            var main = smokes.main;
            var emission = smokes.emission;
            var color = main.startColor;
            float life = main.startLifetimeMultiplier, rate = emission.rateOverTimeMultiplier;
            restore.Add(() =>
            {
                var m = smokes.main;
                var e = smokes.emission;
                m.startColor = color;
                m.startLifetimeMultiplier = life;
                e.rateOverTimeMultiplier = rate;
            });
            main.startColor = new Color(0.12f, 0.11f, 0.1f, 0.9f);
            main.startLifetimeMultiplier = life * 2f;
            emission.rateOverTimeMultiplier = rate * 2f;
        }

        /// <summary>Hands of our own, turned as the truck's are, put on the machine's levers or wheel.</summary>
        private void MakeHands(Machine m)
        {
            var own = target.GetVehicle().GetIKTargets(0);
            if (own == null) return;
            foreach (var t in own)
            {
                if (t.transform == null || (t.avatarGoal != AvatarIKGoal.LeftHand && t.avatarGoal != AvatarIKGoal.RightHand)) continue;
                var left = t.avatarGoal == AvatarIKGoal.LeftHand;
                var hand = new GameObject("tbmDiggerHand").transform;
                hand.SetParent(target.transform, false);
                hand.rotation = t.transform.rotation;
                hand.localPosition = left ? m.HandL : m.HandR;
                if (left) handL = hand;
                else handR = hand;
            }
        }

        internal void Hands(List<IKController.Target> targets)
        {
            for (var i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                var hand = arm != null && (Digger == this || !arm.TurnsSeat) ? arm.Hand(t.avatarGoal) : t.avatarGoal == AvatarIKGoal.LeftHand ? handL : t.avatarGoal == AvatarIKGoal.RightHand ? (worked != null ? worked : handR) : null;
                if (hand != null)
                {
                    t.transform = hand;
                    targets[i] = t;
                }
            }
        }

        /// <summary>What the truck's physics and effects are made of, to the log.</summary>
        private string Physics()
        {
            if (target == null) return "Put a model on a vehicle first.";
            var s = new StringBuilder("Digger spike physics:");
            var v = target.GetVehicle();
            var body = target.PhysicsTransform.GetComponent<Rigidbody>();
            s.Append($"\nmass {body.mass}, centre of mass {body.centerOfMass}, speed {v.VelocityMaxForward}/{v.VelocityMaxBackward}/{v.VelocityMaxTurboForward}/{v.VelocityMaxTurboBackward}");
            foreach (var w in target.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                var at = target.transform.InverseTransformPoint(w.transform.TransformPoint(w.center));
                var spring = w.suspensionSpring;
                s.Append($"\n{w.name} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}), radius {w.radius:0.00}, travel {w.suspensionDistance:0.00}, spring {spring.spring:0}, damper {spring.damper:0}, rest {spring.targetPosition:0.00}");
            }

            foreach (var w in target.PhysicsTransform.GetComponentsInChildren<WheelCollider>())
            {
                WheelHit hit;
                if (w.GetGroundHit(out hit))
                {
                    s.Append($"\n{w.name} touches the ground at height {target.transform.InverseTransformPoint(hit.point).y:0.00}");
                }
            }

            foreach (var c in target.PhysicsTransform.GetComponentsInChildren<Collider>())
            {
                if (c is WheelCollider) continue;
                var b = c.bounds;
                var at = target.transform.InverseTransformPoint(b.center);
                s.Append($"\ncollider {c.name} {c.GetType().Name} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}) size ({b.size.x:0.00}, {b.size.y:0.00}, {b.size.z:0.00})");
            }

            foreach (var ps in v.GetMeshTransform().GetComponentsInChildren<ParticleSystem>(true))
            {
                var at = target.transform.InverseTransformPoint(ps.transform.position);
                var turn = (Quaternion.Inverse(target.transform.rotation) * ps.transform.rotation).eulerAngles;
                s.Append($"\nparticles {ps.transform.parent.name}/{ps.name} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}) turn ({turn.x:0}, {turn.y:0}, {turn.z:0}), active {ps.gameObject.activeInHierarchy}, playing {ps.isPlaying}, alive {ps.particleCount}, rate {ps.emission.rateOverTimeMultiplier:0.0}, size {ps.main.startSizeMultiplier:0.00}, renderer {ps.GetComponent<ParticleSystemRenderer>().enabled}");
            }

            foreach (var t in new[] { handL, handR })
            {
                if (t == null) continue;
                var at = target.transform.InverseTransformPoint(t.position);
                s.Append($"\nhand at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}) turn ({t.localEulerAngles.x:0}, {t.localEulerAngles.y:0}, {t.localEulerAngles.z:0})");
            }

            Bones(s);
            Tbm.Log.Out(s.ToString());
            return "Listed in the log.";
        }

        /// <summary>To the log: where the driver's arms really are, beside where the hand targets ask them to be.</summary>
        private void Bones(StringBuilder s)
        {
            var player = GameManager.Instance.World.GetPrimaryPlayer();
            var ik = player != null ? player.GetComponentInChildren<IKController>() : null;
            if (ik == null) return;
            foreach (var hand in ik.GetComponentsInChildren<Transform>())
            {
                if (hand.name != "LeftHand" && hand.name != "RightHand") continue;
                // the hand, then up the arm: forearm, upper arm
                var t = hand;
                for (var i = 0; i < 3 && t != null; i++, t = t.parent)
                {
                    var at = target.transform.InverseTransformPoint(t.position);
                    var turn = (Quaternion.Inverse(target.transform.rotation) * t.rotation).eulerAngles;
                    s.Append($"\nbone {t.name} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}) turn ({turn.x:0}, {turn.y:0}, {turn.z:0})");
                }
            }
        }
        private static bool Num(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        private static string Wear(EntityPlayerLocal player, Machine machine)
        {
            var vehicle = player.AttachedToEntity as EntityVehicle;
            if (vehicle == null)
            {
                var best = 12f;
                foreach (var e in GameManager.Instance.World.Entities.list)
                {
                    var v = e as EntityVehicle;
                    if (v != null && Vector3.Distance(v.position, player.position) < best)
                    {
                        best = Vector3.Distance(v.position, player.position);
                        vehicle = v;
                    }
                }
            }

            if (vehicle == null)
            {
                return "No vehicle within 12 m. Place a 4x4 first.";
            }

            Of(vehicle)?.Off();
            return new DiggerSpike(vehicle).Dress(player, machine);
        }

        private string Dress(EntityPlayerLocal player, Machine machine)
        {
            var vehicle = target;
            var blockName = machine.Block;
            var block = Block.GetBlockByName(blockName);
            var path = block != null ? block.Properties.GetString("Model") : "";
            var prefab = path.Length > 0 ? DataLoader.LoadAsset<Transform>(path) : null;
            if (prefab == null)
            {
                return "No model for " + blockName + ".";
            }

            worn[vehicle] = this;
            var layer = 0;
            foreach (var r in vehicle.GetComponentsInChildren<Renderer>())
            {
                // a seated player hangs under the vehicle too: leave them visible
                if (r.enabled && !(r is ParticleSystemRenderer) && r.GetComponentInParent<EntityAlive>() == vehicle)
                {
                    layer = r.gameObject.layer;
                    r.enabled = false;
                    hidden.Add(r);
                }
            }

            model = Object.Instantiate(prefab);
            model.name = "tbmDiggerModel";
            // its colliders would fight the vehicle's own physics
            foreach (var c in model.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(c);
            }

            Utils.SetLayerRecursively(model.gameObject, layer);
            model.SetParent(vehicle.transform, false);
            model.localPosition = machine.Offset + Vector3.up * machine.ModelUp;
            model.localRotation = Quaternion.Euler(0f, machine.Yaw, 0f);
            // an excavator has no wheels to cut off, but the same cutter takes its parts
            var wheels = machine.Wheels != null || machine.Excavator ? DiggerWheels.Split(model, vehicle.transform, machine.Wheels ?? new Vector3[0], machine.RearSteer, machine.Cab || machine.Bus ? 0.08f : 0f,
                // the bus's tyres are modelled flat on sound rims: see DiggerWheels.Split
                machine.Bus ? ((float, float, float, float)?)(0.6f, 0.58f, -0.013f, 0.4f) : null) : null;
            if (machine.Swivel.HasValue) DiggerWheels.Turn(model, vehicle.transform, machine.Swivel.Value, machine.SwivelAxis);
            if (wheels != null && machine.Helm.HasValue) wheels.Steering(model, machine.Helm.Value, machine.HelmCentre, machine.HelmColumn);
            if (wheels != null && machine.Brake.HasValue && machine.Gas.HasValue) wheels.Pedals(model, machine.Brake.Value, machine.Gas.Value);
            loader = wheels != null && machine.Loader ? DiggerLoader.Split(model, vehicle.transform, wheels) : null;
            forks = wheels != null && machine.Forks.HasValue ? DiggerForks.Split(model, vehicle.transform, wheels, machine.Forks.Value, machine.Offset + Vector3.up * machine.ModelUp) : null;
            truck = wheels != null && machine.Cab ? DiggerTruck.Split(model, vehicle.transform, wheels, machine.Offset + Vector3.up * machine.ModelUp, machine.Canvas) : null;
            tractor = wheels != null && machine.Farm ? DiggerTractor.Split(model, vehicle.transform, wheels, machine.Offset + Vector3.up * machine.ModelUp, this) : null;
            bus = wheels != null && machine.Bus ? DiggerBus.Split(model, vehicle.transform, wheels, machine.Offset + Vector3.up * machine.ModelUp) : null;
            // where a point of the machine ends up once it is stood on its round tyres (the numbers in Machine are for the model as built)
            System.Func<Vector3, Vector3> stood = at => at;
            var leant = Quaternion.identity;
            if (wheels != null && wheels.Stance(out var about, out var tip, out var lift))
            {
                stood = at => about + tip * (at - about) + Vector3.up * lift;
                model.localPosition = stood(model.localPosition);
                model.localRotation = tip * model.localRotation;
                leant = tip;
            }

            // cut after standing it: the rear end's numbers were measured on the machine as it stands
            var backhoe = loader != null && machine.Rear ? DiggerRear.Split(model, vehicle.transform, wheels) : null;
            var excavator = machine.Excavator ? DiggerExcavator.Split(model, vehicle.transform, machine.Claw) : null;
            arm = backhoe != null ? (DiggerArm)backhoe : excavator;
            if (arm != null) arm.Owner = this;
            model.gameObject.AddComponent<DiggerBoarding>().Owner = this;
            Running(machine);
            smoke = Move("Particles/p_on", stood(machine.Stack), true, !machine.RearPipe);
            Move("Particles/p_damaged", stood(machine.Engine), false);
            Move("Particles/p_broken", stood(machine.Engine), false);
            MakeHands(machine);
            foreach (var hand in new[] { handL, handR })
            {
                if (hand != null) hand.localPosition = stood(hand.localPosition);
            }

            if (wheels != null && machine.Helm.HasValue)
            {
                rim = new GameObject("tbmDiggerRim").transform;
                rim.SetParent(vehicle.transform, false);
                rim.localPosition = stood(machine.HelmCentre);
                foreach (var hand in new[] { handL, handR })
                {
                    if (hand == null) continue;
                    // the truck's grip is for 9 and 3 o'clock: turn it to where the hand is on this wheel
                    var down = (hand == handL ? -1f : 1f) * machine.HandTurn;
                    hand.localRotation = Quaternion.AngleAxis(down, leant * machine.HelmColumn) * hand.localRotation;
                    // the rim is still straight, so this keeps each hand where it is
                    hand.SetParent(rim, true);
                }

                wheels.Hold(rim, leant * machine.HelmColumn);
            }

            if (loader != null && handR != null)
            {
                worked = loader.Joystick(model, stood(machine.LeverFoot), machine.LeverWrist, leant, handR);
            }

            if (forks != null && handR != null) worked = forks.Hand(model, handR);

            if (backhoe != null && handL != null && handR != null)
            {
                backhoe.Stand(loader, model, leant, handL, handR);
            }

            Seat = driving = stood(machine.Seat);
            // the pedestal turns the seat round: it sits as far behind it as it sat ahead
            digging = stood(new Vector3(machine.Seat.x, machine.Seat.y, 2f * machine.SwivelAxis - machine.Seat.z));
            if (excavator != null)
            {
                excavator.Stand(model, stood(machine.Seat), stood(machine.Stack), stood(machine.Engine), smoke, handL, handR);
            }

            if (player != null && player.AttachedToEntity == vehicle)
            {
                player.ModelTransform.localPosition = Seat.Value;
                Arms(player, vehicle);
            }

            Tbm.Log.Out($"Digger spike: {blockName} on {vehicle.EntityName} {vehicle.entityId}, {hidden.Count} of its renderers hidden, layer {layer}");
            return "The " + vehicle.EntityName + " now wears the " + blockName + " model. tbm digger parts lists what can move.";
        }

        /// <summary>The model went without <see cref="Off"/> (the world closed): don't stay in digging.</summary>
        internal void Forget()
        {
            if (Digger != this) return;
            Digger = null;
        }

        /// <summary>Points the seated driver's arms at the vehicle's hand targets as they are now. The game only builds the rig once, so build it again.</summary>
        private static void Arms(EntityPlayerLocal player, EntityVehicle vehicle)
        {
            player.SetIKTargets(vehicle.GetVehicle().GetIKTargets(0));
            var rig = player.emodel.AddIKController();
            if (rig != null) rig.ModifyRig();
        }

        /// <summary>Turns the seat and the operator to the rear arm, or back to drive.</summary>
        internal void Dig(bool on)
        {
            if (arm == null || target == null || on == (Digger == this)) return;
            if (on && Digger != null) Digger.Dig(false);
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            var aboard = player != null && player.AttachedToEntity == target;
            var body = target.PhysicsTransform.GetComponent<Rigidbody>();
            if (on && (!aboard || (arm.TurnsSeat && body.velocity.magnitude > 0.5f))) return;   // the seat doesn't turn on the move

            Digger = on ? this : null;
            if (!arm.TurnsSeat) return;   // the excavator's operator already faces the arm

            model.GetComponent<DiggerWheels>().SeatFacesRear(on);
            Seat = on ? digging : driving;
            if (!aboard) return;
            var facing = target.GetAttachedToInfo(0).enterRotation;
            player.ModelTransform.localPosition = Seat.Value;
            player.ModelTransform.localEulerAngles = on ? facing + new Vector3(0f, 180f, 0f) : facing;
            Arms(player, target);
            Face(player, on);
        }

        private static readonly AccessTools.FieldRef<EntityVehicle, float> followAngle = AccessTools.FieldRefAccess<EntityVehicle, float>("cameraAngle");
        private static readonly AccessTools.FieldRef<EntityVehicle, Vector2> followStart = AccessTools.FieldRefAccess<EntityVehicle, Vector2>("cameraStartVec");

        /// <summary>Points the view where the seat now faces: back at the rear arm, or ahead to drive.</summary>
        internal void Face(EntityPlayerLocal player, bool back)
        {
            var view = player.vp_FPCamera;
            if (view == null || target == null) return;
            var ahead = target.transform.forward;
            // yaw3P is the bearing from the machine to the camera: opposite to the way the camera looks
            view.yaw3P = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg + (back ? 0f : 180f) + (arm != null ? arm.Swung : 0f);
            view.pitch3P = 12f;
            // the game's follow camera adds on however far it thinks the machine has turned: call it up to date
            followAngle(target) = Vector2.SignedAngle(followStart(target), new Vector2(ahead.x, ahead.z));
        }

        /// <summary>The model's parts, to the log: separate boom and bucket transforms are what moving them would need.</summary>
        private string Parts()
        {
            if (model == null) return "Put a model on a vehicle first.";
            var s = new StringBuilder("Digger spike parts:");
            foreach (var r in model.GetComponentsInChildren<MeshFilter>())
            {
                // the extents as the vehicle sees them (right, up, forward)
                var b = r.sharedMesh.bounds;
                var lo = Vector3.one * float.MaxValue;
                var hi = -lo;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var at = target.transform.InverseTransformPoint(r.transform.TransformPoint(corner));
                    lo = Vector3.Min(lo, at);
                    hi = Vector3.Max(hi, at);
                }

                s.Append($"\n{r.name} from ({lo.x:0.0}, {lo.y:0.0}, {lo.z:0.0}) to ({hi.x:0.0}, {hi.y:0.0}, {hi.z:0.0}), readable {r.sharedMesh.isReadable}");
            }

            Walk(model, 0, s);
            Tbm.Log.Out(s.ToString());
            return "Listed in the log.";
        }

        /// <summary>Each mesh's separate shells, to the log. The meshes are not readable, so the geometry is copied back from the graphics card.</summary>
        private string Pieces(Transform model, Transform frame)
        {
            foreach (var r in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = r.sharedMesh;
                try
                {
                    var positions = MeshCopy.Positions(mesh);
                    var found = MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f);
                    var s = new StringBuilder($"Digger spike pieces: {r.name}, {mesh.vertexCount} vertices, {mesh.subMeshCount} submeshes, {found.Count} pieces");
                    var small = 0;
                    for (var i = 0; i < found.Count; i++)
                    {
                        var piece = found[i];
                        if (piece.Triangles < 50) small++;
                        if (i >= 60) continue;
                        // the extents as the vehicle sees them (right, up, forward)
                        var lo = Vector3.one * float.MaxValue;
                        var hi = -lo;
                        for (var c = 0; c < 8; c++)
                        {
                            var corner = new Vector3((c & 1) == 0 ? piece.Lo[0] : piece.Hi[0], (c & 2) == 0 ? piece.Lo[1] : piece.Hi[1], (c & 4) == 0 ? piece.Lo[2] : piece.Hi[2]);
                            var at = frame.InverseTransformPoint(r.transform.TransformPoint(corner));
                            lo = Vector3.Min(lo, at);
                            hi = Vector3.Max(hi, at);
                        }

                        s.Append($"\n  {i + 1}: {piece.Triangles} triangles, from ({lo.x:0.00}, {lo.y:0.00}, {lo.z:0.00}) to ({hi.x:0.00}, {hi.y:0.00}, {hi.z:0.00})");
                    }

                    s.Append($"\n  {small} of the {found.Count} pieces have under 50 triangles");
                    Tbm.Log.Out(s.ToString());
                    var obj = new StringBuilder();
                    for (var v = 0; v < positions.Length; v += 3)
                    {
                        var at = DiggerWheels.Rest(model, r, new Vector3(positions[v], positions[v + 1], positions[v + 2]));
                        obj.Append(string.Format(CultureInfo.InvariantCulture, "v {0:0.####} {1:0.####} {2:0.####}\n", at.x, at.y, at.z));
                    }

                    for (var i = 0; i < found.Count; i++)
                    {
                        obj.Append("g ").Append(i + 1).Append('\n');
                        var c = found[i].Corners;
                        for (var t = 0; t < c.Count; t += 3) obj.Append("f ").Append(c[t] + 1).Append(' ').Append(c[t + 1] + 1).Append(' ').Append(c[t + 2] + 1).Append('\n');
                    }

                    System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"tbm-pieces-{r.sharedMesh.name.Replace(' ', '_')}-{r.name}.obj"), obj.ToString());
                }
                catch (System.Exception e)
                {
                    Tbm.Log.Out($"Digger spike pieces: {r.name} could not be copied: {e}");
                }
            }

            return "Listed in the log.";
        }

        /// <summary>The parts and mesh pieces of any block's model, to the log: loaded by itself, listed and thrown away.</summary>
        private string Look(string blockName)
        {
            var block = Block.GetBlockByName(blockName);
            var path = block != null ? block.Properties.GetString("Model") : "";
            var prefab = path.Length > 0 ? DataLoader.LoadAsset<Transform>(path) : null;
            if (prefab == null) return "No model for " + blockName + ".";

            var thing = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            try
            {
                var s = new StringBuilder($"Digger spike model: {blockName}, {path}");
                Walk(thing, 0, s);
                Tbm.Log.Out(s.ToString());
                return Pieces(thing, thing);
            }
            finally
            {
                Object.DestroyImmediate(thing.gameObject);
            }
        }

        private static void Walk(Transform t, int depth, StringBuilder s)
        {
            var mesh = t.GetComponent<MeshFilter>();
            var skin = t.GetComponent<SkinnedMeshRenderer>();
            var local = t.localPosition;
            s.Append('\n').Append(' ', depth * 2).Append(t.name).Append($" ({local.x:0.00}, {local.y:0.00}, {local.z:0.00})");
            if (mesh != null && mesh.sharedMesh != null) s.Append(" mesh ").Append(mesh.sharedMesh.vertexCount);
            if (skin != null && skin.sharedMesh != null) s.Append(" skinned mesh, bones ").Append(skin.bones.Length);
            foreach (Transform child in t) Walk(child, depth + 1, s);
        }

        internal static void OffAll()
        {
            foreach (var it in new List<DiggerSpike>(worn.Values))
            {
                it.Off();
            }
        }

        internal void Off()
        {
            Dig(false);
            if (target != null) worn.Remove(target);
            // the driver's arms let go first: the animation crashes the game if a hand's target is destroyed under it
            var driver = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (target != null && driver != null && driver.AttachedToEntity == target)
            {
                driver.emodel.AddIKController()?.Cleanup();
            }
            else
            {
                driver = null;
            }

            var was = target;

            if (model != null)
            {
                Object.Destroy(model.gameObject);
            }

            foreach (var r in hidden)
            {
                if (r != null) r.enabled = true;
            }

            hidden.Clear();
            foreach (var put in restore)
            {
                put();
            }

            restore.Clear();
            foreach (var hand in new[] { handL, handR })
            {
                if (hand != null) Object.Destroy(hand.gameObject);
            }

            if (rim != null) Object.Destroy(rim.gameObject);
            smoke = handL = handR = rim = worked = null;
            loader = null;   // it goes with the model
            forks = null;
            arm = null;
            target = null;
            model = null;
            Seat = null;
            if (driver != null) Arms(driver, was);   // back on the truck's own wheel
        }
    }

    /// <summary>The game turns a preview green or red by its first material only: the others follow it.</summary>
    internal class DiggerGhost : MonoBehaviour
    {
        private readonly List<Material[]> many = new List<Material[]>();

        private void Start()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterials.Length > 1) many.Add(r.materials);
            }
        }

        private void LateUpdate()
        {
            foreach (var materials in many)
            {
                for (var i = 1; i < materials.Length; i++) materials[i].color = materials[0].color;
            }
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "GetAttachedToInfo")]
    internal static class DiggerSeatPatch
    {
        public static void Postfix(EntityVehicle __instance, int _slotIdx, AttachedToEntitySlotInfo __result)
        {
            var it = DiggerSpike.Of(__instance);
            if (_slotIdx == 0 && __result != null && it != null && it.Seat.HasValue)
            {
                __result.enterPosition = it.Seat.Value;

                // the truck's ways out are inside a digger: step out further, left side first
                var side = __instance.transform.right * 3.8f;
                for (var i = 0; i < __result.exits.Count; i++)
                {
                    var exit = __result.exits[i];
                    exit.position = __instance.GetPosition() + (i % 2 == 0 ? -side : side) + Vector3.up * (0.02f + i / 2);
                    __result.exits[i] = exit;
                }
            }
        }
    }

    [HarmonyPatch(typeof(Vehicle), "GetIKTargets")]
    internal static class DiggerHandsPatch
    {
        public static void Postfix(Vehicle __instance, int slot, List<IKController.Target> __result)
        {
            if (slot == 0 && __result != null)
            {
                DiggerSpike.Of(__instance.entity)?.Hands(__result);
            }
        }
    }

    /// <summary>A forklift turns by its back wheels: they point the other way, and the front ones stay straight.</summary>
    [HarmonyPatch(typeof(EntityVJeep), "UpdateWheelsSteering")]
    internal static class DiggerSteerPatch
    {
        public static void Postfix(EntityVJeep __instance)
        {
            var it = DiggerSpike.Of(__instance);
            var wheels = __instance.wheels;
            if (wheels == null || wheels.Length < 4) return;
            var rear = it != null && it.RearSteer;
            // the game only ever sets the front two, so the back two are put straight again if the model comes off
            if (rear) wheels[0].wheelC.steerAngle = wheels[1].wheelC.steerAngle = 0f;
            wheels[2].wheelC.steerAngle = wheels[3].wheelC.steerAngle = rear ? -__instance.wheelDir : 0f;
        }
    }

    [HarmonyPatch(typeof(ItemActionSpawnVehicle), "StartHolding")]
    internal static class DiggerPreviewPatch
    {
        public static void Postfix(ItemActionData _actionData)
        {
            if (_actionData is ItemActionSpawnVehicle.ItemActionDataSpawnVehicle data) DiggerSpike.Preview(data);
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "PostInit")]
    internal static class DiggerAppearPatch
    {
        public static void Postfix(EntityVehicle __instance)
        {
            DiggerSpike.Appeared(__instance);
            Truck4x4Rig.Appeared(__instance);
            MotoRig.Appeared(__instance);
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "OnEntityUnload")]
    internal static class DiggerUnloadPatch
    {
        public static void Prefix(EntityVehicle __instance) => DiggerSpike.Of(__instance)?.Off();
    }

    /// <summary>Our vehicles drive as the 4x4 does: they take its entry in vehicles.xml under their own names.</summary>
    [HarmonyPatch(typeof(Vehicle), "SetupProperties")]
    internal static class DiggerVehiclePatch
    {
        public static bool Prefix(Vehicle __instance)
        {
            switch (__instance.vehicleName)
            {
                case "vehicletbmforklift":
                case "vehicletbmfarmtruck":
                case "vehicletbmarmytruck":
                case "vehicletbmtractor":
                case "vehicletbmschoolbus":
                case "vehicletbm4x4":
                case "vehicletbmbackhoe":
                case "vehicletbmexcavator":
                case "vehicletbmclawexcavator":
                    return !Vehicle.PropertyMap.TryGetValue("vehicletruck4x4", out __instance.Properties);
                case "vehicletbmmotorcycle":
                    return !Vehicle.PropertyMap.TryGetValue("vehiclemotorcycle", out __instance.Properties);
                default:
                    return true;
            }
        }
    }
}
