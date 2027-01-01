namespace TunnelBoringMod
{
    /// <summary>
    /// Which of the player 4x4's underside pieces is which. The table is every piece of the model's full-detail mesh (low and high
    /// corners, in the model's own space: right, up, forward); a piece of any level of detail is what the piece nearest to it is.
    /// Game-free.
    /// </summary>
    internal static class Truck4x4Shape
    {
        internal enum Role
        {
            None, FrontAxle, RearAxle, KnuckleL, KnuckleR, Tie, Drag, SpringFL, SpringFR, SpringRL, SpringRR, ShockFL, ShockFR, ShockRL, ShockRR, ArmFL, ArmFR, ArmRL, ArmRR, ShaftFront, ShaftRear, Exhaust
        }

        private struct Piece
        {
            public Role Role;
            public float[] Box;
        }

        private const float Near = 0.15f, ShockNear = 0.3f;   // the low-detail shocks are shorter

        /// <summary>What the piece with these corners is.</summary>
        internal static Role Match(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            var best = float.MaxValue;
            var found = Role.None;
            foreach (var p in Pieces)
            {
                var b = p.Box;
                var away = Off(x0, x1, b[0], b[3]) + Off(y0, y1, b[1], b[4]) + Off(z0, z1, b[2], b[5]);
                if (away >= best) continue;
                best = away;
                found = p.Role;
            }

            var shock = found == Role.ShockFL || found == Role.ShockFR || found == Role.ShockRL || found == Role.ShockRR;
            return best < (shock ? ShockNear : Near) ? found : Role.None;
        }

        // how far apart two spans are: their middles, and their lengths
        private static float Off(float lo, float hi, float otherLo, float otherHi) =>
            System.Math.Abs(lo + hi - otherLo - otherHi) / 2f + System.Math.Abs(hi - lo - (otherHi - otherLo));

        private static Piece P(Role role, float x0, float y0, float z0, float x1, float y1, float z1) =>
            new Piece { Role = role, Box = new[] { x0, y0, z0, x1, y1, z1 } };

        private static readonly Piece[] Pieces =
        {
            P(Role.None, -0.586f, 0.919f, -2.032f, 0.586f, 1.185f, 2.032f),
            P(Role.None, -0.883f, 0.967f, -2.644f, 0.883f, 1.683f, 2.275f),
            P(Role.Exhaust, 0.551f, 0.815f, -2.120f, 1.041f, 1.131f, -0.347f),
            P(Role.Exhaust, -1.041f, 0.815f, -2.120f, -0.551f, 1.131f, -0.347f),
            P(Role.ShockRR, 0.661f, 0.752f, -1.508f, 0.919f, 1.629f, -1.078f),
            P(Role.ShockFR, 0.661f, 0.752f, 1.078f, 0.919f, 1.629f, 1.508f),
            P(Role.ShockFL, -0.919f, 0.752f, 1.078f, -0.661f, 1.629f, 1.508f),
            P(Role.ShockRL, -0.919f, 0.752f, -1.508f, -0.661f, 1.629f, -1.078f),
            P(Role.None, -0.168f, 0.953f, 1.189f, 0.136f, 1.258f, 1.663f),
            P(Role.None, -0.359f, 0.744f, 1.256f, 0.148f, 1.202f, 1.497f),
            P(Role.Exhaust, -1.077f, 0.970f, 0.320f, -0.553f, 1.510f, 1.108f),
            P(Role.Exhaust, 0.553f, 0.970f, 0.320f, 1.077f, 1.510f, 1.108f),
            P(Role.Exhaust, -0.435f, 1.047f, -0.206f, -0.128f, 1.192f, 1.441f),
            P(Role.Exhaust, 0.128f, 1.047f, -0.206f, 0.435f, 1.192f, 1.441f),
            P(Role.None, -0.190f, 0.998f, 1.623f, 0.098f, 1.201f, 1.701f),
            P(Role.RearAxle, -0.192f, 0.447f, -1.623f, 0.192f, 0.831f, -1.511f),
            P(Role.FrontAxle, -0.192f, 0.447f, 1.511f, 0.192f, 0.831f, 1.623f),
            P(Role.Exhaust, -0.471f, 0.788f, -2.893f, -0.340f, 0.913f, -2.631f),
            P(Role.Exhaust, 0.340f, 0.788f, -2.893f, 0.471f, 0.913f, -2.631f),
            P(Role.Exhaust, 0.493f, 0.788f, -2.893f, 0.624f, 0.913f, -2.631f),
            P(Role.Exhaust, -0.624f, 0.788f, -2.893f, -0.493f, 0.913f, -2.631f),
            P(Role.None, -0.589f, 0.947f, -0.834f, -0.447f, 1.001f, -0.783f),
            P(Role.None, 0.447f, 0.947f, 0.783f, 0.589f, 1.001f, 0.834f),
            P(Role.Exhaust, 0.919f, 0.942f, -0.354f, 1.133f, 1.171f, 0.324f),
            P(Role.None, 0.447f, 0.947f, -0.834f, 0.589f, 1.001f, -0.783f),
            P(Role.Exhaust, -1.133f, 0.942f, -0.354f, -0.919f, 1.171f, 0.324f),
            P(Role.None, -0.589f, 0.947f, 0.783f, -0.447f, 1.001f, 0.834f),
            P(Role.RearAxle, -0.159f, 0.679f, -1.395f, 0.138f, 1.226f, -0.968f),
            P(Role.ShaftFront, -0.045f, 0.773f, -0.697f, 0.029f, 0.908f, -0.542f),
            P(Role.SpringRL, -0.558f, 0.771f, -1.965f, -0.470f, 0.985f, -0.818f),
            P(Role.Tie, -0.786f, 0.514f, 1.668f, 0.786f, 0.564f, 1.713f),
            P(Role.SpringFL, -0.558f, 0.771f, 0.818f, -0.470f, 0.985f, 1.965f),
            P(Role.SpringRR, 0.470f, 0.771f, -1.965f, 0.558f, 0.985f, -0.818f),
            P(Role.SpringFR, 0.470f, 0.771f, 0.818f, 0.558f, 0.985f, 1.965f),
            P(Role.FrontAxle, -1.075f, 0.429f, 1.331f, 1.075f, 0.852f, 1.520f),
            P(Role.RearAxle, -1.075f, 0.429f, -1.520f, 1.075f, 0.852f, -1.331f),
            P(Role.KnuckleR, 0.743f, 0.507f, 1.651f, 0.822f, 0.686f, 1.734f),
            P(Role.None, 0.410f, 1.360f, 1.904f, 0.804f, 1.617f, 2.084f),
            P(Role.KnuckleL, -0.822f, 0.507f, 1.651f, -0.743f, 0.686f, 1.734f),
            P(Role.ShaftRear, -0.076f, 0.770f, -0.908f, 0.053f, 0.899f, -0.770f),
            P(Role.ShaftFront, -0.073f, 1.069f, 1.049f, 0.049f, 1.157f, 1.192f),
            P(Role.ShaftFront, -0.044f, 1.038f, 0.984f, 0.029f, 1.173f, 1.139f),
            P(Role.ShaftFront, -0.073f, 0.791f, -0.750f, 0.049f, 0.881f, -0.607f),
            P(Role.ArmRL, -0.694f, 0.571f, -1.323f, -0.310f, 0.960f, -0.189f),
            P(Role.ArmFL, -0.694f, 0.571f, 0.189f, -0.310f, 0.960f, 1.323f),
            P(Role.ArmRR, 0.310f, 0.571f, -1.323f, 0.694f, 0.960f, -0.189f),
            P(Role.ArmFR, 0.310f, 0.571f, 0.189f, 0.694f, 0.960f, 1.323f),
            P(Role.ShaftRear, -0.094f, 0.750f, -0.969f, 0.072f, 0.916f, -0.906f),
            P(Role.Drag, -0.115f, 0.625f, 1.661f, -0.040f, 0.681f, 1.720f),
            P(Role.Drag, 0.040f, 0.625f, 1.661f, 0.115f, 0.681f, 1.720f),
            P(Role.Drag, 0.111f, 0.627f, 1.664f, 0.357f, 0.679f, 1.717f),
            P(Role.Drag, -0.357f, 0.627f, 1.664f, -0.111f, 0.679f, 1.717f),
            P(Role.RearAxle, -0.574f, 0.529f, -1.531f, -0.556f, 0.947f, -1.299f),
            P(Role.FrontAxle, -0.574f, 0.529f, 1.299f, -0.556f, 0.947f, 1.531f),
            P(Role.FrontAxle, -0.471f, 0.529f, 1.299f, -0.453f, 0.947f, 1.531f),
            P(Role.RearAxle, -0.471f, 0.529f, -1.531f, -0.453f, 0.947f, -1.299f),
            P(Role.RearAxle, 0.453f, 0.529f, -1.531f, 0.471f, 0.947f, -1.299f),
            P(Role.FrontAxle, 0.453f, 0.529f, 1.299f, 0.471f, 0.947f, 1.531f),
            P(Role.FrontAxle, 0.556f, 0.529f, 1.299f, 0.574f, 0.947f, 1.531f),
            P(Role.RearAxle, 0.556f, 0.529f, -1.531f, 0.574f, 0.947f, -1.299f),
            P(Role.None, -0.131f, 1.098f, 1.287f, 0.122f, 1.347f, 1.591f),
            P(Role.KnuckleL, -0.818f, 0.632f, 1.656f, -0.748f, 0.675f, 1.729f),
            P(Role.Drag, 0.051f, 0.616f, 1.676f, 0.081f, 0.689f, 1.706f),
            P(Role.Drag, -0.081f, 0.616f, 1.676f, -0.051f, 0.689f, 1.706f),
            P(Role.KnuckleR, 0.748f, 0.632f, 1.656f, 0.818f, 0.675f, 1.729f),
            P(Role.None, -0.348f, 0.926f, -2.443f, 0.348f, 1.190f, -1.103f),
            P(Role.None, 0.583f, 1.531f, 1.063f, 0.651f, 1.636f, 1.169f),
            P(Role.ShaftRear, -0.067f, 0.778f, -0.902f, 0.044f, 0.889f, -0.766f),
            P(Role.None, -0.651f, 1.531f, 1.063f, -0.583f, 1.636f, 1.169f),
            P(Role.None, -0.383f, 0.890f, -0.218f, -0.299f, 0.984f, -0.118f),
            P(Role.None, 0.299f, 0.890f, -0.218f, 0.383f, 0.984f, -0.118f),
            P(Role.None, -0.383f, 0.890f, 0.118f, -0.299f, 0.984f, 0.218f),
            P(Role.None, 0.299f, 0.890f, 0.118f, 0.383f, 0.984f, 0.218f),
            P(Role.Exhaust, 0.315f, 0.756f, -2.582f, 0.646f, 0.931f, -2.111f),
            P(Role.FrontAxle, -0.192f, 0.455f, 1.247f, 0.192f, 0.839f, 1.345f),
            P(Role.Exhaust, -0.646f, 0.756f, -2.582f, -0.315f, 0.931f, -2.111f),
            P(Role.RearAxle, -0.192f, 0.455f, -1.345f, 0.192f, 0.839f, -1.247f),
            P(Role.RearAxle, 0.482f, 0.609f, -1.300f, 0.736f, 0.660f, -1.186f),
            P(Role.None, 0.254f, 0.930f, 0.115f, 0.413f, 0.970f, 0.154f),
            P(Role.RearAxle, 0.432f, 0.727f, -1.582f, 0.593f, 0.822f, -1.301f),
            P(Role.RearAxle, -0.593f, 0.727f, -1.582f, -0.432f, 0.822f, -1.301f),
            P(Role.None, 0.440f, 1.013f, -1.973f, 0.599f, 1.053f, -1.934f),
            P(Role.FrontAxle, 0.432f, 0.727f, 1.301f, 0.593f, 0.822f, 1.582f),
            P(Role.None, 0.440f, 1.013f, 1.934f, 0.599f, 1.053f, 1.973f),
            P(Role.FrontAxle, 0.482f, 0.609f, 1.186f, 0.736f, 0.660f, 1.300f),
            P(Role.None, 0.254f, 0.930f, -0.154f, 0.413f, 0.970f, -0.115f),
            P(Role.RearAxle, -0.736f, 0.609f, -1.300f, -0.482f, 0.660f, -1.186f),
            P(Role.FrontAxle, -0.593f, 0.727f, 1.301f, -0.432f, 0.822f, 1.582f),
            P(Role.None, -0.413f, 0.930f, -0.154f, -0.254f, 0.970f, -0.115f),
            P(Role.FrontAxle, -0.736f, 0.609f, 1.186f, -0.482f, 0.660f, 1.300f),
            P(Role.None, -0.599f, 1.013f, -1.973f, -0.440f, 1.053f, -1.934f),
            P(Role.None, -0.599f, 1.013f, 1.934f, -0.440f, 1.053f, 1.973f),
            P(Role.None, -0.413f, 0.930f, 0.115f, -0.254f, 0.970f, 0.154f),
            P(Role.None, 0.445f, 0.947f, 1.929f, 0.598f, 1.001f, 1.980f),
            P(Role.None, -0.598f, 0.947f, -1.980f, -0.445f, 1.001f, -1.929f),
            P(Role.None, 0.445f, 0.947f, -1.980f, 0.598f, 1.001f, -1.929f),
            P(Role.None, -0.598f, 0.947f, 1.929f, -0.445f, 1.001f, 1.980f),
            P(Role.ShaftFront, -0.078f, 1.091f, 1.066f, 0.053f, 1.129f, 1.101f),
            P(Role.ShaftFront, -0.033f, 0.771f, -0.672f, 0.012f, 0.905f, -0.613f),
            P(Role.ShaftFront, -0.078f, 0.818f, -0.661f, 0.053f, 0.855f, -0.625f),
            P(Role.ShaftFront, -0.050f, 0.815f, -0.519f, 0.032f, 1.133f, 0.972f),
            P(Role.ShaftFront, -0.033f, 1.041f, 1.055f, 0.012f, 1.175f, 1.115f),
            P(Role.None, -0.267f, 0.947f, -0.809f, 0.267f, 1.122f, -0.153f),
            P(Role.None, -0.590f, 0.903f, -1.989f, -0.565f, 1.068f, -1.915f),
            P(Role.RearAxle, -0.951f, 0.757f, -1.483f, -0.767f, 0.826f, -1.446f),
            P(Role.None, -0.612f, 0.954f, 1.935f, -0.598f, 0.995f, 1.974f),
            P(Role.None, -0.475f, 0.903f, 1.915f, -0.451f, 1.068f, 1.989f),
            P(Role.None, -0.612f, 0.954f, -1.974f, -0.598f, 0.995f, -1.935f),
            P(Role.None, -0.590f, 0.903f, 1.915f, -0.565f, 1.068f, 1.989f),
            P(Role.None, -0.475f, 0.903f, -1.989f, -0.451f, 1.068f, -1.915f),
            P(Role.None, 0.565f, 0.903f, 1.915f, 0.590f, 1.068f, 1.989f),
            P(Role.FrontAxle, -0.951f, 0.757f, 1.446f, -0.767f, 0.826f, 1.483f),
            P(Role.None, 0.451f, 0.903f, 1.915f, 0.475f, 1.068f, 1.989f),
            P(Role.None, 0.451f, 0.903f, -1.989f, 0.475f, 1.068f, -1.915f),
            P(Role.None, 0.565f, 0.903f, -1.989f, 0.590f, 1.068f, -1.915f),
            P(Role.None, 0.598f, 0.954f, -1.974f, 0.612f, 0.995f, -1.935f),
            P(Role.None, 0.598f, 0.954f, 1.935f, 0.612f, 0.995f, 1.974f),
            P(Role.RearAxle, 0.767f, 0.757f, -1.483f, 0.951f, 0.826f, -1.446f),
            P(Role.FrontAxle, 0.767f, 0.757f, 1.446f, 0.951f, 0.826f, 1.483f),
            P(Role.FrontAxle, 0.494f, 0.564f, 1.212f, 0.554f, 0.710f, 1.341f),
            P(Role.KnuckleL, -1.084f, 0.581f, 1.534f, -0.737f, 0.676f, 1.739f),
            P(Role.RearAxle, 0.494f, 0.564f, -1.341f, 0.554f, 0.710f, -1.212f),
            P(Role.RearAxle, -0.554f, 0.564f, -1.341f, -0.494f, 0.710f, -1.212f),
            P(Role.FrontAxle, -0.554f, 0.564f, 1.212f, -0.494f, 0.710f, 1.341f),
            P(Role.KnuckleR, 0.737f, 0.581f, 1.534f, 1.084f, 0.676f, 1.739f),
            P(Role.Drag, -0.096f, 0.639f, 1.593f, 0.096f, 0.668f, 1.730f),
            P(Role.RearAxle, -0.096f, 0.639f, -1.730f, 0.096f, 0.668f, -1.593f),
            P(Role.None, -0.871f, 1.554f, 1.090f, -0.572f, 1.640f, 1.137f),
            P(Role.Exhaust, 0.812f, 1.017f, -0.440f, 1.060f, 1.157f, -0.400f),
            P(Role.None, 0.572f, 1.554f, 1.090f, 0.871f, 1.640f, 1.137f),
            P(Role.Exhaust, -1.080f, 1.026f, 0.476f, -0.816f, 1.146f, 0.603f),
            P(Role.Exhaust, -1.060f, 1.017f, -0.440f, -0.812f, 1.157f, -0.400f),
            P(Role.Exhaust, 0.816f, 1.026f, 0.476f, 1.080f, 1.146f, 0.603f),
            P(Role.ShaftRear, -0.035f, 0.808f, -0.775f, 0.010f, 0.858f, -0.727f),
            P(Role.ShaftFront, -0.035f, 1.088f, 1.167f, 0.010f, 1.135f, 1.217f),
            P(Role.ShaftFront, -0.032f, 1.072f, 0.962f, 0.014f, 1.122f, 1.015f),
            P(Role.ShaftFront, -0.032f, 0.826f, -0.562f, 0.014f, 0.877f, -0.508f),
            P(Role.RearAxle, -0.811f, 0.727f, -1.495f, -0.786f, 0.809f, -1.422f),
            P(Role.FrontAxle, -0.811f, 0.727f, 1.422f, -0.786f, 0.809f, 1.495f),
            P(Role.RearAxle, -0.941f, 0.722f, -1.495f, -0.916f, 0.843f, -1.422f),
            P(Role.FrontAxle, -0.941f, 0.722f, 1.422f, -0.916f, 0.843f, 1.495f),
            P(Role.RearAxle, -0.763f, 0.565f, -1.342f, -0.672f, 0.709f, -1.178f),
            P(Role.FrontAxle, -0.763f, 0.565f, 1.178f, -0.672f, 0.709f, 1.342f),
            P(Role.RearAxle, 0.786f, 0.727f, -1.495f, 0.811f, 0.809f, -1.422f),
            P(Role.RearAxle, 0.916f, 0.722f, -1.495f, 0.941f, 0.843f, -1.422f),
            P(Role.FrontAxle, 0.916f, 0.722f, 1.422f, 0.941f, 0.843f, 1.495f),
            P(Role.RearAxle, 0.672f, 0.565f, -1.342f, 0.763f, 0.709f, -1.178f),
            P(Role.FrontAxle, 0.786f, 0.727f, 1.422f, 0.811f, 0.809f, 1.495f),
            P(Role.FrontAxle, 0.672f, 0.565f, 1.178f, 0.763f, 0.709f, 1.342f),
            P(Role.FrontAxle, -0.481f, 0.903f, 1.289f, -0.443f, 0.919f, 1.334f),
            P(Role.FrontAxle, -0.584f, 0.903f, 1.289f, -0.546f, 0.919f, 1.334f),
            P(Role.RearAxle, -0.482f, 0.903f, -1.543f, -0.442f, 0.919f, -1.498f),
            P(Role.FrontAxle, -0.482f, 0.903f, 1.498f, -0.442f, 0.919f, 1.543f),
            P(Role.Exhaust, -0.441f, 0.817f, -2.666f, -0.370f, 0.885f, -2.576f),
            P(Role.RearAxle, -0.131f, 0.511f, -1.567f, -0.106f, 0.535f, -1.547f),
            P(Role.RearAxle, -0.131f, 0.747f, -1.567f, -0.106f, 0.772f, -1.547f),
            P(Role.Drag, -0.758f, 0.642f, 1.679f, -0.223f, 0.665f, 1.702f),
            P(Role.RearAxle, -0.180f, 0.630f, -1.567f, -0.155f, 0.652f, -1.547f),
            P(Role.FrontAxle, -0.180f, 0.630f, 1.547f, -0.155f, 0.652f, 1.567f),
            P(Role.FrontAxle, -0.131f, 0.511f, 1.547f, -0.106f, 0.535f, 1.567f),
            P(Role.FrontAxle, -0.585f, 0.903f, 1.498f, -0.546f, 0.919f, 1.543f),
            P(Role.RearAxle, -0.585f, 0.903f, -1.543f, -0.546f, 0.919f, -1.498f),
            P(Role.RearAxle, -0.481f, 0.903f, -1.334f, -0.443f, 0.919f, -1.289f),
            P(Role.Exhaust, -0.594f, 0.817f, -2.666f, -0.523f, 0.885f, -2.576f),
            P(Role.RearAxle, -0.584f, 0.903f, -1.334f, -0.546f, 0.919f, -1.289f),
            P(Role.RearAxle, 0.442f, 0.903f, -1.543f, 0.482f, 0.919f, -1.498f),
            P(Role.Drag, 0.223f, 0.642f, 1.679f, 0.758f, 0.665f, 1.702f),
            P(Role.FrontAxle, 0.155f, 0.630f, 1.547f, 0.180f, 0.652f, 1.567f),
            P(Role.RearAxle, -0.011f, 0.461f, -1.567f, 0.011f, 0.487f, -1.547f),
            P(Role.FrontAxle, -0.131f, 0.747f, 1.547f, -0.106f, 0.772f, 1.567f),
            P(Role.FrontAxle, 0.106f, 0.747f, 1.547f, 0.131f, 0.772f, 1.567f),
            P(Role.RearAxle, 0.106f, 0.511f, -1.567f, 0.131f, 0.535f, -1.547f),
            P(Role.RearAxle, 0.106f, 0.747f, -1.567f, 0.131f, 0.772f, -1.547f),
            P(Role.FrontAxle, 0.106f, 0.511f, 1.547f, 0.131f, 0.535f, 1.567f),
            P(Role.RearAxle, 0.155f, 0.630f, -1.567f, 0.180f, 0.652f, -1.547f),
            P(Role.FrontAxle, -0.011f, 0.461f, 1.547f, 0.011f, 0.487f, 1.567f),
            P(Role.RearAxle, 0.546f, 0.903f, -1.543f, 0.585f, 0.919f, -1.498f),
            P(Role.FrontAxle, 0.546f, 0.903f, 1.498f, 0.585f, 0.919f, 1.543f),
            P(Role.FrontAxle, 0.443f, 0.903f, 1.289f, 0.481f, 0.919f, 1.334f),
            P(Role.FrontAxle, 0.442f, 0.903f, 1.498f, 0.482f, 0.919f, 1.543f),
            P(Role.FrontAxle, 0.546f, 0.903f, 1.289f, 0.584f, 0.919f, 1.334f),
            P(Role.RearAxle, 0.443f, 0.903f, -1.334f, 0.481f, 0.919f, -1.289f),
            P(Role.Exhaust, 0.370f, 0.817f, -2.666f, 0.441f, 0.885f, -2.576f),
            P(Role.Exhaust, 0.523f, 0.817f, -2.666f, 0.594f, 0.885f, -2.576f),
            P(Role.RearAxle, 0.546f, 0.903f, -1.334f, 0.584f, 0.919f, -1.289f),
            P(Role.SpringFL, -0.564f, 0.809f, 1.734f, -0.466f, 0.940f, 1.795f),
            P(Role.SpringRL, -0.564f, 0.809f, -1.795f, -0.466f, 0.940f, -1.734f),
            P(Role.SpringFL, -0.564f, 0.809f, 0.991f, -0.466f, 0.940f, 1.051f),
            P(Role.RearAxle, -0.608f, 0.878f, -1.550f, -0.417f, 0.903f, -1.284f),
            P(Role.FrontAxle, -0.608f, 0.878f, 1.284f, -0.417f, 0.903f, 1.550f),
            P(Role.SpringRL, -0.564f, 0.809f, -1.051f, -0.466f, 0.940f, -0.991f),
            P(Role.SpringFR, 0.466f, 0.809f, 1.734f, 0.564f, 0.940f, 1.795f),
            P(Role.SpringRR, 0.466f, 0.809f, -1.795f, 0.564f, 0.940f, -1.734f),
            P(Role.SpringRR, 0.466f, 0.809f, -1.051f, 0.564f, 0.940f, -0.991f),
            P(Role.RearAxle, 0.417f, 0.878f, -1.550f, 0.608f, 0.903f, -1.284f),
            P(Role.FrontAxle, 0.417f, 0.878f, 1.284f, 0.608f, 0.903f, 1.550f),
            P(Role.SpringFR, 0.466f, 0.809f, 0.991f, 0.564f, 0.940f, 1.051f),
        };
    }
}
