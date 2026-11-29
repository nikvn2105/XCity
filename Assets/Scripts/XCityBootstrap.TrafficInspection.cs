using System;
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
        private RectTransform _trafficContent;
        private ScrollRect _infoScroll;
        private Text _trafficDirectionText, _trafficFilterText, _trafficTotals, _trafficRouteLabel;
        private Button _trafficDirectionButton;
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
            int road = CitySimulation.CellIndex(cell.x, cell.y);
            if (_trafficRoad != road)
            {
                _trafficRoad = road;
                _trafficHeading = -1;
                ClearTrafficRoute();
                _city.InspectTrafficRoad(road);
            }
            _inspectedCell = null;
            ClearFollow();
            return true;
        }

        private void ClearTrafficRoad()
        {
            if (_trafficRoad < 0) return;
            _trafficRoad = -1;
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
                    _infoBody.gameObject.SetActive(true);
                    _infoScroll.content = _infoBody.rectTransform;
                }
                return false;
            }

            if (_trafficContent == null) SetupTrafficInspector();
            if (!_trafficContent.gameObject.activeSelf)
            {
                _trafficContent.gameObject.SetActive(true);
                _infoBody.gameObject.SetActive(false);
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
            return true;
        }

        private void SetupTrafficInspector()
        {
            _trafficContent = BuildRect(_infoViewport, "TrafficInspector", new Vector2(0, 1), Vector2.one,
                Vector2.zero, Vector2.zero);
            _trafficContent.pivot = new Vector2(0.5f, 1f);
            var layout = _trafficContent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 5f;
            _trafficContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _trafficDirectionButton = AddTrafficButton("TrafficDirection", ChangeTrafficDirection, out _trafficDirectionText);
            _trafficTotals = AddTrafficText();
            AddTrafficButton("TrafficFilter", () =>
            {
                _trafficTrucks = !_trafficTrucks;
                ClearTrafficRoute();
                RefreshTrafficRows();
            }, out _trafficFilterText);
            for (int i = 0; i < _trafficPairButtons.Length; i++)
            {
                int row = i;
                var button = AddTrafficButton("TrafficPair", () => SelectTrafficPair(row), out _trafficPairTexts[i]);
                // District names and coordinates may need more than two lines on a phone.
                button.GetComponent<LayoutElement>().minHeight = UiTheme.MinTouch * 1.5f;
                _trafficPairButtons[i] = button;
            }
            _trafficRouteLabel = AddTrafficText();
            _trafficContent.gameObject.SetActive(false);
        }

        private Text AddTrafficText()
        {
            var text = BuildLabel(_trafficContent, "", UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, TextAnchor.UpperLeft);
            text.resizeTextForBestFit = false;
            text.color = UiTheme.TextSoft;
            return text;
        }

        private Button AddTrafficButton(string name, Action action, out Text text)
        {
            var button = BuildButton(_trafficContent, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiTheme.Round(button.image, 10f, outline: false);
            button.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
            text = BuildLabel(button.transform, "", UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                new Vector2(8, 3), new Vector2(-8, -3), TextAnchor.MiddleLeft);
            text.supportRichText = false;
            button.onClick.AddListener(() => action());
            return button;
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

        private LineRenderer CreateTrafficLine(string name, Color color, float width)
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
                _trafficOutline = CreateTrafficLine("TrafficRoad", UiTheme.Warning, 0.2f);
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

        private void DrawTrafficRoute(int[] path)
        {
            if (_shownTrafficRoute == path) return;
            if (_trafficRoute == null)
                _trafficRoute = CreateTrafficLine("TrafficRoute", UiTheme.MapTeal, 0.45f);
            _trafficRoute.positionCount = path.Length;
            for (int i = 0; i < path.Length; i++)
                _trafficRoute.SetPosition(i, RoutePoint(path[i]));
            _trafficRoute.enabled = true;
            _shownTrafficRoute = path;
        }
    }
}
