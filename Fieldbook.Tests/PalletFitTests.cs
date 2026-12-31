using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class PalletFitTests
    {
        // a flat board a metre square, 0.1 up
        private static readonly float[] Points = { 0, 0.1f, 0, 1, 0.1f, 0, 1, 0.1f, 1, 0, 0.1f, 1 };
        private static readonly int[] Board = { 0, 1, 2, 0, 2, 3 };

        [Fact]
        public void ALineUpUnderABoardMeetsItAtItsHeight() =>
            Assert.Equal(0.06, PalletFit.Hit(new[] { 0.4, 0.04, 0.7 }, new[] { 0.0, 1, 0 }, 0.3, Points, Board), 5);

        [Fact]
        public void ALineAlongUnderItMeetsNothing() =>
            Assert.Equal(-1, PalletFit.Hit(new[] { 0.4, 0.04, -0.5 }, new[] { 0.0, 0, 1 }, 2, Points, Board));

        [Fact]
        public void ALineBesideItMeetsNothing() =>
            Assert.Equal(-1, PalletFit.Hit(new[] { 1.4, 0.04, 0.5 }, new[] { 0.0, 1, 0 }, 0.3, Points, Board));
    }
}
