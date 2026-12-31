using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE: the forklift's carriage and forks, one piece of the model, sliding up its mast. The arrow keys are the lift lever (back raises,
    /// forward lowers). Looks only: the forks have no collider and carry nothing.
    /// </summary>
    internal class DiggerForks : MonoBehaviour
    {
        private const float Top = 1.1f, Speed = 0.45f;   // metres of travel (the other forklift model has them 0.99 up), and a second

        // each level of detail's part, its modelled place, and a metre of the vehicle's up, in its parent
        private readonly List<(Transform At, Vector3 Home, Vector3 Up)> parts = new List<(Transform, Vector3, Vector3)>();
        private Transform vehicle;
        private float height;

        internal static void Split(Transform model, Transform vehicle, DiggerWheels cutter, Bounds limit)
        {
            var forks = model.gameObject.AddComponent<DiggerForks>();
            forks.vehicle = vehicle;
            var counts = cutter.Lift(model, box => limit.Contains(box.min) && limit.Contains(box.max), limit.center, "forks",
                (part, filter) => forks.parts.Add((part, part.localPosition, filter.transform.InverseTransformVector(vehicle.up))));
            Tbm.Log.Out("Digger spike forks: " + counts);
        }

        internal string Set(float to)
        {
            height = Mathf.Clamp(to, 0f, Top);
            Show();
            return "Forks " + height.ToString("0.00") + " m up.";
        }

        private void LateUpdate()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            if (player == null || player.AttachedToEntity == null || player.AttachedToEntity.transform != vehicle) return;
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            if (ui == null || ui.windowManager.IsInputActive() || ui.windowManager.IsModalWindowOpen()) return;
            var move = (Input.GetKey(KeyCode.DownArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.UpArrow) ? 1f : 0f);
            if (move != 0f) Set(height + move * Speed * Time.deltaTime);
        }

        private void Show()
        {
            foreach (var part in parts)
            {
                if (part.At != null) part.At.localPosition = part.Home + part.Up * height;
            }
        }
    }

    /// <summary>The game brings the heading you had on foot into the seat: on boarding, look where the seat faces instead.</summary>
    internal class DiggerBoarding : MonoBehaviour
    {
        internal DiggerSpike Owner;
        private bool wasAboard;
        private float facingUntil;   // held briefly, as the game sets its camera up over the first frames

        private void LateUpdate()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer() as EntityPlayerLocal;
            var aboard = player != null && Owner.Vehicle != null && player.AttachedToEntity == Owner.Vehicle;
            if (aboard && !wasAboard) facingUntil = Time.time + 0.5f;
            wasAboard = aboard;
            if (aboard && Time.time < facingUntil) Owner.Face(player, DiggerSpike.Digger == Owner);
        }
    }
}
