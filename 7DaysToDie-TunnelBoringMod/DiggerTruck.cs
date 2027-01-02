using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using InControl;
using UnityEngine;
using Act = TunnelBoringMod.ShakeMath.Act;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the farm truck's cab parts (and the army truck's, the same cab), cut from the model's own shells: two doors on their front hinges, two top-hung wipers and two pedals
    /// (wheels and steering wheel are DiggerWheels'); and its flatbed, the model's side rails taken off, which carries the pallets a forklift
    /// sets on it (written to a file in the save; single player). Cab parts are looks only. The driver's door swings as they get in or out, [ and ] open and shut the
    /// left and right door from the seat (the left and right stick clicks), and \ (d-pad right) is the wiper switch: by the rain, on, off.
    /// The army truck keeps its side boards, carries no pallets, and its canvas can be taken off (not saved).
    /// </summary>
    internal class DiggerTruck : MonoBehaviour
    {
        private const float Open = 70f;         // degrees
        private const float DoorSpeed = 140f;   // degrees a second
        private const float Passing = 1.1f;     // seconds the door stands open for someone getting in or out
        private const float Sweep = 80f;        // degrees from parked
        private const float Stroke = 0.65f;     // seconds each way
        private const float PedalTravel = 0.035f;

        private sealed class Part
        {
            public Transform Moved;
            public Quaternion Rest;     // parked: a bent wiper is laid on the glass first
            public Vector3 At, Axis;    // in the mesh's own space: where it sits, and what it turns about or slides along
            public int Side;            // 0 left, 1 right
        }

        // the pieces, by their middles on the model as built (right, up, forward)
        private static readonly Vector3 LeftHinge = new Vector3(-0.69f, 1.5f, 1.75f), RightHinge = new Vector3(0.69f, 1.5f, 1.75f);
        private static readonly Vector3 LeftPivot = new Vector3(-0.127f, 2.057f, 1.748f), RightPivot = new Vector3(0.209f, 2.058f, 1.752f);
        private static readonly Vector3 LeftTip = new Vector3(-0.437f, 1.913f, 1.902f);

        private readonly List<Part> doors = new List<Part>(), wipers = new List<Part>(), pedals = new List<Part>();
        private readonly float[] angle = new float[2], until = new float[2];
        private readonly bool[] held = new bool[2];   // left open with its key
        private readonly float[] pressed = new float[2];
        private Transform vehicle;
        private EntityVehicle driven;
        private float wiped;
        private bool canvas;        // the army truck
        private readonly List<GameObject> covers = new List<GameObject>();   // its canvas, one for each level of detail
        private bool wasAboard;

        /// <summary>null: by the rain.</summary>
        internal bool? Wipers;

        /// <summary><paramref name="at"/>: where the model's own origin is, seen from the vehicle's.</summary>
        internal static DiggerTruck Split(Transform model, Transform vehicle, DiggerWheels cutter, Vector3 at, bool canvas)
        {
            var truck = model.gameObject.AddComponent<DiggerTruck>();
            truck.vehicle = vehicle;
            truck.canvas = canvas;
            truck.driven = vehicle.GetComponent<EntityVehicle>();
            var counts = cutter.LiftMany(model, (box, triangles) => Name(box.center - at, box.size, canvas),
                name => at + Origin(name),
                (name, part, filter) => truck.Take(name, part, filter));
            foreach (var mesh in counts)
            {
                var found = new List<string>();
                foreach (var c in mesh.Value) found.Add(c.Key + " " + c.Value);
                Tbm.Log.Out($"Digger spike truck: {mesh.Key}: {string.Join(", ", found)}");
            }

            return truck;
        }

        private static string Name(Vector3 c, Vector3 size, bool canvas)
        {
            // the canvas: the one big sheet over the bed (the hoops under it are thin, and stay)
            if (canvas && size.x > 2.3f && size.z > 3f && size.y > 0.7f && c.y > 1.7f && c.y < 2.2f) return "tbmCover";
            var x = Mathf.Abs(c.x);
            var side = c.x < 0f ? "left" : "right";
            // the bed's side rails and their posts (the front corner posts stay, holding the headboard)
            if (!canvas && x > 0.9f && size.x < 0.15f && c.y > 1.5f && c.y < 2f && c.z < 0.55f && c.z > -2.75f) return "tbmRail " + side;
            // a tall thin panel in the side of the cab
            if (x > 0.6f && x < 0.75f && size.x < 0.1f && size.y > 1f && c.z > 1.2f && c.z < 1.55f) return "tbmDoor " + side;
            // a thin blade above the windscreen
            if (c.y > 1.9f && c.y < 2.05f && c.z > 1.7f && c.z < 1.9f && x > 0.2f && x < 0.45f && size.x > 0.25f && size.y < 0.25f) return "tbmWiper " + side;
            // the two pedals and their rods, under the dashboard on the driver's side
            if (c.x < -0.15f && c.x > -0.48f && c.y > 0.95f && c.y < 1.08f && c.z > 1.6f && c.z < 1.75f && size.y < 0.1f) return c.x < -0.3f ? "tbmPedal brake" : "tbmPedal gas";
            return null;
        }

        private static Vector3 Origin(string name)
        {
            if (name.StartsWith("tbmDoor")) return name.EndsWith("left") ? LeftHinge : RightHinge;
            if (name.StartsWith("tbmWiper")) return name.EndsWith("left") ? LeftPivot : RightPivot;
            return Vector3.zero;
        }

        private void Take(string name, Transform moved, MeshFilter filter)
        {
            if (name.StartsWith("tbmRail"))
            {
                moved.gameObject.SetActive(false);
                return;
            }

            if (name == "tbmCover")
            {
                covers.Add(moved.gameObject);
                return;
            }

            System.Func<Vector3, Vector3> own = v => filter.transform.InverseTransformVector(vehicle.TransformVector(v));
            var part = new Part { Moved = moved, Rest = Quaternion.identity, At = moved.localPosition, Side = name.EndsWith("right") ? 1 : 0 };
            if (name.StartsWith("tbmDoor"))
            {
                // about the upright: turned this way, the back edge goes out
                part.Axis = own(Vector3.up).normalized * (part.Side == 0 ? 1f : -1f);
                doors.Add(part);
            }
            else if (name.StartsWith("tbmWiper"))
            {
                // about the windscreen's face, each swinging in towards the middle
                part.Axis = own(Vector3.forward).normalized * (part.Side == 0 ? 1f : -1f);
                if (part.Side == 0)
                {
                    var out_ = LeftTip - LeftPivot;
                    part.Rest = Quaternion.FromToRotation(own(out_), own(new Vector3(out_.x, out_.y, 0f).normalized * out_.magnitude));
                    moved.localRotation = part.Rest;
                }

                wipers.Add(part);
            }
            else
            {
                part.Side = name.EndsWith("gas") ? 1 : 0;
                part.Axis = own(new Vector3(0f, -0.6f, 0.8f) * PedalTravel);
                pedals.Add(part);
            }
        }

        private readonly List<PalletStack> aboard = new List<PalletStack>();
        private bool restored;

        private static string FilePath => Path.Combine(Tbm.SaveDir, "tbm-truckload.txt");

        internal bool Has(PalletStack stack) => aboard.Any(a => a.Holder == stack.Holder);

        /// <summary>The pallets on the bed under this point (where Unity has it), if any.</summary>
        internal PalletStack At(Vector3 point)
        {
            var p = transform.InverseTransformPoint(point);
            return aboard.FirstOrDefault(a => a.Holder != null && a.Holder.childCount > 0 && Mathf.Abs(a.Holder.localPosition.x - p.x) < 0.7f && Mathf.Abs(a.Holder.localPosition.z - p.z) < 0.7f);
        }

        /// <summary>
        /// A load is being lowered. False: not over this truck. Else it is the truck's: taken (see Has) once it is down to the floor of a
        /// free place, and <paramref name="why"/> it isn't.
        /// </summary>
        internal bool SetDown(PalletStack stack, out string why)
        {
            why = null;
            var p = transform.InverseTransformPoint(stack.Holder.position);
            if (!TruckBed.Near(p.x, p.z)) return false;
            if (canvas)
            {
                why = "Over the army truck: it takes no pallets";
                return true;
            }

            if (!TruckBed.Place(p.x, p.z, out var x, out var z))
            {
                why = "Over the truck: not fully on the bed";
                return true;
            }

            if (aboard.Any(a => TruckBed.Overlaps(x, z, a.Holder.localPosition.x, a.Holder.localPosition.z)))
            {
                why = "Over the truck: that place is taken";
                return true;
            }

            if (p.y > TruckBed.Floor + 0.01)
            {
                why = "Over the bed: lower to set it down";
                return true;
            }

            if (p.y < TruckBed.Floor - 0.2) return true;   // lower than the bed: not a way onto it
            var yaw = (Quaternion.Inverse(transform.rotation) * stack.Holder.rotation).eulerAngles.y;
            stack.Holder.SetParent(transform, true);
            stack.Holder.localPosition = new Vector3((float)x, (float)TruckBed.Floor, (float)z);
            stack.Holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
            aboard.Add(stack);
            Save();
            return true;
        }

        /// <summary>A forklift has taken these off.</summary>
        internal void Release(PalletStack stack)
        {
            aboard.Remove(stack);
            Save();
        }

        private string Id => driven.entityId.ToString(CultureInfo.InvariantCulture);

        /// <summary>One line for each place taken: the truck's id, where and how it stands, then the blocks.</summary>
        private void Save()
        {
            var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).Where(l => l.Split('|')[0] != Id).ToList() : new List<string>();
            foreach (var a in aboard)
            {
                var at = a.Holder.localPosition;
                var sits = string.Join(",", new[] { at.x, at.y, at.z, a.Holder.localEulerAngles.y, a.Settle }.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                lines.Add(string.Join("|", new[] { Id, sits }.Concat(PalletStack.Write(a.Cargo))));
            }

            File.WriteAllLines(FilePath, lines);
        }

        private void Restore()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var fields in File.ReadAllLines(FilePath).Select(l => l.Split('|')).Where(f => f[0] == Id))
                {
                    var sits = fields[1].Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                    var cargo = PalletStack.Read(fields.Skip(2));
                    if (cargo.Count == 0) continue;
                    var holder = PalletStack.Show(cargo, transform.position, null, gameObject.layer, sits[4]);
                    holder.SetParent(transform, false);
                    holder.localPosition = new Vector3(sits[0], sits[1], sits[2]);
                    holder.localRotation = Quaternion.Euler(0f, sits[3], 0f);
                    aboard.Add(new PalletStack { Holder = holder, Cargo = cargo, Settle = sits[4] });
                }

                if (aboard.Count > 0) Tbm.Log.Out($"Farm truck: still carrying {string.Join("; ", aboard.Select(a => a.Names))} from last time");
            }
            catch (System.Exception e)
            {
                Tbm.Log.Out($"Farm truck: could not read {FilePath}: {e.Message}");
            }
        }

        private bool coverOn = true, coverShown = true;

        internal string Cover(bool on)
        {
            if (covers.Count == 0) return "This truck has no cover.";
            coverOn = coverShown = on;
            foreach (var cover in covers) cover.SetActive(on);
            return on ? "Cover on." : "Cover off.";
        }

        internal string Doors(bool open)
        {
            held[0] = held[1] = open;
            return open ? "Doors open." : "Doors shut.";
        }

        private void Update()
        {
            if (!restored && driven != null && GameManager.Instance?.World != null)
            {
                restored = true;
                Restore();
            }

            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            var aboard = player != null && driven != null && player.AttachedToEntity == driven;
            if (aboard != wasAboard) until[0] = Time.time + Passing;
            wasAboard = aboard;

            var ui = aboard ? LocalPlayerUI.GetUIForPlayer(player) : null;
            var free = ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
            var pad = InputManager.ActiveDevice;
            if (free && (Input.GetKeyDown(KeyCode.LeftBracket) || pad.LeftStickButton.WasPressed)) held[0] = !held[0];
            if (free && (Input.GetKeyDown(KeyCode.RightBracket) || pad.RightStickButton.WasPressed)) held[1] = !held[1];
            if (free && (Input.GetKeyDown(KeyCode.Backslash) || pad.DPadRight.WasPressed))
            {
                Wipers = Wipers == null ? true : Wipers == true ? false : (bool?)null;
                GameManager.ShowTooltip(player, Wipers == null ? "Wipers: with the rain" : Wipers == true ? "Wipers: on" : "Wipers: off");
            }

            var rig = driven != null ? VehicleShaker.Of(driven) : null;
            var drive = rig != null ? rig.Throttle : free && player.movementInput != null ? player.movementInput.moveForward : 0f;

            var cover = coverOn && rig?.Open(Act.Tailgate) != true;
            if (cover != coverShown)
            {
                coverShown = cover;
                foreach (var one in covers) one.SetActive(cover);
            }
            pressed[0] = Mathf.MoveTowards(pressed[0], drive < -0.1f ? 1f : 0f, Time.deltaTime * 6f);
            pressed[1] = Mathf.MoveTowards(pressed[1], drive > 0.1f ? 1f : 0f, Time.deltaTime * 6f);

            for (var side = 0; side < 2; side++)
            {
                angle[side] = Mathf.MoveTowards(angle[side], held[side] || Time.time < until[side] || rig?.Open(Act.Doors) == true ? Open : 0f, DoorSpeed * Time.deltaTime);
            }

            var raining = WeatherManager.Instance != null && WeatherManager.Instance.GetCurrentRainfallPercent() > 0.05f;
            var wiping = rig?.Doing(Act.Wipers) == true || (Wipers ?? (aboard && raining));
            // a stroke under way is finished: they stop parked
            if (wiping || wiped > 0f)
            {
                wiped += Time.deltaTime / Stroke;
                if (wiped >= 2f) wiped = wiping ? wiped - 2f : 0f;
            }
        }

        private void LateUpdate()
        {
            foreach (var door in doors)
            {
                if (door.Moved != null) door.Moved.localRotation = Quaternion.AngleAxis(angle[door.Side], door.Axis);
            }

            var across = Sweep * (0.5f - 0.5f * Mathf.Cos(wiped * Mathf.PI));
            foreach (var wiper in wipers)
            {
                if (wiper.Moved != null) wiper.Moved.localRotation = Quaternion.AngleAxis(across, wiper.Axis) * wiper.Rest;
            }

            foreach (var pedal in pedals)
            {
                if (pedal.Moved != null) pedal.Moved.localPosition = pedal.At + pedal.Axis * pressed[pedal.Side];
            }
        }
    }
}
