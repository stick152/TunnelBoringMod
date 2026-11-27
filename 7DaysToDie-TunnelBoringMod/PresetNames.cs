using System;
using System.Collections.Generic;
using System.Text;

namespace TunnelBoringMod
{
    /// <summary>
    /// Names for saved presets, made the way the game names the counties of a generated map (WorldGenerationEngineFinal.RandomCountyNameGenerator):
    /// an optional direction, three or four syllables, then a place word. The game's own generator reseeds its shared random number generator,
    /// which other systems use, so this is the same recipe on a private generator. The seed comes from the program text, so the same
    /// program always gets the same name.
    /// </summary>
    public static class PresetNames
    {
        private const string Consonants = "b,c,d,f,g,h,j,k,l,m,n,p,r,s,t,v,w,x,y,z";
        private const string Vowels = "a,e,i,o,u";
        private static readonly string[] Prefixes = { "Old", "", "New", "", "North", "", "East", "", "South", "", "West", "" };
        private static readonly string[] Suffixes = { " Tunnel", " Bore", " Passage", " Descent", " Run", " Gallery", " Drift", " Adit" };
        private static string[] syllables;

        private static string[] Syllables()
        {
            if (syllables == null)
            {
                var list = new List<string>(Vowels.Split(','));
                foreach (var c in Consonants.Split(','))
                {
                    foreach (var v in Vowels.Split(','))
                    {
                        list.Add(c + v);
                    }
                }

                syllables = list.ToArray();
            }

            return syllables;
        }

        /// <summary>A stable seed for a piece of text (not string.GetHashCode, which differs between runtimes).</summary>
        public static int SeedOf(string text)
        {
            unchecked
            {
                var h = (uint)2166136261;
                foreach (var ch in text ?? "")
                {
                    h = (h ^ ch) * 16777619;
                }

                return (int)h;
            }
        }

        public static string GetName(int seed)
        {
            var rnd = new Random(seed);
            var syl = Syllables();
            var prefix = Prefixes[rnd.Next(Prefixes.Length)];
            var body = new StringBuilder();
            var count = rnd.Next(3, 5);
            for (var i = 0; i < count; i++)
            {
                body.Append(syl[rnd.Next(syl.Length)]);
            }

            body[0] = char.ToUpperInvariant(body[0]);
            return (prefix.Length > 0 ? prefix + " " : "") + body + Suffixes[rnd.Next(Suffixes.Length)];
        }

        /// <summary>A name for a program that no saved preset uses yet (a number is added when the name is taken).</summary>
        public static string Unused(string programText, IEnumerable<UserPreset> taken)
        {
            var name = GetName(SeedOf(programText));
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in taken)
            {
                used.Add(p.Name);
            }

            var candidate = name;
            for (var n = 2; used.Contains(candidate); n++)
            {
                candidate = name + " " + n;
            }

            return candidate;
        }
    }
}
