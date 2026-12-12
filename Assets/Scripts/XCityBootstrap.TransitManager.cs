using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    // Transit Manager tab inside the Budget/Management modal: manage route colors, vehicle counts, rail train consists,
    // focus and removal.
    public partial class XCityBootstrap
    {
        private const int TransitPaletteCount = 16;

        private sealed class RailTrainRow
        {
            public VisualElement Root;
            public Label TitleLabel;
            public Label StatsLabel;
            public Button SellButton;
            public SavedId ConsistId;
        }

        private sealed class TransitRouteRow
        {
            public VisualElement Root;
            public VisualElement MainRow;
            public Button ColorButton;
            public Label NameLabel;
            public Label MetaLabel;
            public Label CarTripsShiftedLabel;
            public Button LoopButton;
            public VisualElement FareBox;
            public Button LessFareButton;
            public Label FareLabel;
            public Button MoreFareButton;
            public VisualElement VehiclesBox;
            public Button LessButton;
            public Label VehiclesLabel;
            public Button MoreButton;
            public Button FocusButton;
            public Button DeleteButton;
            public VisualElement RailSection;
            public Label RailHeaderLabel;
            public Button AddTrainButton;
            public Label RailEmptyLabel;
            public VisualElement RailList;
            public readonly List<RailTrainRow> TrainRows = new List<RailTrainRow>(4);
            public SavedId RouteId;
            public int ColorIndex;
            public int TargetVehicles;
            public bool IsLoop;
            public int TicketPrice;
        }

        private readonly List<TransitRouteRow> _transitRows = new List<TransitRouteRow>();
        private readonly List<SavedTrainConsist> _routeConsistsScratch = new List<SavedTrainConsist>(8);
        private ScrollView _transitList;
        private VisualElement _transitHeader;
        private Label _transitTotals;
        private Label _transitEmpty;
        private TransitSystemV2 _transitShownManager;
        private int _transitShownVersion = -1;
        private long _transitShownTick = -1;
        private int _transitShownWaiting = -1;
        private int _transitShownOnboard = -1;

        private void BuildTransitManagerPage(VisualElement page)
        {
            page.AddToClassList("x-transit");
            _transitTotals = XUi.Text("", XUi.Secondary);
            _transitTotals.AddToClassList("x-transit__totals");
            page.Add(_transitTotals);

            _transitHeader = PanelKit.Box("x-transit__head");
            var routeHead = XUi.Text(UiText.TransitHeaderRoute, XUi.Caption);
            routeHead.AddToClassList("x-transit__head-route");
            var vehHead = XUi.Text(UiText.TransitHeaderVehicles, XUi.Caption);
            vehHead.AddToClassList("x-transit__head-vehicles");
            var actionsHead = PanelKit.Box("x-transit__head-actions");
            _transitHeader.Add(routeHead);
            _transitHeader.Add(vehHead);
            _transitHeader.Add(actionsHead);
            page.Add(_transitHeader);

            _transitList = PanelKit.Scroll("x-transit__scroll");
            page.Add(_transitList);
            _transitEmpty = PanelKit.Line(_transitList, UiText.TransitEmpty, XUi.Secondary);
            _transitEmpty.AddToClassList("x-transit__empty");
        }

        private TransitRouteRow CreateTransitRow()
        {
            var row = new TransitRouteRow();
            row.Root = PanelKit.Box("x-transit-row");
            row.MainRow = PanelKit.Box("x-transit-row__main");

            row.ColorButton = XUi.Styled(new Button(() => CycleTransitRouteColor(row)), "x-transit-row__color");
            row.ColorButton.tooltip = UiText.TransitChangeColor;
            row.MainRow.Add(row.ColorButton);

            var info = PanelKit.Box("x-transit-row__info");
            row.NameLabel = XUi.Text("", XUi.Body);
            row.NameLabel.AddToClassList("x-transit-row__name");
            row.NameLabel.AddToClassList("x-ellipsis");
            row.MetaLabel = XUi.Text("", XUi.Secondary);
            row.MetaLabel.AddToClassList("x-transit-row__meta");
            row.MetaLabel.AddToClassList("x-ellipsis");
            row.CarTripsShiftedLabel = XUi.Text("", XUi.Secondary);
            row.CarTripsShiftedLabel.AddToClassList("x-transit-row__meta");
            row.CarTripsShiftedLabel.style.whiteSpace = WhiteSpace.Normal;
            info.Add(row.NameLabel);
            info.Add(row.MetaLabel);
            info.Add(row.CarTripsShiftedLabel);
            row.MainRow.Add(info);

            row.LoopButton = XUi.Button("2 chiều", () => ToggleTransitRouteLoop(row), ButtonKind.Secondary);
            row.LoopButton.AddToClassList("x-transit-row__action");
            row.LoopButton.tooltip = "Bật/tắt chế độ tuyến vòng";
            row.MainRow.Add(row.LoopButton);

            row.FareBox = PanelKit.Box("x-transit-row__vehicles");
            row.LessFareButton = XUi.IconButton(UiIcon.Remove, () => AdjustTransitRouteFare(row, -1));
            row.LessFareButton.AddToClassList("x-stepper");
            row.FareLabel = XUi.Text("", XUi.Number);
            row.FareLabel.AddToClassList("x-transit-row__veh-val");
            row.MoreFareButton = XUi.IconButton(UiIcon.Add, () => AdjustTransitRouteFare(row, 1));
            row.MoreFareButton.AddToClassList("x-stepper");
            row.FareBox.Add(row.LessFareButton);
            row.FareBox.Add(row.FareLabel);
            row.FareBox.Add(row.MoreFareButton);
            row.MainRow.Add(row.FareBox);

            row.VehiclesBox = PanelKit.Box("x-transit-row__vehicles");
            row.LessButton = XUi.IconButton(UiIcon.Remove, () => AdjustTransitRouteVehicles(row, -1));
            row.LessButton.AddToClassList("x-stepper");
            row.VehiclesLabel = XUi.Text("", XUi.Number);
            row.VehiclesLabel.AddToClassList("x-transit-row__veh-val");
            row.MoreButton = XUi.IconButton(UiIcon.Add, () => AdjustTransitRouteVehicles(row, 1));
            row.MoreButton.AddToClassList("x-stepper");
            row.VehiclesBox.Add(row.LessButton);
            row.VehiclesBox.Add(row.VehiclesLabel);
            row.VehiclesBox.Add(row.MoreButton);
            row.MainRow.Add(row.VehiclesBox);

            var actions = PanelKit.Box("x-transit-row__actions");
            row.FocusButton = XUi.Button(UiText.TransitFocusRoute, () => FocusTransitRoute(row), ButtonKind.Secondary);
            row.FocusButton.AddToClassList("x-transit-row__action");
            row.DeleteButton = XUi.Button(UiText.TransitDeleteRoute, () => DeleteTransitRoute(row), ButtonKind.Danger);
            row.DeleteButton.AddToClassList("x-transit-row__action");
            actions.Add(row.FocusButton);
            actions.Add(row.DeleteButton);
            row.MainRow.Add(actions);

            row.Root.Add(row.MainRow);

            // Rail trains section ("Tàu (n)") — shown only for RailPassenger & RailFreight routes
            row.RailSection = PanelKit.Box("x-transit-rail");
            var railHead = PanelKit.Box("x-transit-rail__head");
            row.RailHeaderLabel = XUi.Text("", XUi.Caption);
            row.RailHeaderLabel.AddToClassList("x-transit-rail__title");
            row.AddTrainButton = XUi.Button(UiText.RailAddTrain, () => OpenTrainBuilder(row.RouteId.Value), ButtonKind.Primary);
            row.AddTrainButton.AddToClassList("x-transit-rail__add");
            railHead.Add(row.RailHeaderLabel);
            railHead.Add(row.AddTrainButton);
            row.RailSection.Add(railHead);

            row.RailEmptyLabel = XUi.Text(UiText.RailNoTrainsOnRoute, XUi.Secondary);
            row.RailEmptyLabel.AddToClassList("x-transit-rail__empty");
            row.RailSection.Add(row.RailEmptyLabel);

            row.RailList = PanelKit.Box("x-transit-rail__list");
            row.RailSection.Add(row.RailList);
            row.Root.Add(row.RailSection);

            _transitList.Add(row.Root);
            return row;
        }

        private RailTrainRow CreateRailTrainRow(TransitRouteRow parent)
        {
            var trainRow = new RailTrainRow();
            trainRow.Root = PanelKit.Box("x-transit-train");

            var info = PanelKit.Box("x-transit-train__info");
            trainRow.TitleLabel = XUi.Text("", XUi.Body);
            trainRow.TitleLabel.AddToClassList("x-transit-train__title");
            trainRow.StatsLabel = XUi.Text("", XUi.Secondary);
            trainRow.StatsLabel.AddToClassList("x-transit-train__stats");
            info.Add(trainRow.TitleLabel);
            info.Add(trainRow.StatsLabel);
            trainRow.Root.Add(info);

            trainRow.SellButton = XUi.Button(UiText.RailSellTrainButton(0), () => SellRailTrainConsist(trainRow.ConsistId), ButtonKind.Danger);
            trainRow.SellButton.AddToClassList("x-transit-train__sell");
            trainRow.Root.Add(trainRow.SellButton);

            parent.RailList.Add(trainRow.Root);
            return trainRow;
        }

        private void RefreshTransitManagerPage(bool force = false)
        {
            if (_worldV2 == null || _transitList == null) return;
            var transit = _worldV2.City.Transit;
            var ops = _worldV2.TransitOperations;
            long tick = _worldV2.City.Economy.TickCount;
            int totalWaiting = ops.TotalWaitingRiders;
            int totalOnboard = ops.TotalOnboardRiders;
            if (!force && _transitShownManager == transit && _transitShownVersion == transit.Version &&
                _transitShownTick == tick && _transitShownWaiting == totalWaiting && _transitShownOnboard == totalOnboard)
                return;

            _transitShownManager = transit;
            _transitShownVersion = transit.Version;
            _transitShownTick = tick;
            _transitShownWaiting = totalWaiting;
            _transitShownOnboard = totalOnboard;

            var routes = transit.Routes;
            int count = routes.Count;
            while (_transitRows.Count < count)
                _transitRows.Add(CreateTransitRow());

            PanelKit.Show(_transitTotals, count > 0);
            if (count > 0) _transitTotals.text = UiText.TransitManagerTotals(totalWaiting, totalOnboard);
            PanelKit.Show(_transitHeader, count > 0);
            PanelKit.Show(_transitEmpty, count == 0);

            for (int i = 0; i < _transitRows.Count; i++)
            {
                var row = _transitRows[i];
                bool active = i < count;
                PanelKit.Show(row.Root, active);
                if (!active) continue;

                var route = routes[i];
                var mode = (TransitModeV2)route.Mode;
                bool isRail = IsRailRouteMode(mode);
                int colorIndex = ((route.ColorIndex % TransitPaletteCount) + TransitPaletteCount) % TransitPaletteCount;
                int stops = route.Stops != null ? route.Stops.Length : 0;
                int routeWaiting = ops.RouteWaitingRiders(route.Id.Value);
                int routeOnboard = ops.RouteOnboardRiders(route.Id.Value);

                bool isLoop = transit.IsRouteLoop(route.Id.Value);
                int ticketPrice = transit.GetRouteTicketPrice(route.Id.Value);
                bool hasFare = mode != TransitModeV2.RailFreight;

                row.RouteId = route.Id;
                row.ColorIndex = colorIndex;
                row.TargetVehicles = route.TargetVehicles;
                row.IsLoop = isLoop;
                row.TicketPrice = ticketPrice;
                row.ColorButton.style.backgroundColor = (Color)DistrictPalette.DistrictColor(colorIndex);
                row.NameLabel.text = string.IsNullOrEmpty(route.Name) ? UiText.RouteName(mode, i + 1) : route.Name;
                row.MetaLabel.text = UiText.TransitRouteSummary(mode, stops, route.LastRidership, route.LastRevenue, routeWaiting, routeOnboard);
                PanelKit.Show(row.CarTripsShiftedLabel, mode == TransitModeV2.Bus);
                if (mode == TransitModeV2.Bus)
                    row.CarTripsShiftedLabel.text = UiText.CarTripsShiftedToBus(ops.RouteCarTripsShiftedToBus(route.Id.Value));
                row.FocusButton.SetEnabled(stops > 0);

                row.LoopButton.text = isLoop ? "Vòng" : "2 chiều";
                row.LoopButton.EnableInClassList("x-button--active", isLoop);
                row.LoopButton.SetEnabled(stops >= 2);

                PanelKit.Show(row.FareBox, hasFare);
                if (hasFare)
                {
                    row.FareLabel.text = ticketPrice <= 0 ? "Miễn phí" : "$" + ticketPrice;
                    row.LessFareButton.SetEnabled(ticketPrice > 0);
                    row.MoreFareButton.SetEnabled(ticketPrice < TransitSystemV2.MaxTicketPrice);
                }

                PanelKit.Show(row.VehiclesBox, !isRail);
                if (!isRail)
                {
                    row.VehiclesLabel.text = UiText.TransitVehiclesCount(route.TargetVehicles);
                    row.LessButton.SetEnabled(route.TargetVehicles > 0);
                    row.MoreButton.SetEnabled(route.TargetVehicles < TransitSystemV2.MaxTargetVehicles);
                }

                PanelKit.Show(row.RailSection, isRail);
                if (isRail)
                    RefreshRailRouteSection(row, transit, route.Id.Value, mode == TransitModeV2.RailFreight);
            }
        }

        private void RefreshRailRouteSection(TransitRouteRow row, TransitSystemV2 transit, EntityId routeId, bool freight)
        {
            transit.GetConsistsForRoute(routeId, _routeConsistsScratch);
            int trainCount = _routeConsistsScratch.Count;
            row.RailHeaderLabel.text = UiText.RailRouteTrainsHeader(trainCount);
            PanelKit.Show(row.RailEmptyLabel, trainCount == 0);

            while (row.TrainRows.Count < trainCount)
                row.TrainRows.Add(CreateRailTrainRow(row));

            for (int t = 0; t < row.TrainRows.Count; t++)
            {
                var trainRow = row.TrainRows[t];
                bool shown = t < trainCount;
                PanelKit.Show(trainRow.Root, shown);
                if (!shown) continue;

                var consist = _routeConsistsScratch[t];
                trainRow.ConsistId = consist.Id;
                string breakdown = FormatConsistCarBreakdown(consist.Cars);
                float lengthM = RailStockCatalog.ComputeTrainLength(in consist);
                int capacity = freight
                    ? RailStockCatalog.ComputeCargoCapacity(consist.Cars)
                    : RailStockCatalog.ComputePassengerCapacity(consist.Cars);
                int upkeep = RailStockCatalog.ComputeTrainUpkeep(in consist);
                int refund = RailStockCatalog.ComputeTrainSellRefund(in consist);

                trainRow.TitleLabel.text = UiText.RailConsistRowTitle(consist.Locomotive, breakdown);
                trainRow.StatsLabel.text = UiText.RailConsistStats(lengthM, capacity, freight, upkeep);
                trainRow.SellButton.text = UiText.RailSellTrainButton(refund);
            }
        }

        private void SellRailTrainConsist(SavedId consistId)
        {
            if (_worldV2 == null) return;
            if (!_worldV2.City.Economy.TrySellTrainConsist(_worldV2.City.Transit, consistId, out int refund)) return;
            _audio?.PlayBulldoze();
            XCityHaptics.Bulldoze();
            ShowToast(UiText.RailTrainSold(refund), ChipKind.Good, UiIcon.Info);
            RefreshTransitManagerPage(force: true);
            RefreshTopBarV2();
            RefreshHUD();
        }

        private void CycleTransitRouteColor(TransitRouteRow row)
        {
            if (_worldV2 == null) return;
            int nextColor = (row.ColorIndex + 1) % TransitPaletteCount;
            if (!_worldV2.City.Transit.TrySetRouteColor(row.RouteId.Value, nextColor)) return;
            _audio?.PlayBuild();
            RefreshTransitManagerPage(force: true);
        }

        private void ToggleTransitRouteLoop(TransitRouteRow row)
        {
            if (_worldV2 == null) return;
            if (!_worldV2.City.Transit.TrySetRouteLoop(row.RouteId.Value, !row.IsLoop)) return;
            _audio?.PlayBuild();
            RefreshTransitManagerPage(force: true);
        }

        private void AdjustTransitRouteFare(TransitRouteRow row, int delta)
        {
            if (_worldV2 == null) return;
            int next = Mathf.Clamp(row.TicketPrice + delta, 0, TransitSystemV2.MaxTicketPrice);
            if (next == row.TicketPrice) return;
            if (!_worldV2.City.Transit.TrySetRouteTicketPrice(row.RouteId.Value, next)) return;
            _audio?.PlayBuild();
            RefreshTransitManagerPage(force: true);
        }

        private void AdjustTransitRouteVehicles(TransitRouteRow row, int delta)
        {
            if (_worldV2 == null) return;
            int next = Mathf.Clamp(row.TargetVehicles + delta, 0, TransitSystemV2.MaxTargetVehicles);
            if (next == row.TargetVehicles) return;
            if (!_worldV2.City.Transit.TrySetRouteVehicles(row.RouteId.Value, next)) return;
            _audio?.PlayBuild();
            RefreshTransitManagerPage(force: true);
        }

        private void FocusTransitRoute(TransitRouteRow row)
        {
            if (_worldV2 == null) return;
            if (!_worldV2.City.Transit.TryGetRoute(row.RouteId.Value, out var route)) return;
            if (route.Stops == null || route.Stops.Length == 0) return;
            if (!RouteStopPointV2(route.Stops[0], out var pos)) return;
            if (BudgetOpen) _budgetScreen.Hide();
            _camDistance = InfoFocusDistance;
            FocusCamera(pos);
        }

        private void DeleteTransitRoute(TransitRouteRow row)
        {
            if (_worldV2 == null) return;
            string name = row.NameLabel.text;
            if (!_worldV2.RemoveRoute(row.RouteId)) return;
            _audio?.PlayBulldoze();
            XCityHaptics.Bulldoze();
            ShowToast(UiText.TransitRouteDeleted(name), ChipKind.Neutral, UiIcon.Info);
            RefreshTransitManagerPage(force: true);
            RefreshHUD();
        }
    }
}
