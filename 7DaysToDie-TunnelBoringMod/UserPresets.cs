using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>A saved program together with the machine settings it was made for.</summary>
    public sealed class UserPreset
    {
        public string Name;
        public string Text;
        public int Size, Tunnel, Frame, Lining, Support, Torch;
    }

    /// <summary>
    /// The player's own presets, kept in a file in the game's user data folder: they belong to this installation (this player),
    /// not to a console or a world, so they follow the player to every console, carrier and save.
    /// </summary>
    public static class UserPresets
    {
        private const string FileName = "TunnelBoringMod-presets.txt";
        private static readonly List<UserPreset> Items = new List<UserPreset>();
        private static bool loaded;

        private static string FilePath => Path.Combine(GameIO.GetUserGameDataDir(), FileName);

        public static List<UserPreset> All
        {
            get
            {
                if (!loaded)
                {
                    Load();
                }

                return Items;
            }
        }

        private static void Load()
        {
            loaded = true;
            Items.Clear();
            try
            {
                if (!File.Exists(FilePath))
                {
                    return;
                }

                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    int size, tunnel, frame, lining, support, torch;
                    if (f.Length >= 8 && int.TryParse(f[2], out size) && int.TryParse(f[3], out tunnel) && int.TryParse(f[4], out frame)
                        && int.TryParse(f[5], out lining) && int.TryParse(f[6], out support) && int.TryParse(f[7], out torch))
                    {
                        Items.Add(new UserPreset { Name = f[0], Text = f[1], Size = size, Tunnel = tunnel, Frame = frame, Lining = lining, Support = support, Torch = torch });
                    }
                }
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not read the saved presets: {e.Message}");
            }
        }

        private static void Persist()
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var p in Items)
                {
                    sb.Append(p.Name).Append('\t').Append(p.Text).Append('\t').Append(p.Size).Append('\t').Append(p.Tunnel).Append('\t')
                        .Append(p.Frame).Append('\t').Append(p.Lining).Append('\t').Append(p.Support).Append('\t').Append(p.Torch).Append('\n');
                }

                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Log.Warning($"[{TunnelBoringModApi.ModId}] Could not save the presets: {e.Message}");
            }
        }

        public static string CleanName(string name)
        {
            var n = (name ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return n.Length > 40 ? n.Substring(0, 40) : n;
        }

        /// <summary>Adds the preset, or replaces the one with the same name (any case). Returns its index in the user list.</summary>
        public static int Save(UserPreset preset)
        {
            var list = All;
            var at = list.FindIndex(p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
            {
                list[at] = preset;
            }
            else
            {
                list.Add(preset);
                at = list.Count - 1;
            }

            Persist();
            return at;
        }

        /// <summary>Gives a saved preset a new name. False if the name is empty or another preset already has it.</summary>
        public static bool Rename(int index, string name)
        {
            name = CleanName(name);
            var list = All;
            if (index < 0 || index >= list.Count || name.Length == 0)
            {
                return false;
            }

            if (list.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) >= 0 && !string.Equals(list[index].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            list[index].Name = name;
            Persist();
            return true;
        }

        /// <summary>A name for a copy of a preset that no saved preset has yet: "Name copy", then "Name copy 2" and so on.</summary>
        public static string UnusedCopyName(string name)
        {
            var baseName = CleanName(name + " copy");
            var candidate = baseName;
            for (var n = 2; All.FindIndex(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)) >= 0; n++)
            {
                var tail = " " + n;
                candidate = (baseName.Length + tail.Length > 40 ? baseName.Substring(0, 40 - tail.Length) : baseName) + tail;
            }

            return candidate;
        }

        public static void Remove(int index)
        {
            if (index >= 0 && index < All.Count)
            {
                Items.RemoveAt(index);
                Persist();
            }
        }
    }
}
