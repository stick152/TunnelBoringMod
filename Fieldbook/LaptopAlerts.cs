using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// Watches the things worth an alert while the laptop is open (low battery, a lost link, a device's own warning, damage taken), keeps the
    /// <see cref="AlertLog"/>, and tells the player: a toast for warnings and worse, a beep for critical. The tray bell shows the unread count.
    /// </summary>
    internal static class LaptopAlerts
    {
        public static readonly AlertLog Log = new AlertLog();
        private static float checkAt;
        private static int lastHealth = -1;
        private static float reactAt = -1f;

        /// <summary>Called as the laptop opens: damage taken while it was closed is not news, and a pending reaction is forgotten.</summary>
        public static void Reset()
        {
            lastHealth = -1;
            reactAt = -1f;
        }

        public static void Tick()
        {
            if (Time.time < checkAt)
            {
                return;
            }

            checkAt = Time.time + 0.5f;
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return;
            }

            if (LaptopPower.HeldLaptop() == null)
            {
                return; // not holding a laptop: no alerts (the bell keeps what it has)
            }

            Battery(me);
            Devices(me);
            if (Laptop.IsOpen(me.PlayerUI))
            {
                Damage(me); // hits matter to the laptop only while it is open (it may lower or shut down)
            }
        }

        private static void Say(EntityPlayerLocal me, Severity sev, string text)
        {
            if (sev >= Severity.Warning)
            {
                GameManager.ShowTooltip(me, text);
            }

            if (sev == Severity.Critical)
            {
                Audio.Manager.PlayInsidePlayerHead("ui_denied");
            }
        }

        private static void Raise(EntityPlayerLocal me, string key, Severity sev, string text)
        {
            if (Log.Raise(key, sev, text, Time.time))
            {
                Say(me, sev, text);
            }
        }

        private static void Battery(EntityPlayerLocal me)
        {
            var level = LaptopPower.Level();
            if (level < 0f)
            {
                return;
            }

            var pct = Mathf.CeilToInt(level * 100f);
            if (level <= LaptopPower.LowLevel)
            {
                Raise(me, "bat-low", Severity.Warning, "Laptop battery low: " + pct + "%.");
            }

            if (level <= LaptopPower.CriticalLevel)
            {
                Raise(me, "bat-crit", Severity.Critical, "Laptop battery critical: " + pct + "%.");
            }

            if (level > LaptopPower.LowLevel + 0.05f)
            {
                Log.Clear("bat-low");
                Log.Clear("bat-crit");
            }
        }

        private static void Devices(EntityPlayerLocal me)
        {
            foreach (var d in LaptopSignal.Devices())
            {
                var bars = SignalMath.BarCount(LaptopSignal.LinkOf(d));
                var link = "link-" + d.Key;
                if (bars == 0)
                {
                    Raise(me, link, Severity.Warning, d.Name + " lost its link.");
                }
                else if (bars >= 2)
                {
                    Log.Clear(link);
                }

                var own = "dev-" + d.Key;
                if (d.Warn >= 2)
                {
                    Raise(me, own + "-crit", Severity.Critical, d.Name + ": " + d.Detail + ".");
                }
                else
                {
                    Log.Clear(own + "-crit");
                }

                if (d.Warn >= 1)
                {
                    Raise(me, own + "-warn", Severity.Warning, d.Name + ": " + d.Detail + ".");
                }
                else
                {
                    Log.Clear(own + "-warn");
                }
            }
        }

        private static void Damage(EntityPlayerLocal me)
        {
            var mode = (AttackMode)ShellSettings.Attack;
            var health = me.Health;
            if (AttackRule.Hurt(mode, lastHealth, health))
            {
                var text = "You took " + (lastHealth - health) + " damage.";
                Log.Post(Severity.Critical, text, Time.time);
                Say(me, Severity.Critical, text);
                if (reactAt < 0f && AttackRule.Reacts(mode, ShellSettings.AttackAt, lastHealth, health, me.GetMaxHealth()))
                {
                    reactAt = Time.time + AttackRule.Grace; // the alert shows first
                }
            }

            lastHealth = health;
            if (reactAt >= 0f && Time.time >= reactAt)
            {
                reactAt = -1f;
                React(me, mode);
            }
        }

        private static void React(EntityPlayerLocal me, AttackMode mode)
        {
            if (mode == AttackMode.ShutDown)
            {
                LaptopPower.ShutDown = true;
                FieldbookCore.LaptopDesktop.Off = true;
            }

            Log.Post(Severity.Warning, mode == AttackMode.ShutDown ? "The laptop shut down: you were hit." : "The laptop was lowered: you were hit.", Time.time);
            Laptop.CloseWindow(me.PlayerUI);
        }
    }
}
