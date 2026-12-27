using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The arithmetic of FarTerrain: where a column's smooth ground is, what that is on the far terrain's heightmap and which of its samples a chunk owns.
    /// The far terrain is 512 m tiles of 257 x 257 samples, one every 2 m, a sample being metres / 256. No game types, so the tests compile it in.
    /// </summary>
    public static class FarTerrainMath
    {
        public const int TileSize = 512;
        public const int Step = 2;
        public const int LastIndex = TileSize / Step;
        public const int PerChunk = 16 / Step; // samples along one side of a chunk
        public const int Samples = PerChunk * PerChunk;
        public const float Height = 256f;

        /// <summary>A change smaller than this is the game's own rounding and smoothing, not an earthwork.</summary>
        public const float ChangeMetres = 0.25f;

        /// <summary>How far ground must have gone down before something standing at its old height means a floor rather than an earthwork.</summary>
        public const float BuiltOverMetres = 1f;

        /// <summary>What a far sample is paved with. The numbers are stored in the save file.</summary>
        public const byte Unpaved = 0, Asphalt = 1, Gravel = 2, Concrete = 3;

        /// <summary>The paving a terrain block's texture stands for: the three the world's road map has a colour for.</summary>
        public static byte PaintOf(int textureId) => textureId == 10 ? Asphalt : textureId == 11 ? Gravel : textureId == 8 ? Concrete : Unpaved;

        /// <summary>The paving of a 2 m cell from its four columns: at least half must be paved, and the most common kind wins.</summary>
        public static byte CellPaint(byte a, byte b, byte c, byte d)
        {
            int asphalt = 0, gravel = 0, concrete = 0;
            Count(a, ref asphalt, ref gravel, ref concrete);
            Count(b, ref asphalt, ref gravel, ref concrete);
            Count(c, ref asphalt, ref gravel, ref concrete);
            Count(d, ref asphalt, ref gravel, ref concrete);
            if (asphalt + gravel + concrete < 2)
            {
                return Unpaved;
            }

            return asphalt >= gravel && asphalt >= concrete ? Asphalt : gravel >= concrete ? Gravel : Concrete;
        }

        private static void Count(byte paint, ref int asphalt, ref int gravel, ref int concrete)
        {
            if (paint == Asphalt)
            {
                asphalt++;
            }
            else if (paint == Gravel)
            {
                gravel++;
            }
            else if (paint == Concrete)
            {
                concrete++;
            }
        }

        public static bool AnyPaint(byte[] paint) => paint != null && Array.Exists(paint, p => p != Unpaved);

        /// <summary>The smooth surface of the topmost terrain block: between its centre and the centre above, where the density crosses zero.</summary>
        public static float SurfaceY(int blockY, int density, int densityAbove)
        {
            if (density >= 0 || densityAbove < 0)
            {
                return blockY + 1f;
            }

            return blockY + 0.5f + (float)-density / (densityAbove - density);
        }

        /// <summary>The heightmap value for a surface. The game's own values sit 1 m under the block surface (and are drawn 0.5 m higher).</summary>
        public static float ToValue(float surfaceY) => Math.Max(0f, Math.Min(1f, (surfaceY - 1f) / Height));

        public static bool Differs(float a, float b, float metres) => Math.Abs(a - b) * Height > metres;

        /// <summary>
        /// Ground that went down while something still stands at the old ground height is a floor under a building, not an earthwork: the far
        /// terrain keeps the old height there.
        /// </summary>
        public static bool BuiltOver(float measured, float original, int topBlockY) =>
            (original - measured) * Height > BuiltOverMetres && topBlockY >= (int)(original * Height);

        public static int Tile(int world) => world >= 0 ? world / TileSize : -((-world + TileSize - 1) / TileSize);

        public static int Index(int world) => (world - Tile(world) * TileSize) / Step;

        public static ushort Pack(float value) => (ushort)Math.Round(Math.Max(0f, Math.Min(1f, value)) * ushort.MaxValue);

        public static float Unpack(ushort packed) => packed / (float)ushort.MaxValue;

        public static string Line(int chunkX, int chunkZ, float[] values, byte[] paint = null)
        {
            var bytes = new byte[Samples * 2];
            for (var i = 0; i < Samples; i++)
            {
                var v = Pack(values[i]);
                bytes[i * 2] = (byte)v;
                bytes[i * 2 + 1] = (byte)(v >> 8);
            }

            var line = chunkX + " " + chunkZ + " " + Convert.ToBase64String(bytes);
            return AnyPaint(paint) ? line + " " + Convert.ToBase64String(paint) : line;
        }

        public static bool TryParse(string line, out int chunkX, out int chunkZ, out float[] values, out byte[] paint)
        {
            chunkX = 0;
            chunkZ = 0;
            values = null;
            paint = new byte[Samples];
            var parts = (line ?? "").Split(' ');
            if ((parts.Length != 3 && parts.Length != 4) || !int.TryParse(parts[0], out chunkX) || !int.TryParse(parts[1], out chunkZ))
            {
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(parts[2].Trim());
                if (parts.Length == 4)
                {
                    var read = Convert.FromBase64String(parts[3].Trim());
                    if (read.Length == Samples)
                    {
                        paint = read;
                    }
                }
            }
            catch (FormatException)
            {
                return false;
            }

            if (bytes.Length != Samples * 2)
            {
                return false;
            }

            values = new float[Samples];
            for (var i = 0; i < Samples; i++)
            {
                values[i] = Unpack((ushort)(bytes[i * 2] | (bytes[i * 2 + 1] << 8)));
            }

            return true;
        }
    }
}
