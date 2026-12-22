using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>Test aids for comparing surveys (tbm survey stats, tbm survey run &lt;plan id&gt; [tier]): the same plan before and after a change to the reading must give the same numbers.</summary>
    internal static class SurveyCheck
    {
        /// <summary>Counts and an order-independent checksum of everything the survey holds.</summary>
        public static string Stats()
        {
            long sum = 0;
            long runs = 0;
            foreach (var b in Survey.Hazards.Blocks)
            {
                for (var i = 0; i < 256; i++)
                {
                    long x = b.Cx * 16 + (i >> 4), z = b.Cz * 16 + (i & 15);
                    foreach (var r in b.Column(i))
                    {
                        runs++;
                        unchecked
                        {
                            sum += (x * 73856093L) ^ (z * 19349663L) ^ (r.Y0 * 83492791L) ^ (r.Y1 * 2654435761L) ^ ((int)r.Kind * 97L) ^ (r.Ore * 31L) ^ (r.Probable ? 7L : 0L);
                        }
                    }
                }
            }

            var c = Survey.Counts;
            return "columns " + Survey.Columns + ", unreadable " + Survey.Unreadable + ", hazard columns " + Survey.Hazards.Count + ", runs " + runs + ", covered chunks " + Survey.Covered.Count
                + ", counts [" + string.Join(" ", System.Array.ConvertAll(c, n => n.ToString())) + "], checksum " + sum;
        }

        /// <summary>Forgets what the survey holds of a plan's corridor, then flies the survey of it again with the player's drone.</summary>
        public static string Run(string planId, int tier)
        {
            var me = GameManager.Instance.World.GetPrimaryPlayer() as EntityPlayerLocal;
            ProjectRecords.EnsureLoadedPublic();
            var plan = ProjectRecords.Plans.Find(p => p.Id == planId);
            if (plan == null || me == null)
            {
                return "No such plan (tbm plan list).";
            }

            var forgotten = Survey.ForgetArea(plan);
            var failed = SurveyFlight.Start(me, plan, tier);
            return failed ?? "Forgot " + forgotten + " chunks of " + plan.Name + " and began its survey. Stats before: " + Stats();
        }
    }
}
