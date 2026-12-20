using FieldbookCore;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// A drone out of radio range hovers where it is and carries on when the link returns (carriers and diggers keep running their program: they are
    /// not flown from the laptop). The laptop shell models the radio; with no shell installed the link is always there.
    /// </summary>
    internal sealed class LinkState
    {
        private const float Regain = 0.05f; // a little margin so a drone on the edge of range does not stutter
        private bool lost;

        /// <summary>True while the drone at this place has no link: the caller holds it still instead of flying on.</summary>
        public bool Lost(Vector3 pos)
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

        public void Reset()
        {
            lost = false;
        }
    }

    /// <summary>The one shared link state, for the flights that are not jobs yet (the survey flight).</summary>
    internal static class LinkHold
    {
        private static readonly LinkState shared = new LinkState();

        public static bool Lost(Vector3 pos)
        {
            return shared.Lost(pos);
        }

        public static void Reset()
        {
            shared.Reset();
        }
    }
}
