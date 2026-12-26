using System;

namespace TunnelBoringMod
{
    /// <summary>What the drone's owner is doing, as far as staying out of the way goes.</summary>
    public enum CompanionMood { Calm, Working, Fighting }

    /// <summary>A place relative to the owner's chest, in the frame of where they look (flat): metres to their right, ahead of them, and above the chest.</summary>
    public struct CompanionSpot
    {
        public float Side, Ahead, Up;

        public CompanionSpot(float side, float ahead, float up) { Side = side; Ahead = ahead; Up = up; }

        public float FlatDistance { get { return (float)Math.Sqrt(Side * Side + Ahead * Ahead); } }

        /// <summary>Degrees away from straight ahead: 0 dead ahead, 90 abreast, 180 directly behind.</summary>
        public float Angle { get { return (float)(Math.Atan2(Math.Abs(Side), Ahead) * 180.0 / Math.PI); } }
    }

    /// <summary>Where a following drone should wait and when it should move. Game-free and unit-tested; <c>DroneCompanion</c> does the flying.</summary>
    public static class CompanionMath
    {
        public const float TooClose = 1.5f, CalmMax = 5f, BusyMax = 7f, BusyAngle = 110f, CalmAngle = 60f, Arrived = 0.6f, KeepClear = 1.3f, LookHold = 6f, InputGap = 0.8f;

        /// <summary>Stations to try in order (the first one with a clear line from the owner wins). <paramref name="side"/> is +1 right, -1 left.</summary>
        public static CompanionSpot[] Stations(CompanionMood mood, int side)
        {
            var s = side < 0 ? -1f : 1f;
            if (mood == CompanionMood.Calm)
            {
                return new[]
                {
                    new CompanionSpot(s * 2.8f, -1f, 0.2f), new CompanionSpot(-s * 2.8f, -1f, 0.2f),
                    new CompanionSpot(s * 1.6f, -1.8f, 0.2f), new CompanionSpot(0f, -2.5f, 0.3f), new CompanionSpot(0f, -1.5f, 0.3f)
                };
            }

            var back = mood == CompanionMood.Fighting ? -4.5f : -3.5f;
            var wide = mood == CompanionMood.Fighting ? 2f : 1.5f;
            var up = mood == CompanionMood.Fighting ? 2.2f : 1.4f;
            return new[]
            {
                new CompanionSpot(s * wide, back, up), new CompanionSpot(-s * wide, back, up),
                new CompanionSpot(s * wide, back, 0.3f), new CompanionSpot(-s * wide, back, 0.3f),
                new CompanionSpot(0f, -3f, 0.5f), new CompanionSpot(0f, -2f, 0.3f), new CompanionSpot(0f, -1.2f, 0.8f)
            };
        }

        /// <summary>
        /// Whether the drone should be flying to its station. Calm: it holds still while looked at and while the owner stands still (so it can be walked up to),
        /// unless it is too close or too far. Busy: it has to be well behind, looked at or not. Once moving it carries on until it arrives.
        /// Working but with the controls let go (<paramref name="working"/> false): it holds still, so turning round to it doesn't send it off again.
        /// </summary>
        public static bool ShouldMove(CompanionMood mood, CompanionSpot now, CompanionSpot station, bool moving, bool ownerWalking, bool lookedAt, bool working = true)
        {
            float ds = now.Side - station.Side, da = now.Ahead - station.Ahead, du = now.Up - station.Up;
            var arrived = ds * ds + da * da + du * du <= Arrived * Arrived;
            var far = now.FlatDistance;

            if (mood == CompanionMood.Calm)
            {
                if (lookedAt && far <= LookHold) return false;
                if (far > CalmMax || far < TooClose) return true;
                if (moving) return !arrived;
                return ownerWalking && now.Angle < CalmAngle;
            }

            if (mood == CompanionMood.Working && !working && far >= TooClose && far <= BusyMax) return false;
            if (moving) return !arrived;
            var good = now.Angle >= BusyAngle && far >= TooClose && far <= BusyMax && now.Up >= -0.5f;
            return !good && !arrived;
        }

        /// <summary>True when the straight way from here to the station passes through the owner's space, so the drone should go round the side first.</summary>
        public static bool CrossesOwner(CompanionSpot from, CompanionSpot to)
        {
            float dx = to.Side - from.Side, dz = to.Ahead - from.Ahead;
            var len = dx * dx + dz * dz;
            var t = len < 1e-6f ? 0f : Math.Max(0f, Math.Min(1f, -(from.Side * dx + from.Ahead * dz) / len));
            float x = from.Side + dx * t, z = from.Ahead + dz * t;
            return x * x + z * z < KeepClear * KeepClear;
        }

        public static CompanionMood Mood(bool busy, bool threatened)
        {
            return threatened ? CompanionMood.Fighting : busy ? CompanionMood.Working : CompanionMood.Calm;
        }
    }
}
