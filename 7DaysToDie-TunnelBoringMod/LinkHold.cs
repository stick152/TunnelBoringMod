using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A drone out of radio range hovers where it is and carries on when the link returns (carriers and diggers keep running their program: they are
    /// not flown from the laptop). The laptop shell models the radio; with no shell installed the link is always there.
    /// </summary>
    internal static class LinkHold
    {
        private const float Regain = 0.05f; // a little margin so a drone on the edge of range does not stutter
        private static bool lost;

        /// <summary>True while the drone at this place has no link: the caller holds it still instead of flying on.</summary>
        public static bool Lost(Vector3 pos)
        {
            var s = LaptopDevices.Link(pos);
            var now = s <= 0f || (lost && s < Regain);
            if (now != lost)
            {
                lost = now;
                Tbm.Log.Out(now ? "Drone link lost: the drone hovers." : "Drone link regained: the drone flies on.");
                var world = GameManager.Instance != null ? GameManager.Instance.World : null;
                var me = world != null ? world.GetPrimaryPlayer() : null;
                if (me != null)
                {
                    GameManager.ShowTooltip(me, now ? "Drone link lost: it hovers until the link returns." : "Drone link regained.");
                }
            }

            return lost;
        }

        public static void Reset()
        {
            lost = false;
        }
    }
}
