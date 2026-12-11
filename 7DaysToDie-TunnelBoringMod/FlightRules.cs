namespace TunnelBoringMod
{
    /// <summary>
    /// When the autopilots may fly by themselves. For now one rule: not through the horde night. The window is the game's own (<c>GameUtils.IsBloodMoonTime</c>, with the
    /// dusk and dawn hours of the day-light length and the blood moon day the game keeps), and the rule starts an hour before it so a flight in the air has time to land.
    /// </summary>
    internal static class FlightRules
    {
        public static int Mode = 1; // 0 no rules, 1 blood moon only

        private const ulong Hour = 1000; // world time ticks in a game hour (GameUtils.WorldTimeToElements)

        private static bool BloodMoonAt(World world, ulong extra)
        {
            var dusk = GameUtils.CalcDuskDawnHours(GamePrefs.GetInt(EnumGamePrefs.DayLightLength));
            return GameUtils.IsBloodMoonTime(world.worldTime + extra, dusk, GameStats.GetInt(EnumGameStats.BloodMoonDay));
        }

        /// <summary>Why an autopilot may not start, or must come down now (null when it may fly).</summary>
        public static string Gate(World world)
        {
            if (Mode == 0 || world == null)
            {
                return null;
            }

            if (BloodMoonAt(world, 0))
            {
                return "It is the horde night: the autopilot does not fly until dawn";
            }

            if (BloodMoonAt(world, Hour))
            {
                return "The horde night begins within the hour: the autopilot does not fly now";
            }

            return null;
        }
    }
}
