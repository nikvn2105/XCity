using XCity.V2;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {

        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone, V2.EntityId SignalNode) _pinnedV2;
        private (V2.EntityId Building, V2.EntityId Road, V2.EntityId Zone, V2.EntityId SignalNode) SelectedTargetV2
        {
            get => (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2, _inspectSignalNodeV2);
            set => (_inspectBuildingV2, _inspectRoadV2, _inspectZoneV2, _inspectSignalNodeV2) = value;
        }
        private Button _pinControlV2, _demolishControlV2, _diagnosisControlV2, _lessOutputV2, _moreOutputV2, _moduleV2;
        private V2.EntityId _inspectDistrictV2, _inspectSignalNodeV2;
        private Button _roadControlV2, _signalControlV2;
        private SavedId _inspectBusStopV2;
        private Button _showRoutesV2, _yardControlV2;
        private GameObject _demolitionPickerV2;
        private CityOverlayMode _diagnosisOverlayV2;
        private static readonly Color32 DemolitionOutlineV2 = new Color32(245, 66, 55, 255);

        private void SetupEntityControlsV2(RectTransform content)
        {
            _diagnosisControlV2 = CreateUiSecondaryButton(content, "", () =>
            {
                if (_worldV2 == null || _diagnosisOverlayV2 == CityOverlayMode.None) return;
                _pinnedV2 = SelectedTargetV2;
                ApplyMapOverlay(_diagnosisOverlayV2);
                FocusEntityV2();
                RefreshInspectorV2();
            });
            _lessOutputV2 = CreateUiSecondaryButton(content, "", () => AdjustOutputV2(-UtilityCatalog.OutputStep));
            _moreOutputV2 = CreateUiSecondaryButton(content, "", () => AdjustOutputV2(UtilityCatalog.OutputStep));
            _moduleV2 = CreateUiSecondaryButton(content, "", () =>
            {
                if (_worldV2.City.Buildings.InstallUtilityModule(_inspectBuildingV2)) _cityDirty = true;
                RefreshInspectorV2();
            });
            CreateUiSecondaryButton(content, UiText.FocusInspectedCell, FocusEntityV2);
            _roadControlV2 = CreateUiSecondaryButton(content, UiText.RoadEdit, () =>
            {
                if (_worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var road)) OpenRoadEditV2(road);
            });
            _signalControlV2 = CreateUiSecondaryButton(content, UiText.TrafficLight, () => ReviewSignalNodeV2(_inspectSignalNodeV2));
            _yardControlV2 = CreateUiSecondaryButton(content, UiText.CampusSlots, () =>
            {
                if (_worldV2.City.Buildings.TryGet(_inspectBuildingV2, out var owner)) OpenCampusSlotsV2(owner);
            });
            _showRoutesV2 = CreateUiSecondaryButton(content, UiText.TransitRoutesAtStop, ShowInspectedRoutesV2);
            _demolishControlV2 = CreateUiSecondaryButton(content, UiText.Bulldoze, RemoveInspectedV2);
            _pinControlV2 = DistrictButton(_infoPanel, UiText.InspectorPin, TogglePinV2);
            Place((RectTransform)_pinControlV2.transform, Vector2.zero, Vector2.right,
                new Vector2(12,10), new Vector2(-12,10 + UiTheme.MinTouch));
        }

        private void TogglePinV2()
        {
            if (_pinnedV2 == default) _pinnedV2 = SelectedTargetV2;
            else if (_pinnedV2 != SelectedTargetV2 || _worldV2.Overlay != CityOverlayMode.None)
            {
                SelectedTargetV2 = _pinnedV2;
                ApplyMapOverlay(CityOverlayMode.None);
                FocusEntityV2();
            }
            else _pinnedV2 = default;
            RefreshInspectorV2();
        }

        private void FocusEntityV2()
        {
            var city = _worldV2.City;
            Vector3 position;
            if (city.Buildings.TryGet(_inspectBuildingV2, out var b)) position = V2.RoadRibbonRenderer.Vector(b.Position);
            else if (city.Roads.TryGetEdge(_inspectRoadV2, out var e)) position = V2.RoadRibbonRenderer.Vector(e.Curve.Evaluate(.5f));
            else if (city.Zones.TryGetSlot(_inspectZoneV2, out var z))
            {
                var p = z.Footprint.Center;
                position = new Vector3(p.X, city.Terrain.SampleHeight(p.X,p.Z), p.Z);
            }
            else return;
            _camDistance = InfoFocusDistance;
            FocusCamera(position);
        }

        private void RemoveInspectedV2()
        {
            var city = _worldV2.City;
            if (city.Districts.TryGetSnapshot(_inspectDistrictV2, out var district))
            {
                _districtPointsV2.Clear();
                _districtPointsV2.AddRange(district.Vertices);
                UpdateDistrictGuideV2();
                ReviewGuideV2(DemolitionOutlineV2);
                ReviewDemolitionV2(district.Name, () => _worldV2.RemoveDistrict(district.Id));
            }
            else if (city.Buildings.TryGet(_inspectBuildingV2, out var building)) ReviewBuildingRemovalV2(building);
            else if (city.Transit.TryGetStop(_inspectBusStopV2, out var stop)) ReviewStopRemovalV2(stop);
            else if (city.Roads.TryGetEdge(_inspectRoadV2, out var road)) ReviewRoadRemovalV2(road);
        }

        private void PickDemolitionV2(Vec2 point)
        {
            var city = _worldV2.City;
            var items = new System.Collections.Generic.List<(int Priority, float Distance, string Label, Action Select)>(4);
            var hits = new System.Collections.Generic.List<V2.EntityId>();
            if (_worldV2.FindBuilding(point, out var building))
                items.Add((0, 0, BuildingRemovalName(building), () => ReviewBuildingRemovalV2(building)));
            foreach (var stop in city.Transit.Stops)
            {
                if (!BusStopPositionV2(stop, out var position)) continue;
                float distance = Vec2.DistanceSq(point, CityWorldV2.Flat(position));
                if (distance <= 16) items.Add((1, distance, UiText.DemolitionTarget(UiText.BusStop, stop.Id.Value),
                    () => ReviewStopRemovalV2(stop)));
            }
            const float railRadius = 2.4f;
            city.Rails.QueryRails(new Bounds2D(point.X - railRadius, point.Z - railRadius, point.X + railRadius, point.Z + railRadius), hits);
            foreach (var id in hits)
            {
                if (!city.Rails.TryGetEdge(id, out var rail)) continue;
                rail.Curve.ClosestPoint(point, out _, out float distance);
                if (distance > railRadius * railRadius) continue;
                items.Add((2, distance, UiText.DemolitionTarget(UiText.BuildRail, rail.Id), () =>
                {
                    ShowRemovalCurveV2(rail.Curve);
                    ReviewDemolitionV2(UiText.BuildRail, () => _worldV2.RemoveRail(rail.Id));
                }));
            }
            city.Roads.QueryEdgesInRadius(point, 10, hits);
            foreach (var id in hits)
            {
                if (!city.Roads.TryGetEdge(id, out var road) || road.Elevation == RoadElevationMode.Tunnel) continue;
                road.Curve.ClosestPoint(point, out _, out float distance);
                float width = RoadProfile.Get(road.Kind).HalfWidth;
                if (distance <= width * width)
                    items.Add((3, distance, UiText.DemolitionTarget(UiText.RoadKind(road.Kind), road.Id), () => ReviewRoadRemovalV2(road)));
            }
            int existingTargets = items.Count;
            var utilities = city.Economy.Utilities;
            for (int i = 0; i < utilities.LineCount; i++)
            {
                var line = utilities.LineAt(i);
                float distance = line.DistanceSquared(point);
                if (distance <= 16)
                    items.Add((3, distance, UiText.UtilityLineTarget(line), () => ReviewUtilityLineRemovalV2(line)));
            }
            if (items.Count == 0) return;
            items.Sort(static (a, b) => a.Priority != b.Priority ? a.Priority.CompareTo(b.Priority) : a.Distance.CompareTo(b.Distance));
            if (items.Count == 1 || (_quickBuildV2 && items.Count == existingTargets)) items[0].Select();
            else
            {
                var panel = OpenDemolitionPickerV2(UiText.DemolitionChooseTarget);
                var entries = CreateDistrictList(panel, out _);
                foreach (var option in items)
                    AddMenuButton(entries, option.Label, UiIcon.Delete, () =>
                    {
                        CloseDemolitionPickerV2();
                        option.Select();
                    }, UiTheme.Button);
            }
        }

        private bool FindBusStopV2(Vec2 point, out SavedBusStop picked)
        {
            picked = default;
            float best = 16;
            foreach (var stop in _worldV2.City.Transit.Stops)
            {
                if (!BusStopPositionV2(stop, out var position)) continue;
                float distance = Vec2.DistanceSq(point, CityWorldV2.Flat(position));
                if (distance > best) continue;
                best = distance;
                picked = stop;
            }
            return picked.Id.Value.IsValid;
        }

        private bool BusStopPositionV2(SavedBusStop stop, out Vec3 position)
        {
            position = default;
            if (!_worldV2.City.Roads.TryGetEdge(stop.EdgeId.Value, out var road)) return false;
            road.Curve.SampleAtDistance(stop.Distance, out var along, out var tangent);
            var normal = CityWorldV2.Flat(tangent).Normalized.PerpRight;
            var offset = normal * (RoadProfile.Get(road.Kind).HalfWidth * stop.Side);
            position = along + new Vec3(offset.X, .35f, offset.Z);
            return true;
        }

        private void ReviewStopRemovalV2(SavedBusStop stop)
        {
            if (BusStopPositionV2(stop, out var position))
            {
                var line = ReviewGuideV2(DemolitionOutlineV2);
                line.loop = true;
                line.positionCount = 4;
                var p = RoadRibbonRenderer.Vector(position);
                line.SetPosition(0, p + new Vector3(-2, 0, -2));
                line.SetPosition(1, p + new Vector3(2, 0, -2));
                line.SetPosition(2, p + new Vector3(2, 0, 2));
                line.SetPosition(3, p + new Vector3(-2, 0, 2));
            }
            ReviewDemolitionV2(UiText.BusStop, () => _worldV2.RemoveBusStop(stop.Id));
        }

        private bool InspectedRouteV2(SavedTransitRoute route)
        {
            var target = route.Mode == (int)TransitModeV2.Bus ? _inspectBusStopV2.Value : _inspectBuildingV2;
            if (!target.IsValid || route.Stops == null) return false;
            foreach (var stop in route.Stops) if (stop.Value == target) return true;
            return false;
        }

        private void ShowInspectedRoutesV2()
        {
            var panel = OpenDemolitionPickerV2(UiText.TransitRoutesAtStop);
            var entries = CreateDistrictList(panel, out _);
            foreach (var route in _worldV2.City.Transit.Routes)
            {
                if (!InspectedRouteV2(route)) continue;
                string name = string.IsNullOrEmpty(route.Name) ? UiText.RouteName((TransitModeV2)route.Mode, 1) : route.Name;
                AddMenuButton(entries, name, UiIcon.Road, () => ShowRouteInfoV2(route, name), UiTheme.Button);
            }
        }

        private void ShowRouteInfoV2(SavedTransitRoute route, string name)
        {
            var panel = OpenDemolitionPickerV2(name);
            AddMenuLabel(panel, UiText.TransitRouteRemovalInfo(route.Stops?.Length ?? 0), UiTheme.BodySize, 70, UiTheme.TextSoft);
            AddMenuButton(panel, UiText.Bulldoze, UiIcon.Delete, () =>
            {
                CloseDemolitionPickerV2();
                ReviewDemolitionV2(name, () => _worldV2.RemoveRoute(route.Id), forceConfirm: true);
            }, UiTheme.Danger);
        }

        private Transform OpenDemolitionPickerV2(string title)
        {
            CloseDemolitionPickerV2();
            _demolitionPickerV2 = CreatePanel(_safeAreaRoot, "RemovalOptions", Vector2.zero, Vector2.zero,
                new Vector2(8, 62), new Vector2(322, Mathf.Min(290, _safeAreaRoot.rect.height * .6f)), UiTheme.PanelSolid);
            var panel = _demolitionPickerV2.transform;
            AddMenuColumn(panel, UiTheme.SpaceMedium, UiTheme.SpaceMedium);
            AddMenuLabel(panel, title, UiTheme.SmallSize, 28, UiTheme.Text);
            AddMenuButton(panel, UiText.Cancel, UiIcon.Info, CloseDemolitionPickerV2, UiTheme.Button);
            return panel;
        }

        private void CloseDemolitionPickerV2()
        {
            if (_demolitionPickerV2 == null) return;
            _demolitionPickerV2.SetActive(false);
            Destroy(_demolitionPickerV2);
            _demolitionPickerV2 = null;
        }

        private static string BuildingRemovalName(in BuildingEntity building) =>
            building.ExtensionKind != BuildingExtensionKind.None ? UiText.CampusKind(building.ExtensionKind) : building.Type == CellType.FarmField ? UiText.FarmField : BuildingCatalog.Get(building.Model).Name;

        private void ReviewBuildingRemovalV2(in BuildingEntity building)
        {
            var line = ReviewGuideV2(DemolitionOutlineV2);
            line.loop = true;
            Span<Vec2> corners = stackalloc Vec2[4];
            building.Footprint.GetCorners(corners);
            ReadOnlySpan<Vec2> outline = building.CustomPolygon == null ? corners : building.CustomPolygon;
            line.positionCount = outline.Length;
            for (int i = 0; i < outline.Length; i++)
            {
                var p = outline[i];
                line.SetPosition(i, new Vector3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z) + .45f, p.Z));
            }
            var id = building.Id;
            string name = BuildingRemovalName(building);
            int count = _worldV2.City.Buildings.CountExtensions(id);
            ReviewDemolitionV2(count == 0 ? name : UiText.CampusRemove(name, count), () => _worldV2.RemoveBuilding(id), forceConfirm: count > 0);
        }

        private void ReviewRoadRemovalV2(in RoadEdge edge)
        {
            if (RoadBuilderV2.IsMapGateEdge(_worldV2.City.Roads, edge.Id))
            {
                ShowToast(UiText.MapGateProtected, UiTheme.Warning, UiIcon.Info);
                return;
            }
            ShowRemovalCurveV2(edge.Curve);
            var id = edge.Id;
            ReviewDemolitionV2(UiText.RoadKind(edge.Kind), () => TryBulldozeRoadV2(id));
        }

        private void ShowRemovalCurveV2(in CubicBezier3D curve)
        {
            var line = ReviewGuideV2(DemolitionOutlineV2);
            line.loop = false;
            line.positionCount = 24;
            for (int i = 0; i < line.positionCount; i++)
                line.SetPosition(i, RoadRibbonRenderer.Vector(curve.Evaluate(i / (float)(line.positionCount - 1))) + Vector3.up * .45f);
        }

        private void ReviewDemolitionV2(string name, Func<bool> remove, int refund = 0, bool forceConfirm = false)
        {
            _gestureToolV2 = _activeTool;
            if (_quickBuildV2 && !forceConfirm) { Confirm(); return; }
            ShowSiteReviewV2(UiText.DemolitionReview(name, refund), true, Confirm, UiText.Bulldoze);

            void Confirm()
            {
                if (!remove()) { ShowToast(UiText.InvalidDemolition, UiTheme.Warning, UiIcon.Info); return; }
                _cityDirty = true;
                CloseInfoView();
                CancelWorldGestureV2();
                RefreshTopBarV2();
            }
        }

        private void AdjustOutputV2(int change)
        {
            var buildings = _worldV2.City.Buildings;
            if (buildings.TryGet(_inspectBuildingV2, out var b) && buildings.SetUtilityOutput(b.Id,
                UtilityCatalog.Output(V2.UtilitiesV2.Facts(b)) + change)) _cityDirty = true;
            RefreshInspectorV2();
        }

        private void RefreshEntityControlsV2(V2.BuildingEntity b)
        {
            bool hasBuilding = b.Id.IsValid;
            var facts = V2.UtilitiesV2.Facts(b);
            var kind = UtilityCatalog.Kind(facts);
            bool utility = hasBuilding && !b.ParentBuildingId.IsValid && (kind != UtilityKind.None || CampusCatalog.TryGet(b.Model, out _));
            _lessOutputV2.gameObject.SetActive(utility);
            _moreOutputV2.gameObject.SetActive(utility);
            if (utility)
            {
                int output = UtilityCatalog.Output(facts);
                UiButtonCaption(_lessOutputV2).text = UiText.UtilityOutputChange(output, false);
                UiButtonCaption(_moreOutputV2).text = UiText.UtilityOutputChange(output, true);
                _lessOutputV2.interactable = output > UtilityCatalog.MinOutput;
                _moreOutputV2.interactable = output < UtilityCatalog.MaxOutput;
            }
            int price = UtilityCatalog.ModuleCost(b.Model);
            _moduleV2.gameObject.SetActive(false);
            if (utility && price != 0)
            {
                UiButtonCaption(_moduleV2).text = b.HasUtilityModule ? UiText.UtilityModuleInstalled : UiText.UtilityModulePurchase(b.Model, price);
                _moduleV2.interactable = !b.HasUtilityModule && _worldV2.City.Economy.AvailableFunds >= price;
            }
            _demolishControlV2.gameObject.SetActive(hasBuilding || _inspectRoadV2.IsValid ||
                _inspectDistrictV2.IsValid || _inspectBusStopV2.Value.IsValid);
            _roadControlV2.gameObject.SetActive(_inspectRoadV2.IsValid);
            _signalControlV2.gameObject.SetActive(_inspectRoadV2.IsValid &&
                _worldV2.City.Economy.QuoteTrafficLight(_inspectSignalNodeV2, out _));
            _yardControlV2.gameObject.SetActive(hasBuilding && !b.ParentBuildingId.IsValid && CampusCatalog.TryLayout(b, out _));
            bool hasRoute = false;
            if (hasBuilding || _inspectBusStopV2.Value.IsValid)
                foreach (var route in _worldV2.City.Transit.Routes)
                    if (InspectedRouteV2(route)) { hasRoute = true; break; }
            _showRoutesV2.gameObject.SetActive(hasRoute);
            UiButtonCaption(_pinControlV2).text = _pinnedV2 == default ? UiText.InspectorPin :
                _pinnedV2 != SelectedTargetV2 || _worldV2.Overlay != CityOverlayMode.None ? UiText.InspectorBack : UiText.InspectorUnpin;
            string diagnosis = "";
            _diagnosisOverlayV2 = CityOverlayMode.None;
            int hour = _worldV2.City.Economy.Hour;
            int water = UtilityCatalog.WaterDemandM3h(facts, hour);
            if (hasBuilding && V2.BuildingManagerV2.NeedsRoad(b.Model) && !b.ParentBuildingId.IsValid && b.NetworkId == 0)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingRoad, CityOverlayMode.Traffic);
            else if (hasBuilding && UtilityCatalog.PowerDemandKw(facts, hour) > 0 && !b.Powered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingPower, CityOverlayMode.Power);
            else if (hasBuilding && b.DirtyWater)
                (diagnosis, _diagnosisOverlayV2) = (UiText.UtilityDiagnosis(UtilityIssue.PollutedWater), CityOverlayMode.Water);
            else if (hasBuilding && water > 0 && !b.Watered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingWater, CityOverlayMode.Water);
            else if (hasBuilding && UtilityCatalog.SewageDemandM3h(facts, water) > 0 && !b.Sewered)
                (diagnosis, _diagnosisOverlayV2) = (UiText.InspectionMissingSewage, CityOverlayMode.Water);
            else if (_worldV2.City.Roads.TryGetEdge(_inspectRoadV2, out var road) && road.TrafficLoad >= 1)
                (diagnosis, _diagnosisOverlayV2) = (UiText.StatsMetrics[3], CityOverlayMode.Traffic);
            _diagnosisControlV2.gameObject.SetActive(diagnosis.Length != 0);
            if (diagnosis.Length != 0) UiButtonCaption(_diagnosisControlV2).text = diagnosis;
        }
    }
}
