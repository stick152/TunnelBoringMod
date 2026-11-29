using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The dry run: the route the carrier's queued program would bore from where it stands, walked offline with the same <see cref="PathWalker"/>
    /// the real job uses and kept as a list of cells. The map draws it as a ghost on the plan, and the profile shows it as the route "PREVIEW".
    /// It follows the queue on the tablet, and goes when the program starts or the queue is emptied. Host and single player only.
    /// </summary>
    public static class RoutePreview
    {
        public const string Id = "PREVIEW";
        private const int Limit = 3000;
        private const int MinY = 3; // the real job stays above the bedrock layer

        public static readonly List<Vector3i> Cells = new List<Vector3i>();
        public static Vector3i Start;
        public static int Version;
        public static bool Capped;
        public static int CarrierId;

        public static bool Has { get { return Cells.Count > 0; } }

        public static void Clear()
        {
            if (Cells.Count > 0)
            {
                Cells.Clear();
                Version++;
            }
        }

        /// <summary>Walk a program from where the carrier is, facing as it faces (to the nearest eighth of the compass).</summary>
        public static void Set(int carrierId, string programText)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer || string.IsNullOrEmpty(programText) || carrierId == 0)
            {
                Clear();
                return;
            }

            var world = GameManager.Instance.World;
            var vehicle = world != null ? world.GetEntity(carrierId) as EntityVehicle : null;
            BoreProgram program;
            string error;
            if (BoringJobs.CarrierHasJob(carrierId))
            {
                Clear();
                return;
            }

            if (vehicle == null || !BoreProgram.TryParse(programText, out program, out error) || !program.HasEnabled)
            {
                Clear();
                return;
            }

            var p = vehicle.position;
            var pos = new Vector3i(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y + 0.2f), Mathf.FloorToInt(p.z));
            var fwd = vehicle.PhysicsTransform != null ? vehicle.PhysicsTransform.forward : vehicle.transform.forward;
            var yaw = (((Mathf.RoundToInt(Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg / 45f) % 8) + 8) % 8) * 45.0;
            var walker = new PathWalker(program, new Cell(pos.x, pos.y, pos.z), yaw);
            Cells.Clear();
            CarrierId = carrierId;
            Start = pos;
            Capped = false;
            Cell cell;
            while (walker.TryNext(out cell))
            {
                if (Cells.Count >= Limit)
                {
                    Capped = true;
                    break;
                }

                // a slope that meets the bedrock layer ends there and the program goes on level, as the real job does
                Cells.Add(new Vector3i(cell.X, Math.Max(cell.Y, MinY), cell.Z));
            }

            Version++;
        }
    }
}
