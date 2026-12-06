using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Icons drawn in code for the panels and the laptop (shared, so the on-device terminal does not reach into the laptop).</summary>
    public static class PanelIcons
    {
        /// <summary>A gear, light on clear, for the settings buttons.</summary>
        public static Texture2D Cog()
        {
            const int n = 48;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TunnelBoringMod.Cog" };
            var px = new Color32[n * n];
            var light = new Color32(232, 226, 212, 255);
            var none = new Color32(0, 0, 0, 0);
            for (var y = 0; y < n; y++)
            {
                for (var x = 0; x < n; x++)
                {
                    float dx = x - (n - 1) / 2f, dy = y - (n - 1) / 2f;
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Atan2(dy, dx);
                    var tooth = Mathf.Abs(Mathf.Sin(a * 4f)) > 0.6f ? 1f : 0f; // eight teeth
                    var edge = 15f + 6f * tooth;
                    px[y * n + x] = r <= edge && r >= 6.5f ? light : none;
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }
    }
}
