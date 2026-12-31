using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the operator's two hands ask of the rear arm, from keys, mouse or gamepad. Each hand is a stick, -1 to 1 each way,
    /// sideways (right positive) and fore and aft (forward positive). The backhoe (SAE) pattern, the default, puts the boom under the
    /// left hand and the stick (dipper) under the right; the excavator (ISO) pattern swaps those two. Swing is always the left hand,
    /// the bucket always the right. No game types: unit-tested.
    /// </summary>
    public static class RearControls
    {
        /// <summary>The excavator pattern instead of the backhoe one.</summary>
        public static bool Iso;

        /// <summary>How far the mouse moves, in the game's mouse units, to push a lever all the way.</summary>
        public static float MouseTravel = 12f;

        public const float MouseDead = 0.08f;

        /// <summary>
        /// The four arm levers from the operator's left, forward or left-hand-left positive: the left hand's sideways and fore-and-aft
        /// levers, then the right hand's fore-and-aft and sideways ones.
        /// </summary>
        public static void Levers(float leftX, float leftY, float rightX, float rightY, out float one, out float two, out float three, out float four)
        {
            one = -Within(leftX);
            two = Within(leftY);
            three = Within(rightY);
            four = -Within(rightX);
        }

        /// <summary>
        /// What the levers do: swing toward the operator's left, boom down, stick out and bucket curl, each -1 to 1.
        /// The pattern decides which of the two inner levers is the boom's.
        /// </summary>
        public static void Work(bool iso, float one, float two, float three, float four, out float swingLeft, out float boomDown, out float stickOut, out float curl)
        {
            swingLeft = one;
            boomDown = iso ? three : two;
            stickOut = iso ? two : three;
            curl = four;
        }

        /// <summary>The mouse, held, is a lever: each movement pushes it further, and it stays until moved back or let go.</summary>
        public static float Push(float at, float moved, float travel) => Within(at + moved / Math.Max(0.1f, travel));

        /// <summary>Nothing within the dead zone, then up to full from its edge.</summary>
        public static float Dead(float v, float zone) => Math.Abs(v) <= zone ? 0f : Math.Sign(v) * Within((Math.Abs(v) - zone) / (1f - zone));

        public static float Within(float v) => Math.Max(-1f, Math.Min(1f, v));
    }
}
