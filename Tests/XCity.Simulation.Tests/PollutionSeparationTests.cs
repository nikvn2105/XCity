using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class PollutionSeparationTests
    {
        private readonly ContinuousHeightmap _terrain = new ContinuousHeightmap(129, 4);
        private readonly RoadNetworkV2 _roads = new RoadNetworkV2(512);
        private readonly DistrictManagerV2 _districts = new DistrictManagerV2(512);
        private readonly BuildingManagerV2 _buildings;
        private readonly EntityId _edge;
        private int _nextId;

        public PollutionSeparationTests()
        {
            var start = new Vec3(20, 0, 260);
            var end = new Vec3(490, 0, 260);
            _edge = _roads.AddEdge(_roads.AddNode(start), _roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            _buildings = new BuildingManagerV2(_roads, _terrain, 1_000_000, districts: _districts);
        }

        private BuildingEntity Existing(BuildingModel model, float x, float z, EntityId parent = default,
            BuildingExtensionKind kind = BuildingExtensionKind.None)
        {
            var b = new BuildingEntity
            {
                Id = new EntityId(_nextId++, 1), Model = model, Type = BuildingCatalog.Get(model).Type,
                Position = new Vec3(x, 0, z), Footprint = new Obb2D(new Vec2(x, z), 2, 2, 1, 0),
                Width = 4, Depth = 4, Height = 3, Level = 1, ParentBuildingId = parent, ExtensionKind = kind
            };
            _buildings.RestoreBuilding(b);
            return b;
        }

        [Theory]
        [InlineData(BuildingModel.Landfill, BuildingModel.RowHouse, BuildingPlacementFailure.TooCloseToResidential, 140)]
        [InlineData(BuildingModel.CoalPlant, BuildingModel.WaterPump, BuildingPlacementFailure.TooCloseToWaterSource, 120)]
        [InlineData(BuildingModel.VnIndustrialComplex, BuildingModel.RowHouse, BuildingPlacementFailure.TooCloseToResidential, 75)]
        public void PollutingProjectHasAnEnforcedMinimumClearance(BuildingModel polluter, BuildingModel sensitive,
            BuildingPlacementFailure expected, float range)
        {
            var site = Existing(sensitive, 250, 230);
            Assert.True(PollutionSeparationRules.FindNearestViolation(new Vec2(250, 270), 3, polluter,
                BuildingCatalog.Get(polluter).Type, _buildings, _districts, out var blocker, out float required, out var reason));
            Assert.Equal(site.Id, blocker);
            Assert.Equal(expected, reason);
            Assert.Equal(range, required);
        }

        [Theory]
        [InlineData(BuildingModel.Hospital)]
        [InlineData(BuildingModel.PrimarySchool)]
        public void SensitivePlacementAndHousingBrushCannotEnterToxicBuffer(BuildingModel model)
        {
            Existing(BuildingModel.Landfill, 220, 222);
            Assert.False(_buildings.TryQuoteManualPlacement(model, new Vec2(220, 269), 0, 1, out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.PollutedSite, failure);
            var zones = _buildings.Zones;
            zones.SyncWithRoadNetwork();
            Assert.True(zones.TryGetSlot(_edge, -1, 49, 0, out var slot));
            Assert.False(zones.TryAssignZone(slot.Id, ZoneCategory.Residential, ZoneDensity.Low));
        }

        [Fact]
        public void LandfillBlocksManualPlacementAndMovingItNearHomes()
        {
            Existing(BuildingModel.RowHouse, 250, 222);
            var unsafePoint = new Vec2(250, 272);
            Assert.False(_buildings.TryQuoteManualPlacement(BuildingModel.Landfill, unsafePoint, 0, 1,
                out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.TooCloseToResidential, failure);
            Assert.True(_buildings.TryPlaceManual(BuildingModel.Landfill, new Vec2(60, 272), 0, 1, out var landfill));
            Assert.False(_buildings.QuoteTransfer(landfill.BuildingId, unsafePoint, 0, true, out var move));
            Assert.Equal(failure, move.Failure);
        }

        [Theory]
        [InlineData(BuildingModel.LargePark)]
        [InlineData(BuildingModel.BotanicalGarden)]
        public void ParkFiltersAirWithoutRemovingTheHardBuffer(BuildingModel green)
        {
            Existing(BuildingModel.Landfill, 216, 216);
            var fields = new ScalarFieldsV2(512);
            var point = new Vec2(248, 216);
            fields.RefreshPollution(_roads, _buildings);
            float before = fields.SampleAirPollution(point);
            Assert.True(before > 0);
            Existing(green, 248, 216);
            fields.RefreshPollution(_roads, _buildings);
            Assert.InRange(fields.SampleAirPollution(point) / before, .649f, .651f);
            Assert.True(PollutionSeparationRules.FindNearestViolation(point, 0, BuildingModel.RowHouse,
                CellType.Residential, _buildings, _districts, out _, out _, out _));
        }

        [Fact]
        public void IndustrialTreatmentAndDistrictApplyOnlyToIndustrialHeavyTier()
        {
            var factory = Existing(BuildingModel.VnElectronicsPlant, 220, 220);
            var coal = Existing(BuildingModel.CoalPlant, 230, 230);
            Existing(BuildingModel.Default, 240, 240, factory.Id, BuildingExtensionKind.EcoTreatmentWing);
            _districts.CreateDistrict("Technology", 0, new[] { new Vec2(180, 180), new Vec2(260, 180),
                new Vec2(260, 260), new Vec2(180, 260) }, specialization: DistrictSpecialization.HighTechIndustry);
            Assert.Equal(75f * .9f * .75f, PollutionSeparationRules.GetHardBufferRadius(factory, _buildings, _districts), 4);
            Assert.Equal(140f * .85f * .75f, PollutionSeparationRules.GetSoftBufferRadius(factory, _buildings, _districts), 4);
            Assert.Equal(120f, PollutionSeparationRules.GetHardBufferRadius(coal, _buildings, _districts));
        }

        [Fact]
        public void AirPollutionBlocksBothResidentialUpgradeEntryPoints()
        {
            var home = Existing(BuildingModel.RowHouse, 216, 216);
            Existing(BuildingModel.CoalPlant, 232, 216);
            var city = new CityEconomyV2(_buildings);
            city.Fields.RefreshPollution(_roads, _buildings);
            Assert.True(city.Fields.SampleAirPollution(home.Footprint.Center) >= PollutionSeparationRules.UpgradeAirLimit);
            Assert.Equal(ResidentialUpgradeIssue.Pollution, city.QuoteResidentialUpgrade(home.Id, out _, out _, out _));
            Assert.False(city.TryAdvanceResidentialLevel(home.Id, 100));
        }
    }
}
