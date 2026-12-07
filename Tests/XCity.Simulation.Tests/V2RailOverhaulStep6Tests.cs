using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2RailOverhaulStep6Tests
    {
        private static Vec3 P(float x, float z) => new Vec3(x, 0f, z);

        private static (BuildingManagerV2 buildings, CityEconomyV2 economy, TransitSystemV2 transit,
            EntityId smallStationId, EntityId largeStationId, SavedId passRouteId, SavedId freightRouteId)
            CreateRailTestCity(int startingFunds = 500000)
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var rA = roads.AddNode(P(20, 200));
            var rB = roads.AddNode(P(490, 200));
            roads.AddEdge(rA, rB, CubicBezier3D.Line(P(20, 200), P(490, 200)), RoadKind.Street);

            var buildings = new BuildingManagerV2(roads, terrain, startingFunds);
            var economy = new CityEconomyV2(buildings);
            var transit = new TransitSystemV2(null, null) { Buildings = buildings };
            economy.Transit = transit;

            Assert.True(buildings.TryPlaceManual(BuildingModel.RailStation, new Vec2(160, 208), 0, 1, out var smallCmd));
            Assert.True(buildings.TryPlaceManual(BuildingModel.LargeRailStation, new Vec2(360, 212), 0, 1, out var largeCmd));

            Assert.True(transit.TryCreateRoute(TransitModeV2.RailPassenger,
                new[] { new SavedId(smallCmd.BuildingId), new SavedId(largeCmd.BuildingId) },
                "Tuyến Khách 1", out var passRouteId));
            Assert.True(transit.TryCreateRoute(TransitModeV2.RailFreight,
                new[] { new SavedId(smallCmd.BuildingId), new SavedId(largeCmd.BuildingId) },
                "Tuyến Hàng 1", out var freightRouteId));

            return (buildings, economy, transit, smallCmd.BuildingId, largeCmd.BuildingId, passRouteId, freightRouteId);
        }

        [Fact]
        public void BuyValidConsist_DeductsExactPurchasePrice_AndAddsConsistToRoute()
        {
            var (_, economy, transit, _, _, passRouteId, _) = CreateRailTestCity();
            var cars = new[]
            {
                RailStockId.PassengerHardSeat,
                RailStockId.PassengerSoftAc,
                RailStockId.PassengerSleeper
            };

            int expectedPrice = RailStockCatalog.ComputeTrainPrice(RailStockId.LocomotiveDiesel, cars);
            int fundsBefore = economy.AvailableFunds;

            Assert.True(economy.TryBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveDiesel,
                cars, out var consistId, out int paidCost, out var issue));
            Assert.Equal(RailConsistIssue.None, issue);
            Assert.Equal(expectedPrice, paidCost);
            Assert.Equal(fundsBefore - expectedPrice, economy.AvailableFunds);

            var routeConsists = new List<SavedTrainConsist>();
            transit.GetConsistsForRoute(passRouteId.Value, routeConsists);
            Assert.Single(routeConsists);
            Assert.Equal(consistId.Value, routeConsists[0].Id.Value);
            Assert.Equal(RailStockId.LocomotiveDiesel, routeConsists[0].Locomotive);
            Assert.Equal(3, routeConsists[0].Cars.Length);
            var saved = routeConsists[0];
            Assert.Equal(expectedPrice, RailStockCatalog.ComputeTrainPrice(in saved));
        }

        [Fact]
        public void SellConsist_RefundsExactly50Percent_AndRemovesFromRoute()
        {
            var (_, economy, transit, _, _, _, freightRouteId) = CreateRailTestCity();
            var cars = new[]
            {
                RailStockId.FreightOpen,
                RailStockId.FreightTanker,
                RailStockId.FreightContainer
            };

            Assert.True(economy.TryBuyTrainConsist(transit, freightRouteId.Value, RailStockId.LocomotiveDiesel,
                cars, out var consistId, out int paidCost, out _));
            int fundsAfterBuy = economy.AvailableFunds;
            int expectedRefund = paidCost * RailStockCatalog.SellRefundPercent / 100;

            Assert.True(economy.TrySellTrainConsist(transit, consistId, out int refund));
            Assert.Equal(expectedRefund, refund);
            Assert.Equal(fundsAfterBuy + expectedRefund, economy.AvailableFunds);

            Assert.False(transit.TryGetConsist(consistId, out _));
            var routeConsists = new List<SavedTrainConsist>();
            transit.GetConsistsForRoute(freightRouteId.Value, routeConsists);
            Assert.Empty(routeConsists);

            // Selling again fails cleanly without double refunding
            Assert.False(economy.TrySellTrainConsist(transit, consistId, out int secondRefund));
            Assert.Equal(0, secondRefund);
            Assert.Equal(fundsAfterBuy + expectedRefund, economy.AvailableFunds);
        }

        [Fact]
        public void ConsistValidation_RejectsOverPlatform_ZeroCars_OverMaxCars_MixedModes_AndLowFunds()
        {
            var (buildings, economy, transit, _, _, passRouteId, freightRouteId) = CreateRailTestCity(startingFunds: 500000);

            // 1. Rejects 0 cars
            Assert.False(economy.CanBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveDiesel,
                new RailStockId[0], out _, out var noCarsIssue));
            Assert.Equal(RailConsistIssue.NoCars, noCarsIssue);

            // 2. Rejects exceeding locomotive MaxCars (Shunter max = 3, trying 4 cars)
            var fourFreightCars = new[]
            {
                RailStockId.FreightOpen, RailStockId.FreightOpen,
                RailStockId.FreightOpen, RailStockId.FreightOpen
            };
            Assert.False(economy.CanBuyTrainConsist(transit, freightRouteId.Value, RailStockId.LocomotiveShunter,
                fourFreightCars, out _, out var tooManyIssue));
            Assert.Equal(RailConsistIssue.TooManyCars, tooManyIssue);

            // 3. Rejects passenger/freight mixing
            var mixedCars = new[] { RailStockId.PassengerHardSeat, RailStockId.FreightContainer };
            Assert.False(economy.CanBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveDiesel,
                mixedCars, out _, out var mixedPassIssue));
            Assert.Equal(RailConsistIssue.CarModeMismatch, mixedPassIssue);

            Assert.False(economy.CanBuyTrainConsist(transit, freightRouteId.Value, RailStockId.LocomotiveDiesel,
                mixedCars, out _, out var mixedFreightIssue));
            Assert.Equal(RailConsistIssue.CarModeMismatch, mixedFreightIssue);

            // 4. Rejects consist longer than shortest platform (130 m):
            // Electric (20 m) + 5 × HardSeat (23 m + 1 m gap = 24 m) = 140 m > 130 m
            var fivePassengerCars = new[]
            {
                RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat,
                RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat
            };
            Assert.True(RailStockCatalog.ComputeTrainLength(RailStockId.LocomotiveElectric, fivePassengerCars) > 130f);
            Assert.False(economy.CanBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveElectric,
                fivePassengerCars, out _, out var overPlatformIssue));
            Assert.Equal(RailConsistIssue.ExceedsPlatformLength, overPlatformIssue);

            // 5. Rejects insufficient funds
            int drain = economy.AvailableFunds - 1000;
            Assert.True(economy.TrySpend(drain));
            var validOneCar = new[] { RailStockId.PassengerHardSeat };
            Assert.False(economy.TryBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveDiesel,
                validOneCar, out _, out int neededCost, out var lowFundsIssue));
            Assert.Equal(RailConsistIssue.InsufficientFunds, lowFundsIssue);
            Assert.True(neededCost > economy.AvailableFunds);
            Assert.Empty(transit.Consists);

            // 6. Clamping excess cars when switching to a smaller locomotive
            var builderCars = new List<RailStockId>
            {
                RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc,
                RailStockId.PassengerSleeper, RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc
            };
            int trimmed = RailStockCatalog.ClampCarsForLocomotive(RailStockId.LocomotiveShunter, builderCars);
            Assert.Equal(2, trimmed);
            Assert.Equal(3, builderCars.Count);

            // 7. Localized Vietnamese & English UiText reason strings are non-empty
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailConsistIssueReason(RailConsistIssue.ExceedsPlatformLength, 140f, 130f, 10, 12500)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailConsistIssueReasonEnglish(RailConsistIssue.ExceedsPlatformLength, 140f, 130f, 10, 12500)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailConsistIssueReason(RailConsistIssue.InsufficientFunds, 43f, 130f, 6, 4900)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailStationUpgradeIssueReason(RailStationUpgradeIssue.ObstructedBothEnds)));
            Assert.False(string.IsNullOrWhiteSpace(UiText.RailStationUpgradeIssueReasonEnglish(RailStationUpgradeIssue.InsufficientFunds)));
            Assert.Equal("Tàu (2)", UiText.RailRouteTrainsHeader(2));
            Assert.Equal("Trains (2)", UiText.RailRouteTrainsHeaderEnglish(2));
        }

        [Fact]
        public void InPlaceRailStationUpgrade_DeductsUpgradeCost_PreservesRoutesAndConsists_AndUnlocks260mTrains()
        {
            var (buildings, economy, transit, smallStationId, _, passRouteId, _) = CreateRailTestCity(startingFunds: 500000);

            // Complete all 4 Stage-1 modules on the small station so in-place upgrade is eligible
            Assert.True(buildings.TryAttachExtension(smallStationId, "T", BuildingExtensionKind.PassengerPlatformWing, out _));
            Assert.True(buildings.TryAttachExtension(smallStationId, "P", BuildingExtensionKind.FreightPlatformWing, out _));
            Assert.True(buildings.TryAttachExtension(smallStationId, "T2", BuildingExtensionKind.TractorGarage, out _));
            Assert.True(buildings.TryAttachExtension(smallStationId, "P2", BuildingExtensionKind.ContainerYard, out _));

            // Buy an initial train that fits 130 m
            var initialCars = new[] { RailStockId.PassengerHardSeat, RailStockId.PassengerSoftAc };
            Assert.True(economy.TryBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveDiesel,
                initialCars, out var existingConsistId, out _, out _));

            // A 5-car electric train (140 m) is blocked while the small station is still 130 m
            var longCars = new[]
            {
                RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat, RailStockId.PassengerHardSeat,
                RailStockId.PassengerSoftAc, RailStockId.PassengerSleeper
            };
            Assert.False(economy.CanBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveElectric,
                longCars, out _, out var beforeUpgradeIssue));
            Assert.Equal(RailConsistIssue.ExceedsPlatformLength, beforeUpgradeIssue);

            // Dry-run and execute in-place upgrade via CityEconomyV2
            Assert.True(economy.TryDryRunUpgradeRailStation(smallStationId, out _, out var dryIssue));
            Assert.Equal(RailStationUpgradeIssue.None, dryIssue);

            int fundsBeforeUpgrade = economy.AvailableFunds;
            Assert.True(economy.TryUpgradeRailStation(smallStationId, out var undo, out var redo, out var upgradeIssue));
            Assert.Equal(RailStationUpgradeIssue.None, upgradeIssue);
            Assert.Equal(fundsBeforeUpgrade - BuildingManagerV2.RailStationUpgradeCost, economy.AvailableFunds);

            // Station upgraded to LargeRailStation (260 m), route & existing consist preserved
            Assert.True(buildings.TryGet(smallStationId, out var upgraded));
            Assert.Equal(BuildingModel.LargeRailStation, upgraded.Model);
            Assert.Equal(260f, BuildingRules.RailPlatformLength(upgraded.Model));
            Assert.True(transit.TryGetRoute(passRouteId.Value, out _));
            Assert.True(transit.TryGetConsist(existingConsistId, out _));

            // Now the 5-car electric train (140 m <= 260 m) can be purchased!
            Assert.True(economy.TryBuyTrainConsist(transit, passRouteId.Value, RailStockId.LocomotiveElectric,
                longCars, out _, out _, out var afterUpgradeIssue));
            Assert.Equal(RailConsistIssue.None, afterUpgradeIssue);

            var routeConsists = new List<SavedTrainConsist>();
            transit.GetConsistsForRoute(passRouteId.Value, routeConsists);
            Assert.Equal(2, routeConsists.Count);

            // Undo & Redo remain intact
            Assert.NotNull(undo);
            Assert.NotNull(redo);
        }
    }
}
