using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Shape = TunnelBoringMod.Truck4x4PlowShape;
using Act = TunnelBoringMod.ShakeMath.Act;

namespace TunnelBoringMod
{
    /// <summary>
    /// The trial 4x4's V-plow: the whole of it lifts about its pins on the truck, each wing swings on the centre post, and the four rams follow,
    /// opening like telescopes. With it down and the truck going forward it pushes: see <see cref="Truck4x4PlowWork"/>.
    /// </summary>
    internal class Truck4x4Plow : MonoBehaviour
    {
        // degrees about the pins: the cutting edge on the ground, as modelled (10 cm up), and 25 cm up
        private const float Down = 4.7f, Carried = 0f, Raised = -12.5f;
        private const float LiftSpeed = 12f, WingSpeed = 15f;   // degrees a second, set by eye
        private static readonly Vector3 Pins = new Vector3(0f, 0.673f, 2.196f), Post = new Vector3(0f, 0f, Shape.PostZ);

        private sealed class Ram
        {
            public float Side;
            public bool Upper;
            // each moves rigidly along the ram: the share of the lengthening it takes
            public readonly List<(Transform part, float share, bool slides)> Parts = new List<(Transform, float, bool)>();
        }

        private Transform lifted;
        private EntityVehicle driven;
        private Truck4x4PlowWork work;
        private readonly List<Transform> leftWing = new List<Transform>(), rightWing = new List<Transform>();
        private readonly List<Ram> rams = new List<Ram>();
        private readonly List<Mesh> made = new List<Mesh>();
        private float lift = Carried, liftTo = Carried;
        private Vector2 wings = new Vector2(Shape.Modelled, Shape.Modelled), wingsTo = new Vector2(Shape.Modelled, Shape.Modelled);

        internal void Drive(EntityVehicle vehicle) => driven = vehicle;

        internal bool Fitted => lifted != null && lifted.gameObject.activeInHierarchy;

        /// <summary>Cuts one level of detail of the plow into what moves.</summary>
        internal void Cut(MeshFilter filter, LODGroup group)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            lifted = filter.transform.parent;

            var positions = MeshCopy.Positions(mesh);
            var left = new List<int>();
            var right = new List<int>();
            var frame = new List<int>();
            var found = new List<(int[] corners, float side, bool upper)>();
            foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var hi = -lo;
                foreach (var v in piece.Corners)
                {
                    var at = new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]);
                    lo = Vector3.Min(lo, at);
                    hi = Vector3.Max(hi, at);
                }

                var kind = Shape.Match(lo.x, lo.y, lo.z, hi.x, hi.y, hi.z);
                if (kind == Shape.Piece.Ram) found.Add((piece.Corners.ToArray(), Mathf.Sign(lo.x), lo.y > 0.6f));
                else (kind == Shape.Piece.LeftBlade ? left : kind == Shape.Piece.RightBlade ? right : frame).AddRange(piece.Corners);
            }

            if (left.Count > 0) leftWing.Add(Mitred(Part(filter, renderer, group, "tbm4x4 plow left", left), false));
            if (right.Count > 0) rightWing.Add(Mitred(Part(filter, renderer, group, "tbm4x4 plow right", right), true));
            foreach (var one in found) Add(filter, renderer, group, one.corners, one.side, one.upper);

            var rest = MeshCopy.Subset(mesh, frame, Vector3.zero, mesh.name);
            made.Add(rest);
            filter.sharedMesh = rest;
            Tbm.Log.Out($"4x4: {mesh.name}: left wing {left.Count / 3}, right wing {right.Count / 3}, rams {found.Count}, frame {frame.Count / 3} triangles");
        }

        /// <summary>The wing's inner edge cut back so the two do not run into each other with the blade straight.</summary>
        private static Transform Mitred(Transform wing, bool right)
        {
            var mesh = wing.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            for (var i = 0; i < vertices.Length; i++)
            {
                var to = Shape.Mitre(right, vertices[i].x, vertices[i].z);
                vertices[i] = new Vector3(to.x, vertices[i].y, to.z);
            }

            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            return wing;
        }

        private readonly List<GameObject> bumper = new List<GameObject>(), stubs = new List<GameObject>();

        /// <summary>
        /// Takes the push bumper out of one level of detail of the truck's body, to be hidden while the plow is on. Its lowest crossbar is copied,
        /// short and turned fore and aft, to carry the bar the plow hangs on, which the bumper's side plates held.
        /// </summary>
        internal void CutBumper(MeshFilter filter, LODGroup group)
        {
            var mesh = filter.sharedMesh;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null) return;

            var positions = MeshCopy.Positions(mesh);
            var gone = new List<int>();
            var rest = new List<int>();
            int[] bar = null;
            foreach (var piece in MeshPieces.Find(positions, MeshCopy.Triangles(mesh), 0.001f))
            {
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var hi = -lo;
                foreach (var v in piece.Corners)
                {
                    var at = new Vector3(positions[v * 3], positions[v * 3 + 1], positions[v * 3 + 2]);
                    lo = Vector3.Min(lo, at);
                    hi = Vector3.Max(hi, at);
                }

                if (!Shape.Bumper(lo.x, lo.y, lo.z, hi.x, hi.y, hi.z))
                {
                    rest.AddRange(piece.Corners);
                    continue;
                }

                gone.AddRange(piece.Corners);
                if (lo.y > 0.7f && hi.y < 0.82f && hi.x - lo.x > 0.8f) bar = piece.Corners.ToArray();
            }

            if (gone.Count == 0) return;
            bumper.Add(Part(filter, renderer, group, "tbm4x4 push bumper", gone).gameObject);
            if (bar != null)
            {
                foreach (var side in new[] { -0.43f, 0.43f }) stubs.Add(Stub(filter, renderer, group, bar.ToList(), side).gameObject);
            }

            var left = MeshCopy.Subset(mesh, rest, Vector3.zero, mesh.name);
            made.Add(left);
            filter.sharedMesh = left;
            Tbm.Log.Out($"4x4: {mesh.name}: push bumper {gone.Count / 3} triangles");
        }

        /// <summary>The crossbar drawn short, from the end of the truck's own support to the plow's bar.</summary>
        private Transform Stub(MeshFilter filter, MeshRenderer renderer, LODGroup group, List<int> bar, float x)
        {
            var part = Part(filter, renderer, group, "tbm4x4 plow stub", bar);
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var bounds = mesh.bounds;
            Vector3 from = new Vector3(x, 0.72f, 2.08f), to = new Vector3(x, Pins.y, Pins.z);
            var turn = Quaternion.FromToRotation(Vector3.right, to - from);
            var length = (to - from).magnitude / bounds.size.x;
            for (var i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i] - bounds.center;
                v.x *= length;
                vertices[i] = (from + to) / 2f + turn * v;
            }

            for (var i = 0; i < normals.Length; i++) normals[i] = turn * normals[i];
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            return part;
        }

        private Transform Part(MeshFilter filter, MeshRenderer renderer, LODGroup group, string name, List<int> corners)
        {
            var cut = MeshCopy.Subset(filter.sharedMesh, corners, Vector3.zero, filter.sharedMesh.name + " " + name);
            made.Add(cut);
            return DiggerWheels.Part(filter, renderer, group, name, Vector3.zero, cut);
        }

        /// <summary>
        /// A ram is a thin rod from the frame into a fat barrel on the wing. Neither is ever stretched: the barrel goes with the wing, and as the ram
        /// lengthens two thinner copies of it come out of it, and a second length of rod, so it opens out like a telescope.
        /// </summary>
        private void Add(MeshFilter filter, MeshRenderer renderer, LODGroup group, int[] corners, float side, bool upper)
        {
            var positions = MeshCopy.Positions(filter.sharedMesh);
            Vector3 foot = Mirrored(Shape.Foot(upper), side), along = Mirrored(Shape.Eye(upper), side) - foot;
            float length = along.magnitude;
            var line = along / length;

            var still = new List<int>();     // the eye on the frame and the rod
            var gone = new List<int>();      // the barrel and the eye on the wing
            var rod = new List<int>();       // the rod's own tube
            var barrel = new List<int>();    // the barrel without the eye
            for (var i = 0; i + 2 < corners.Length; i += 3)
            {
                float near = float.MaxValue, far = float.MinValue;
                for (var k = 0; k < 3; k++)
                {
                    var v = corners[i + k] * 3;
                    var on = Vector3.Dot(new Vector3(positions[v], positions[v + 1], positions[v + 2]) - foot, line);
                    near = Mathf.Min(near, on);
                    far = Mathf.Max(far, on);
                }

                var three = new[] { corners[i], corners[i + 1], corners[i + 2] };
                (near < 0.1f ? still : gone).AddRange(three);
                if (near < 0.1f && far > 0.2f) rod.AddRange(three);
                if (near > 0.2f && far < length - 0.04f) barrel.AddRange(three);
            }

            var ram = new Ram { Side = side, Upper = upper };
            void Piece(List<int> of, string name, float share, bool slides, float thick)
            {
                if (of.Count == 0) return;
                var part = Part(filter, renderer, group, name, of);
                if (thick < 1f) Thin(part.GetComponent<MeshFilter>().sharedMesh, foot, line, thick);
                ram.Parts.Add((part, share, slides));
            }

            Piece(still, "tbm4x4 plow rod", 0f, false, 1f);
            Piece(gone, "tbm4x4 plow barrel", 1f, false, 1f);
            Piece(rod, "tbm4x4 plow rod out", 1f / 3f, true, 0.96f);
            Piece(barrel, "tbm4x4 plow stage 1", 2f / 3f, false, 0.92f);
            Piece(barrel, "tbm4x4 plow stage 2", 1f / 3f, false, 0.85f);
            rams.Add(ram);
        }

        /// <summary>Draws a tube in about its own line.</summary>
        private static void Thin(Mesh mesh, Vector3 on, Vector3 line, float by)
        {
            var vertices = mesh.vertices;
            for (var i = 0; i < vertices.Length; i++)
            {
                var middle = on + line * Vector3.Dot(vertices[i] - on, line);
                vertices[i] = middle + (vertices[i] - middle) * by;
            }

            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }

        private static Vector3 Mirrored((float x, float y, float z) p, float side) => new Vector3(side * p.x, p.y, p.z);

        /// <summary><c>tbm 4x4 plow up|down|carry|straight|v|left|right</c>.</summary>
        internal string Work(string word)
        {
            if (!Fitted) return "4x4: no plow fitted: put the plow mod in this truck.";
            var pose = Shape.Wings(word);
            if (pose != null)
            {
                wingsTo = new Vector2(pose.Value.left, pose.Value.right);
                return "4x4: plow " + (word == "v" ? "in the V." : word == "straight" ? "straight." : "angled " + word + ".");
            }

            if (word == "up") liftTo = Raised;
            else if (word == "down") liftTo = Down;
            else if (word == "carry") liftTo = Carried;
            else return "tbm 4x4 plow up|down|carry|straight|v|left|right";
            return word == "up" ? "4x4: plow up." : word == "down" ? "4x4: plow down." : "4x4: plow carried.";
        }

        // how it was before the shaker took it, and which of its poses the shaker last asked for
        private (float lift, Vector2 wings)? before;
        private int posed = -1;

        private void Shaken(VehicleShaker rig)
        {
            if (rig != null && rig.Doing(Act.Plow) && Fitted)
            {
                if (before == null) before = (liftTo, wingsTo);
                var pose = (int)(rig.Into(Act.Plow) / ShakeMath.PlowEvery) % ShakeMath.PlowPoses.Length;
                if (pose == posed) return;
                posed = pose;
                Work(ShakeMath.PlowPoses[pose]);
                return;
            }

            if (before == null) return;
            (liftTo, wingsTo) = before.Value;
            before = null;
            posed = -1;
        }

        private void LateUpdate()
        {
            if (lifted == null) return;
            var rig = VehicleShaker.Of(driven);
            Shaken(rig);
            var on = Fitted;
            foreach (var part in bumper)
            {
                if (part.activeSelf == on) part.SetActive(!on);
            }

            foreach (var part in stubs)
            {
                if (part.activeSelf != on) part.SetActive(on);
            }

            var dt = Time.deltaTime;
            if (driven != null && Fitted && rig == null)
            {
                if (work == null) work = new Truck4x4PlowWork(driven, transform);
                work.Gather(lifted, wings, lift == Down && liftTo == Down);
            }
            if (lift != liftTo)
            {
                lift = Mathf.MoveTowards(lift, liftTo, LiftSpeed * dt);
                var tip = Quaternion.AngleAxis(lift, Vector3.right);
                lifted.localRotation = tip;
                lifted.localPosition = Pins - tip * Pins;
            }

            if (wings == wingsTo) return;
            wings.x = Mathf.MoveTowards(wings.x, wingsTo.x, WingSpeed * dt);
            wings.y = Mathf.MoveTowards(wings.y, wingsTo.y, WingSpeed * dt);
            // about the upright post; the left wing comes forward turning one way, the right one the other
            var left = Quaternion.AngleAxis(Shape.Modelled - wings.x, Vector3.up);
            var right = Quaternion.AngleAxis(wings.y - Shape.Modelled, Vector3.up);
            Swing(leftWing, left);
            Swing(rightWing, right);
            foreach (var ram in rams) Reach(ram, ram.Side < 0f ? left : right);
        }

        private void FixedUpdate()
        {
            work?.Resist(Time.fixedDeltaTime);
        }

        private static void Swing(List<Transform> parts, Quaternion turn)
        {
            foreach (var part in parts)
            {
                if (part == null) continue;
                part.localRotation = turn;
                part.localPosition = Post - turn * Post;
            }
        }

        /// <summary>A ram from its eye on the frame to its eye on the wing: turned about the one to point at the other, and drawn out to reach it.</summary>
        private static void Reach(Ram ram, Quaternion wing)
        {
            var foot = Mirrored(Shape.Foot(ram.Upper), ram.Side);
            var eye = Mirrored(Shape.Eye(ram.Upper), ram.Side);
            var now = Post + wing * (eye - Post);
            var along = eye - foot;
            var turn = Quaternion.FromToRotation(along, now - foot);
            var longer = (now - foot).magnitude - along.magnitude;
            var line = along.normalized;
            foreach (var (part, share, slides) in ram.Parts)
            {
                if (part == null) continue;
                // the stages go with the barrel when the ram is shorter than modelled; the second length of rod stays put
                var on = slides ? Mathf.Max(longer, 0f) * share : longer >= 0f ? longer * share : share > 0f ? longer : 0f;
                part.localRotation = turn;
                part.localPosition = foot - turn * foot + turn * line * on;
            }
        }

        private void OnDestroy()
        {
            foreach (var mesh in made) Destroy(mesh);
        }
    }
}
