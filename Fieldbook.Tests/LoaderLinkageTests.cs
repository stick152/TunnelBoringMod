using TunnelBoringMod;
using Xunit;
using L = TunnelBoringMod.LoaderLinkage;

namespace Fieldbook.Tests
{
    public class LoaderLinkageTests
    {
        [Fact]
        public void The_modelled_pose_moves_nothing()
        {
            Assert.True(L.TryPose(0, L.TiltRest, out var p));
            foreach (var angle in new[] { p.Arm, p.Bucket, p.Rocker, p.Coupler, p.Lifter, p.Tilter }) Assert.Equal(0, angle, 6);
        }

        [Fact]
        public void Raising_lifts_the_bucket_pin_and_lengthens_the_lift_cylinder()
        {
            Assert.True(L.TryPose(30, L.TiltRest, out var p));
            Assert.True(p.Bucketed.Y > L.BucketPin.Y + 0.8);
            Assert.True(p.LiftLength > L.Distance(L.LiftBase, L.LiftRod) + 0.2);
        }

        [Fact]
        public void A_longer_bucket_cylinder_dumps_and_a_shorter_one_curls()
        {
            Assert.True(L.TryPose(0, L.TiltRest + 0.2, out var dump));
            Assert.True(L.TryPose(15, L.TiltRest - 0.2, out var curl));
            Assert.True(dump.Bucket < -15);
            Assert.True(curl.Bucket > 15);
        }

        [Fact]
        public void The_links_keep_their_lengths()
        {
            Assert.True(L.TryPose(25, 1.3, out var p));
            Assert.Equal(L.Distance(L.RockerPin, L.TiltRod), L.Distance(p.Rocked, p.Joint), 6);
            var ear = L.Turn(L.CouplerPin, L.BucketPin, p.Bucket);
            var moved = new L.Point(ear.Z + p.Bucketed.Z - L.BucketPin.Z, ear.Y + p.Bucketed.Y - L.BucketPin.Y);
            Assert.Equal(L.Distance(L.TiltRod, L.CouplerPin), L.Distance(p.Joint, moved), 6);
        }

        [Fact]
        public void Every_lever_movement_stays_within_the_stops()
        {
            double lift = 0, tilt = L.TiltRest;
            // curl right back, then raise, dump, and lower again
            foreach (var (up, out_) in new[] { (0.0, -0.01), (1.0, 0.0), (0.0, 0.01), (-1.0, 0.0) })
            {
                for (var i = 0; i < 100; i++)
                {
                    L.Move(ref lift, ref tilt, up, out_);
                    Assert.True(L.TryPose(lift, tilt, out _), $"lift {lift} tilt {tilt}");
                }

                if (up > 0) Assert.Equal(L.LiftHigh, lift, 6);
                if (up < 0) Assert.Equal(L.LiftLow, lift, 6);
            }
        }

        [Fact]
        public void Only_the_rod_slides_until_it_is_all_in()
        {
            Assert.Equal(0.5, L.Slide(0.5, 1.14, 1.4), 6);      // barrel stays
            Assert.Equal(1.4, L.Slide(1.14, 1.14, 1.4), 6);     // the rod's end is on its pin
            Assert.Equal(0.9, L.Slide(1.14, 1.14, 0.9), 6);
            Assert.True(L.Slide(1.06, 1.14, 0.9) < 0.9);        // the barrel does not poke through
        }

        [Theory]   // bounds of the pieces in the backhoe's close-up model
        [InlineData(-0.55f, 0.36f, 0.34f, -0.46f, 1.53f, 2.63f, 1)]
        [InlineData(-0.46f, 0.65f, 1.83f, 0.46f, 0.97f, 2.20f, 1)]
        [InlineData(0.55f, 0.66f, 2.07f, 0.61f, 0.79f, 2.16f, 1)]
        [InlineData(-1.15f, 0.27f, 2.58f, 1.15f, 1.15f, 3.39f, 2)]
        [InlineData(1.09f, 0.47f, 3.35f, 1.18f, 0.51f, 3.51f, 2)]
        [InlineData(0.42f, 0.37f, 2.48f, 0.45f, 0.86f, 2.63f, 2)]
        [InlineData(0.44f, 0.86f, 0.33f, 0.55f, 0.97f, 1.50f, 3)]
        [InlineData(0.44f, 1.18f, 0.99f, 0.56f, 1.68f, 2.10f, 4)]
        [InlineData(0.43f, 0.59f, 2.08f, 0.58f, 1.22f, 2.31f, 5)]
        [InlineData(0.45f, 0.76f, 2.07f, 0.55f, 1.23f, 2.61f, 6)]
        [InlineData(0.47f, 1.16f, 2.07f, 0.53f, 1.24f, 2.15f, 6)]
        [InlineData(0.55f, 1.09f, 1.00f, 0.58f, 1.67f, 1.25f, 0)]     // the tower
        [InlineData(0.43f, 1.09f, 0.59f, 0.55f, 1.30f, 1.24f, 0)]     // its strut
        [InlineData(-0.43f, 0.42f, -0.23f, 0.43f, 1.60f, 1.61f, 0)]   // the hood
        [InlineData(0.61f, 0.67f, 0.61f, 1.10f, 1.05f, 1.29f, 0)]     // a mudguard
        public void The_pieces_are_sorted_into_parts(float x0, float y0, float z0, float x1, float y1, float z1, int part)
        {
            Assert.Equal((L.Part)part, L.Of(x0, y0, z0, x1, y1, z1));
        }
    }
}
