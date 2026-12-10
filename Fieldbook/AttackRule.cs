namespace Fieldbook
{
    /// <summary>What the laptop does when the player is hurt while it is open.</summary>
    internal enum AttackMode { Off = 0, Alert = 1, Lower = 2, ShutDown = 3 }

    /// <summary>The attack-reaction rule as plain arithmetic (no game types, so it is unit-tested).</summary>
    internal static class AttackRule
    {
        public const float Grace = 1f; // seconds between the alert and the laptop reacting, so the alert shows first

        public static string Name(int mode)
        {
            switch ((AttackMode)mode)
            {
                case AttackMode.Off: return "off";
                case AttackMode.Alert: return "alert only";
                case AttackMode.Lower: return "lower the laptop";
                case AttackMode.ShutDown: return "shut down";
                default: return "off";
            }
        }

        /// <summary>Is health being lost worth an alert at all: anything but Off, and health actually dropped.</summary>
        public static bool Hurt(AttackMode mode, int before, int after)
        {
            return mode != AttackMode.Off && before >= 0 && after < before;
        }

        /// <summary>Does the laptop act (lower or shut down): the mode asks for it and health has fallen to the threshold percent of the maximum or below.</summary>
        public static bool Reacts(AttackMode mode, int thresholdPct, int before, int after, int max)
        {
            return (mode == AttackMode.Lower || mode == AttackMode.ShutDown) && Hurt(mode, before, after) && max > 0 && after * 100L <= (long)thresholdPct * max;
        }
    }
}
