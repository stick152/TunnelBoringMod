using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The fire goes on where nobody is. A tree burning in a chunk that unloads keeps burning and heating the trees round it, found in the
    /// game's whole-map tree list (<see cref="TreeRecord"/>); what burns out there is charred when the chunk loads again, and what is still
    /// burning flares up. Grass is not in the list, so it does not spread out of sight. Buildings and vehicles are not either: their ground is held loaded
    /// instead (<see cref="FireAnchors"/>). All of it is saved with the game.
    /// </summary>
    public static partial class TreeFire
    {
        private const float ListShareFor = 30f;     // seconds an unseen fire's reach is kept: only the wind changes it
        private const int ListCasts = 20;           // most worked out in one pass
        private const int CharsAPass = 40;          // most charred in one pass on the way back

        private static readonly Dictionary<Vector3i, Burning> Gone = new Dictionary<Vector3i, Burning>();
        private static readonly Dictionary<Vector3i, string> Scorched = new Dictionary<Vector3i, string>();   // burnt out, not charred yet
        private static bool awayLoaded;
        private static bool awayWritten;            // the file holds a fire, to be cleared away once that is over
        private static float nextAwaySave;

        private static bool AnyAway => Gone.Count > 0 || Scorched.Count > 0;

        private static string AwayFile => Path.Combine(GameIO.GetSaveGameDir(), "TunnelBoringMod.fire.txt");

        internal static bool Ready(World world, Vector3i pos)
        {
            return world.GetChunkFromWorldPos(pos) is Chunk chunk && !chunk.NeedsDecoration && !chunk.InProgressDecorating;
        }

        /// <summary>Takes up a burning tree whose chunk has gone. Grass is let go: it would be out in seconds.</summary>
        private static void Leave(Burning b)
        {
            if (b.Fuel == FireMath.Fuel.DryGrass || b.Fuel == FireMath.Fuel.GreenGrass)
            {
                return;
            }

            var away = Make(b.Pos, b.Name, b.Fuel, b.Height, b.Life);
            away.Age = b.Age;
            Gone[b.Pos] = away;
        }

        /// <summary>One pass over what burns out of sight: back into sight what has loaded again; the rest ages, rains out and sends its heat.</summary>
        private static void Away(World world, float seconds)
        {
            var chars = 0;
            foreach (var pair in Scorched.ToList())
            {
                if (chars < CharsAPass && Ready(world, pair.Key))
                {
                    Scorched.Remove(pair.Key);
                    if (NameAt(world, pair.Key, out _) == pair.Value)
                    {
                        ForestRecovery.Char(world, pair.Key);
                        chars++;
                    }
                }
            }

            var casts = 0;
            var now = Time.time;
            foreach (var b in Gone.Values.ToList())
            {
                if (world.GetChunkFromWorldPos(b.Pos) != null)
                {
                    if (Ready(world, b.Pos))
                    {
                        Gone.Remove(b.Pos);
                        if (NameAt(world, b.Pos, out _) == b.Name)
                        {
                            b.Shares = null;
                            b.Flared = true;    // no burst of sparks: it has been alight a while
                            Alight[b.Pos] = b;
                        }
                    }

                    continue;
                }

                b.Age += seconds;
                var rained = Roll.NextDouble() < FireMath.DouseChance(b.Low, rain);
                if (rained || b.Age >= b.Life)
                {
                    Gone.Remove(b.Pos);
                    if (!rained || b.Age > b.Crown / 2)
                    {
                        Scorched[b.Pos] = b.Name;
                    }

                    continue;
                }

                if ((b.Shares == null || now - b.SharedAt > ListShareFor) && casts < ListCasts)
                {
                    CastListed(world, b);
                    b.SharedAt = now;
                    casts++;
                }

                Send(b);
            }

            if (now >= nextAwaySave || now < nextAwaySave - 60f)
            {
                SaveAway();
            }
        }

        /// <summary>What a tree burning out of sight can heat, from the tree list.</summary>
        private static void CastListed(World world, Burning from)
        {
            (from.Shares ?? (from.Shares = new List<Share>())).Clear();
            var far = Far(from);
            var cells = (int)Math.Ceiling(Math.Max(far, FireMath.TinderFromTrees) * FireMath.WindStretch(windStrength, 1));
            for (var cx = World.toChunkXZ(from.Pos.x - cells); cx <= World.toChunkXZ(from.Pos.x + cells); cx++)
            {
                for (var cz = World.toChunkXZ(from.Pos.z - cells); cz <= World.toChunkXZ(from.Pos.z + cells); cz++)
                {
                    foreach (var d in TreeRecord.InChunk(cx, cz))
                    {
                        var pos = d.pos;
                        var block = d.bv.Block;
                        var name = block.GetBlockName();
                        var fuel = FireMath.FuelOf(name);
                        if (fuel == FireMath.Fuel.None || pos == from.Pos || Math.Abs(pos.x - from.Pos.x) > cells || Math.Abs(pos.z - from.Pos.z) > cells)
                        {
                            continue;
                        }

                        var height = block.isMultiBlock ? block.multiBlockPos.dim.y : 1;
                        Reach(world, from, pos, name, fuel, height, far);
                    }
                }
            }
        }

        /// <summary>Catching out of sight, from the tree list.</summary>
        private static bool LightListed(World world, Vector3i pos)
        {
            var entry = TreeRecord.At(pos);
            if (entry == null || entry.pos != pos || Gone.Count >= FireRealism.Trees || Gone.ContainsKey(pos) || Scorched.ContainsKey(pos)
                || ForestRecovery.OffLimits(world, pos))
            {
                return false;
            }

            var block = entry.bv.Block;
            var name = block.GetBlockName();
            var fuel = FireMath.FuelOf(name);
            if (fuel == FireMath.Fuel.None)
            {
                return false;
            }

            var height = block.isMultiBlock ? block.multiBlockPos.dim.y : 1;
            Gone[pos] = Make(pos, name, fuel, height, Lifetime(name, fuel, height));
            caught++;
            return true;
        }

        /// <summary>Writes what is burning, in sight or out of it, so the fire is still there next time.</summary>
        public static void SaveAway()
        {
            nextAwaySave = Time.time + 60f;
            if (!awayLoaded)
            {
                return;
            }

            var lines = Alight.Values.Concat(Gone.Values)
                .Where(b => b.Fuel != FireMath.Fuel.DryGrass && b.Fuel != FireMath.Fuel.GreenGrass)
                .Select(b => FormattableString.Invariant($"B {b.Pos.x} {b.Pos.y} {b.Pos.z} {b.Name} {b.Height} {b.Age:0.#} {b.Life:0.#}"))
                .Concat(Scorched.Select(s => $"S {s.Key.x} {s.Key.y} {s.Key.z} {s.Value}"))
                .Concat(BuildingFire.Save())
                .Concat(VehicleFire.Save())
                .ToList();
            try
            {
                awayWritten = lines.Count > 0;
                if (lines.Count > 0)
                {
                    File.WriteAllLines(AwayFile, lines);
                }
                else if (File.Exists(AwayFile))
                {
                    File.Delete(AwayFile);
                }
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Fire: could not write " + AwayFile + ": " + e.Message);
            }
        }

        /// <summary>
        /// The world is closing: write the fire and forget there is a game. Otherwise, loading again without restarting finds nothing
        /// burning yet and clears the file away before it has been read.
        /// </summary>
        public static void EndSession()
        {
            SaveAway();
            awayLoaded = awayWritten = false;
            Clear();
        }

        public static void LoadAway()
        {
            Clear();
            var world = GameManager.Instance.World;
            awayLoaded = world != null && !world.IsRemote();
            awayWritten = awayLoaded && File.Exists(AwayFile);
            if (!awayWritten)
            {
                return;
            }

            try
            {
                var culture = CultureInfo.InvariantCulture;
                foreach (var line in File.ReadAllLines(AwayFile))
                {
                    var f = line.Split(' ');
                    if (f.Length < 4)
                    {
                        continue;
                    }

                    var pos = new Vector3i(int.Parse(f[1], culture), int.Parse(f[2], culture), int.Parse(f[3], culture));
                    if (f[0] == "H")
                    {
                        BuildingFire.Load(pos, line);
                    }
                    else if (f[0] == "P" || f[0] == "C")
                    {
                        BuildingFire.LoadEmbers(pos, f);
                    }
                    else if (f[0] == "V" || f[0] == "X")
                    {
                        VehicleFire.Load(pos, line);
                    }
                    else if (f[0] == "S" && f.Length >= 5)
                    {
                        Scorched[pos] = f[4];
                    }
                    else if (f[0] == "B" && f.Length >= 8 && FireMath.FuelOf(f[4]) != FireMath.Fuel.None)
                    {
                        var b = Make(pos, f[4], FireMath.FuelOf(f[4]), int.Parse(f[5], culture), float.Parse(f[7], culture));
                        b.Age = float.Parse(f[6], culture);
                        Gone[pos] = b;
                    }
                }

                Tbm.Log.Out($"Fire: {Gone.Count} still burning and {Scorched.Count} to char, from the last session. " + BuildingFire.Status() + " " + VehicleFire.Status());
            }
            catch (Exception e)
            {
                Tbm.Log.Out("Fire: could not read " + AwayFile + ": " + e.Message);
            }
        }
    }
}
