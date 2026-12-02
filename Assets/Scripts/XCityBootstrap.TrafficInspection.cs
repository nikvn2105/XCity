using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int _trafficRoad = -1;
        private int _trafficHeading = -1;
        private bool _trafficTrucks;
        private (int Origin, int Destination)? _trafficPair;
        private TrafficFlowPair[] _trafficRows = Array.Empty<TrafficFlowPair>();
        private TrafficFlowSnapshot _shownTraffic;
        private TrafficInspectionStatus _shownTrafficStatus;
        private int _trafficViewRoad = -1, _trafficRoadVersion = -1, _trafficDistrictVersion = -1;
        private int _trafficGradeVersion = -1, _trafficGradeRoad = -1;
        private int[] _shownTrafficRoute;
        private LineRenderer _trafficOutline, _trafficRoute;
        private Text _trafficPinText, _trafficComparison;
        private Button _trafficPinButton;
        private (int Heading, long Tick, double Load, double TruckShare)? _trafficPinned;
        private RectTransform _trafficContent;
        private ScrollRect _infoScroll;
        private RectTransform _trafficVisualHeader, _trafficTripsGroup;
        private Text _trafficDirectionText, _trafficFilterText, _trafficTotals, _trafficRouteLabel, _trafficSignalText;
        private Button _trafficDirectionButton, _trafficSignalButton;
        private readonly Button[] _trafficPairButtons = new Button[3];
        private readonly Text[] _trafficPairTexts = new Text[3];

        private bool TrySelectTrafficRoad(Vector2 pointer)
        {
            if (_overlays.Mode != CityOverlayMode.Traffic) return false;
            if (!TryGetCell(pointer, out var cell, includeBridgeDeck: true) || _city.GetCell(cell.x, cell.y).Type != CellType.Road)
            {
                ClearTrafficRoad();
                return false;
            }
            SelectTrafficRoad(cell, _pickedOverpassUpper);
            ClearFollow();
            return true;
        }

        private void SelectTrafficRoad(Vector2Int cell, bool upper)
        {
            int road = CitySimulation.CellIndex(cell.x, cell.y);
            if (_trafficRoad != road)
            {
                _trafficRoad = road;
                _trafficHeading = -1;
                _trafficPinned = null;
                ClearTrafficRoute();
                _city.InspectTrafficRoad(road);
            }
            _inspectedCell = null;
            _inspectedOverpassUpper = upper;
        }

        private void ClearTrafficRoad()
        {
            if (_trafficRoad < 0) return;
            _trafficRoad = -1;
            _trafficPinned = null;
            _trafficGradeRoad = -1;
            _trafficViewRoad = -1;
            _shownTraffic = null;
            _trafficRows = Array.Empty<TrafficFlowPair>();
            _city.InspectTrafficRoad(-1);
            ClearTrafficRoute();
            if (_trafficOutline != null) _trafficOutline.enabled = false;
        }

        private void ClearTrafficRoute()
        {
            _trafficPair = null;
            HideTrafficRoute();
        }

        private void HideTrafficRoute()
        {
            _shownTrafficRoute = null;
            if (_trafficRoute != null) _trafficRoute.enabled = false;
        }

        private bool RefreshTrafficInspector(bool overlay)
        {
            if (!overlay || _trafficRoad >= 0 &&
                _city.GetCell(_trafficRoad / GridSize, _trafficRoad % GridSize).Type != CellType.Road)
                ClearTrafficRoad();

            bool show = _trafficRoad >= 0;
            if (!show)
            {
                if (_trafficContent != null && _trafficContent.gameObject.activeSelf)
                {
                    _trafficContent.gameObject.SetActive(false);
                    if (_infoModularContent != null)
                    {
                        _infoModularContent.gameObject.SetActive(true);
                        _infoScroll.content = _infoModularContent;
                    }
                    else
                    {
                        _infoBody.gameObject.SetActive(true);
                        _infoScroll.content = _infoBody.rectTransform;
                    }
                    _infoModularSignature = null;
                }
                return false;
            }

            if (_trafficContent == null) SetupTrafficInspector();
            if (!_trafficContent.gameObject.activeSelf)
            {
                _trafficContent.gameObject.SetActive(true);
                _infoBody.gameObject.SetActive(false);
                if (_infoModularContent != null) _infoModularContent.gameObject.SetActive(false);
                _infoScroll.content = _trafficContent;
            }

            TrafficInspectionStatus status = _city.TrafficInspection(_trafficRoad, out var snapshot);
            bool gradeChanged = _trafficGradeVersion != _city.TerrainVersion || _trafficGradeRoad != _trafficRoad;
            if (gradeChanged)
            {
                DrawTrafficOutline();
                HideTrafficRoute();
            }
            if (!gradeChanged && _trafficViewRoad == _trafficRoad && _shownTraffic == snapshot &&
                _shownTrafficStatus == status && _trafficRoadVersion == _city.Roads.Version &&
                _trafficDistrictVersion == _city.DistrictVersion) return true;

            if (_trafficViewRoad != _trafficRoad)
            {
                _infoScroll.StopMovement();
                _trafficContent.anchoredPosition = Vector2.zero;
            }
            _trafficViewRoad = _trafficRoad;
            _shownTraffic = snapshot;
            _shownTrafficStatus = status;
            _trafficRoadVersion = _city.Roads.Version;
            _trafficDistrictVersion = _city.DistrictVersion;
            RefreshTrafficRows();
            int x = _trafficRoad / GridSize, z = _trafficRoad % GridSize;
            RefreshInspectorDiagnosis(true, x, z, _trafficRoad, _city.GetCell(x, z), default);
            return true;
        }

        private void SetupTrafficInspector()
        {
            _trafficContent = CreateInspectorContent("TrafficInspector");
            _trafficVisualHeader = CreateInspectorContent(_trafficContent, "TrafficVisualHeader");

            var controlsRow = CreateUiChipRow(_trafficContent, "TrafficControlsRow", UiTheme.MinTouch);
            _trafficDirectionButton = AddInspectorButton(controlsRow, "TrafficDirection", ChangeTrafficDirection, out _trafficDirectionText);
            AddInspectorButton(controlsRow, "TrafficFilter", () =>
            {
                _trafficTrucks = !_trafficTrucks;
                ClearTrafficRoute();
                RefreshTrafficRows();
            }, out _trafficFilterText);
            _trafficSignalButton = AddInspectorButton(_trafficContent, "TrafficSignalQuick", () =>
            {
                if (_trafficRoad < 0) return;
                ToggleTrafficLight(new Vector2Int(_trafficRoad / GridSize, _trafficRoad % GridSize));
                RefreshTrafficRows();
            }, out _trafficSignalText);
            _trafficTotals = AddInspectorText(_trafficContent);
            _trafficTripsGroup = CreateUiAccordion(_trafficContent, UiText.InspectorTrafficTrips, false, UiTheme.MapTeal,
                out RectTransform tripDetails, null);
            for (int i = 0; i < _trafficPairButtons.Length; i++)
            {
                int row = i;
                var button = AddInspectorButton(tripDetails, "TrafficPair", () => SelectTrafficPair(row), out _trafficPairTexts[i]);
                // District names and coordinates may need more than two lines on a phone.
                button.GetComponent<LayoutElement>().minHeight = UiTheme.MinTouch * 1.5f;
                _trafficPairButtons[i] = button;
            }
            _trafficRouteLabel = AddInspectorText(tripDetails);
            CreateUiAccordion(_trafficContent, UiText.InspectorTrafficComparison, false, UiTheme.RoadGray,
                out RectTransform comparison, null);
            _trafficPinButton = AddInspectorButton(comparison, "PinTraffic", ToggleTrafficPin, out _trafficPinText);
            _trafficComparison = AddInspectorText(comparison);
            _trafficContent.gameObject.SetActive(false);
        }

        private RoadConnections TrafficDirections => _shownTraffic?.Directions ?? _city.TrafficInspectionDirections(_trafficRoad);

        private void ChangeTrafficDirection()
        {
            _trafficHeading = NextTrafficHeading(TrafficDirections, _trafficHeading);
            ClearTrafficRoute();
            RefreshTrafficRows();
        }

        private static int NextTrafficHeading(RoadConnections directions, int current)
        {
            for (int step = 1; step <= 4; step++)
            {
                int heading = (current + step) % 4;
                if ((directions & (RoadConnections)(1 << heading)) != 0) return heading;
            }
            return -1;
        }

        private void RefreshTrafficRows()
        {
            RoadConnections directions = TrafficDirections;
            if (_trafficHeading < 0 || (directions & (RoadConnections)(1 << _trafficHeading)) == 0)
            {
                _trafficHeading = NextTrafficHeading(directions, -1);
                ClearTrafficRoute();
            }
            bool canSwitch = _trafficHeading >= 0 && NextTrafficHeading(directions, _trafficHeading) != _trafficHeading;
            _trafficDirectionButton.interactable = canSwitch;
            _trafficDirectionText.text = _trafficHeading < 0 ? UiText.TrafficDirectionUnavailable :
                UiText.TrafficDirection(_trafficHeading, canSwitch);
            _trafficFilterText.text = _trafficTrucks ? UiText.TrafficFilterTrucks : UiText.TrafficFilterCommuters;
            _trafficRows = Array.Empty<TrafficFlowPair>();
            if (_shownTrafficStatus == TrafficInspectionStatus.Updating)
                _trafficTotals.text = UiText.TrafficUpdating;
            else if (_shownTraffic == null || _trafficHeading < 0)
                _trafficTotals.text = UiText.TrafficUnavailable;
            else
            {
                TrafficDirectionFlow flow = _shownTraffic.Flow(_trafficHeading);
                _trafficRows = _trafficTrucks ? flow.Trucks : flow.Commuters;
                _trafficTotals.text = flow.TotalLoad == 0 ? UiText.TrafficNoTrips :
                    UiText.TrafficDirectionLoad(flow, _shownTraffic.UnitsPerCar, _trafficTrucks);
            }

            _trafficTripsGroup.gameObject.SetActive(_trafficRows.Length > 0);
            RefreshTrafficVisualHeader();
            RefreshTrafficComparison();
            TrafficFlowPair selected = null;
            for (int i = 0; i < _trafficPairButtons.Length; i++)
            {
                bool hasRow = i < _trafficRows.Length;
                _trafficPairButtons[i].gameObject.SetActive(hasRow);
                if (!hasRow) continue;
                var row = _trafficRows[i];
                bool active = _trafficPair == (row.Origin, row.Destination);
                _trafficPairButtons[i].image.color = active ? UiTheme.Active : UiTheme.Button;
                _trafficPairTexts[i].text = UiText.TrafficPair(TrafficEndpoint(row.Origin), TrafficEndpoint(row.Destination), row.Trips);
                if (active) selected = row;
            }

            _trafficRouteLabel.gameObject.SetActive(selected != null);
            if (selected != null)
            {
                _trafficRouteLabel.text = UiText.TrafficRouteMostUsed;
                DrawTrafficRoute(selected.Route);
            }
            else HideTrafficRoute();
        }

        private void ToggleTrafficPin()
        {
            if (_trafficPinned.HasValue) _trafficPinned = null;
            else if (_shownTraffic != null && _trafficHeading >= 0)
            {
                var flow = _shownTraffic.Flow(_trafficHeading);
                _trafficPinned = (_trafficHeading, _shownTraffic.Tick,
                    (double)flow.TotalLoad / _shownTraffic.UnitsPerCar, flow.TruckLoadShare);
            }
            RefreshTrafficComparison();
        }

        private void RefreshTrafficVisualHeader()
        {
            if (_trafficVisualHeader == null || _trafficRoad < 0) return;
            for (int i = _trafficVisualHeader.childCount - 1; i >= 0; i--)
            {
                GameObject child = _trafficVisualHeader.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            int rx = _trafficRoad / GridSize, rz = _trafficRoad % GridSize;
            if (!_city.TrafficResultsPending)
            {
                int load = _city.GetTrafficLoad(rx, rz);
                Color loadColor = load > CitySimulation.JammedRoadLoad ? UiTheme.Danger :
                    load >= CitySimulation.BusyRoadLoad ? UiTheme.Warning : UiTheme.Positive;
                CreateUiMetricBar(_trafficVisualHeader, UiText.Traffic, $"{load}%", load / 100f, loadColor);
            }

            if (_shownTraffic != null && _trafficHeading >= 0)
            {
                TrafficDirectionFlow flow = _shownTraffic.Flow(_trafficHeading);
                if (flow.TotalLoad > 0)
                {
                    CreateUiSegmentedBar(_trafficVisualHeader, UiText.InspectorTrafficMix,
                        $"{flow.TruckLoadShare:0.#}% tải",
                        new (float, Color)[]
                        {
                            (flow.CarLoad, UiTheme.Sky),
                            (flow.TruckLoad, UiTheme.Industrial),
                            (flow.BusLoad, UiTheme.Positive)
                        });
                }
            }

            SignalQuote sigQuote = _city.QuoteTrafficLight(rx, rz);
            bool canSignal = sigQuote != SignalQuote.NotJunction;
            _trafficSignalButton.gameObject.SetActive(canSignal);
            if (canSignal)
            {
                bool installed = sigQuote == SignalQuote.Remove;
                _trafficSignalText.text = installed ? UiText.InspectorSignalRemove : UiText.InspectorSignalInstall;
                _trafficSignalButton.interactable = installed || sigQuote == SignalQuote.Install;
                StyleUiButton(_trafficSignalButton, installed ? UiTheme.Active : UiTheme.Button);
            }
        }

        private void RefreshTrafficComparison()
        {
            bool ready = _shownTraffic != null && _trafficHeading >= 0;
            _trafficPinButton.interactable = ready || _trafficPinned.HasValue;
            _trafficPinText.text = _trafficPinned.HasValue ? UiText.TrafficUnpin : UiText.TrafficPin;
            _trafficComparison.gameObject.SetActive(ready);
            if (!ready) return;
            var flow = _shownTraffic.Flow(_trafficHeading);
            _trafficComparison.text = _trafficPinned is { } pinned && pinned.Heading == _trafficHeading
                ? UiText.TrafficComparison(pinned.Tick, pinned.Load, (double)flow.TotalLoad / _shownTraffic.UnitsPerCar,
                    pinned.TruckShare, flow.TruckLoadShare)
                : UiText.TrafficSampleTick(_shownTraffic.Tick);
        }

        private string TrafficEndpoint(int index)
        {
            int x = index / GridSize, z = index % GridSize;
            string district = _city.GetDistrict(_city.LotDistrictAt(x, z)).name;
            return UiText.TrafficEndpoint(district, x, z);
        }

        private void SelectTrafficPair(int row)
        {
            if ((uint)row >= _trafficRows.Length) return;
            var pair = _trafficRows[row];
            _trafficPair = _trafficPair == (pair.Origin, pair.Destination) ? null : (pair.Origin, pair.Destination);
            RefreshTrafficRows();
        }

        private LineRenderer CreateMapLine(string name, Color color, float width)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = BusPreviewMaterial();
            line.startColor = line.endColor = color;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        private void DrawTrafficOutline()
        {
            if (_trafficOutline == null)
            {
                _trafficOutline = CreateMapLine("TrafficRoad", UiTheme.Warning, 0.2f);
                _trafficOutline.loop = true;
                _trafficOutline.positionCount = 4;
            }
            int x = _trafficRoad / GridSize, z = _trafficRoad % GridSize;
            var tile = new Vector2Int(x, z);
            SetCorner(0, 0.08f, 0.08f);
            SetCorner(1, 0.92f, 0.08f);
            SetCorner(2, 0.92f, 0.92f);
            SetCorner(3, 0.08f, 0.92f);
            _trafficOutline.enabled = true;
            _trafficGradeRoad = _trafficRoad;
            _trafficGradeVersion = _city.TerrainVersion;

            void SetCorner(int i, float u, float v)
            {
                var position = new Vector3((x + u) * CellSize, 0.20f, (z + v) * CellSize);
                var tangent = Vector3.forward;
                CityChunkRenderer.ApplyRoadGrade(_city, tile, CellSize, ref position, ref tangent);
                _trafficOutline.SetPosition(i, position);
            }
        }

        private void DrawInspectorRoute(LineRenderer line, IReadOnlyList<int> path, MeshBuilder arrows = null)
        {
            line.positionCount = path.Count;
            arrows?.Clear();
            Vector3 previous = RoutePoint(path[0]);
            line.SetPosition(0, previous);
            for (int i = 1; i < path.Count; i++)
            {
                Vector3 point = RoutePoint(path[i]);
                line.SetPosition(i, point);
                if (arrows != null && i % 4 == 1)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, point - previous).normalized * .74f;
                    Vector3 tail = Vector3.Lerp(previous, point, .30f) + Vector3.up * .25f;
                    Vector3 tip = Vector3.Lerp(previous, point, .75f) + Vector3.up * .25f;
                    arrows.AddTriangle(tail - side, tip, tail + side, Vector3.up, UiTheme.Gold);
                }
                previous = point;
            }
            line.enabled = true;
        }

        private void DrawTrafficRoute(int[] path)
        {
            if (_shownTrafficRoute == path) return;
            if (_trafficRoute == null)
                _trafficRoute = CreateMapLine("TrafficRoute", UiTheme.MapTeal, 0.45f);
            DrawInspectorRoute(_trafficRoute, path);
            _shownTrafficRoute = path;
        }
    }
}
