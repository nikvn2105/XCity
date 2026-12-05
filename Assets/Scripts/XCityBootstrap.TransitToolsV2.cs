using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using XCity.V2;

namespace XCity
{
    // V2 public transport tools: pick stops or stations, review the price, then create the route.
    public partial class XCityBootstrap
    {
        private readonly List<SavedId> _routeStopsV2 = new List<SavedId>();
        private TransitModeV2 _routeModeV2;
        private GameObject _routeReviewV2;
        private Button _routeConfirmV2;
        private Text _routeQuoteV2;

        private bool TransitRouteToolV2 => _activeTool is BuildTool.BusRoute or BuildTool.MetroRoute or BuildTool.FerryRoute or
            BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute;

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
            TransitModeV2.RailFreight => model is BuildingModel.RailStation or BuildingModel.CargoPort,
            TransitModeV2.RailPassenger => model == BuildingModel.RailStation,
            _ => false
        };

        private void TapRouteStopV2(Vec2 point)
        {
            var mode = ModeOfTool(_activeTool);
            if (mode != _routeModeV2) _routeStopsV2.Clear();
            _routeModeV2 = mode;
            var city = _worldV2.City;
            SavedId id;
            if (mode == TransitModeV2.Bus)
            {
                if (!_worldV2.FindRoad(point, out var edge) || edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp or RoadKind.Pedestrian)
                {
                    ShowToast(UiText.RouteNeedsStop(mode), UiTheme.Warning, UiIcon.Info);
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
                        ShowToast(UiText.RoadFailure(RoadBuildFailure.InsufficientFunds), UiTheme.Warning, UiIcon.Info);
                        return;
                    }
                    id = city.Transit.FindOrAddStop(edge.Id, distance, side, out _);
                }
            }
            else
            {
                if (!_worldV2.FindBuilding(point, out var building) || !ServesMode(building.Model, mode))
                {
                    ShowToast(UiText.RouteNeedsStop(mode), UiTheme.Warning, UiIcon.Info);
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

        private void ShowRouteReviewV2()
        {
            if (_routeReviewV2 == null)
            {
                (_routeReviewV2, _routeConfirmV2) = CreateUiActionArea(_safeAreaRoot, UiText.CreateRoute, ConfirmRouteV2, CancelRouteV2);
                var rect = (RectTransform)_routeReviewV2.transform;
                rect.offsetMax += Vector2.up * 30f;
                _routeQuoteV2 = BuildLabel(rect, "", UiTheme.SmallSize, Vector2.up, Vector2.one, new Vector2(8, -28), new Vector2(-8, -4));
            }
            var transit = _worldV2.City.Transit;
            int cost = TransitSystemV2.RouteCost(_routeModeV2, _routeStopsV2.Count);
            bool navigable = _routeStopsV2.Count >= 2 && FerryRouteNavigableV2();
            bool ok = navigable && transit.CanCreateRoute(_routeModeV2, _routeStopsV2);
            _routeReviewV2.SetActive(true);
            _routeReviewV2.transform.SetAsLastSibling();
            _routeConfirmV2.interactable = ok && cost <= _worldV2.City.Economy.AvailableFunds;
            _routeQuoteV2.text = _routeStopsV2.Count < 2 ? UiText.RouteNeedsStop(_routeModeV2) :
                !navigable ? UiText.FerryNeedsWaterConnection :
                UiText.RouteQuote(_routeStopsV2.Count, cost, TransitSystemV2.MonthlyCost(_routeModeV2, _routeStopsV2.Count));
            var line = GuideV2();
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
            if (_routeStopsV2.Count >= 2 && !FerryRouteNavigableV2())
            {
                ShowToast(UiText.FerryNeedsWaterConnection, UiTheme.Warning, UiIcon.Info);
                return;
            }
            string name = UiText.RouteName(_routeModeV2, city.Transit.CountRoutes(_routeModeV2) + 1);
            if (!city.Economy.TryBuildTransitRoute(city.Transit, _routeModeV2, _routeStopsV2, name, out var undo, out var redo))
            {
                ShowToast(city.Economy.AvailableFunds < TransitSystemV2.RouteCost(_routeModeV2, _routeStopsV2.Count)
                    ? UiText.RoadFailure(RoadBuildFailure.InsufficientFunds) : UiText.RouteNeedsStop(_routeModeV2),
                    UiTheme.Warning, UiIcon.Info);
                return;
            }
            _worldV2.RememberChange(undo, redo);
            if (_routeModeV2 == TransitModeV2.Bus && !_worldV2.TransitOperations.DepotHasRoom())
                ShowToast(UiText.RouteWithoutDepot(name), UiTheme.Warning, UiIcon.Info, lines: 2);
            else ShowToast(UiText.RouteCreated(name), UiTheme.Positive, UiIcon.Info);
            CancelRouteV2();
        }

        private void CancelRouteV2()
        {
            _routeStopsV2.Clear();
            if (_routeReviewV2 != null) _routeReviewV2.SetActive(false);
            if (_guideV2 != null) _guideV2.positionCount = 0;
        }

        private void TapYardV2(Vec2 point)
        {
            bool port = _activeTool == BuildTool.PortYard;
            var city = _worldV2.City;
            if (!_worldV2.FindBuilding(point, out var owner) ||
                owner.Model != (port ? BuildingModel.CargoPort : BuildingModel.RailStation))
            {
                ShowToast(port ? UiText.PortYardTapV2 : UiText.RailYardTapV2, UiTheme.Warning, UiIcon.Info);
                return;
            }
            ExtendYardV2(owner);
        }

        private void ExtendYardV2(BuildingEntity owner)
        {
            var city = _worldV2.City;
            bool port = owner.Model == BuildingModel.CargoPort;
            if (!port && owner.Model != BuildingModel.RailStation) return;
            int cost = port ? TransitSystemV2.PortYardCost : TransitSystemV2.RailYardCost;
            if (city.Transit.YardCount(owner.Id) >= TransitSystemV2.MaxYardsPerOwner)
            {
                ShowToast(UiText.YardFull, UiTheme.Warning, UiIcon.Info);
                return;
            }
            if (!city.Economy.TrySpend(cost))
            {
                ShowToast(UiText.RoadFailure(RoadBuildFailure.InsufficientFunds), UiTheme.Warning, UiIcon.Info);
                return;
            }
            city.Transit.AddYard(owner.Id);
            ShowToast(UiText.YardAdded(city.Transit.YardCount(owner.Id)), UiTheme.Positive, UiIcon.Info);
        }
    }
}
