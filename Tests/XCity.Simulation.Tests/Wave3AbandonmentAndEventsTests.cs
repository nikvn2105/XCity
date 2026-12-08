using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave3AbandonmentAndEventsTests
    {
        private static (RoadNetworkV2 Roads, ContinuousHeightmap Terrain, BuildingManagerV2 Buildings, CityEconomyV2 Economy, EntityId EdgeId) CreateRoadCity(int budget = 500000)
        {
            var roads = new RoadNetworkV2();
            var terrain = new ContinuousHeightmap(129, 8);
            EntityId edgeId = default;
            roads.Execute(net =>
            {
                var a = net.AddNode(new Vec3(100, 0, 200));
                var b = net.AddNode(new Vec3(300, 0, 200));
                edgeId = net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100, 0, 200), new Vec3(300, 0, 200)), RoadKind.Street);
            });
            var buildings = new BuildingManagerV2(roads, terrain, budget);
            var economy = new CityEconomyV2(buildings);
            return (roads, terrain, buildings, economy, edgeId);
        }

        [Fact]
        public void ResidentialAbandonment_MarksAbandoned_StopsTax_LowersLandValue_AndRoundTripsSnapshot()
        {
            var (roads, terrain, buildings, economy, edgeId) = CreateRoadCity();
            var homeId = new EntityId(10, 1);
            var center = new Vec2(160, 212);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = homeId,
                Type = CellType.Residential,
                Model = BuildingModel.TubeHouse,
                Level = 1,
                ResidentCount = 0,
                Width = 8,
                Depth = 16,
                Height = 10,
                Position = new Vec3(center.X, 0, center.Z),
                Footprint = Obb2D.FromAngle(center, 4, 8, 0),
                Access = new RoadAccessPoint
                {
                    EdgeId = edgeId,
                    Distance = 60,
                    Side = -1,
                    RoadPoint = new Vec3(160, 0, 204),
                    OutwardNormal = new Vec3(0, 0, 1)
                }
            });

            economy.Fields.RefreshLand(buildings);
            float landBefore = economy.Fields.SampleLandValue(center);

            // Advance enough ticks without utilities so HousingStress >= threshold and AbandonmentCounter reaches threshold.
            int ticksNeeded = (CityEconomyV2.AbandonmentStressThreshold + CityEconomyV2.AbandonmentTicksRequired + 2) * HousingRules.HousingInterval;
            for (int i = 0; i < ticksNeeded; i++)
                economy.Tick();

            Assert.True(buildings.TryGet(homeId, out var abandoned));
            Assert.True(abandoned.Abandoned);
            Assert.Equal(1, economy.AbandonedBuildings);
            Assert.Equal(0, economy.Budget.ResidentialTax);

            // Land value around the abandoned building must drop.
            economy.Fields.RefreshLand(buildings);
            float landAfter = economy.Fields.SampleLandValue(center);
            Assert.True(landAfter < landBefore, $"Expected land value to drop around abandoned building ({landBefore} -> {landAfter}).");

            // Round-trip through CitySnapshotV2.
            var snapshot = CitySnapshotV2.Capture(economy, default);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(snapshot, out var reloaded));

            Assert.True(reloaded.Buildings.TryGet(homeId, out var reloadedHome));
            Assert.True(reloadedHome.Abandoned);
            Assert.Equal(abandoned.AbandonmentCounter, reloadedHome.AbandonmentCounter);
        }

        [Fact]
        public void TransitHubsAndBusStops_BoostNearbyLandValue()
        {
            var (roads, terrain, buildings, economy, edgeId) = CreateRoadCity();
            var baselinePoint = new Vec2(400, 400);
            var metroPos = new Vec2(160, 220);
            var railPos = new Vec2(260, 220);

            economy.Fields.RefreshLand(buildings);
            float baseMetro = economy.Fields.SampleLandValue(metroPos);
            float baseRail = economy.Fields.SampleLandValue(railPos);

            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(1, 1),
                Type = BuildingCatalog.Get(BuildingModel.MetroStation).Type,
                Model = BuildingModel.MetroStation,
                Level = 1,
                Width = 16,
                Depth = 16,
                Height = 8,
                Position = new Vec3(metroPos.X, 0, metroPos.Z),
                Footprint = Obb2D.FromAngle(metroPos, 8, 8, 0),
                Access = new RoadAccessPoint { EdgeId = edgeId, Distance = 60, Side = -1, RoadPoint = new Vec3(160, 0, 204), OutwardNormal = new Vec3(0, 0, 1) }
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(2, 1),
                Type = BuildingCatalog.Get(BuildingModel.RailStation).Type,
                Model = BuildingModel.RailStation,
                Level = 1,
                Width = 24,
                Depth = 16,
                Height = 10,
                Position = new Vec3(railPos.X, 0, railPos.Z),
                Footprint = Obb2D.FromAngle(railPos, 12, 8, 0),
                Access = new RoadAccessPoint { EdgeId = edgeId, Distance = 160, Side = -1, RoadPoint = new Vec3(260, 0, 204), OutwardNormal = new Vec3(0, 0, 1) }
            });

            var busStop = new SavedBusStop
            {
                Id = new SavedId(new EntityId(100, 1)),
                EdgeId = new SavedId(edgeId),
                Distance = 20f,
                Side = 1
            };
            var transit = new TransitSystemV2(new[] { busStop }, Array.Empty<SavedTransitRoute>());
            var stopPos = new Vec2(120, 200);
            float baseStop = economy.Fields.SampleLandValue(stopPos);

            economy.Fields.RefreshLand(buildings, transit);

            float boostedMetro = economy.Fields.SampleLandValue(metroPos);
            float boostedRail = economy.Fields.SampleLandValue(railPos);
            float boostedStop = economy.Fields.SampleLandValue(stopPos);
            float farLand = economy.Fields.SampleLandValue(baselinePoint);

            Assert.True(boostedMetro > baseMetro + 10f, $"Expected MetroStation land boost ({baseMetro} -> {boostedMetro}).");
            Assert.True(boostedRail > baseRail + 8f, $"Expected RailStation land boost ({baseRail} -> {boostedRail}).");
            Assert.True(boostedStop > baseStop + 3f, $"Expected BusStop land boost ({baseStop} -> {boostedStop}).");
            Assert.True(boostedMetro > farLand);
        }

        [Fact]
        public void CityEventSystemV2_AppliesMultipliersAndExpiresCleanly()
        {
            var (_, _, buildings, economy, edgeId) = CreateRoadCity();
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(1, 1),
                Type = CellType.PowerPlant,
                Model = BuildingModel.WindPlant,
                Level = 1,
                Width = 12,
                Depth = 12,
                Height = 20,
                Position = new Vec3(120, 0, 214),
                Footprint = Obb2D.FromAngle(new Vec2(120, 214), 6, 6, 0),
                Access = new RoadAccessPoint { EdgeId = edgeId, Distance = 20, Side = -1, RoadPoint = new Vec3(120, 0, 204), OutwardNormal = new Vec3(0, 0, 1) }
            });
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = new EntityId(2, 1),
                Type = CellType.Commercial,
                Model = BuildingModel.Market,
                Level = 1,
                Width = 12,
                Depth = 12,
                Height = 8,
                Position = new Vec3(180, 0, 214),
                Footprint = Obb2D.FromAngle(new Vec2(180, 214), 6, 6, 0),
                Access = new RoadAccessPoint { EdgeId = edgeId, Distance = 80, Side = -1, RoadPoint = new Vec3(180, 0, 204), OutwardNormal = new Vec3(0, 0, 1) }
            });

            economy.Tick();
            Assert.Equal(CityEventKind.None, economy.Events.ActiveEvent);
            Assert.Equal(1f, economy.Events.PowerDemandMultiplier);
            Assert.Equal(1f, economy.Events.WaterDemandMultiplier);
            Assert.Equal(1f, economy.Events.TrafficCapacityMultiplier);
            Assert.Equal(1f, economy.Events.CommercialRevenueMultiplier);
            Assert.Equal(1f, economy.Events.PedestrianMultiplier);

            // Heatwave
            economy.Events.TriggerEvent(CityEventKind.Heatwave, 3);
            Assert.Equal(CityEventKind.Heatwave, economy.Events.ActiveEvent);
            Assert.Equal(1.25f, economy.Events.PowerDemandMultiplier);
            Assert.Equal(1.25f, economy.Events.WaterDemandMultiplier);
            Assert.True(economy.Events.TryConsumeNotification(out var started, out var ended));
            Assert.Equal(CityEventKind.Heatwave, started);
            Assert.Equal(CityEventKind.None, ended);
            Assert.True(economy.EffectivePowerDemandKw >= economy.Utilities.PowerDemandKw);
            Assert.True(economy.EffectiveWaterDemandM3h >= economy.Utilities.WaterDemandM3h);

            economy.Tick();
            economy.Tick();
            Assert.Equal(CityEventKind.Heatwave, economy.Events.ActiveEvent);
            Assert.Equal(1, economy.Events.RemainingTicks);
            economy.Tick();
            Assert.Equal(CityEventKind.None, economy.Events.ActiveEvent);
            Assert.Equal(0, economy.Events.RemainingTicks);
            Assert.Equal(1f, economy.Events.PowerDemandMultiplier);
            Assert.True(economy.Events.TryConsumeNotification(out started, out ended));
            Assert.Equal(CityEventKind.None, started);
            Assert.Equal(CityEventKind.Heatwave, ended);

            // Storm
            economy.Events.TriggerEvent(CityEventKind.Storm, 2);
            Assert.Equal(CityEventKind.Storm, economy.Events.ActiveEvent);
            Assert.Equal(0.78f, economy.Events.TrafficCapacityMultiplier);
            Assert.True(economy.EffectiveTrafficFlowPercent < economy.Traffic.TrafficFlowPercent);
            economy.Tick();
            economy.Tick();
            Assert.Equal(CityEventKind.None, economy.Events.ActiveEvent);
            Assert.Equal(1f, economy.Events.TrafficCapacityMultiplier);

            // Festival
            economy.Events.TriggerEvent(CityEventKind.Festival, 2);
            Assert.Equal(CityEventKind.Festival, economy.Events.ActiveEvent);
            Assert.Equal(1.20f, economy.Events.CommercialRevenueMultiplier);
            Assert.Equal(1.25f, economy.Events.PedestrianMultiplier);
            economy.Tick();
            economy.Tick();
            Assert.Equal(CityEventKind.None, economy.Events.ActiveEvent);
            Assert.Equal(1f, economy.Events.CommercialRevenueMultiplier);
            Assert.Equal(1f, economy.Events.PedestrianMultiplier);
        }
    }
}
