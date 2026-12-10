using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class Wave5DisastersTests
    {
        private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };
        private static string Encode(object value) => JsonSerializer.Serialize(value, value.GetType(), Fields);
        private static CitySnapshotV2 Decode(string json) => JsonSerializer.Deserialize<CitySnapshotV2>(json, Fields);

        private static (ContinuousHeightmap Terrain, RoadNetworkV2 Roads, BuildingManagerV2 Buildings, CityEconomyV2 Economy)
            CreateFlatCity(float groundHeight = 0.5f, int budget = 500000, bool longRoad = false)
        {
            var terrain = new ContinuousHeightmap(longRoad ? 257 : 129, 4);
            int verts = terrain.VertexResolution * terrain.VertexResolution;
            for (int i = 0; i < verts; i++) terrain.SetHeight(i, groundHeight);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var a = new Vec3(40, groundHeight, 160);
            var b = new Vec3(longRoad ? 980 : 460, groundHeight, 160);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, budget);
            var economy = new CityEconomyV2(buildings);
            return (terrain, roads, buildings, economy);
        }

        private static EntityId Place(BuildingManagerV2 buildings, BuildingModel model, float x, float z)
        {
            Assert.True(buildings.TryPlaceManual(model, new Vec2(x, z), 0f, 1f, out var placed), model.ToString());
            return placed.BuildingId;
        }

        [Fact]
        public void DisastersDefaultDisabledAndDoNotTriggerWhenOff()
        {
            var (terrain, _, buildings, economy) = CreateFlatCity();
            Place(buildings, BuildingModel.Factory, 120f, 174f);

            Assert.False(economy.Disasters.Enabled);
            Assert.Equal(CityDisasterKind.None, economy.Disasters.ActiveDisaster);
            Assert.Equal(default(SavedCityDisaster), economy.Disasters.Capture());

            for (int i = 0; i < 400; i++)
                economy.Disasters.Step(CityDisasterSystemV2.InitialAutoCooldown + i, 1000, CityEventKind.Storm, buildings, terrain);

            Assert.Equal(CityDisasterKind.None, economy.Disasters.ActiveDisaster);
            Assert.Equal(1f, economy.Disasters.TrafficCapacityMultiplier);
            Assert.Equal(default(SavedCityDisaster), economy.Disasters.Capture());

            // Toggling off while active immediately ends the disaster cleanly.
            economy.Disasters.Enabled = true;
            Assert.True(economy.Disasters.TriggerFlashFlood(new Vec2(120f, 174f), buildings: buildings, terrain: terrain));
            Assert.Equal(CityDisasterKind.FlashFlood, economy.Disasters.ActiveDisaster);

            economy.Disasters.Enabled = false;
            economy.Disasters.Step(500, 1000, CityEventKind.None, buildings, terrain);
            Assert.Equal(CityDisasterKind.None, economy.Disasters.ActiveDisaster);
            Assert.Equal(0f, economy.Disasters.LocalWaterLevelBoost);
        }

        [Fact]
        public void FlashFloodOccursInLowlandSlowsTrafficAndRecedes()
        {
            var (terrain, _, buildings, economy) = CreateFlatCity(groundHeight: 0.5f);
            // Raise an upland hill around x = 360..420 so buildings there stay above floodwater.
            for (int vx = 85; vx <= 110; vx++)
                for (int vz = 35; vz <= 50; vz++)
                    terrain.SetHeight(vx * terrain.VertexResolution + vz, 12f);

            var lowlandShop = Place(buildings, BuildingModel.Market, 120f, 172f);
            var highlandShop = Place(buildings, BuildingModel.Market, 380f, 172f);
            Assert.True(buildings.TryGet(lowlandShop, out var lowB));
            Assert.True(buildings.TryGet(highlandShop, out var highB));

            economy.Disasters.Enabled = true;
            Assert.True(economy.Disasters.TriggerFlashFlood(new Vec2(120f, 172f), radius: 100f, durationTicks: 10,
                buildings: buildings, terrain: terrain));

            Assert.True(economy.Disasters.TryConsumeNotification(out var started, out var ended, out var focus));
            Assert.Equal(CityDisasterKind.FlashFlood, started);
            Assert.Equal(CityDisasterKind.None, ended);
            Assert.Equal(120f, focus.X, 1);
            Assert.Equal(172f, focus.Z, 1);

            Assert.True(economy.Disasters.LocalWaterLevelBoost > 0f);
            Assert.True(economy.Disasters.TrafficCapacityMultiplier < 0.9f);
            Assert.True(economy.Disasters.IsBuildingFlooded(in lowB, terrain));
            Assert.False(economy.Disasters.IsBuildingFlooded(in highB, terrain));
            Assert.True(economy.Disasters.BuildingEfficiencyMultiplier(in lowB, terrain) < 0.6f);
            Assert.Equal(1f, economy.Disasters.BuildingEfficiencyMultiplier(in highB, terrain));

            // Step through full flood duration until water recedes.
            for (int i = 0; i < 10; i++)
                economy.Disasters.Step(300 + i, 500, CityEventKind.Storm, buildings, terrain);

            Assert.Equal(CityDisasterKind.None, economy.Disasters.ActiveDisaster);
            Assert.Equal(0f, economy.Disasters.LocalWaterLevelBoost);
            Assert.Equal(1f, economy.Disasters.TrafficCapacityMultiplier);
            Assert.True(economy.Disasters.TryConsumeNotification(out started, out ended, out _));
            Assert.Equal(CityDisasterKind.None, started);
            Assert.Equal(CityDisasterKind.FlashFlood, ended);
        }

        [Fact]
        public void IndustrialWildfireSpreadsDispatchesFireAndEndsWhenExtinguished()
        {
            var (terrain, roads, buildings, economy) = CreateFlatCity(groundHeight: 1.0f);
            var factory = Place(buildings, BuildingModel.Factory, 140f, 176f);
            var neighbor = Place(buildings, BuildingModel.Warehouse, 172f, 176f);
            var fireStation = Place(buildings, BuildingModel.FireStation, 240f, 176f);

            // Enable helipad on the fire station so priority air support can be verified.
            ref var stationRef = ref buildings.GetSimulationRef(fireStation);
            stationRef.RoofUpgraded = true;

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var vehicles = new VehicleSimulationV2(roads, lanes, signals);
            var dispatch = new EmergencyDispatchV2(buildings, lanes, vehicles);

            economy.Disasters.Enabled = true;
            Assert.True(economy.Disasters.TriggerIndustrialWildfire(factory, buildings, durationTicks: 24));
            Assert.Equal(CityDisasterKind.IndustrialWildfire, economy.Disasters.ActiveDisaster);
            Assert.Single(economy.Disasters.BurningBuildings);
            Assert.Equal(factory, economy.Disasters.PrimaryFireBuilding);

            // Immediate priority dispatch target for fire engines & helicopter.
            Assert.True(economy.Disasters.TryConsumeFireDispatchTarget(out var dispatchTarget));
            Assert.Equal(factory, dispatchTarget);
            var response = dispatch.DispatchDisasterFire(dispatchTarget);
            Assert.NotNull(response);
            var heliStation = dispatch.HelicopterStation(EmergencyServiceV2.Fire, dispatchTarget, response, priorityAir: true);
            Assert.Equal(fireStation, heliStation);

            // Stepping past WildfireSpreadIntervalTicks spreads the fire to the adjacent building.
            for (int i = 0; i < CityDisasterSystemV2.WildfireSpreadIntervalTicks; i++)
                economy.Disasters.Step(300 + i, 500, CityEventKind.None, buildings, terrain);

            Assert.True(economy.Disasters.BurningBuildings.Count >= 2);
            Assert.True(economy.Disasters.IsBuildingBurning(neighbor));
            Assert.True(economy.Disasters.TryConsumeFireDispatchTarget(out var spreadTarget));
            Assert.Equal(neighbor, spreadTarget);

            // Extinguishing all burning buildings ends the wildfire early.
            Assert.True(economy.Disasters.NotifyFireExtinguished(factory));
            Assert.Equal(CityDisasterKind.IndustrialWildfire, economy.Disasters.ActiveDisaster);
            Assert.True(economy.Disasters.NotifyFireExtinguished(neighbor));
            Assert.Equal(CityDisasterKind.None, economy.Disasters.ActiveDisaster);
            Assert.Empty(economy.Disasters.BurningBuildings);
        }

        [Fact]
        public void EmergencyShelterCatalogPlacementAndProtectionWork()
        {
            var models = (BuildingModel[])Enum.GetValues(typeof(BuildingModel));
            Assert.Equal(97, models.Length);
            Assert.Equal((int)BuildingModel.HeritageSquare + 1, (int)BuildingModel.EmergencyShelter);
            Assert.True(BuildingRules.IsEmergencyShelter(BuildingModel.EmergencyShelter));
            var info = BuildingCatalog.Get(BuildingModel.EmergencyShelter);
            Assert.Equal(CellType.CivicService, info.Type);
            Assert.True(info.Cost > 0);
            Assert.True(BuildingCatalog.ServiceUpkeep(BuildingModel.EmergencyShelter) > 0);

            var (terrain, _, buildings, economy) = CreateFlatCity(groundHeight: 0.5f, longRoad: true);
            var shelteredHomeId = Place(buildings, BuildingModel.Apartment, 120f, 174f);
            var shelterId = Place(buildings, BuildingModel.EmergencyShelter, 152f, 176f);
            var unshelteredHomeId = Place(buildings, BuildingModel.Apartment, 800f, 174f);
            buildings.GetSimulationRef(shelterId).Powered = true;

            // Give both homes identical utilities so happiness comparison isolates shelter effect.
            ref var shelteredHome = ref buildings.GetSimulationRef(shelteredHomeId);
            ref var unshelteredHome = ref buildings.GetSimulationRef(unshelteredHomeId);
            shelteredHome.ResidentCount = unshelteredHome.ResidentCount = 20;
            shelteredHome.Powered = unshelteredHome.Powered = true;
            shelteredHome.Watered = unshelteredHome.Watered = true;
            shelteredHome.Sewered = unshelteredHome.Sewered = true;

            economy.Disasters.RefreshShelters(buildings);
            Assert.Equal(1, economy.Disasters.ActiveShelterCount);
            Assert.True(economy.Disasters.IsProtectedByShelter(shelteredHome.Footprint.Center));
            Assert.False(economy.Disasters.IsProtectedByShelter(unshelteredHome.Footprint.Center));

            // Flood covering both homes shows strong efficiency & happiness protection inside shelter radius.
            economy.Disasters.Enabled = true;
            Assert.True(economy.Disasters.TriggerFlashFlood(new Vec2(460f, 174f), radius: 410f, durationTicks: 20,
                buildings: buildings, terrain: terrain));

            float effSheltered = economy.Disasters.BuildingEfficiencyMultiplier(in shelteredHome, terrain);
            float effUnsheltered = economy.Disasters.BuildingEfficiencyMultiplier(in unshelteredHome, terrain);
            Assert.True(effSheltered > effUnsheltered + 0.30f, $"Expected sheltered {effSheltered} >> unsheltered {effUnsheltered}");

            int penSheltered = economy.Disasters.HappinessPenalty(in shelteredHome, terrain);
            int penUnsheltered = economy.Disasters.HappinessPenalty(in unshelteredHome, terrain);
            Assert.True(penSheltered > penUnsheltered + 10, $"Expected sheltered penalty {penSheltered} milder than {penUnsheltered}");

            int happySheltered = economy.HomeHappiness(shelteredHome);
            int happyUnsheltered = economy.HomeHappiness(unshelteredHome);
            Assert.True(happySheltered > happyUnsheltered + 10, $"Expected sheltered happiness {happySheltered} > {happyUnsheltered}");
            Assert.True(buildings.TryGet(shelterId, out _));
        }

        [Fact]
        public void ShelterProtectionFollowsPowerAndAbandonmentWithoutStructuralChange()
        {
            var (_, _, buildings, economy) = CreateFlatCity();
            var id = Place(buildings, BuildingModel.EmergencyShelter, 152f, 176f);
            ref var shelter = ref buildings.GetSimulationRef(id);
            Vec2 position = shelter.Footprint.Center;
            int version = buildings.Version;

            shelter.Powered = true;
            RefreshAndAssertProtection(true);
            shelter.Powered = false;
            RefreshAndAssertProtection(false);
            shelter.Powered = true;
            RefreshAndAssertProtection(true);
            shelter.Abandoned = true;
            RefreshAndAssertProtection(false);
            shelter.Abandoned = false;
            RefreshAndAssertProtection(true);
            shelter.Level = 0;
            RefreshAndAssertProtection(false);
            Assert.Equal(version, buildings.Version);

            void RefreshAndAssertProtection(bool expected)
            {
                economy.Disasters.RefreshShelters(buildings);
                Assert.Equal(expected, economy.Disasters.IsProtectedByShelter(position));
                Assert.Equal(expected ? 1 : 0, economy.Disasters.ActiveShelterCount);
            }
        }

        [Fact]
        public void SnapshotBackwardCompatibilityAndRoundTripPreserveDisasterState()
        {
            var (terrain, _, buildings, economy) = CreateFlatCity(groundHeight: 0.5f);
            Place(buildings, BuildingModel.EmergencyShelter, 140f, 176f);
            var factory = Place(buildings, BuildingModel.Factory, 200f, 176f);

            // 1. Legacy snapshot without DisastersEnabled / CityDisaster restores with DisastersEnabled = false.
            var legacyNode = JsonNode.Parse(Encode(CitySnapshotV2.Capture(economy, MapSpec.Classic))).AsObject();
            legacyNode.Remove(nameof(CitySnapshotV2.DisastersEnabled));
            legacyNode.Remove(nameof(CitySnapshotV2.CityDisaster));
            var legacyDecoded = Decode(legacyNode.ToJsonString());
            UnityJsonSaveTests.LikeJsonUtility(legacyDecoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacyDecoded, out var legacyCity));
            Assert.False(legacyCity.Economy.Disasters.Enabled);
            Assert.Equal(CityDisasterKind.None, legacyCity.Economy.Disasters.ActiveDisaster);

            // 2. Active disaster + DisastersEnabled = true round-trips cleanly.
            economy.Disasters.Enabled = true;
            Assert.True(economy.Disasters.TriggerIndustrialWildfire(factory, buildings, radius: 90f, durationTicks: 25));
            economy.Disasters.Step(300, 500, CityEventKind.None, buildings, terrain);

            string json = Encode(CitySnapshotV2.Capture(economy, MapSpec.Classic));
            var decoded = Decode(json);
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.True(decoded.DisastersEnabled);
            Assert.Equal((int)CityDisasterKind.IndustrialWildfire, decoded.CityDisaster.ActiveDisaster);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.True(restored.Economy.Disasters.Enabled);
            Assert.Equal(CityDisasterKind.IndustrialWildfire, restored.Economy.Disasters.ActiveDisaster);
            Assert.Equal(economy.Disasters.RemainingTicks, restored.Economy.Disasters.RemainingTicks);
            Assert.Equal(factory, restored.Economy.Disasters.PrimaryFireBuilding);
            Assert.True(restored.Buildings.HasBuildingOfModel(BuildingModel.EmergencyShelter));
            Assert.Equal(json, Encode(CitySnapshotV2.Capture(restored.Economy, restored.Map)));
        }

        [Fact]
        public void SnapshotRestoresAllBurningBuildingsAndReadsLegacyPrimaryOnly()
        {
            var (terrain, _, buildings, economy) = CreateFlatCity(groundHeight: 1f);
            var factory = Place(buildings, BuildingModel.Factory, 140f, 176f);
            var warehouse = Place(buildings, BuildingModel.Warehouse, 172f, 176f);
            economy.Disasters.Enabled = true;
            Assert.True(economy.Disasters.TriggerIndustrialWildfire(factory, buildings));
            for (int i = 0; i < CityDisasterSystemV2.WildfireSpreadIntervalTicks; i++)
                economy.Disasters.Step(300 + i, 500, CityEventKind.None, buildings, terrain);

            var fires = new[] { factory, warehouse };
            Assert.Equal(fires, economy.Disasters.BurningBuildings);
            string json = Encode(CitySnapshotV2.Capture(economy, MapSpec.Classic));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(Decode(json), out var restored));
            Assert.Equal(fires, restored.Economy.Disasters.BurningBuildings);
            Assert.Equal(factory, restored.Economy.Disasters.PrimaryFireBuilding);
            Assert.True(restored.Economy.Disasters.NotifyFireExtinguished(factory));
            Assert.Equal(warehouse, Assert.Single(restored.Economy.Disasters.BurningBuildings));
            Assert.Equal(CityDisasterKind.IndustrialWildfire, restored.Economy.Disasters.ActiveDisaster);

            var legacy = JsonNode.Parse(json).AsObject();
            Assert.True(legacy[nameof(CitySnapshotV2.CityDisaster)].AsObject().Remove(nameof(SavedCityDisaster.BurningBuildings)));
            Assert.Equal(SnapshotLoadResult.Success,
                CitySnapshotV2.Restore(Decode(legacy.ToJsonString()), out var legacyCity));
            Assert.Equal(factory, Assert.Single(legacyCity.Economy.Disasters.BurningBuildings));
            Assert.Equal(factory, legacyCity.Economy.Disasters.PrimaryFireBuilding);
        }
    }
}
