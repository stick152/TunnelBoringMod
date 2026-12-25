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

        public const float LowLevel = 0.25f, CriticalLevel = 0.10f;

        private static float saveAt;

        /// <summary>The held laptop's item value, or null when the player holds no laptop.</summary>
        public static ItemValue HeldLaptop()
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var player = world != null ? world.GetPrimaryPlayer() : null;
            var item = player != null && player.inventory != null ? player.inventory.holdingItemItemValue : null;
            if (item != null && item.ItemClass != null && item.ItemClass.GetItemName() == FbShell.ItemName)
            {
                return item;
            }

            return player != null && player.AttachedToEntity != null ? Carried(player) : null; // in a seat nothing can be held: the laptop opened from the seat runs from the one carried
        }

        private static ItemValue Carried(EntityPlayerLocal player)
        {
            ItemValue found = null;
            for (var i = 0; found == null && i < player.inventory.Length; i++)
            {
                found = LaptopIn(player.inventory.GetStackAt(i));
            }

            if (found == null && player.bag != null)
            {
                ItemValue first = null;
                player.bag.PerformActionOnSlots(s => first = first ?? LaptopIn(s));
                found = first;
            }

            return found;
        }

        private static ItemValue LaptopIn(ItemStack s)
        {
            return s != null && !s.IsEmpty() && s.itemValue.ItemClass != null && s.itemValue.ItemClass.GetItemName() == FbShell.ItemName ? s.itemValue : null;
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

        private static int Quality(ItemValue battery)
        {
            return Mathf.Max(1, (int)battery.Quality);
        }

        public static float Capacity(ItemValue battery)
        {
            return BatteryMath.Capacity(Quality(battery));
        }

        /// <summary>Minutes a full battery of this quality runs the laptop.</summary>
        public static float Minutes(ItemValue battery)
        {
            return BatteryMath.Minutes(Quality(battery));
        }

        /// <summary>0 to 1, or -1 when there is no battery (or no held laptop).</summary>
        public static float Level()
        {
            return Level(HeldLaptop());
        }

        /// <summary>0 to 1, or -1 when this laptop item has no battery.</summary>
        public static float Level(ItemValue laptop)
        {
            var battery = FindBattery(laptop);
            return battery == null ? -1f : BatteryMath.Level(battery.UseTimes, Capacity(battery));
        }

        /// <summary>Runs the laptop's battery down for dt seconds of screen time. True when it is now flat.</summary>
        public static bool Drain(ItemValue laptop, float dt)
        {
            var battery = FindBattery(laptop);
            if (battery == null)
            {
                return true;
            }

            battery.UseTimes = BatteryMath.Drain(battery.UseTimes, Capacity(battery), Minutes(battery), dt);
            return battery.UseTimes >= Capacity(battery);
        }

        /// <summary>Why the laptop cannot be switched on, or null when it can. Broken screen, bad memory and the like add their reasons here.</summary>
        /// <summary>The laptop shut itself down because the player was hit (the attack-reaction setting); it stays dark until a click turns it on.</summary>
        public static bool ShutDown;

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
            return BootFault() ?? (FieldbookCore.LaptopDesktop.RestartAt > 0f ? "Restarting..." : ShutDown ? "Shut down when you were hit. Click to turn on" : "Click to turn on");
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

            if (FindBattery(laptop) == null)
            {
                FieldbookCore.LaptopDesktop.Off = true;
                return;
            }

            if (Drain(laptop, dt))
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

        /// <summary>fieldbook battery [percent]: shows the held laptop's battery, or sets its charge (a test aid).</summary>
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
