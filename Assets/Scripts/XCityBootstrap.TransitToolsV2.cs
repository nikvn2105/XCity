using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    // V2 public transport tools: pick stops or stations, review the price, then create the route.
    public partial class XCityBootstrap
    {
        private readonly List<SavedId> _routeStopsV2 = new List<SavedId>();
        private readonly List<EntityId> _railPickedStationsV2 = new List<EntityId>();
        private readonly List<SavedId> _railResolvedStopsV2 = new List<SavedId>();
        private readonly List<Vec3> _railPreviewPointsV2 = new List<Vec3>();
        private TransitModeV2 _routeModeV2;
        private ToolReview _routeReviewV2;
        private Button _routeUndoBtnV2;

        private bool TransitRouteToolV2 => _activeTool is BuildTool.BusRoute or BuildTool.MetroRoute or BuildTool.FerryRoute or
            BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute;

        private static bool IsRailRouteMode(TransitModeV2 mode) =>
            mode is TransitModeV2.RailPassenger or TransitModeV2.RailFreight;

        private static bool IsTrackRouteMode(TransitModeV2 mode) =>
            mode is TransitModeV2.RailPassenger or TransitModeV2.RailFreight or TransitModeV2.Metro;

        private static TransitModeV2 ModeOfTool(BuildTool tool) => tool switch
        {
            BuildTool.MetroRoute => TransitModeV2.Metro,
            BuildTool.FerryRoute => TransitModeV2.Ferry,
            BuildTool.RailPassengerRoute => TransitModeV2.RailPassenger,
            BuildTool.RailFreightRoute => TransitModeV2.RailFreight,
            _ => TransitModeV2.Bus
        };

        private static bool ServesMode(BuildingModel model, TransitModeV2 mode) => mode switch
        {
            TransitModeV2.Metro => model == BuildingModel.MetroStation,
            TransitModeV2.Ferry => model is BuildingModel.FerryTerminal or BuildingModel.Harbor or BuildingModel.Marina,
            TransitModeV2.RailFreight => BuildingRules.IsRailStation(model) || model == BuildingModel.CargoPort,
            TransitModeV2.RailPassenger => BuildingRules.IsRailStation(model),
            _ => false
        };

        private void TapRouteStopV2(Ray ray)
        {
            var mode = ModeOfTool(_activeTool);
            if (mode != _routeModeV2) _routeStopsV2.Clear();
            _routeModeV2 = mode;
            var city = _worldV2.City;
            SavedId id;
            if (TransitSystemV2.IsRoadTransit(mode))
            {
                if (!_worldV2.FindRoad(ray, out var edge, out var point) || edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp or RoadKind.Pedestrian ||
                    (mode == TransitModeV2.Tram && !edge.HasTramTrack))
                {
                    ShowToast(UiText.RouteNeedsStop(mode), ChipKind.Warning, UiIcon.Info);
                    return;
                }
                float along = edge.Curve.ClosestPoint(point, out float t, out _);
                var on = edge.Curve.Evaluate(t);
                var tangent = edge.Curve.Tangent(t);
                sbyte side = tangent.Z * (point.X - on.X) - tangent.X * (point.Z - on.Z) >= 0 ? (sbyte)1 : (sbyte)-1;
                float distance = Mathf.Clamp(along, 0, edge.Length);
                if (!city.Transit.TryFindNearbyStop(edge.Id, distance, side, out id))
                {
                    if (!city.Economy.TrySpend(TransitSystemV2.StopCost))
                    {
                        ShowToast(UiText.RoadFailure(RoadBuildFailure.InsufficientFunds), ChipKind.Warning, UiIcon.Info);
                        return;
                    }
                    id = city.Transit.FindOrAddStop(edge.Id, distance, side, out _);
                }
            }
            else
            {
                if (!_worldV2.FindBuilding(ray, out var building) || !ServesMode(building.Model, mode))
                {
                    ShowToast(UiText.RouteNeedsStop(mode), ChipKind.Warning, UiIcon.Info);
                    return;
                }
                id = new SavedId(building.Id);
            }
            for (int i = 0; i < _routeStopsV2.Count; i++)
                if (_routeStopsV2[i].Index == id.Index && _routeStopsV2[i].Generation == id.Generation) { ShowRouteReviewV2(); return; }
            if (_routeStopsV2.Count < TransitSystemV2.MaxStopsPerRoute) _routeStopsV2.Add(id);
            ShowRouteReviewV2();
        }

        private bool RouteStopPointV2(SavedId id, out Vector3 position)
        {
            var city = _worldV2.City;
            position = default;
            if (city.Transit.TryGetStop(id, out var stop))
            {
                if (!city.Roads.TryGetEdge(stop.EdgeId.Value, out var edge)) return false;
                edge.Curve.SampleAtDistance(stop.Distance, out var p, out _);
                position = new Vector3(p.X, p.Y + .4f, p.Z);
                return true;
            }
            if (!city.Buildings.TryGet(id.Value, out var b)) return false;
            position = new Vector3(b.Position.X, b.Position.Y + b.Height + .4f, b.Position.Z);
            return true;
        }

        private readonly List<HarborDockV2> _ferryBerthsV2 = new List<HarborDockV2>();

        private bool FerryRouteNavigableV2() => _routeModeV2 != TransitModeV2.Ferry ||
            HarborDockV2.TryPlanFerry(_worldV2.City.Buildings, _routeStopsV2, _ferryBerthsV2);

        private void EnsureRouteReviewV2()
        {
            if (_routeReviewV2 != null) return;
            _routeReviewV2 = new ToolReview(_hud, UiText.CreateRoute, ConfirmRouteV2, CancelRouteV2);
            _routeUndoBtnV2 = _routeReviewV2.AddAction(UiText.UndoLastStop, UndoLastRouteStopV2);
        }

        private void PopulateRailPickedStationsV2()
        {
            _railPickedStationsV2.Clear();
            for (int i = 0; i < _routeStopsV2.Count; i++)
                _railPickedStationsV2.Add(_routeStopsV2[i].Value);
        }

        private void UndoLastRouteStopV2()
        {
            if (_routeStopsV2.Count == 0)
            {
                CancelRouteV2();
                return;
            }
            _routeStopsV2.RemoveAt(_routeStopsV2.Count - 1);
            if (_routeStopsV2.Count == 0)
            {
                CancelRouteV2();
                return;
            }
            ShowRouteReviewV2();
        }

        private void ShowRouteReviewV2()
        {
            EnsureRouteReviewV2();
            var transit = _worldV2.City.Transit;
            bool isTrack = IsTrackRouteMode(_routeModeV2);
            SetShown(_routeUndoBtnV2, isTrack && _routeStopsV2.Count > 0);

            if (isTrack)
            {
                PopulateRailPickedStationsV2();
                if (_railPickedStationsV2.Count < 2)
                {
                    _routeReviewV2.Show(UiText.RouteNeedsStop(_routeModeV2), false);
                    if (_guideV2 != null) _guideV2.positionCount = 0;
                    return;
                }

                bool planned = _worldV2.City.TryBuildRailRouteWithIntermediates(
                    _railPickedStationsV2, _routeModeV2, _railResolvedStopsV2, _railPreviewPointsV2, out var issue);
                int stopCount = planned ? _railResolvedStopsV2.Count : _routeStopsV2.Count;
                int cost = TransitSystemV2.RouteCost(_routeModeV2, stopCount);
                bool canCreate = planned && transit.CanCreateRoute(_routeModeV2, _railResolvedStopsV2);
                bool ok = canCreate && cost <= _worldV2.City.Economy.AvailableFunds;
                string quote = !planned ? UiText.RailRouteIssue(issue) :
                    !canCreate ? UiText.RouteNeedsStop(_routeModeV2) :
                    UiText.RouteQuote(stopCount, cost, TransitSystemV2.MonthlyCost(_routeModeV2, stopCount));
                _routeReviewV2.Show(quote, ok);

                Color guideColor = !canCreate ? new Color(1f, .32f, .32f) :
                    _routeModeV2 == TransitModeV2.Metro ? new Color(.18f, .86f, 1f) : MapPresentationColors.Residential;
                var railLine = ReviewGuideV2(guideColor);
                railLine.loop = false;
                if (_railPreviewPointsV2.Count >= 2)
                {
                    var terrain = _worldV2.City.Terrain;
                    bool isMetro = _routeModeV2 == TransitModeV2.Metro;
                    railLine.positionCount = _railPreviewPointsV2.Count;
                    for (int i = 0; i < _railPreviewPointsV2.Count; i++)
                    {
                        var p = _railPreviewPointsV2[i];
                        float y = isMetro ? terrain.SampleHeight(p.X, p.Z) + .55f : p.Y + .4f;
                        railLine.SetPosition(i, new Vector3(p.X, y, p.Z));
                    }
                }
                else
                {
                    railLine.positionCount = 0;
                    for (int i = 0; i < _routeStopsV2.Count; i++)
                    {
                        if (!RouteStopPointV2(_routeStopsV2[i], out var p)) continue;
                        railLine.positionCount++;
                        railLine.SetPosition(railLine.positionCount - 1, p);
                    }
                }
                return;
            }

            int nonRailCost = TransitSystemV2.RouteCost(_routeModeV2, _routeStopsV2.Count);
            bool navigable = _routeStopsV2.Count >= 2 && FerryRouteNavigableV2();
            bool nonRailOk = navigable && transit.CanCreateRoute(_routeModeV2, _routeStopsV2);
            string nonRailQuote = _routeStopsV2.Count < 2 ? UiText.RouteNeedsStop(_routeModeV2) :
                !navigable ? UiText.FerryNeedsWaterConnection :
                UiText.RouteQuote(_routeStopsV2.Count, nonRailCost, TransitSystemV2.MonthlyCost(_routeModeV2, _routeStopsV2.Count));
            _routeReviewV2.Show(nonRailQuote, nonRailOk && nonRailCost <= _worldV2.City.Economy.AvailableFunds);
            var line = GuideV2();
            line.sharedMaterial = _roadMat;
            line.startColor = line.endColor = Color.white;
            line.loop = false;
            line.positionCount = 0;
            for (int i = 0; i < _routeStopsV2.Count; i++)
            {
                if (!RouteStopPointV2(_routeStopsV2[i], out var p)) continue;
                line.positionCount++;
                line.SetPosition(line.positionCount - 1, p);
            }
        }

        private void ConfirmRouteV2()
        {
            var city = _worldV2.City;
            IReadOnlyList<SavedId> stopsToCreate = _routeStopsV2;
            if (IsTrackRouteMode(_routeModeV2))
            {
                PopulateRailPickedStationsV2();
                if (!city.TryBuildRailRouteWithIntermediates(
                    _railPickedStationsV2, _routeModeV2, _railResolvedStopsV2, _railPreviewPointsV2, out var issue))
                {
                    ShowToast(UiText.RailRouteIssue(issue), ChipKind.Warning, UiIcon.Info);
                    return;
                }
                stopsToCreate = _railResolvedStopsV2;
            }
            else if (_routeStopsV2.Count >= 2 && !FerryRouteNavigableV2())
            {
                ShowToast(UiText.FerryNeedsWaterConnection, ChipKind.Warning, UiIcon.Info);
                return;
            }

            string name = UiText.RouteName(_routeModeV2, city.Transit.CountRoutes(_routeModeV2) + 1);
            if (!city.Economy.TryBuildTransitRoute(city.Transit, _routeModeV2, stopsToCreate, name, out var undo, out var redo))
            {
                ShowToast(city.Economy.AvailableFunds < TransitSystemV2.RouteCost(_routeModeV2, stopsToCreate.Count)
                    ? UiText.RoadFailure(RoadBuildFailure.InsufficientFunds) : UiText.RouteNeedsStop(_routeModeV2),
                    ChipKind.Warning, UiIcon.Info);
                return;
            }
            _worldV2.RememberChange(undo, redo);
            XCityHaptics.Build();
            var status = _routeModeV2 == TransitModeV2.Bus
                ? _worldV2.TransitOperations.DepotStatus(city.Transit.Routes[city.Transit.Routes.Count - 1])
                : BusDepotStatus.Assigned;
            if (status == BusDepotStatus.Assigned) ShowToast(UiText.RouteCreated(name), ChipKind.Good, UiIcon.Info);
            else ShowToast(UiText.RouteDepotNotice(status), ChipKind.Warning, UiIcon.Info);
            CancelRouteV2();
        }

        private void CancelRouteV2()
        {
            _routeStopsV2.Clear();
            _railPickedStationsV2.Clear();
            _railResolvedStopsV2.Clear();
            _railPreviewPointsV2.Clear();
            _routeReviewV2?.Hide();
            if (_guideV2 != null) _guideV2.positionCount = 0;
        }
    }
}
