using System.Collections.Generic;
using InControl;
using UnityEngine;
using Act = TunnelBoringMod.ShakeMath.Act;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: what moves on the school bus, cut from the model's own shells (wheels, steering wheel and pedals are DiggerWheels').
    /// [ (left stick click) steps through the stop as a driver does: amber warning flashers; door open, stop arm out, red flashers;
    /// all shut. ] (right stick click) drops or shuts the windows. \ (d-pad right) is the wiper switch: by the rain, on, off.
    /// The door also opens for someone getting in or out. The hood tilts forward and the roof hatches lift by console command.
    /// The mud flaps swing back with speed. Looks only, and none of it is saved.
    /// </summary>
    internal class DiggerBus : MonoBehaviour
    {
        internal enum Stop { Shut, Warning, Open }

        private const float Fold = 85f, ArmOut = 90f, HoodUp = 45f, HatchUp = 25f, Sweep = 80f;   // degrees
        private const float Stroke = 0.65f;     // seconds each way, a wiper
        private const float Passing = 1.1f;     // seconds the door stands open for someone getting in or out
        private const float Blink = 0.45f;      // seconds each side stays lit
        private const float PaneShut = 2.04f, PaneOpen = 1.58f;   // the sliding panes' middles, on the model as built
        private const float DriverSlide = 0.36f;

        // hinges and pivots, on the model as built (right, up, forward)
        private static readonly Vector3 FrontHinge = new Vector3(0.93f, 1.04f, 2.73f), RearHinge = new Vector3(0.93f, 1.04f, 1.91f);
        private static readonly Vector3 ArmHinge = new Vector3(-1.96f, 1.015f, 1.96f);
        private static readonly Vector3 LeftWiper = new Vector3(-1.36f, 1.49f, 3.14f), RightWiper = new Vector3(0f, 1.49f, 3.14f);
        private static readonly Vector3 HoodHinge = new Vector3(-0.5f, -0.05f, 4.9f);

        private sealed class Part
        {
            public string Name;
            public Transform Moved;
            public Quaternion Rest = Quaternion.identity;
            public Vector3 At;          // where it sits, in the mesh's own space
            public Vector3 Axis;        // what it turns about, or the whole way it slides
            public Vector3 Middle;      // its middle, on the model as built
            public Renderer Lens;
            public Material[] Off;
        }

        private readonly List<Part> leaves = new List<Part>(), arms = new List<Part>(), wipers = new List<Part>(), panes = new List<Part>(),
            sliders = new List<Part>(), hatches = new List<Part>(), hoods = new List<Part>(), flaps = new List<Part>(), lamps = new List<Part>();
        private readonly Dictionary<string, Vector3> origins = new Dictionary<string, Vector3>();
        private readonly List<Object> made = new List<Object>();
        private Material red, amber;
        private Transform vehicle;
        private EntityVehicle driven;
        private float door, until, wiped, windows, hatch, hood, speed;
        private bool wasAboard;
        private Vector3 last;

        /// <summary>null: by the rain.</summary>
        internal bool? Wipers;

        internal Stop Stopping;
        private Stop shown;   // what the lamps and arm show: Stopping, or the shaker's
        internal bool WindowsOpen, HatchesOpen, HoodOpen;

        /// <summary><paramref name="at"/>: where the model's own origin is, seen from the vehicle's.</summary>
        internal static DiggerBus Split(Transform model, Transform vehicle, DiggerWheels cutter, Vector3 at)
        {
            var bus = model.gameObject.AddComponent<DiggerBus>();
            bus.vehicle = vehicle;
            bus.driven = vehicle.GetComponent<EntityVehicle>();
            bus.last = vehicle.position;
            var shader = Shader.Find("Standard");
            if (shader != null)
            {
                bus.red = bus.Lit(shader, new Color(1f, 0.05f, 0.02f));
                bus.amber = bus.Lit(shader, new Color(1f, 0.5f, 0f));
            }

            // every sliding pane, lamp, hatch and flap is a part of its own, named by its place
            var middles = new Dictionary<string, Vector3>();
            var counts = cutter.LiftMany(model, (box, triangles) =>
            {
                var name = Name(box.center - at, box.size, out var origin);
                if (name == null) return null;
                if (!bus.origins.ContainsKey(name))
                {
                    bus.origins[name] = origin;
                    middles[name] = box.center - at;
                }

                return name;
            }, name => at + bus.origins[name], (name, part, filter) => bus.Take(cutter, model, name, middles[name], part, filter));

            foreach (var mesh in counts)
            {
                var pieces = 0;
                foreach (var c in mesh.Value) pieces += c.Value;
                Tbm.Log.Out($"Digger spike bus: {mesh.Key}: {pieces} pieces in {mesh.Value.Count} parts");
            }

            Tbm.Log.Out($"Digger spike bus: {bus.leaves.Count} door leaf meshes, {bus.arms.Count} stop arm, {bus.wipers.Count} wipers, {bus.panes.Count} sliding panes, {bus.sliders.Count} driver window, {bus.lamps.Count} lamps, {bus.hatches.Count} hatches, {bus.hoods.Count} hood, {bus.flaps.Count} mud flaps");
            return bus;
        }

        private static string Key(Vector3 c) => $"{Mathf.RoundToInt(c.x * 5f)} {Mathf.RoundToInt(c.z * 5f)}";

        /// <summary>A piece's part, by its middle and size on the model as built, and that part's pivot; null stays on the body.</summary>
        private static string Name(Vector3 c, Vector3 size, out Vector3 origin)
        {
            origin = c;
            var out_ = Mathf.Abs(c.x + 0.5f);   // out from the bus's centre line
            // the door: two tall leaves and their glass, in the front of the right side
            if (c.x > 0.85f && c.z > 1.85f && c.z < 2.8f && size.y > 2f)
            {
                var rear = c.z < 2.32f;
                origin = rear ? RearHinge : FrontHinge;
                return rear ? "tbmLeaf rear" : "tbmLeaf front";
            }

            // the octagon on the left side
            if (c.x < -1.9f && c.y > 0.85f && c.y < 1.2f && size.y > 0.5f && size.z > 0.8f)
            {
                origin = ArmHinge;
                return "tbmArm";
            }

            if (size.z < 0.1f && c.z > 3.05f && c.z < 3.25f && c.y > 1.45f && c.y < 1.62f && size.x > 0.6f)
            {
                origin = c.x < -0.5f ? LeftWiper : RightWiper;
                return c.x < -0.5f ? "tbmWiper left" : "tbmWiper right";
            }

            if (out_ > 1.3f && size.x < 0.05f && c.y > 1.65f && c.y < 2.12f && size.y < 0.55f && size.z > 0.4f && c.z < 1.6f)
                return "tbmPane " + Key(c);

            // the driver's window: the pane nearer the front slides back
            if (c.x < -1.8f && c.y > 1.85f && c.y < 2f && size.y > 0.7f && size.z < 0.6f && c.z > 2.3f && c.z < 2.6f)
                return "tbmSlider";

            // the round lamps over the front and back windows
            if (c.y > 2.2f && size.x > 0.18f && size.x < 0.28f && size.y > 0.18f && size.y < 0.28f && size.z < 0.1f && Mathf.Abs(c.z) > 2.9f)
                return "tbmLamp " + Key(c);

            if (c.y > 2.75f && size.x > 1.3f && size.z > 0.5f && size.z < 0.7f)
            {
                origin = new Vector3(c.x, 2.85f, c.z + size.z / 2f);
                return "tbmHatch " + Key(c);
            }

            // the front clip: hood, fenders and grille in one
            if (c.z > 3.5f && size.x > 2.3f && size.y > 1.2f && size.z > 1.5f)
            {
                origin = HoodHinge;
                return "tbmHood";
            }

            if (c.y < 0f && size.z < 0.05f && size.x > 0.8f && c.z < -4f)
            {
                origin = new Vector3(c.x, c.y + size.y / 2f, c.z);
                return "tbmFlap " + Key(c);
            }

            return null;
        }

        private Material Lit(Shader shader, Color colour)
        {
            var material = new Material(shader) { color = colour };
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", colour * 3f);
            made.Add(material);
            return material;
        }

        private void Take(DiggerWheels cutter, Transform model, string name, Vector3 middle, Transform moved, MeshFilter filter)
        {
            System.Func<Vector3, Vector3> own = v => filter.transform.InverseTransformVector(vehicle.TransformVector(v));
            System.Func<Vector3, Vector3> about = v => own(v).normalized;
            var part = new Part { Name = name, Moved = moved, At = moved.localPosition, Middle = middle };
            if (name.StartsWith("tbmLeaf"))
            {
                // each about its outer edge, the inner edges going out
                var front = name.EndsWith("front");
                part.Axis = about(Vector3.up) * (front ? -1f : 1f);
                if (front)
                {
                    // modelled a little folded: shut is flat with the side
                    part.Rest = Quaternion.FromToRotation(own(new Vector3(0.1f, 0f, -0.38f)), own(new Vector3(0f, 0f, -0.393f)));
                    moved.localRotation = part.Rest;
                }

                leaves.Add(part);
            }
            else if (name == "tbmArm")
            {
                part.Axis = about(Vector3.up);
                arms.Add(part);
                Back(cutter, model, filter, moved, own);
            }
            else if (name.StartsWith("tbmWiper"))
            {
                part.Axis = about(Vector3.forward);
                wipers.Add(part);
            }
            else if (name.StartsWith("tbmPane"))
            {
                part.Axis = own(Vector3.up);   // one metre
                panes.Add(part);
            }
            else if (name == "tbmSlider")
            {
                part.Axis = own(Vector3.back * DriverSlide + Vector3.left * 0.02f);
                sliders.Add(part);
            }
            else if (name.StartsWith("tbmLamp"))
            {
                part.Lens = moved.GetComponent<MeshRenderer>();
                part.Off = part.Lens.sharedMaterials;
                lamps.Add(part);
            }
            else if (name.StartsWith("tbmHatch"))
            {
                part.Axis = about(Vector3.right);
                hatches.Add(part);
            }
            else if (name == "tbmHood")
            {
                part.Axis = about(Vector3.right);
                hoods.Add(part);
            }
            else
            {
                part.Axis = about(Vector3.right);
                flaps.Add(part);
            }
        }

        /// <summary>The stop sign is one face: a copy turned about its middle gives it the other, lettering the right way round.</summary>
        private void Back(DiggerWheels cutter, Transform model, MeshFilter filter, Transform sign, System.Func<Vector3, Vector3> own)
        {
            var mesh = sign.GetComponent<MeshFilter>().sharedMesh;
            var back = cutter.Copy(model, filter, sign, Instantiate(mesh), "tbmArmBack");
            back.SetParent(sign, false);
            var turn = Quaternion.AngleAxis(180f, own(Vector3.up).normalized);
            var middle = mesh.bounds.center;
            back.localRotation = turn;
            back.localPosition = middle - turn * middle;
        }

        internal string Doors(bool open)
        {
            Stopping = open ? Stop.Open : Stop.Shut;
            return Said();
        }

        internal string Warn()
        {
            Stopping = Stop.Warning;
            return Said();
        }

        private string Said()
        {
            return Stopping == Stop.Shut ? "Door shut, lights off." : Stopping == Stop.Warning ? "Amber warning flashers." : "Door open: stop arm out, red flashers.";
        }

        private void Update()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            var aboard = player != null && driven != null && player.AttachedToEntity == driven;
            if (aboard != wasAboard) until = Time.time + Passing;
            wasAboard = aboard;

            var ui = aboard ? LocalPlayerUI.GetUIForPlayer(player) : null;
            var free = ui != null && !ui.windowManager.IsInputActive() && !ui.windowManager.IsModalWindowOpen();
            var pad = InputManager.ActiveDevice;
            if (free && (Input.GetKeyDown(KeyCode.LeftBracket) || pad.LeftStickButton.WasPressed))
            {
                Stopping = (Stop)(((int)Stopping + 1) % 3);
                GameManager.ShowTooltip(player, Said());
            }

            if (free && (Input.GetKeyDown(KeyCode.RightBracket) || pad.RightStickButton.WasPressed)) WindowsOpen = !WindowsOpen;
            if (free && (Input.GetKeyDown(KeyCode.Backslash) || pad.DPadRight.WasPressed))
            {
                Wipers = Wipers == null ? true : Wipers == true ? false : (bool?)null;
                GameManager.ShowTooltip(player, Wipers == null ? "Wipers: with the rain" : Wipers == true ? "Wipers: on" : "Wipers: off");
            }

            var rig = driven != null ? VehicleShaker.Of(driven) : null;
            shown = rig?.Doing(Act.StopSigns) == true ? (Stop)ShakeMath.StopAt(rig.Into(Act.StopSigns)) : Stopping;
            door = Mathf.MoveTowards(door, shown == Stop.Open || Time.time < until || rig?.Open(Act.Doors) == true ? 1f : 0f, Time.deltaTime / 0.8f);
            windows = Mathf.MoveTowards(windows, WindowsOpen || rig?.Open(Act.Windows) == true ? 1f : 0f, Time.deltaTime / 0.7f);
            hatch = Mathf.MoveTowards(hatch, HatchesOpen || rig?.Open(Act.Windows) == true ? 1f : 0f, Time.deltaTime / 0.6f);
            hood = Mathf.MoveTowards(hood, HoodOpen || rig?.Open(Act.Hood) == true ? 1f : 0f, Time.deltaTime / 2f);

            var raining = WeatherManager.Instance != null && WeatherManager.Instance.GetCurrentRainfallPercent() > 0.05f;
            var wiping = rig?.Doing(Act.Wipers) == true || (Wipers ?? (aboard && raining));
            // a stroke under way is finished: they stop parked
            if (wiping || wiped > 0f)
            {
                wiped += Time.deltaTime / Stroke;
                if (wiped >= 2f) wiped = wiping ? wiped - 2f : 0f;
            }

            var moved = vehicle.position - last;
            last = vehicle.position;
            var forward = Vector3.Dot(moved, vehicle.forward);
            var now = Mathf.Abs(forward) > 3f || Time.deltaTime <= 0f ? 0f : forward / Time.deltaTime;   // a jump is not driving
            // on the shaker the mud flaps swing as if it were going
            speed = Mathf.Lerp(speed, rig != null ? rig.Spin / 36f : now, Time.deltaTime * 4f);
        }

        private void LateUpdate()
        {
            foreach (var p in leaves) Turn(p, door * Fold);
            foreach (var p in arms) Turn(p, (shown == Stop.Open ? door : 0f) * ArmOut);
            var across = Sweep * (0.5f - 0.5f * Mathf.Cos(wiped * Mathf.PI));
            foreach (var p in wipers) Turn(p, across);
            foreach (var p in hatches) Turn(p, hatch * HatchUp);
            foreach (var p in hoods) Turn(p, hood * HoodUp);
            foreach (var p in flaps) Turn(p, Mathf.Clamp(speed * 3f, -15f, 35f));
            foreach (var p in sliders)
            {
                if (p.Moved != null) p.Moved.localPosition = p.At + p.Axis * windows;
            }

            var height = Mathf.Lerp(PaneShut, PaneOpen, windows);
            foreach (var p in panes)
            {
                if (p.Moved != null) p.Moved.localPosition = p.At + p.Axis * (height - p.Middle.y);
            }

            var left = (int)(Time.time / Blink) % 2 == 0;
            foreach (var p in lamps)
            {
                if (p.Lens == null) continue;
                var out_ = p.Middle.x + 0.5f;
                var outer = Mathf.Abs(out_) > 0.93f;   // red outside, amber inside
                var lit = shown == (outer ? Stop.Open : Stop.Warning) && (out_ < 0f) == left;
                var lens = outer ? red : amber;
                if (!lit || lens == null) p.Lens.sharedMaterials = p.Off;
                else
                {
                    var all = new Material[p.Off.Length];
                    for (var i = 0; i < all.Length; i++) all[i] = lens;
                    p.Lens.sharedMaterials = all;
                }
            }
        }

        private static void Turn(Part p, float degrees)
        {
            if (p.Moved != null) p.Moved.localRotation = Quaternion.AngleAxis(degrees, p.Axis) * p.Rest;
        }

        private void OnDestroy()
        {
            foreach (var thing in made) Destroy(thing);
        }
    }
}
