using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Test aid for what a fire costs: frame times and the time spent in the mod's own work since the last report, a freeze that holds a fire
    /// still so two settings can be compared on it, and switches that leave one part of the fire out.
    /// </summary>
    public static class FirePerf
    {
        /// <summary>Nothing ages, burns out or catches; the sums for spreading are still worked.</summary>
        public static bool Frozen;

        /// <summary>Parts left out: trees, ground, smoke, lights, sound, spread.</summary>
        public static readonly HashSet<string> Hidden = new HashSet<string>();

        private static int frames;
        private static double seconds, worst;
        private static readonly Dictionary<string, (int Times, double Sum, double Max)> Work = new Dictionary<string, (int, double, double)>();

        public static void Frame(float dt)
        {
            frames++;
            seconds += dt;
            worst = Math.Max(worst, dt);
        }

        public static long Start() => Stopwatch.GetTimestamp();

        public static void Stop(string what, long started)
        {
            var ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
            Work.TryGetValue(what, out var w);
            Work[what] = (w.Times + 1, w.Sum + ms, Math.Max(w.Max, ms));
        }

        public static string Report()
        {
            var text = $"PERF {frames / Math.Max(0.001, seconds):0} fps over {seconds:0.0} s, worst frame {worst * 1000:0} ms.";
            foreach (var w in Work)
            {
                text += $" {w.Key}: {w.Value.Sum / w.Value.Times:0.00} ms (max {w.Value.Max:0.0}) x{w.Value.Times}.";
            }

            text += $" Frozen {Frozen}, hidden [{string.Join(",", Hidden)}].";
            frames = 0;
            seconds = worst = 0;
            Work.Clear();
            return text;
        }
    }
}
