using System;

namespace Fieldbook
{
    /// <summary>
    /// The arithmetic behind the Screen tab: the little picture of where the desktop and the taskbar sit, and the "snap the taskbar to the bottom" button.
    /// Rectangles are in the laptop screen's own units: x to the right, y up, (x, y) the top-left corner, height going down. No game types: unit-tested.
    /// </summary>
    internal static class ScreenDiagram
    {
        public struct Box
        {
            public int X, Y, W, H;

            public Box(int x, int y, int w, int h)
            {
                X = x;
                Y = y;
                W = w;
                H = h;
            }
        }

        /// <summary>
        /// Scales the given rectangles to fit one picture of <paramref name="areaW"/> by <paramref name="areaH"/> pixels, all together with one scale and centred.
        /// The result is in pixels from the picture's top-left corner, y going down; every box is at least 1 pixel each way.
        /// </summary>
        public static Box[] Fit(int areaW, int areaH, Box[] boxes, int pad = 4)
        {
            int minX = int.MaxValue, maxX = int.MinValue, top = int.MinValue, bottom = int.MaxValue;
            foreach (var b in boxes)
            {
                minX = Math.Min(minX, b.X);
                maxX = Math.Max(maxX, b.X + b.W);
                top = Math.Max(top, b.Y);
                bottom = Math.Min(bottom, b.Y - b.H);
            }

            double spanX = Math.Max(1, maxX - minX), spanY = Math.Max(1, top - bottom);
            var s = Math.Min((areaW - 2.0 * pad) / spanX, (areaH - 2.0 * pad) / spanY);
            var offX = (areaW - spanX * s) / 2.0;
            var offY = (areaH - spanY * s) / 2.0;
            var result = new Box[boxes.Length];
            for (var i = 0; i < boxes.Length; i++)
            {
                var b = boxes[i];
                result[i] = new Box(
                    (int)Math.Round(offX + (b.X - minX) * s),
                    (int)Math.Round(offY + (top - b.Y) * s),
                    Math.Max(1, (int)Math.Round(b.W * s)),
                    Math.Max(1, (int)Math.Round(b.H * s)));
            }

            return result;
        }

        /// <summary>Puts the taskbar along the bottom edge of the desktop: the same left and width, its bottom on the desktop's bottom. Returns the bar's left, top and width (its height is kept).</summary>
        public static void SnapBarToBottom(int deskX, int deskY, int deskW, int deskH, int barH, out int barX, out int barY, out int barW)
        {
            barX = deskX;
            barW = deskW;
            barY = deskY - deskH + barH;
        }
    }
}
