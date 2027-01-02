using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE (throwaway): can a player sit on a wooden chair? <c>tbm chair</c> seats you on the nearest one through the game's own rider
    /// attach (what vehicle seats use), to judge the pose, the camera and standing up. Host or single player only: the seat is a local
    /// object, not a world entity, so nobody else's game hears of it.
    /// </summary>
    internal static class ChairSpike
    {
        private const float Reach = 3f;

        private static int pose = 51;                 // a vanilla vehicle's passenger pose
        private static Vector3 offset = new Vector3(0f, -0.5f, 0.05f); // the vehicle pose sits half a metre high for a chair (user's pick); of the player model from the chair's floor centre: right, up, forward
        private static float turn;                    // degrees added to the chair's own facing
        internal static float CameraBack = 1f;        // metres, changed by the mouse wheel while seated; each sit starts fully in (CameraNear)
        private static ChairSeat seat;
        private static string fitted;                 // the chair block the values below were loaded for; tuning lasts until another kind is sat on

        /// <summary>
        /// Loads a chair's own fit. The dining chair's (chairWood01) is the user's, set in game 2027-01-02; the other wooden chair starts
        /// with the same body and feet and the pose's own hands, not yet fitted.
        /// </summary>
        private static void Fit(string block)
        {
            if (block == fitted) return;
            fitted = block;
            pose = 51;
            offset = new Vector3(0f, -0.5f, 0.05f); // the vehicle pose sits half a metre high for a chair
            turn = 0f;
            Foot = new Vector3(0.13f, 0.12f, 0.38f);
            Toe = 0f;
            Hand = block == "chairWood01" ? new Vector3(0.18f, 0.7f, 0.1f) : (Vector3?)null;
            HandTurn = block == "chairWood01" ? new Vector3(-40f, 20f, -40f) : Vector3.zero;
        }

        // Limb places from the chair's floor centre: out to the side (mirrored for the two), up, forward.
        internal static Vector3 Foot = new Vector3(0.13f, 0.12f, 0.38f);
        internal static float Toe;            // degrees added to a standing foot's angle; positive points the toes down
        internal static Vector3? Hand;        // null: the pose's own hands
        internal static Vector3 HandTurn;     // degrees added to the pose's own hand angle, mirrored for the right
        internal const float CameraNear = 1f; // fully zoomed in: the camera is at the eyes
        internal const float EyeFrom = 1.8f;  // from this far in, it slides toward them

        internal static string Command(List<string> p)
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null)
            {
                return "Run this in the game, as a player.";
            }

            var sub = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            switch (sub)
            {
                case "":
                    return Sit(player);
                case "stand":
                    if (seat == null) return "You are not on a chair.";
                    player.SendDetach();
                    return "Standing.";
                case "pose":
                    if (p.Count != 3 || !int.TryParse(p[2], out var n)) return "tbm chair pose <number>";
                    pose = n;
                    break;
                case "move":
                    if (p.Count != 5 || !Num(p[2], out var x) || !Num(p[3], out var y) || !Num(p[4], out var z)) return "tbm chair move <right> <up> <forward>";
                    offset = new Vector3(x, y, z);
                    break;
                case "turn":
                    if (p.Count != 3 || !Num(p[2], out var degrees)) return "tbm chair turn <degrees>";
                    turn = degrees;
                    break;
                case "foot":
                    if ((p.Count != 5 && p.Count != 6) || !Three(p, 2, out var foot)) return "tbm chair foot <out> <up> <forward> [toe degrees]";
                    if (p.Count == 6 && !Num(p[5], out Toe)) return "tbm chair foot <out> <up> <forward> [toe degrees]";
                    Foot = foot;
                    seat?.Limbs();
                    return string.Format(CultureInfo.InvariantCulture, "Chair: feet {0} {1} {2}, toe {3}.", Foot.x, Foot.y, Foot.z, Toe);
                case "hand":
                    if (p.Count == 3 && p[2].ToLowerInvariant() == "off")
                    {
                        Hand = null;
                        seat?.Limbs();
                        return "Chair: hands back to the pose's own.";
                    }

                    var turnBy = HandTurn;
                    if ((p.Count != 5 && p.Count != 8) || !Three(p, 2, out var hand) || (p.Count == 8 && !Three(p, 5, out turnBy))) return "tbm chair hand <out> <up> <forward> [x y z degrees] | off";
                    Hand = hand;
                    HandTurn = turnBy;
                    seat?.Limbs();
                    return string.Format(CultureInfo.InvariantCulture, "Chair: hands {0} {1} {2}, turn {3} {4} {5}.", hand.x, hand.y, hand.z, turnBy.x, turnBy.y, turnBy.z);
                default:
                    return "tbm chair [stand|pose <n>|move <right up forward>|turn <degrees>|foot <out up forward>|hand <out up forward>|hand off]";
            }

            seat?.Apply(pose, offset, turn);
            return string.Format(CultureInfo.InvariantCulture, "Chair: pose {0}, move {1} {2} {3}, turn {4}.", pose, offset.x, offset.y, offset.z, turn);
        }

        private static bool Num(string s, out float value) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private static bool Three(List<string> p, int from, out Vector3 value)
        {
            value = Vector3.zero;
            return Num(p[from], out value.x) && Num(p[from + 1], out value.y) && Num(p[from + 2], out value.z);
        }

        private static string Sit(EntityPlayerLocal player)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer) return "This trial works for the host or in single player only.";
            var world = GameManager.Instance.World;
            var at = World.worldToBlockPos(player.position);
            var found = false;
            var chair = Vector3i.zero;
            var best = Reach * Reach;
            for (var dx = -3; dx <= 3; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -3; dz <= 3; dz++)
            {
                var pos = new Vector3i(at.x + dx, at.y + dy, at.z + dz);
                if (!IsChair(world.GetBlock(pos))) continue;
                var far = (Centre(pos) - player.position).sqrMagnitude;
                if (far >= best) continue;
                best = far;
                chair = pos;
                found = true;
            }

            return found ? SitOn(player, chair) : "No wooden chair within 3 m.";
        }

        /// <summary>Seats the player on the chair at a block position.</summary>
        internal static string SitOn(EntityPlayerLocal player, Vector3i chair)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer) return "This trial works for the host or in single player only.";
            if (player.AttachedToEntity != null) return "You are already seated.";

            var world = GameManager.Instance.World;
            var block = world.GetBlock(chair);
            if (!IsChair(block)) return "That is not a wooden chair.";
            Fit(block.Block.GetBlockName());
            CameraBack = CameraNear; // sit down looking through your own eyes
            var holder = new GameObject("TbmChairSeat");
            seat = holder.AddComponent<ChairSeat>();
            seat.Setup(chair, block, player.position, pose, offset, turn);
            seat.Report("before sitting", player.position);
            if (player.AttachToEntity(seat, 0) < 0)
            {
                Object.Destroy(holder);
                seat = null;
                return "The game would not seat you.";
            }

            Tbm.Log.Out($"Chair spike: seated on {block.Block.GetBlockName()} at {chair}, rotation {block.rotation}, pose {pose}");
            return $"Seated on {block.Block.GetBlockName()}. Your activate key (or 'tbm chair stand') stands you up.";
        }

        internal static bool IsChair(BlockValue block)
        {
            if (block.isair || block.ischild) return false;
            var name = block.Block.GetBlockName();
            return name == "woodChair1" || name == "chairWood01";
        }

        internal static Vector3 Centre(Vector3i pos) => new Vector3(pos.x + 0.5f, pos.y, pos.z + 0.5f);
    }

    /// <summary>
    /// The thing a chair sitter is attached to. It is never added to the world, so none of the entity set-up or ticking of the base class
    /// applies to it: it only holds one rider, and goes when they stand.
    /// </summary>
    internal sealed class ChairSeat : Entity
    {
        private Vector3i chair;
        private Vector3 stoodAt, offset;
        private float turn;
        private int pose;
        private float nextReport;
        private float aimUntil;                                         // the view is held along the chair's facing until this
        private static readonly AccessTools.FieldRef<vp_FPCamera, float> Yaw3P = AccessTools.FieldRefAccess<vp_FPCamera, float>("yaw3P");
        private static readonly AccessTools.FieldRef<vp_FPCamera, float> Pitch3P = AccessTools.FieldRefAccess<vp_FPCamera, float>("pitch3P");
        private static readonly AccessTools.FieldRef<vp_FPCamera, Vector3> CameraOffset3P = AccessTools.FieldRefAccess<vp_FPCamera, Vector3>("current3rdPersonOffset");
        private float handsFrom;                                        // the hands' own angle is read once the seated pose has settled
        private readonly Transform[] limbs = new Transform[4];          // by AvatarIKGoal
        private readonly Quaternion?[] natural = new Quaternion?[4];    // each end bone's own angle, relative to the body
        private static readonly string[] Ends = { "LeftFoot", "RightFoot", "LeftHand", "RightHand" };

        private static Animator Body(EntityAlive rider)
        {
            var model = rider.emodel.GetModelTransform();
            return model != null ? model.GetComponentInChildren<Animator>() : null;
        }

        private void Remember(EntityAlive rider, int goal)
        {
            var body = Body(rider);
            if (body == null) return;
            foreach (var bone in body.GetComponentsInChildren<Transform>())
            {
                if (bone.name != Ends[goal]) continue;
                natural[goal] = Quaternion.Inverse(body.transform.rotation) * bone.rotation;
                return;
            }
        }

        /// <summary>Puts the feet, and the hands where set, on points fixed to the chair, by the game's own limb placing (as on a vehicle's pedals and grips).</summary>
        public void Limbs()
        {
            if (!(attachedEntities[0] is EntityAlive rider)) return;
            var targets = new List<IKController.Target>();
            for (var goal = 0; goal < 4; goal++)
            {
                var isHand = goal >= 2;
                if (isHand && (!ChairSpike.Hand.HasValue || Time.time < handsFrom)) continue;
                if (!natural[goal].HasValue) Remember(rider, goal);
                if (!natural[goal].HasValue)
                {
                    Tbm.Log.Out($"Chair spike: the body has no {Ends[goal]} bone; not placed.");
                    continue;
                }

                var side = goal % 2 == 0 ? -1f : 1f;
                var at = isHand ? ChairSpike.Hand.Value : ChairSpike.Foot;
                var turned = isHand ? Quaternion.Euler(ChairSpike.HandTurn.x, ChairSpike.HandTurn.y * -side, ChairSpike.HandTurn.z * -side) : Quaternion.Euler(ChairSpike.Toe, 0f, 0f);
                if (limbs[goal] == null)
                {
                    limbs[goal] = new GameObject("tbmChair" + Ends[goal]).transform;
                    limbs[goal].SetParent(transform, false);
                }

                limbs[goal].localPosition = new Vector3(at.x * side, at.y, at.z);
                limbs[goal].localRotation = turned * natural[goal].Value;
                targets.Add(new IKController.Target { avatarGoal = (AvatarIKGoal)goal, transform = limbs[goal] });
            }

            var ik = rider.emodel.AddIKController();
            if (ik == null) return;
            ik.Cleanup(); // a limb no longer placed goes back to the pose's own
            ik.SetTargets(targets);
            if (System.Array.Exists(ik.rigConstraints, c => c.tbConstraint != null)) ik.ModifyRig(); // one not yet started places them itself when it does
        }
        private int reports = 6;

        /// <summary>Where the rider, the chair and the vehicles near it are: an excavator was seen to land on a sitter, and this says which of them moved.</summary>
        internal void Report(string when, Vector3 rider)
        {
            var text = new System.Text.StringBuilder($"Chair spike {when}: rider {rider}, chair {position}");
            foreach (var entity in world.Entities.list)
            {
                if (entity is EntityVehicle vehicle && (vehicle.position - position).sqrMagnitude < 60f * 60f)
                {
                    text.Append($"; {vehicle.EntityName} {vehicle.entityId} at {vehicle.position}, body {vehicle.PhysicsTransform.position + Origin.position}");
                }
            }

            Tbm.Log.Out(text.ToString());
        }

        public override void Awake()
        {
            world = GameManager.Instance.World;
            entityId = -1; // what the rider reports as "attached to": nothing another game could look up
            attachedEntities = new Entity[1];
            PhysicsTransform = transform; // standing up sets the layer of the seat's colliders (it has none); null throws and leaves the rider stuck
        }

        public void Setup(Vector3i at, BlockValue block, Vector3 riderAt, int sitPose, Vector3 move, float degrees)
        {
            chair = at;
            handsFrom = Time.time + 1f;
            aimUntil = Time.time + 0.3f; // long enough to outlast the switch to third person
            stoodAt = riderAt;
            position = ChairSpike.Centre(at);
            Apply(sitPose, move, degrees);
        }

        public void Apply(int sitPose, Vector3 move, float degrees)
        {
            pose = sitPose;
            offset = move;
            turn = degrees;
            Place();
            if (attachedEntities[0] is EntityAlive rider)
            {
                rider.SetVehiclePoseMode(pose);
                rider.ModelTransform.localPosition = offset;
            }
        }

        private void Place()
        {
            var block = world.GetBlock(chair);
            var facing = block.isair ? transform.rotation : block.Block.shape.GetRotation(block) * Quaternion.Euler(0f, turn, 0f);
            transform.SetPositionAndRotation(position - Origin.position, facing);
        }

        public override void Update()
        {
            var rider = attachedEntities[0] as EntityAlive;
            if (rider == null) return;
            if (rider.IsDead() || !ChairSpike.IsChair(world.GetBlock(chair)))
            {
                rider.SendDetach();
                return;
            }

            Place(); // every frame: the floating origin moves
            if (handsFrom > 0f && Time.time >= handsFrom)
            {
                handsFrom = 0f;
                if (ChairSpike.Hand.HasValue) Limbs();
            }

            if (reports > 0 && Time.time >= nextReport)
            {
                reports--;
                nextReport = Time.time + 1f;
                Report("seated", rider.transform.position + Origin.position);
            }
        }

        /// <summary>
        /// Called every frame for the local rider. While seated the game's third-person camera orbits a point that the thing sat on has to
        /// keep supplying (a vehicle does); without it the camera stays where it was and does not turn.
        /// </summary>
        public override void MoveByAttachedEntity(EntityPlayerLocal player)
        {
            var input = LocalPlayerUI.GetUIForPlayer(player)?.playerInput;
            if (input != null)
            {
                ChairSpike.CameraBack = Mathf.Clamp(ChairSpike.CameraBack - input.VehicleActions.Scroll.Value * 0.8f, ChairSpike.CameraNear, 6f);
            }

            player.vp_FPCamera.DrivingPosition = position - Origin.position + Vector3.up * 1.1f;
            player.vp_FPCamera.Position3rdPersonOffset = new Vector3(0f, 0.2f, ChairSpike.CameraBack); // up, and back along the look direction
            if (Time.time >= aimUntil) return;
            var camera = player.vp_FPCamera;
            Yaw3P(camera) = transform.eulerAngles.y + 180f; // from the point looked at back to the camera: behind the sitter
            Pitch3P(camera) = 0f;
            CameraOffset3P(camera) = camera.Position3rdPersonOffset; // there at once, not sliding in
        }

        public override int AttachEntityToSelf(Entity other, int slot)
        {
            slot = base.AttachEntityToSelf(other, slot);
            if (slot >= 0)
            {
                var rider = (EntityAlive)other;
                rider.SetVehiclePoseMode(pose);
                rider.transform.gameObject.layer = 24;
                rider.m_characterController.Enable(isEnabled: false);
                SeatedControls(rider, on: true);
                for (var goal = 0; goal < 2; goal++) Remember(rider, goal); // now, while the body still stands: flat feet
                Limbs();
            }

            return slot;
        }

        /// <summary>The vehicle controls are switched on while seated, as in a vehicle: they carry the camera zoom (wheel or pad).</summary>
        private static void SeatedControls(EntityAlive rider, bool on)
        {
            var ui = rider is EntityPlayerLocal local ? LocalPlayerUI.GetUIForPlayer(local) : null;
            if (ui == null || ui.playerInput == null) return;
            if (on) ui.ActionSetManager.Insert(ui.playerInput.VehicleActions, 1);
            else ui.ActionSetManager.Remove(ui.playerInput.VehicleActions, 1);
        }

        public override void DetachEntity(Entity other)
        {
            if (FindAttachSlot(other) < 0) return;
            var rider = (EntityAlive)other;
            rider.SetVehiclePoseMode(-1);
            SeatedControls(rider, on: false);
            rider.RemoveIKTargets();
            rider.SetModelLayer(rider.GetModelLayer(), force: true);
            rider.transform.gameObject.layer = 20;
            rider.ModelTransform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            rider.m_characterController.Enable(isEnabled: true);
            base.DetachEntity(other);
            Destroy(gameObject);
        }

        public override AttachedToEntitySlotInfo GetAttachedToInfo(int slot)
        {
            var info = new AttachedToEntitySlotInfo
            {
                bKeep3rdPersonModelVisible = true,
                bHolsterHeldItem = true,
                pitchRestriction = new Vector2(-30f, 30f),
                yawRestriction = new Vector2(-90f, 90f),
                enterParentTransform = transform,
                enterPosition = offset,
                enterRotation = Vector3.zero,
            };

            // Where to stand up: in front, either side, behind, and last where they stood before sitting.
            var yaw = transform.eulerAngles.y;
            foreach (var step in new[] { Vector3.forward, Vector3.right, Vector3.left, Vector3.back })
            {
                info.exits.Add(new AttachedToEntitySlotExit
                {
                    position = position + transform.TransformDirection(step) + Vector3.up * 0.02f,
                    rotation = new Vector3(0f, yaw, 0f),
                });
            }

            info.exits.Add(new AttachedToEntitySlotExit { position = stoodAt, rotation = new Vector3(0f, yaw, 0f) });
            return info;
        }

        public override void CleanupAssets()
        {
            // Nothing was loaded for it.
        }
    }
}
