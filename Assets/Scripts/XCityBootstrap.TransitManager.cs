using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using Button = UnityEngine.UIElements.Button;

namespace XCity
{
    // Transit Manager tab inside the Budget/Management modal: manage route colors, vehicle counts, focus and removal.
    public partial class XCityBootstrap
    {
        private const int TransitPaletteCount = 16;

        private sealed class TransitRouteRow
        {
            public VisualElement Root;
            public Button ColorButton;
            public Label NameLabel;
            public Label MetaLabel;
            public Button LessButton;
            public Label VehiclesLabel;
            public Button MoreButton;
            public Button FocusButton;
            public Button DeleteButton;
            public SavedId RouteId;
            public int ColorIndex;
            public int TargetVehicles;
        }

        private readonly List<TransitRouteRow> _transitRows = new List<TransitRouteRow>();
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

            row.ColorButton = XUi.Styled(new Button(() => CycleTransitRouteColor(row)), "x-transit-row__color");
            row.ColorButton.tooltip = UiText.TransitChangeColor;
            row.Root.Add(row.ColorButton);

            var info = PanelKit.Box("x-transit-row__info");
            row.NameLabel = XUi.Text("", XUi.Body);
            row.NameLabel.AddToClassList("x-transit-row__name");
            row.NameLabel.AddToClassList("x-ellipsis");
            row.MetaLabel = XUi.Text("", XUi.Secondary);
            row.MetaLabel.AddToClassList("x-transit-row__meta");
            row.MetaLabel.AddToClassList("x-ellipsis");
            info.Add(row.NameLabel);
            info.Add(row.MetaLabel);
            row.Root.Add(info);

            var vehicles = PanelKit.Box("x-transit-row__vehicles");
            row.LessButton = XUi.IconButton(UiIcon.Remove, () => AdjustTransitRouteVehicles(row, -1));
            row.LessButton.AddToClassList("x-stepper");
            row.VehiclesLabel = XUi.Text("", XUi.Number);
            row.VehiclesLabel.AddToClassList("x-transit-row__veh-val");
            row.MoreButton = XUi.IconButton(UiIcon.Add, () => AdjustTransitRouteVehicles(row, 1));
            row.MoreButton.AddToClassList("x-stepper");
            vehicles.Add(row.LessButton);
            vehicles.Add(row.VehiclesLabel);
            vehicles.Add(row.MoreButton);
            row.Root.Add(vehicles);

            var actions = PanelKit.Box("x-transit-row__actions");
            row.FocusButton = XUi.Button(UiText.TransitFocusRoute, () => FocusTransitRoute(row), ButtonKind.Secondary);
            row.FocusButton.AddToClassList("x-transit-row__action");
            row.DeleteButton = XUi.Button(UiText.TransitDeleteRoute, () => DeleteTransitRoute(row), ButtonKind.Danger);
            row.DeleteButton.AddToClassList("x-transit-row__action");
            actions.Add(row.FocusButton);
            actions.Add(row.DeleteButton);
            row.Root.Add(actions);

            _transitList.Add(row.Root);
            return row;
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
                int colorIndex = ((route.ColorIndex % TransitPaletteCount) + TransitPaletteCount) % TransitPaletteCount;
                int stops = route.Stops != null ? route.Stops.Length : 0;
                int routeWaiting = ops.RouteWaitingRiders(route.Id.Value);
                int routeOnboard = ops.RouteOnboardRiders(route.Id.Value);

                row.RouteId = route.Id;
                row.ColorIndex = colorIndex;
                row.TargetVehicles = route.TargetVehicles;
                row.ColorButton.style.backgroundColor = (Color)DistrictPalette.DistrictColor(colorIndex);
                row.NameLabel.text = string.IsNullOrEmpty(route.Name) ? UiText.RouteName(mode, i + 1) : route.Name;
                row.MetaLabel.text = UiText.TransitRouteSummary(mode, stops, route.LastRidership, route.LastRevenue, routeWaiting, routeOnboard);
                row.VehiclesLabel.text = UiText.TransitVehiclesCount(route.TargetVehicles);
                row.LessButton.SetEnabled(route.TargetVehicles > 0);
                row.MoreButton.SetEnabled(route.TargetVehicles < TransitSystemV2.MaxTargetVehicles);
                row.FocusButton.SetEnabled(stops > 0);
            }
        }

        private void CycleTransitRouteColor(TransitRouteRow row)
        {
            if (_worldV2 == null) return;
            int nextColor = (row.ColorIndex + 1) % TransitPaletteCount;
            if (!_worldV2.City.Transit.TrySetRouteColor(row.RouteId.Value, nextColor)) return;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshTransitManagerPage(force: true);
        }

        private void AdjustTransitRouteVehicles(TransitRouteRow row, int delta)
        {
            if (_worldV2 == null) return;
            int next = Mathf.Clamp(row.TargetVehicles + delta, 0, TransitSystemV2.MaxTargetVehicles);
            if (next == row.TargetVehicles) return;
            if (!_worldV2.City.Transit.TrySetRouteVehicles(row.RouteId.Value, next)) return;
            _cityDirty = true;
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
            _cityDirty = true;
            _audio?.PlayBulldoze();
            XCityHaptics.Bulldoze();
            ShowToast(UiText.TransitRouteDeleted(name), ChipKind.Neutral, UiIcon.Info);
            RefreshTransitManagerPage(force: true);
            RefreshHUD();
        }
    }
}
