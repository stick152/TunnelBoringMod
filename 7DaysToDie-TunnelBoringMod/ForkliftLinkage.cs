using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The forklift's mast, seen from the side (forward, up; as the model is built): it tips about a pin at its foot, pushed by the two
    /// tilt cylinders, and the carriage rides up it. Pins measured from the model's pieces. No game types: unit-tested.
    /// </summary>
    internal static class ForkliftLinkage
    {
        internal const double PivotZ = -0.30, PivotUp = 0.25;   // the mast's foot
        internal const double BaseZ = -0.70, BaseUp = 0.745;    // the cylinders' ends on the body
        internal const double RodZ = -0.31, RodUp = 0.89;       // and on the mast, with the mast upright
        internal const double TiltBack = -10, TiltForward = 6;  // degrees; forward is positive
        internal const double TiltSpeed = 5;                    // degrees a second
        internal const double LiftTop = 2.2, LiftSpeed = 0.45;  // metres of travel, and a second
        internal const double FreeLift = 0.84;                  // the carriage alone, until its top is level with the mast's
        internal const double LiftBottom = -0.17;               // the tines are modelled this far above the ground
        internal const double Barrel = 0.25;                    // of the cylinder's length, from the body end

        // the tines hang on the carriage's crossbar; each is this far to its side of the middle
        internal const double SpreadMin = 0.125;                // about touching the pieces at the bar's middle
        internal const double SpreadMax = 0.52;                 // the outer edge at the bar's end
        internal const double SpreadStart = 0.225;              // fits a box pallet's slots from all sides
        internal const double SpreadSpeed = 0.15;               // each tine, metres a second

        internal static double Spread(double to) => Math.Max(SpreadMin, Math.Min(SpreadMax, to));

        /// <summary>A pallet block the forks take up: one with goods on it, not a bare pallet or a piece that only sits on another.</summary>
        internal static bool IsLoadedPallet(string block) =>
            block.StartsWith("pallet") && !block.StartsWith("palletEmpty") && !block.EndsWith("Helper")
            && (block.Contains("Base") || block == "palletCans" || block == "palletCompressedCardboard");

        /// <summary>How far the inner stage has slid up: it waits for the carriage to reach the top of the outer rails.</summary>
        internal static double InnerRise(double height) => Math.Max(0, height - FreeLift);

        /// <summary>A point of the upright mast, once it is tipped.</summary>
        internal static void Tip(double z, double up, double degrees, out double toZ, out double toUp)
        {
            var a = degrees * Math.PI / 180;
            var dz = z - PivotZ;
            var dy = up - PivotUp;
            toZ = PivotZ + dz * Math.Cos(a) + dy * Math.Sin(a);
            toUp = PivotUp + dy * Math.Cos(a) - dz * Math.Sin(a);
        }

        /// <summary>The tilt cylinders: their length, and degrees turned (nose up is positive) from how they are modelled.</summary>
        internal static void Cylinder(double tilt, out double length, out double turn)
        {
            Tip(RodZ, RodUp, tilt, out var z, out var up);
            double dz = z - BaseZ, dy = up - BaseUp;
            length = Math.Sqrt(dz * dz + dy * dy);
            turn = (Math.Atan2(dy, dz) - Math.Atan2(RodUp - BaseUp, RodZ - BaseZ)) * 180 / Math.PI;
        }

        internal static double Modelled => Math.Sqrt((RodZ - BaseZ) * (RodZ - BaseZ) + (RodUp - BaseUp) * (RodUp - BaseUp));
    }
}
