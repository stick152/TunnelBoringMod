using System.Collections.Generic;
using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// The laptop's link to its devices: strength from distance and depth (<see cref="SignalMath"/>), the active device the tray bars follow, and the
    /// tray readout. The device list is cached for half a second; the tray asks every frame.
    /// </summary>
    internal static class LaptopSignal
    {
        public static string ActiveKey = "";   // set by choosing a device in a flyout (later); "" = the nearest one
        private static float refreshAt;
        private static List<LaptopDevice> cache = new List<LaptopDevice>();
        private static LaptopDevice active;
        private static float strength;
        private static readonly Dictionary<string, float> links = new Dictionary<string, float>();

        public static void Invalidate()
        {
            refreshAt = 0f;
        }

        /// <summary>Every device, with its link strength worked out (refreshed twice a second).</summary>
        public static List<LaptopDevice> Devices()
        {
            Refresh();
            return cache;
        }

        public static float LinkOf(LaptopDevice d)
        {
            float s;
            return links.TryGetValue(d.Key, out s) ? s : 0f;
        }

        public static bool IsActive(LaptopDevice d)
        {
            return active != null && active.Key == d.Key;
        }

        public const string Radio = "modFbRadio";
        private static int lastTier;

        /// <summary>The fitted radio module's quality (1 to 6), or 0 for the laptop's built-in radio. Works from the held laptop; with none held (a drone still flying after the laptop was stowed) the last tier seen stands.</summary>
        public static int RadioTier
        {
            get
            {
                var held = LaptopPower.HeldLaptop();
                if (held != null)
                {
                    lastTier = TierOf(held);
                }

                return lastTier;
            }
        }

        public static int TierOf(ItemValue laptop)
        {
            for (var i = 0; laptop != null && i < laptop.ModificationCount; i++)
            {
                var mod = laptop.GetModification(i);
                if (mod != null && !mod.IsEmpty() && mod.ItemClass != null && mod.ItemClass.GetItemName() == Radio)
                {
                    return Mathf.Clamp((int)mod.Quality, 1, SignalMath.MaxTier);
                }
            }

            return 0;
        }

        /// <summary>Metres below the ground surface at this spot (0 in open air or when the terrain is not loaded).</summary>
        public static float Depth(Vector3 p)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            if (world == null)
            {
                return 0f;
            }

            int h = world.GetTerrainHeight(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
            return h <= 0 ? 0f : Mathf.Max(0f, h - p.y);
        }

        /// <summary>Link strength from the local player to any place (what drones ask while flying).</summary>
        public static float LinkAt(Vector3 pos)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return 1f;
            }

            return SignalMath.Strength(Vector3.Distance(pos, me.position), Depth(me.position), Depth(pos), RadioTier);
        }

        public static float StrengthTo(LaptopDevice d, EntityPlayer me)
        {
            var dist = Vector3.Distance(d.Position, me.position);
            return SignalMath.DeviceStrength(dist, Depth(me.position), Depth(d.Position), RadioTier, d.Tier);
        }

        private static void Refresh()
        {
            if (Time.time < refreshAt)
            {
                return;
            }

            refreshAt = Time.time + 0.5f;
            active = null;
            strength = 0f;
            var me = LaptopPower.HeldLaptop() != null ? GameManager.Instance.World.GetPrimaryPlayer() : null;
            cache = LaptopDevices.All();
            links.Clear();
            if (me == null)
            {
                return;
            }

            foreach (var d in cache)
            {
                links[d.Key] = StrengthTo(d, me);
            }

            float nearest = float.MaxValue;
            foreach (var d in cache)
            {
                if (d.Key == ActiveKey)
                {
                    active = d;
                    break;
                }

                var sq = (d.Position - me.position).sqrMagnitude;
                if (sq < nearest)
                {
                    nearest = sq;
                    active = d;
                }
            }

            if (active != null)
            {
                strength = links[active.Key];
            }
        }

        /// <summary>Bars (0 to 4) of the active device's link, or -1 when there is no device.</summary>
        public static int ActiveBars()
        {
            Refresh();
            return active == null ? -1 : SignalMath.BarCount(strength);
        }

        /// <summary>The signal readout for the taskbar: bars for the active device, or NO DEVICE when none is deployed.</summary>
        public static string TrayText()
        {
            Refresh();
            if (active == null)
            {
                return "[808080]SIG --[-]";
            }

            var bars = SignalMath.BarCount(strength);
            var colour = bars == 0 ? "FF5050" : bars == 1 ? "FFB030" : "FFFFFF";
            return "[" + colour + "]SIG " + bars + "/" + SignalMath.Bars + "[-]";
        }

        /// <summary>fieldbook signal: every device with distance, depth and link strength (a test aid).</summary>
        public static string Console()
        {
            var me = GameManager.Instance.World.GetPrimaryPlayer();
            if (me == null)
            {
                return "No player.";
            }

            var all = LaptopDevices.All();
            if (all.Count == 0)
            {
                return "No devices registered (no carrier, digger or drone).";
            }

            var sb = new System.Text.StringBuilder((RadioTier == 0 ? "Built-in radio" : "Radio module tier " + RadioTier) + ", range " + SignalMath.Range(RadioTier).ToString("0") + " m, rock scale " + SignalMath.RockScale(RadioTier).ToString("0") + " m. You are " + Depth(me.position).ToString("0") + " m down.");
            foreach (var d in all)
            {
                var s = StrengthTo(d, me);
                sb.Append("\n  " + d.Key + " " + d.Name + ": " + Vector3.Distance(d.Position, me.position).ToString("0") + " m away, " + Depth(d.Position).ToString("0") + " m down, link " + (s * 100f).ToString("0") + "% (" + SignalMath.BarCount(s) + " bars)");
            }

            return sb.ToString();
        }
    }
}
