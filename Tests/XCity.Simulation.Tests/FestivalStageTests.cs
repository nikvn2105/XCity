using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class FestivalStageTests
    {
        [Theory]
        [InlineData(18.999f, false, false)]
        [InlineData(19f, false, true)]
        [InlineData(23.99f, false, true)]
        [InlineData(0f, false, true)]
        [InlineData(1.999f, false, true)]
        [InlineData(2f, false, false)]
        [InlineData(12f, false, false)]
        [InlineData(12f, true, true)]
        [InlineData(2f, true, true)]
        public void PerformanceUsesGameHoursAndCityFestival(float hour, bool festivalActive, bool live)
        {
            Assert.Equal(live, AudioAcoustics.IsFestivalStageLive(hour, festivalActive));
        }

        [Fact]
        public void DistanceFadesStageToBassAndRestoresCityMusic()
        {
            var near = AudioAcoustics.FestivalStageMix(10f);
            var clear = AudioAcoustics.FestivalStageMix(150f);
            var midway = AudioAcoustics.FestivalStageMix(375f);
            var far = AudioAcoustics.FestivalStageMix(580f);
            var edge = AudioAcoustics.FestivalStageMix(600f);
            var outside = AudioAcoustics.FestivalStageMix(800f);

            Assert.Equal(1f, near.Volume);
            Assert.InRange(near.LowPassHz, 16000f, 20000f);
            Assert.InRange(near.CityMusicGain, .09f, .11f);
            Assert.Equal(near, clear);
            Assert.InRange(midway.Volume, .4f, .6f);
            Assert.InRange(midway.LowPassHz, 1500f, 3000f);
            Assert.InRange(midway.CityMusicGain, .45f, .65f);
            Assert.InRange(far.Volume, .001f, .025f);
            Assert.InRange(far.LowPassHz, 320f, 500f);
            Assert.InRange(far.CityMusicGain, .97f, 1f);
            Assert.Equal((0f, 320f, 1f), edge);
            Assert.Equal(edge, outside);
        }

        [Fact]
        public void WaterfrontStageUsesParkPricesAndRoundTripsInV2Save()
        {
            var buildings = Waterfront();
            const BuildingModel stage = BuildingModel.FestivalStage;
            Assert.True(BuildingManagerV2.NeedsShore(stage));
            Assert.Equal(BuildingCatalog.Get(BuildingModel.LargePark).Cost, BuildingCatalog.Get(stage).Cost);
            Assert.Equal(BuildingCatalog.ServiceUpkeep(BuildingModel.LargePark), BuildingCatalog.ServiceUpkeep(stage));
            Assert.False(buildings.TryQuoteManualPlacement(stage, new Vec2(80, 72), 0, 1, out _, out var failure));
            Assert.Equal(BuildingPlacementFailure.NeedsShore, failure);
            Assert.True(buildings.TryPlaceManual(stage, new Vec2(80, 151.5f), 0, 1, out var placed));
            Assert.True(buildings.TryGet(placed.BuildingId, out var original));

            var fields = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            var decoded = JsonSerializer.Deserialize<CitySnapshotV2>(JsonSerializer.Serialize(snapshot, fields), fields);
            UnityJsonSaveTests.LikeJsonUtility(decoded);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.True(restored.Buildings.TryGet(placed.BuildingId, out var saved));
            Assert.Equal(stage, saved.Model);
            Assert.InRange(Vec3.DistanceSq(original.Position, saved.Position), 0f, .000001f);
            Assert.Equal(snapshot.Buildings[0].Footprint.Value, saved.Footprint);
            Assert.Equal(original.Width, saved.Width);
            Assert.Equal(original.Depth, saved.Depth);
        }

        [Fact]
        public void StageAddsParkCoverageAndLandValueWithLocalNoiseDuringShows()
        {
            var buildings = Waterfront();
            var economy = new CityEconomyV2(buildings);
            var near = new Vec2(80f, 112f);
            var far = new Vec2(80f, 16f);
            var home = new BuildingEntity
            {
                Id = buildings.NextBuildingId, Model = BuildingModel.RowHouse, Type = CellType.Residential,
                Level = 1, Position = new Vec3(near.X, 1, near.Z), Width = 4f, Depth = 8f, Height = 6f,
                Footprint = new Obb2D(near, 2f, 4f, 1f, 0f), Powered = true, Watered = true, Sewered = true,
                ResidentCount = 4
            };
            buildings.RestoreBuilding(home);
            var fields = economy.Fields;
            fields.RefreshLand(buildings);
            float landBefore = fields.SampleLandValue(near);
            int happinessBefore = economy.HomeHappiness(home);
            Assert.True(buildings.TryPlaceManual(BuildingModel.FestivalStage, new Vec2(80, 151.5f), 0, 1, out _));

            economy.Services.Refresh(buildings);
            Assert.True(buildings.TryGet(home.Id, out var covered));
            Assert.True((covered.Coverage & CoverageV2.Park) != 0);
            fields.RefreshPollution(buildings.Roads, buildings);
            fields.RefreshLand(buildings);
            int quietHappiness = economy.HomeHappiness(covered);
            Assert.Equal(0f, fields.SampleNoisePollution(near));
            Assert.True(quietHappiness > happinessBefore);

            fields.RefreshPollution(buildings.Roads, buildings, festivalStageLive: true);
            fields.RefreshLand(buildings);
            Assert.True(fields.SampleLandValue(near) > landBefore);
            Assert.InRange(fields.SampleNoisePollution(near), 8f, 16f);
            Assert.Equal(0f, fields.SampleNoisePollution(far));
            Assert.True(economy.HomeHappiness(covered) < quietHappiness);
        }

        private static BuildingManagerV2 Waterfront()
        {
            const int resolution = 97;
            var terrain = new ContinuousHeightmap(resolution, 2f);
            for (int x = 0; x < resolution; x++)
                for (int z = 0; z < resolution; z++)
                    terrain.SetHeight(x * resolution + z, (160f - z * 2f) * .03f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            void Street(float z)
            {
                var start = new Vec3(10, 1, z);
                var end = new Vec3(180, 1, z);
                roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            }
            Street(60); // Inland frontage is insufficient for a waterfront venue.
            Street(159.5f - BuildingCatalog.Footprint(BuildingModel.FestivalStage).Depth * 4 -
                RoadProfile.Get(RoadKind.Street).HalfWidth - 1);
            return new BuildingManagerV2(roads, terrain, 10000);
        }
    }
}
