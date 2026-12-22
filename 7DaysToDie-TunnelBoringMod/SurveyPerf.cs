using System;
using System.Diagnostics;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Where the time goes during a survey: one log line with each checkpoint (every 30 s), so a slow survey can be told apart from a slow game.</summary>
    internal static class SurveyPerf
    {
        /// <summary>What is timed. Map is the whole of the terminal map's frame; Ground and Overlay are parts of it.</summary>
        public enum Part { Read, Summary, Map, Ground, Overlay, Card, Count }

        private static readonly long[] ticks = new long[(int)Part.Count];
        private static readonly int[] times = new int[(int)Part.Count];
        private static double copyMs;
        private static int collections, frame;
        private static float since;
        internal static volatile int LastWriteMs; // set by the saving thread

        /// <summary>Count the time since this Stopwatch timestamp (or, with <paramref name="elapsed"/>, this many ticks) to a part.</summary>
        public static void Add(Part part, long from, bool elapsed = false)
        {
            ticks[(int)part] += elapsed ? from : Stopwatch.GetTimestamp() - from;
            times[(int)part]++;
        }

        public static void Copy(Stopwatch clock) { copyMs = clock.Elapsed.TotalMilliseconds; }

        private static string Took(Part part)
        {
            return $"{ticks[(int)part] * 1000.0 / Stopwatch.Frequency:0} ms in {times[(int)part]}";
        }

        public static void Log(int columns)
        {
            var seconds = Time.realtimeSinceStartup - since;
            var frames = Time.frameCount - frame;
            var gc = GC.CollectionCount(0);
            if (since > 0 && seconds < 120f) // not the first of a survey: its span began before the flight
            {
                Tbm.Log.Out($"Survey perf: {seconds:0} s, {frames / seconds:0.0} frames a second; reading {Took(Part.Read)}; summaries {Took(Part.Summary)}; "
                    + $"map frames {Took(Part.Map)} (of which ground {Took(Part.Ground)}, overlay {Took(Part.Overlay)}); survey card {Took(Part.Card)}; "
                    + $"save copy {copyMs:0} ms, last write {LastWriteMs} ms (other thread), {gc - collections} garbage collections, heap {GC.GetTotalMemory(false) / 1048576} MB, {columns} columns held");
            }

            since = Time.realtimeSinceStartup;
            frame = Time.frameCount;
            collections = gc;
            Array.Clear(ticks, 0, ticks.Length);
            Array.Clear(times, 0, times.Length);
        }
    }
}
