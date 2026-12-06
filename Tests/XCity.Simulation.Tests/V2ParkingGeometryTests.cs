using System.Collections.Generic;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public sealed class V2ParkingGeometryTests
    {
        [Theory]
        [InlineData(BuildingModel.VnShoppingPlaza)]
        [InlineData(BuildingModel.VnGarmentFactory)]
        [InlineData(BuildingModel.VnMidriseCondo)]
        public void IntegratedModelsUseTheSameLocalAndWorldBayCenters(BuildingModel model)
        {
            var footprint = BuildingCatalog.Footprint(model);
            float width = footprint.Width * CityBuildRules.MetersPerCell;
            float depth = footprint.Depth * CityBuildRules.MetersPerCell;
            Assert.True(IntegratedParkingLayout.TryCreate(model, width, depth, out var local));
            var lot = new BuildingEntity
            {
                Model = model, Width = width, Depth = depth,
                Footprint = Obb2D.FromAngle(default, width / 2, depth / 2, 0)
            };
            Assert.Equal(local.Capacity, ParkingGeometryV2.Capacity(lot));
            for (int bay = 0; bay < local.Capacity; bay++)
            {
                Assert.True(ParkingGeometryV2.TryGet(lot, bay, out var world));
                Assert.Equal(local.GateIn, new Vec2(world.GateIn.X, world.GateIn.Z));
                Assert.Equal(local.BayPosition(bay), new Vec2(world.Bay.X, world.Bay.Z));
                Assert.True(lot.Footprint.ContainsPoint(local.BayAisle(bay)));
            }
        }

        [Theory]
        [InlineData(BuildingModel.ParkingLot, 24, 24, 12, 18)]
        [InlineData(BuildingModel.ParkingLot, 20, 12, 6, 6)]
        [InlineData(BuildingModel.ParkingGarage, 32, 20, 60, 60)]
        public void ParkingPlanUsesTheRotatedFrontageAndInterior(BuildingModel model, float width,
            float depth, int cars, int total)
        {
            var center = new Vec2(100, 170);
            var lot = new BuildingEntity
            {
                Model = model, Width = width, Depth = depth, Position = new Vec3(center.X, 4, center.Z),
                Footprint = Obb2D.FromAngle(center, width / 2, depth / 2, .73f)
            };
            Assert.Equal(cars, ParkingGeometryV2.CarCapacity(lot));
            Assert.Equal(total, ParkingGeometryV2.Capacity(lot));
            var distinct = new HashSet<Vec2>();
            for (int bay = 0; bay < total; bay++)
            {
                Assert.True(ParkingGeometryV2.TryGet(lot, bay, out var plan));
                Check(plan.GateIn, true);
                Check(plan.GateOut, true);
                Check(plan.AisleIn);
                Check(plan.AisleBay);
                Check(plan.AisleOut);
                Check(plan.Bay);
                Assert.NotEqual(plan.GateIn, plan.GateOut);
                Assert.Equal(1, plan.BayForward.Length, 4);
                if (!plan.Sheltered) Assert.True(distinct.Add(new Vec2(plan.Bay.X, plan.Bay.Z)));
            }
            Assert.False(ParkingGeometryV2.TryGet(lot, total, out _));

            void Check(Vec3 p, bool gate = false)
            {
                var flat = new Vec2(p.X, p.Z);
                Assert.True(lot.Footprint.ContainsPoint(flat) || gate);
                Assert.InRange(System.MathF.Abs(Vec2.Dot(flat - center, lot.Footprint.Axis)), 0, width / 2 + .0001f);
                if (gate) Assert.InRange(Vec2.Dot(flat - center, lot.Footprint.Axis.PerpLeft), depth / 2 - .0001f, depth / 2 + .0001f);
            }
        }
    }
}
