using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// The held laptop's power: a battery (the <c>modFbBattery</c> modifier installed in the laptop item) that drains while the screen is on, and the reasons the laptop
    /// cannot boot. The charge is kept the way the game keeps a <c>carBattery</c>'s: <c>UseTimes</c> is what has been used, so 0 is full and the capacity is the
    /// quality tier's. A tier 1 battery holds less and runs shorter than a tier 6, on the vanilla car battery's numbers (items.xml: 5000 to 10000 charge, 30 to 90 minutes).
    /// </summary>
    internal static class LaptopPower
    {
        public const string Battery = "modFbBattery";

        private const float CapacityLow = 5000f, CapacityHigh = 10000f; // vanilla carBattery DegradationMax, tier 1 and tier 6
        private const float MinutesLow = 30f, MinutesHigh = 90f;        // vanilla carBattery BatteryDischargeTimeInMinutes, tier 1 and tier 6
        private const float LowLevel = 0.25f, CriticalLevel = 0.10f;

        private static float saveAt;

        /// <summary>The held laptop's item value, or null when the player holds no laptop.</summary>
        public static ItemValue HeldLaptop()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            var item = player != null && player.inventory != null ? player.inventory.holdingItemItemValue : null;
            return item != null && item.ItemClass != null && item.ItemClass.GetItemName() == FbShell.ItemName ? item : null;
        }

        public static ItemValue FindBattery(ItemValue laptop)
        {
            for (var i = 0; laptop != null && i < laptop.ModificationCount; i++)
            {
                var mod = laptop.GetModification(i);
                if (mod != null && !mod.IsEmpty() && mod.ItemClass != null && mod.ItemClass.GetItemName() == Battery)
                {
                    return mod;
                }
            }

            return null;
        }

        private static float Tier(ItemValue battery)
        {
            return Mathf.Clamp01((Mathf.Max(1, (int)battery.Quality) - 1) / 5f);
        }

        public static float Capacity(ItemValue battery)
        {
            return Mathf.Lerp(CapacityLow, CapacityHigh, Tier(battery));
        }

        /// <summary>Minutes a full battery of this quality runs the laptop.</summary>
        public static float Minutes(ItemValue battery)
        {
            return Mathf.Lerp(MinutesLow, MinutesHigh, Tier(battery));
        }

        /// <summary>0 to 1, or -1 when there is no battery (or no held laptop).</summary>
        public static float Level()
        {
            var battery = FindBattery(HeldLaptop());
            return battery == null ? -1f : Mathf.Clamp01(1f - battery.UseTimes / Capacity(battery));
        }

        /// <summary>Why the laptop cannot be switched on, or null when it can. Broken screen, bad memory and the like add their reasons here.</summary>
        public static string BootFault()
        {
            if (HeldLaptop() == null)
            {
                return null; // not a held laptop (a console command opened the window): nothing to check against
            }

            var level = Level();
            if (level < 0f)
            {
                return "This device needs a battery to boot.";
            }

            return level <= 0f ? "The battery is flat. Charge it or fit another to boot." : null;
        }

        /// <summary>The text on the dark screen: the reason it will not boot, or the invitation to switch it on.</summary>
        public static string OffText()
        {
            return BootFault() ?? "Click to turn on";
        }

        /// <summary>Drains the battery while the screen is on, and shuts the laptop down when it is flat or gone. Called every frame the laptop window is open.</summary>
        public static void Tick(float dt)
        {
            var laptop = HeldLaptop();
            if (laptop == null)
            {
                return;
            }

            if (LaptopDesktopOff())
            {
                return;
            }

            var battery = FindBattery(laptop);
            if (battery == null)
            {
                FieldbookCore.LaptopDesktop.Off = true;
                return;
            }

            battery.UseTimes = Mathf.Min(Capacity(battery), battery.UseTimes + dt / (Minutes(battery) * 60f) * Capacity(battery));
            if (battery.UseTimes >= Capacity(battery))
            {
                FieldbookCore.LaptopDesktop.Off = true; // flat: the screen goes dark
                Save();
            }
            else if (Time.time > saveAt)
            {
                Save();
            }
        }

        /// <summary>Tells the game the held item changed, so the charge is kept with the item (throttled: the value itself is changed in place every frame).</summary>
        public static void Save()
        {
            saveAt = Time.time + 5f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            if (player != null && player.inventory != null)
            {
                player.inventory.CallOnToolbeltChangedInternal();
            }
        }

        private static bool LaptopDesktopOff()
        {
            return FieldbookCore.LaptopDesktop.Off;
        }

        /// <summary>The battery readout for the taskbar, coloured by how much is left.</summary>
        public static string TrayText()
        {
            var level = Level();
            if (level < 0f)
            {
                return "[FF5050]NO BATTERY[-]";
            }

            var pct = Mathf.CeilToInt(level * 100f);
            var colour = level <= CriticalLevel ? "FF5050" : level <= LowLevel ? "FFB030" : "FFFFFF";
            return "[" + colour + "]BAT " + pct + "%[-]";
        }

        /// <summary>fb battery [percent]: shows the held laptop's battery, or sets its charge (a test aid).</summary>
        public static string Console(string[] args)
        {
            var battery = FindBattery(HeldLaptop());
            if (battery == null)
            {
                return "No battery in the held laptop.";
            }

            float pct;
            if (args.Length > 1 && float.TryParse(args[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct))
            {
                battery.UseTimes = Capacity(battery) * (1f - Mathf.Clamp01(pct / 100f));
                Save();
            }

            return "Battery tier " + Mathf.Max(1, (int)battery.Quality) + ": " + Mathf.RoundToInt(Level() * 100f) + "% of " + Mathf.RoundToInt(Minutes(battery)) + " min.";
        }
    }
}
