using System;
using FieldbookCore;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>The laptop's own settings, kept in <c>Fieldbook-settings.txt</c> in the user data folder: the desktop layout, the press-twice confirmation, the zoom.</summary>
    public static class ShellSettings
    {
        private const string FileName = "Fieldbook-settings.txt";

        /// <summary>Ask for a second press before something the apps think is destructive (clearing a route, discarding a job).</summary>
        public static bool Confirm = SettingDefaults.Confirm != 0;

        /// <summary>What the laptop does when the player is hurt while it is open (an <see cref="AttackMode"/>): alert only by default.</summary>
        public static int Attack = SettingDefaults.Attack;

        /// <summary>Lower or shut down only once health has fallen to this percent of the maximum or below (100 = any damage).</summary>
        public static int AttackAt = SettingDefaults.AttackAt;

        private static readonly SettingsFile Store = Build();

        private static SettingsFile Build()
        {
            var f = SettingsFile.For(FileName, Fb.Log);
            f.Unregistered = LaptopDesktop.Load;
            f.WriteExtra = LaptopDesktop.Write;
            LaptopLayout.Register(f);
            f.Add("confirm", () => Confirm, v => Confirm = v);
            f.Add("attackMode", () => Attack, v => Attack = Math.Max(0, Math.Min(v, (int)AttackMode.ShutDown)));
            f.Add("attackAt", () => AttackAt, v => AttackAt = Math.Max(10, Math.Min(v, 100)));
            f.Add("laptopZoom", () => Mathf.RoundToInt(LaptopZoom.Factor * 100f), v => LaptopZoom.Factor = Math.Max(1f, Math.Min(v / 100f, 4f)));
            return f;
        }

        public static void EnsureLoaded() { Store.EnsureLoaded(); }

        /// <summary>Every second or two, from the game update: load the file the first time, and write it when a setting has changed.</summary>
        public static void Tick() { Store.Tick(); }

        public static void Save() { Store.Save(); }
    }
}
