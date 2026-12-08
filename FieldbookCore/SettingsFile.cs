using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>
    /// One mod's settings file in the user data folder: a line per setting, <c>key TAB integer</c>. The mod owns its values and registers each with a
    /// getter and a setter; the store loads them, notices changes (from the laptop, the console or a key) and writes the file. Each child makes its own
    /// store with its own file name, so one mod's settings never touch another's. Setters do their own clamping.
    /// </summary>
    public sealed class SettingsFile
    {
        private sealed class Entry
        {
            public string Key;
            public Func<int> Get;
            public Action<int> Set;
        }

        private readonly string fileName;
        private readonly Logger log;
        private readonly List<Entry> entries = new List<Entry>();
        private bool loaded;
        private string written = "";
        private float nextCheck;

        private SettingsFile(string fileName, Logger log)
        {
            this.fileName = fileName;
            this.log = log;
        }

        /// <summary>Read once, before anything else, when the file does not exist yet (the first run): the place to seed values from an older source.</summary>
        public Action OnFirstRun { get; set; }

        /// <summary>Offered each line whose key is not registered; return true if it was taken.</summary>
        public Func<string, int, bool> Unregistered { get; set; }

        /// <summary>Appends extra lines (for keys handled through <see cref="Unregistered"/>) after the registered ones.</summary>
        public Action<StringBuilder> WriteExtra { get; set; }

        public static SettingsFile For(string fileName, Logger log)
        {
            return new SettingsFile(fileName, log);
        }

        private string FilePath => Path.Combine(GameIO.GetUserGameDataDir(), fileName);

        /// <summary>Registers a setting. Order of registration is the order in the file.</summary>
        public void Add(string key, Func<int> get, Action<int> set)
        {
            entries.Add(new Entry { Key = key, Get = get, Set = set });
        }

        public void Add(string key, Func<bool> get, Action<bool> set)
        {
            Add(key, () => get() ? 1 : 0, v => set(v != 0));
        }

        public void EnsureLoaded()
        {
            if (loaded)
            {
                return;
            }

            loaded = true;
            try
            {
                if (!File.Exists(FilePath))
                {
                    OnFirstRun?.Invoke();
                    return;
                }

                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var f = line.Split('\t');
                    int v;
                    if (f.Length != 2 || !int.TryParse(f[1], out v))
                    {
                        continue;
                    }

                    if (Unregistered != null && Unregistered(f[0], v))
                    {
                        continue;
                    }

                    var e = entries.Find(x => x.Key == f[0]);
                    if (e != null)
                    {
                        e.Set(v);
                    }
                }
            }
            catch (Exception e)
            {
                log.Warning($"Could not read the settings: {e.Message}");
            }
            finally
            {
                written = Text();
            }
        }

        /// <summary>Every second or two, from the game update: load the file the first time, and write it when a setting has changed.</summary>
        public void Tick()
        {
            if (Time.time < nextCheck || GameManager.Instance == null || GameManager.Instance.World == null)
            {
                return;
            }

            nextCheck = Time.time + 2f;
            if (!loaded)
            {
                EnsureLoaded();
                return;
            }

            if (Text() != written)
            {
                Save();
            }
        }

        public void Save()
        {
            try
            {
                var text = Text();
                File.WriteAllText(FilePath, text, new UTF8Encoding(false));
                written = text;
            }
            catch (Exception e)
            {
                log.Warning($"Could not save the settings: {e.Message}");
            }
        }

        private string Text()
        {
            var sb = new StringBuilder();
            foreach (var e in entries)
            {
                sb.Append(e.Key).Append('\t').Append(e.Get()).Append('\n');
            }

            WriteExtra?.Invoke(sb);
            return sb.ToString();
        }
    }
}
