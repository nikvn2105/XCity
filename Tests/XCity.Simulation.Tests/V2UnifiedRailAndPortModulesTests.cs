using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public class V2UnifiedRailAndPortModulesTests
    {
        [Fact]
        public void SmallAndLargeRailStationsHaveUnifiedSpecsAndPreservedEnumOrder()
        {
            Assert.Equal(42, (int)BuildingModel.RailStation);
            Assert.True((int)BuildingModel.LargeRailStation > (int)BuildingModel.Crematorium);

            var small = BuildingCatalog.Get(BuildingModel.RailStation);
            var large = BuildingCatalog.Get(BuildingModel.LargeRailStation);

            Assert.Equal("Ga nhỏ", small.Name);
            Assert.Equal("Ga lớn", large.Name);
            Assert.Equal(3800, large.Cost);
            Assert.Equal(42, BuildingCatalog.ServiceUpkeep(BuildingModel.LargeRailStation));
            Assert.Equal(2000, BuildingCatalog.UnlockPopulation(BuildingModel.LargeRailStation));
            Assert.Equal(24, ServiceCatalog.Jobs(new BuildingFacts { Type = CellType.CivicService, Model = BuildingModel.RailStation, Level = 1 }));
            Assert.Equal(48, ServiceCatalog.Jobs(new BuildingFacts { Type = CellType.CivicService, Model = BuildingModel.LargeRailStation, Level = 1 }));
            Assert.Equal(new BuildingFootprint(10, 5), BuildingCatalog.Footprint(BuildingModel.LargeRailStation));
            Assert.True(BuildingRules.IsRailStation(BuildingModel.RailStation));
            Assert.True(BuildingRules.IsRailStation(BuildingModel.LargeRailStation));
            Assert.True(BuildingRules.IsTransitStop(BuildingModel.LargeRailStation));
            Assert.Equal("Sân ga chở khách", UiText.CampusKind(BuildingExtensionKind.PassengerPlatformWing));
            Assert.Equal("Kho ga chở hàng", UiText.CampusKind(BuildingExtensionKind.FreightPlatformWing));
        }

        [Fact]
        public void SmallAndLargeRailStationsSupportIndependentPassengerAndFreightWingsWithoutOverlap()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 0, 140);
            var b = new Vec3(460, 0, 140);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 200000);
            var transit = new TransitSystemV2(null, null) { Buildings = buildings };

            // Small Rail Station (Ga nhỏ): 40x36 m
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(120, 148), 0, 1, out var smallCmd));
            Assert.True(buildings.TryGet(smallCmd.BuildingId, out var smallStation));
            Assert.Equal(40f, smallStation.Width);
            Assert.Equal(36f, smallStation.Depth);

            int smallPassBefore = CampusCatalog.RailPassengerCapacity(buildings, smallStation.Id);
            int smallFreightBefore = CampusCatalog.RailFreightCapacity(buildings, smallStation.Id);

            Assert.True(buildings.TryAttachExtension(smallStation.Id, "T", BuildingExtensionKind.PassengerPlatformWing, out var smallPassWing));
            Assert.True(buildings.TryAttachExtension(smallStation.Id, "P", BuildingExtensionKind.FreightPlatformWing, out var smallFreightWing));

            Assert.True(CampusCatalog.RailPassengerCapacity(buildings, smallStation.Id) > smallPassBefore);
            Assert.True(CampusCatalog.RailFreightCapacity(buildings, smallStation.Id) > smallFreightBefore);
            Assert.Equal(1, transit.YardCount(smallStation.Id));

            Assert.True(buildings.TryGet(smallPassWing.BuildingId, out var smallPassEntity));
            Assert.True(buildings.TryGet(smallFreightWing.BuildingId, out var smallFreightEntity));
            AssertNoOverlap(smallStation.Footprint, smallPassEntity.Footprint);
            AssertNoOverlap(smallStation.Footprint, smallFreightEntity.Footprint);
            AssertNoOverlap(smallPassEntity.Footprint, smallFreightEntity.Footprint);

            // Large Rail Station (Ga lớn): 40x20 m with multiple Passenger, Freight, ContainerYard, TractorGarage slots
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(300, 152), 0, 1, out var largeCmd));
            Assert.True(buildings.TryGet(largeCmd.BuildingId, out var largeStation));
            Assert.Equal(40f, largeStation.Width);
            Assert.Equal(20f, largeStation.Depth);

            Assert.True(buildings.TryAttachExtension(largeStation.Id, "T", BuildingExtensionKind.PassengerPlatformWing, out var largePass1));
            Assert.True(buildings.TryAttachExtension(largeStation.Id, "P", BuildingExtensionKind.FreightPlatformWing, out var largeFreight1));
            Assert.True(buildings.TryAttachExtension(largeStation.Id, "T2", BuildingExtensionKind.ContainerYard, out var largeYard1));
            Assert.True(buildings.TryAttachExtension(largeStation.Id, "P2", BuildingExtensionKind.ContainerYard, out var largeYard2));
            Assert.True(buildings.TryAttachExtension(largeStation.Id, "T3", BuildingExtensionKind.TractorGarage, out var largeDepot1));
            Assert.True(buildings.TryAttachExtension(largeStation.Id, "P3", BuildingExtensionKind.TractorGarage, out var largeDepot2));

            Assert.Equal(3, transit.YardCount(largeStation.Id));
            Assert.Equal(10, buildings.MaxVehicles(largeStation.Id));

            var attached = new[] { largePass1, largeFreight1, largeYard1, largeYard2, largeDepot1, largeDepot2 };
            for (int i = 0; i < attached.Length; i++)
            {
                Assert.True(buildings.TryGet(attached[i].BuildingId, out var ei));
                AssertNoOverlap(largeStation.Footprint, ei.Footprint);
                for (int j = 0; j < i; j++)
                {
                    Assert.True(buildings.TryGet(attached[j].BuildingId, out var ej));
                    AssertNoOverlap(ei.Footprint, ej.Footprint);
                }
            }
        }

        [Fact]
        public void FreightLogisticsExportsThroughSmallStationWithFreightWingAndLargeRailStation()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, 0, 120);
            var b = new Vec3(460, 0, 120);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 200000);
            var graph = new LaneGraph();
            graph.Build(roads, terrain);
            var vehicles = new VehicleSimulationV2(roads, graph, new TrafficSignalSystemV2(roads, graph));
            var rail = new RailNetworkV2(terrain.WorldSize);

            // Place a factory + Small Rail Station (without FreightStation flag, relying purely on FreightPlatformWing)
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(80, 128), 0, 1, out var fac1));
            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(160, 128), 0, 1, out var smallStation));
            Assert.True(buildings.TryAttachExtension(smallStation.BuildingId, "P", BuildingExtensionKind.FreightPlatformWing, out _));

            var smallNode = rail.AddNode(new Vec3(160, 0, 134));
            var exitNode = rail.AddNode(new Vec3(512, 0, 134));
            rail.AddEdge(smallNode, exitNode, CubicBezier3D.Line(new Vec3(160, 0, 134), new Vec3(512, 0, 134)));

            var freight = new FreightLogisticsV2(buildings, graph, vehicles, rail)
            {
                StationNode = id => id == smallStation.BuildingId ? smallNode : default
            };

            Assert.Equal(1, freight.DispatchCargo());
            var smallJob = Assert.Single(freight.Active);
            Assert.Equal(fac1.BuildingId, smallJob.Factory);
            Assert.Equal(36, smallJob.Units); // 24 base + 12 from FreightPlatformWing

            // Now verify LargeRailStation handles freight out of the box (without legacy FreightStation flag)
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(250, 128), 0, 1, out var fac2));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(330, 132), 0, 1, out var largeStation));
            var largeNode = rail.AddNode(new Vec3(330, 0, 146));
            rail.AddEdge(largeNode, exitNode, CubicBezier3D.Line(new Vec3(330, 0, 146), new Vec3(512, 0, 134)));

            freight.StationNode = id => id == largeStation.BuildingId ? largeNode : id == smallStation.BuildingId ? smallNode : default;
            Assert.Equal(1, freight.DispatchCargo());
            Assert.Equal(2, freight.Active.Count);
            Assert.Equal(fac2.BuildingId, freight.Active[1].Factory);
            Assert.Equal(36, freight.Active[1].Units); // LargeRailStation base freight throughput
        }

        [Fact]
        public void CargoPortCampusModulesMatch128x64PortScaleWithoutOverlap()
        {
            Assert.True(CampusCatalog.TryGet(BuildingModel.CargoPort, out var campus));
            Assert.Equal(128, campus.WidthM);
            Assert.Equal(24, campus.DepthM);
            Assert.Equal(5, campus.Slots.Length);

            int yardCount = 0, garageCount = 0;
            foreach (var slot in campus.Slots)
            {
                if (slot.Kind == BuildingExtensionKind.ContainerYard)
                {
                    Assert.Equal(32, slot.WidthM);
                    Assert.Equal(24, slot.DepthM);
                    yardCount++;
                }
                else if (slot.Kind == BuildingExtensionKind.TractorGarage)
                {
                    Assert.Equal(24, slot.WidthM);
                    Assert.Equal(20, slot.DepthM);
                    garageCount++;
                }
            }
            Assert.Equal(3, yardCount);
            Assert.Equal(2, garageCount);

            // Verify non-overlapping OBB footprints against the full 128x64 m CargoPort body (including rotated pose)
            var portBody = Obb2D.FromAngle(new Vec2(250, 250), 64f, 32f, 0.58f);
            var portEntity = new BuildingEntity
            {
                Model = BuildingModel.CargoPort,
                Width = 128f,
                Depth = 64f,
                Footprint = portBody
            };
            var yardFrame = CampusCatalog.Yard(portEntity);
            var boxes = new Obb2D[campus.Slots.Length];
            for (int i = 0; i < campus.Slots.Length; i++)
            {
                boxes[i] = campus.Slots[i].Footprint(yardFrame);
                AssertNoOverlap(portBody, boxes[i]);
                for (int j = 0; j < i; j++)
                    AssertNoOverlap(boxes[i], boxes[j]);
            }
        }

        private static void AssertNoOverlap(in Obb2D a, in Obb2D b)
        {
            var inset = new Obb2D(b.Center, b.HalfWidth - 0.01f, b.HalfDepth - 0.01f, b.Cos, b.Sin);
            Assert.False(Geometry2D.Overlaps(inset, a));
        }
    }
}
