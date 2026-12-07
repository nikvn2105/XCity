using System;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2RushHourScheduleTests
    {
        private static (ContinuousHeightmap terrain, RoadNetworkV2 roads, BuildingManagerV2 buildings, LaneGraph lanes,
            TrafficSignalSystemV2 signals, VehicleSimulationV2 fleet) CreateTown(bool withBuildings)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2f);
            var roads = new RoadNetworkV2(512f, 16f);
            var gateIn = roads.AddNode(new Vec3(40, 2, 120), isMapGate: true);
            var mid = roads.AddNode(new Vec3(160, 2, 120));
            var gateOut = roads.AddNode(new Vec3(300, 2, 120), isMapGate: true);
            roads.AddEdge(gateIn, mid, CubicBezier3D.Line(new Vec3(40, 2, 120), new Vec3(160, 2, 120)), RoadKind.Street);
            roads.AddEdge(mid, gateOut, CubicBezier3D.Line(new Vec3(160, 2, 120), new Vec3(300, 2, 120)), RoadKind.Street);

            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            var buildings = new BuildingManagerV2(roads, terrain, 200000, zones);

            if (withBuildings)
            {
                Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(100, 134), 0, 1, out var home1));
                buildings.GetSimulationRef(home1.BuildingId).ResidentCount = 40;
                Assert.True(buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(130, 134), 0, 1, out var home2));
                buildings.GetSimulationRef(home2.BuildingId).ResidentCount = 40;
                Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(220, 134), 0, 1, out _));
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            return (terrain, roads, buildings, lanes, signals, fleet);
        }

        [Theory]
        [InlineData(0.0f, DayPeriod.QuietNight)]
        [InlineData(2.0f, DayPeriod.QuietNight)]
        [InlineData(4.99f, DayPeriod.QuietNight)]
        [InlineData(5.0f, DayPeriod.Dawn)]
        [InlineData(6.5f, DayPeriod.Dawn)]
        [InlineData(7.0f, DayPeriod.MorningRush)]
        [InlineData(8.0f, DayPeriod.MorningRush)]
        [InlineData(8.99f, DayPeriod.MorningRush)]
        [InlineData(9.0f, DayPeriod.Midday)]
        [InlineData(12.0f, DayPeriod.Midday)]
        [InlineData(16.99f, DayPeriod.Midday)]
        [InlineData(17.0f, DayPeriod.EveningRush)]
        [InlineData(18.0f, DayPeriod.EveningRush)]
        [InlineData(18.99f, DayPeriod.EveningRush)]
        [InlineData(19.0f, DayPeriod.Evening)]
        [InlineData(21.0f, DayPeriod.Evening)]
        [InlineData(22.99f, DayPeriod.Evening)]
        [InlineData(23.0f, DayPeriod.QuietNight)]
        [InlineData(23.95f, DayPeriod.QuietNight)]
        public void AllSixHourBandsReturnExactDayPeriod(float hour, DayPeriod expected)
        {
            Assert.Equal(expected, DayRhythmV2.PeriodAt(hour));
        }

        [Fact]
        public void MultipliersFollowExpectedOrderingAndSmoothBoundaries()
        {
            float quietTraffic = DayRhythmV2.TrafficMultiplier(2f);
            float dawnTraffic = DayRhythmV2.TrafficMultiplier(6f);
            float morningTraffic = DayRhythmV2.TrafficMultiplier(8f);
            float middayTraffic = DayRhythmV2.TrafficMultiplier(12f);
            float eveningRushTraffic = DayRhythmV2.TrafficMultiplier(18f);
            float eveningTraffic = DayRhythmV2.TrafficMultiplier(21f);

            Assert.Equal(0.30f, quietTraffic, 3);
            Assert.Equal(0.65f, dawnTraffic, 3);
            Assert.Equal(1.35f, morningTraffic, 3);
            Assert.Equal(1.00f, middayTraffic, 3);
            Assert.Equal(1.40f, eveningRushTraffic, 3);
            Assert.Equal(0.70f, eveningTraffic, 3);

            Assert.True(eveningRushTraffic >= morningTraffic);
            Assert.True(morningTraffic > middayTraffic);
            Assert.True(middayTraffic > eveningTraffic);
            Assert.True(eveningTraffic > quietTraffic);

            float quietPed = DayRhythmV2.PedestrianMultiplier(2f);
            float dawnPed = DayRhythmV2.PedestrianMultiplier(6f);
            float morningPed = DayRhythmV2.PedestrianMultiplier(8f);
            float middayPed = DayRhythmV2.PedestrianMultiplier(12f);
            float eveningRushPed = DayRhythmV2.PedestrianMultiplier(18f);
            float eveningPed = DayRhythmV2.PedestrianMultiplier(21f);

            Assert.Equal(0.25f, quietPed, 3);
            Assert.Equal(0.60f, dawnPed, 3);
            Assert.Equal(1.25f, morningPed, 3);
            Assert.Equal(1.00f, middayPed, 3);
            Assert.Equal(1.30f, eveningRushPed, 3);
            Assert.Equal(0.75f, eveningPed, 3);

            Assert.True(eveningRushPed >= morningPed);
            Assert.True(morningPed > middayPed);
            Assert.True(middayPed > eveningPed);
            Assert.True(eveningPed > quietPed);

            // Unset negative hour stays neutral (1.0f).
            Assert.Equal(1.0f, DayRhythmV2.TrafficMultiplier(-1f), 4);
            Assert.Equal(1.0f, DayRhythmV2.PedestrianMultiplier(-1f), 4);

            // Verify smooth continuity across all 24 hours in 6-minute increments (0.1h).
            float prevTraffic = DayRhythmV2.TrafficMultiplier(0f);
            float prevPed = DayRhythmV2.PedestrianMultiplier(0f);
            for (int step = 1; step <= 240; step++)
            {
                float h = step * 0.1f;
                float t = DayRhythmV2.TrafficMultiplier(h);
                float p = DayRhythmV2.PedestrianMultiplier(h);
                Assert.True(MathF.Abs(t - prevTraffic) < 0.12f, $"Abrupt traffic jump at {h:0.0}h: {prevTraffic} -> {t}");
                Assert.True(MathF.Abs(p - prevPed) < 0.12f, $"Abrupt pedestrian jump at {h:0.0}h: {prevPed} -> {p}");
                prevTraffic = t;
                prevPed = p;
            }
        }

        [Fact]
        public void AmbientTrafficDesiredVehiclesScalesWithRushHoursAndQuietNight()
        {
            var (_, _, buildings, lanes, _, fleet) = CreateTown(withBuildings: true);
            var traffic = new AmbientTrafficV2(buildings, lanes, fleet, maxVehicles: 500);

            Assert.Equal(-1f, traffic.TimeOfDayHours);
            int neutralDesired = traffic.DesiredVehicleCount;

            traffic.TimeOfDayHours = 12f;
            int middayDesired = traffic.DesiredVehicleCount;
            Assert.Equal(neutralDesired, middayDesired);

            traffic.TimeOfDayHours = 8f;
            int morningRushDesired = traffic.DesiredVehicleCount;

            traffic.TimeOfDayHours = 18f;
            int eveningRushDesired = traffic.DesiredVehicleCount;

            traffic.TimeOfDayHours = 2f;
            int quietNightDesired = traffic.DesiredVehicleCount;

            Assert.True(morningRushDesired > middayDesired, $"Morning rush ({morningRushDesired}) should exceed midday ({middayDesired}).");
            Assert.True(eveningRushDesired >= morningRushDesired, $"Evening rush ({eveningRushDesired}) should be >= morning rush ({morningRushDesired}).");
            Assert.True(quietNightDesired < middayDesired, $"Quiet night ({quietNightDesired}) should be below midday ({middayDesired}).");
            Assert.True(quietNightDesired > 0, "Quiet night desired vehicles must stay above 0.");

            // Empty map with only highway gates still preserves a non-zero through-traffic floor at night.
            var (_, _, emptyBuildings, emptyLanes, _, emptyFleet) = CreateTown(withBuildings: false);
            var emptyTraffic = new AmbientTrafficV2(emptyBuildings, emptyLanes, emptyFleet, maxVehicles: 500)
            {
                TimeOfDayHours = 2f
            };
            Assert.True(emptyTraffic.DesiredVehicleCount >= 2, "Through-traffic floor must stay >= 2 at quiet night.");
        }

        [Fact]
        public void CitizenSimulationRoamingTargetScalesWithTimeOfDay()
        {
            var (_, _, _, lanes, signals, _) = CreateTown(withBuildings: false);
            var citizens = new CitizenSimulationV2(lanes, signals)
            {
                BaseRoamingTarget = 40
            };

            // Default unset TimeOfDayHours = -1f stays neutral.
            Assert.Equal(-1f, citizens.TimeOfDayHours);
            Assert.Equal(40, citizens.TargetRoamingCount);

            citizens.TimeOfDayHours = 12f;
            int middayTarget = citizens.TargetRoamingCount;
            Assert.Equal(40, middayTarget);

            citizens.TimeOfDayHours = 8f;
            int morningRushTarget = citizens.TargetRoamingCount;
            Assert.Equal(50, morningRushTarget); // 40 * 1.25

            citizens.TimeOfDayHours = 18f;
            int eveningRushTarget = citizens.TargetRoamingCount;
            Assert.Equal(52, eveningRushTarget); // 40 * 1.30

            citizens.TimeOfDayHours = 2f;
            int quietNightTarget = citizens.TargetRoamingCount;
            Assert.Equal(10, quietNightTarget); // 40 * 0.25

            Assert.True(eveningRushTarget >= morningRushTarget);
            Assert.True(morningRushTarget > middayTarget);
            Assert.True(quietNightTarget < middayTarget);

            // Verify live roaming population scales up at 18:00 and down at 2:00.
            citizens.TimeOfDayHours = 18f;
            for (int i = 0; i < 60; i++)
            {
                signals.Step(0.5f);
                citizens.Step(0.5f);
            }
            int rushLiveCount = citizens.RoamingCount;
            Assert.True(rushLiveCount > middayTarget, $"Expected rush-hour live walkers ({rushLiveCount}) > midday ({middayTarget}).");

            citizens.TimeOfDayHours = 2f;
            for (int i = 0; i < 60; i++)
            {
                signals.Step(0.5f);
                citizens.Step(0.5f);
            }
            int nightLiveCount = citizens.RoamingCount;
            Assert.True(nightLiveCount <= quietNightTarget + 2, $"Expected quiet-night live walkers ({nightLiveCount}) near target ({quietNightTarget}).");
            Assert.True(nightLiveCount < rushLiveCount);
        }

        [Fact]
        public void ClockHudIndicatorsProvideBilingualRushAndNightLabels()
        {
            Assert.Equal("Cao điểm sáng", UiText.DayPeriodIndicator(DayPeriod.MorningRush));
            Assert.Equal("Morning Rush", UiText.DayPeriodIndicatorEn(DayPeriod.MorningRush));
            Assert.Equal("Cao điểm chiều", UiText.DayPeriodIndicator(DayPeriod.EveningRush));
            Assert.Equal("Evening Rush", UiText.DayPeriodIndicatorEn(DayPeriod.EveningRush));
            Assert.Equal("Đêm yên tĩnh", UiText.DayPeriodIndicator(DayPeriod.QuietNight));
            Assert.Equal("Quiet Night", UiText.DayPeriodIndicatorEn(DayPeriod.QuietNight));
            Assert.Equal(string.Empty, UiText.DayPeriodIndicator(DayPeriod.Dawn));
            Assert.Equal(string.Empty, UiText.DayPeriodIndicator(DayPeriod.Midday));
            Assert.Equal(string.Empty, UiText.DayPeriodIndicator(DayPeriod.Evening));
        }
    }
}
