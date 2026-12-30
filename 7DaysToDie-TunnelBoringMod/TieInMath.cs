using System;
using System.Collections.Generic;
using System.Globalization;

namespace TunnelBoringMod
{
    /// <summary>
    /// Where a road runs into a tunnel mouth (game-free, unit-tested): the road stops at the face, ends at the tunnel's floor height, and lies on a pad
    /// that fans outward between 45 degree banks (the shape of RoundPortal). d is the metres out from the face into the open (0 and less: the tunnel's own
    /// ground), across the metres to the side of the tunnel's centre line.
    /// </summary>
    internal sealed class TieIn
    {
        internal const int Back = 24;   // how far behind the face the road leaves the ground to the tunnel

        public int FaceX, FaceZ;        // the first tunnel slice's centre column
        public int OutX, OutZ;          // unit cardinal from the tunnel out into the open
        public int Floor;               // the top ground cell the carrier stands on
        public int HalfWidth;           // the level, paved half width (the wider of the tunnel and the road)
        public int Length;              // metres of pad in front of the face
        public bool AtEnd;              // at the road's END (else its START)
        public int NodeD;               // how far out from the face the road's end point lies

        /// <summary>Metres of the road, from its end point, that are held level at the floor's height.</summary>
        public double Flat => Math.Max(0, Length - NodeD);

        public int Out(int x, int z) => (x - FaceX) * OutX + (z - FaceZ) * OutZ;

        public int Across(int x, int z) => (x - FaceX) * OutZ - (z - FaceZ) * OutX;

        private bool Beside(int x, int z) => Math.Abs(Across(x, z)) <= HalfWidth + RoundPortal.MaxBank;

        /// <summary>The column is at the face or behind it: the road does not touch it.</summary>
        public bool Inside(int x, int z)
        {
            var d = Out(x, z);
            return d <= 0 && d >= -Back && Beside(x, z);
        }

        /// <summary>The column is at the mouth, inside or in front: whatever the tunnel built there stays.</summary>
        public bool Near(int x, int z)
        {
            var d = Out(x, z);
            return d <= Length && d >= -Back && Beside(x, z);
        }

        /// <summary>
        /// The height the pad wants in a column whose ground is at <paramref name="ground"/>: the floor on the level part, a 45 degree bank beside it (cut
        /// only). False when the pad has no say there.
        /// </summary>
        public bool Target(int x, int z, float ground, out float target, out bool paved)
        {
            target = ground;
            paved = false;
            var d = Out(x, z);
            if (d < 1 || d > Length)
            {
                return false;
            }

            var side = Math.Abs(Across(x, z));
            var beyond = side - HalfWidth - RoundPortal.Flare(Math.Min(d, RoundPortal.Apron));
            if (beyond > RoundPortal.MaxBank)
            {
                return false;
            }

            paved = side <= HalfWidth;
            if (beyond <= 0)
            {
                target = Floor;
                return true;
            }

            if (ground <= Floor + beyond)
            {
                return false;
            }

            target = Floor + beyond;
            return true;
        }

        /// <summary>Every column the pad may shape.</summary>
        public IEnumerable<KeyValuePair<int, int>> Columns()
        {
            var reach = HalfWidth + RoundPortal.Flare(RoundPortal.Apron) + RoundPortal.MaxBank;
            for (var d = 1; d <= Length; d++)
            {
                for (var a = -reach; a <= reach; a++)
                {
                    yield return new KeyValuePair<int, int>(FaceX + OutX * d + OutZ * a, FaceZ + OutZ * d - OutX * a);
                }
            }
        }

        public static string Encode(IEnumerable<TieIn> ties)
        {
            var words = new List<string>();
            foreach (var t in ties)
            {
                words.Add(string.Join(",", new[] { t.FaceX, t.FaceZ, t.OutX, t.OutZ, t.Floor, t.HalfWidth, t.Length, t.AtEnd ? 1 : 0, t.NodeD }));
            }

            return string.Join("/", words);
        }

        public static List<TieIn> Parse(string text)
        {
            var ties = new List<TieIn>();
            foreach (var word in (text ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = word.Split(',');
                var v = new int[9];
                var ok = f.Length == v.Length;
                for (var i = 0; ok && i < v.Length; i++)
                {
                    ok = int.TryParse(f[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]);
                }

                if (ok)
                {
                    ties.Add(new TieIn { FaceX = v[0], FaceZ = v[1], OutX = v[2], OutZ = v[3], Floor = v[4], HalfWidth = v[5], Length = v[6], AtEnd = v[7] != 0, NodeD = v[8] });
                }
            }

            return ties;
        }

        /// <summary>
        /// Holds a road's design heights to the floor over each mouth's flat part and brings the rest within the grade limit of it. False when the road is too
        /// short to get from one end's height to the other's (the design is left as it was).
        /// </summary>
        public static bool Pin(double[] design, double step, IList<TieIn> ties, double maxGrade)
        {
            if (design == null || design.Length < 2 || ties == null || ties.Count == 0)
            {
                return true;
            }

            var n = design.Length;
            var fixedAt = new double?[n];
            foreach (var t in ties)
            {
                for (var i = 0; i < n; i++)
                {
                    var from = (t.AtEnd ? n - 1 - i : i) * step;
                    if (from > t.Flat + step * 0.999)
                    {
                        continue;
                    }

                    if (fixedAt[i].HasValue && Math.Abs(fixedAt[i].Value - t.Floor) > 1e-9)
                    {
                        return false;
                    }

                    fixedAt[i] = t.Floor;
                }
            }

            // each station must be reachable from every pinned one within the grade: the heights allowed are a band
            var rise = maxGrade * step;
            var result = new double[n];
            for (var i = 0; i < n; i++)
            {
                double lo = double.MinValue, hi = double.MaxValue;
                for (var k = 0; k < n; k++)
                {
                    if (fixedAt[k].HasValue)
                    {
                        lo = Math.Max(lo, fixedAt[k].Value - rise * Math.Abs(i - k));
                        hi = Math.Min(hi, fixedAt[k].Value + rise * Math.Abs(i - k));
                    }
                }

                if (lo > hi + 1e-9)
                {
                    return false;
                }

                result[i] = Math.Max(lo, Math.Min(hi, design[i]));
            }

            Array.Copy(result, design, n);
            return true;
        }
    }
}
