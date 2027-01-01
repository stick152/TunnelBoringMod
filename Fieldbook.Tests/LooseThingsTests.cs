using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class LooseThingsTests
    {
        [Theory]
        [InlineData("cntSedan01Red", 15)]
        [InlineData("cntCar03SedanDamage1v04", 15)]
        [InlineData("cntPickupTruck01", 20)]
        [InlineData("cntBusSchool", 110)]
        [InlineData("resourceRock01", 25)]
        [InlineData("oreShaleBoulder", 30)]
        [InlineData("couchUglyLargeRed", 1.5)]
        [InlineData("airConditioner", 1.5)]
        public void LooseThingsHaveAWeight(string block, double weight) => Assert.Equal(weight, LooseThings.Weight(block));

        [Theory]
        [InlineData("cntCardboardBox")]
        [InlineData("cntLootCrateCarParts")]
        [InlineData("cntSedan01RandomHelper")]
        [InlineData("abandonedSUV01Doors")]
        [InlineData("terrStone")]
        [InlineData("treeCactus01")]
        public void TheRestAreNotPickedUp(string block) => Assert.Equal(0, LooseThings.Weight(block));
    }
}
