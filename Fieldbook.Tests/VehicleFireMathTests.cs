using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class VehicleFireMathTests
    {
        [Theory]
        [InlineData("cntSedan01White", "burntSedan01")]
        [InlineData("cntSUV3Wide01Red", "burntSedan3Wide01")]
        [InlineData("cntCar03SedanDamage0v01", "cntCar03SedanDamage2v01")]
        [InlineData("cntCar03SedanDamage2v01", null)]
        [InlineData("cntBusCity", null)]
        public void What_is_left_of_a_burnt_vehicle(string name, string wreck)
        {
            Assert.True(VehicleFireMath.IsVehicle(name));
            Assert.Equal(wreck, VehicleFireMath.Wreck(name));
        }

        [Fact]
        public void A_cardboard_box_is_not_a_car()
        {
            Assert.False(VehicleFireMath.IsVehicle("cntCardboardBox"));
        }

        [Fact]
        public void Tanks_and_barrels_are_not_vehicles()
        {
            Assert.False(VehicleFireMath.IsVehicle("tankPropane"));
            Assert.False(VehicleFireMath.IsVehicle("cntBarrelGasSingle00"));
            Assert.False(VehicleFireMath.IsVehicle("cntGasPumpFull"));
        }

        [Fact]
        public void Most_burn_out_and_few_blow()
        {
            Assert.Equal(VehicleFireMath.End.BurnsOut, VehicleFireMath.Ending(0));
            Assert.Equal(VehicleFireMath.End.TankFlares, VehicleFireMath.Ending(0.7));
            Assert.Equal(VehicleFireMath.End.Blows, VehicleFireMath.Ending(0.99));
        }
    }
}
