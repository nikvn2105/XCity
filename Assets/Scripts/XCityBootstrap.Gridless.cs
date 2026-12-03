using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private int BuildUnlockPopulation => _worldV2?.City.Economy.Population ?? _city.PeakPopulation;
        private Transform _legacyWorldRoot;
        private CityWorldV2 _worldV2;
        private readonly RoadSnapEngine _snapV2 = new RoadSnapEngine();
        private readonly List<Vec2> _districtPointsV2 = new List<Vec2>();
        private Vec3? _startV2, _endV2;
        private RoadSnapResult _startSnapV2;
        private Vec2? _anchorTangentV2;
        private BuildTool _gestureToolV2;
        private RoadBuildPlan _roadPlanV2;
        private float _liftV2, _bendV2;
        private bool _fillStripV2;
        private GameObject _reviewV2;
        private Button _confirmV2;
        private Text _quoteV2;
        private Material _ghostMaterialV2;
        private RoadRibbonRenderer _ghostV2;
        private Transform _ghostRootV2;
        private CitySnapshotStoreV2 _storeV2;

        private CitySnapshotStoreV2 StoreV2(int slot) => new CitySnapshotStoreV2(
            Path.Combine(Application.persistentDataPath, $"slot-{slot}.v2.json"), JsonUtility.ToJson, JsonUtility.FromJson);

        private bool HasCitySlot(int slot) => StoreV2(slot).Exists || _save.HasSave(slot);
        private CitySaveSummary CitySlotSummary(int slot) => StoreV2(slot).ReadSummary() ?? _save.ReadSummary(slot);

        private bool TryEnterV2(RestoredCityV2 city, int slot, string name, bool saveFirst)
        {
            var store = StoreV2(slot);
            if (saveFirst && !WriteV2(store, city, name)) return false;
            CancelGesture();
            _worldV2?.Dispose();
            _worldV2 = new CityWorldV2(city, transform, _vertexColorMat, _waterMat);
            _legacyWorldRoot.gameObject.SetActive(false);
            _storeV2 = store;
            _activeSaveSlot = slot;
            _activeCityName = name;
            _simSpeed = Mathf.Clamp(city.Clock.Speed, 0, 3);
            _nextAutosave = Time.unscaledTime + 15;
            PlayerPrefs.SetInt(LastSaveSlotKey, slot);
            PlayerPrefs.Save();
            if (_mainMenu != null) HideMainMenu();
            _activeTool = BuildTool.Pan;
            Vec2 center = city.Terrain.StartPosition;
            if (center.LengthSq == 0) center = new Vec2(595, 500);
            FocusCamera(new Vector3(center.X, city.Terrain.SampleHeight(center.X, center.Z), center.Z));
            RefreshHUD();
            return true;
        }

        private static bool WriteV2(CitySnapshotStoreV2 store, RestoredCityV2 city, string name)
        {
            try { store.Write(city, name); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            { Debug.LogWarning(ex.Message); return false; }
        }

        private void UpdateWorldV2()
        {
            if (_gestureToolV2 != _activeTool) CancelWorldGestureV2();
            if (Input.GetKeyDown(KeyCode.PageUp)) AdjustV2Elevation(2);
            if (Input.GetKeyDown(KeyCode.PageDown)) AdjustV2Elevation(-2);
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.Z)) _worldV2.UndoTerrain();
            _worldV2.Step(Mathf.Min(Time.deltaTime, .1f) * _simSpeed);
            RefreshBudgetPanel();
            HandleInput();
            UpdateCameraInertia();
            RefreshTopBarV2();
            UpdateToasts();
            UpdateFpsCounter();
            if (Time.unscaledTime >= _nextAutosave) SaveCity();
        }

        private void DrawWorldV2()
        {
            _worldV2.Draw(_cam, _camTarget, UsingDeepZoning && !MainMenuOpen);
            _ghostV2?.Refresh(_cam, int.MaxValue);
            SyncWeatherAndClock();
            if (_audio?.Enabled == true)
            {
                float hour = (float)(GameClock.ClockMinutes(GameClock.CycleAt(_worldV2.City.Economy.TickCount,
                    _worldV2.TickRemainder)) / 60);
                _audio.Update(Time.deltaTime, _worldV2.SampleAudio(_camTarget), hour, _cam.transform.position.y - _camTarget.y,
                    0, false, 0);
            }
        }

        private void RefreshTopBarV2()
        {
            if (_moneyText == null) return;
            var economy = _worldV2.City.Economy;
            _moneyText.text = $"<b>${economy.Money:N0}</b>\n{economy.Budget.Net:+#,##0;-#,##0;0}{UiText.PerTick}";
            _peopleText.text = $"<b>{economy.Population:N0}</b>\n{economy.Happiness}%";
            SetHudWarning(_powerWarning, economy.Utilities.UnpoweredZones > 0);
            SetHudWarning(_waterWarning, economy.Utilities.UnwateredZones > 0);
            SetHudWarning(_trafficWarning, false);
            for (int i = 0; i < SpeedSteps.Length; i++)
                _speedButtons[i].color = Mathf.Approximately(_simSpeed, SpeedSteps[i]) ? UiTheme.Selected : Color.clear;
            RefreshClock();
        }

        private bool GroundV2(Vector2 position, out Vec3 point) => _worldV2.PickGround(_cam.ScreenPointToRay(position), out point);
        private bool RoadToolV2 => _activeTool is BuildTool.Road or BuildTool.Bridge or BuildTool.Overpass or BuildTool.AvenueOverpass;
        private bool PanToolV2 => _buildViewOnly || _activeTool == BuildTool.Pan;

        private void BeginWorldGestureV2(Vector2 position)
        {
            if (IsPointerOverUI(position)) return;
            CancelWorldGestureV2();
            _gestureToolV2 = _activeTool;
            StopCameraInertia();
            CloseBuildPicker();
            _isDragging = true;
            _gestureStart = _lastPointerPos = position;
            _panMoved = false;
            if (!GroundV2(position, out var point) || PanToolV2) return;
            _startV2 = point;
            if (RoadToolV2)
            {
                _snapV2.Reset();
                _startSnapV2 = _snapV2.Snap(_worldV2.City.Roads, CityWorldV2.Flat(point));
                _startV2 = ResolveSnapV2(_startSnapV2);
                var roads = _worldV2.City.Roads;
                if (roads.TryGetEdge(_startSnapV2.TargetEdge, out var edge))
                    _anchorTangentV2 = CityWorldV2.Flat(edge.Curve.Tangent(_startSnapV2.EdgeT));
                else if (_startSnapV2.TargetNode.IsValid)
                {
                    var connected = new List<V2.EntityId>();
                    roads.GetConnectedEdges(_startSnapV2.TargetNode, connected);
                    if (connected.Count > 0 && roads.TryGetEdge(connected[0], out edge))
                        _anchorTangentV2 = CityWorldV2.Flat(edge.Curve.Tangent(edge.StartNode == _startSnapV2.TargetNode ? 0 : 1));
                }
                _snapV2.Reset();
            }
            else if (_activeTool == BuildTool.District) _districtPointsV2.Add(CityWorldV2.Flat(point));
        }

        private Vec3 ResolveSnapV2(RoadSnapResult snap)
        {
            var p = snap.Position;
            return snap.Kind is RoadSnapKind.Node or RoadSnapKind.Edge ? p :
                new Vec3(p.X, _worldV2.City.Terrain.SampleHeight(p.X, p.Z), p.Z);
        }

        private void ContinueWorldGestureV2(Vector2 position)
        {
            if (!_isDragging || IsPointerOverUI(position)) return;
            if (PanToolV2)
            {
                PanMapGesture(position);
                _lastPointerPos = position;
                return;
            }
            if (!_startV2.HasValue || !GroundV2(position, out var p)) return;
            if (RoadToolV2)
            {
                _endV2 = p;
                RequoteRoadV2();
            }
            else if (UsingDeepZoning && (position - _lastPointerPos).sqrMagnitude >= 16)
                PaintZoneV2(CityWorldV2.Flat(p));
            else if (_activeTool == BuildTool.District &&
                (_districtPointsV2.Count == 0 || (_districtPointsV2[_districtPointsV2.Count - 1] - CityWorldV2.Flat(p)).Length >= 4))
                _districtPointsV2.Add(CityWorldV2.Flat(p));
            _lastPointerPos = position;
        }

        private void EndWorldGestureV2(Vector2 position)
        {
            if (!_isDragging) return;
            _isDragging = false;
            if (IsPointerOverUI(position) || !GroundV2(position, out var p)) { CancelWorldGestureV2(); return; }
            var point = CityWorldV2.Flat(p);
            var city = _worldV2.City;
            if (PanToolV2)
            {
                if (!_panMoved) InspectV2(point);
            }
            else if (RoadToolV2 && _startV2.HasValue)
            {
                _endV2 = p;
                RequoteRoadV2();
                ShowRoadReviewV2();
                return;
            }
            else if (UsingDeepZoning) PaintZoneV2(point);
            else if (_activeTool == BuildTool.District)
            {
                if (!city.Districts.CreateDistrict("Quận " + (city.Districts.Version + 1), 2, _districtPointsV2.ToArray()).IsValid)
                    ShowToast("Cần một ranh giới kín có ít nhất ba điểm.", UiTheme.Warning, UiIcon.Info);
            }
            else if (IsTerraformAction(_activeTool))
                _worldV2.Terraform(point, TerrainBrushRadius * 4, _activeTool, _startV2?.Y ?? p.Y);
            else if (_activeTool == BuildTool.Bulldoze)
            {
                if (_worldV2.FindBuilding(point, out var building)) city.Buildings.RemoveBuilding(building.Id);
                else if (_worldV2.FindRoad(point, out var edge))
                {
                    city.Roads.RemoveEdge(edge.Id);
                    city.Zones.SyncWithRoadNetwork();
                }
            }
            else if (_activeTool == BuildTool.TrafficLight || _activeTool == BuildTool.RoadEdit)
            {
                var snap = _snapV2.Snap(city.Roads, point);
                if (city.Roads.TryGetNode(snap.TargetNode, out var node))
                { node.HasTrafficLight = !node.HasTrafficLight; city.Roads.UpdateNode(node); }
            }
            else if (_activeBuildingModel != BuildingModel.Default &&
                !city.Buildings.TryPlaceManual(_activeBuildingModel, point, 0, 1, out _))
                ShowToast("Vị trí không đủ điều kiện xây dựng.", UiTheme.Warning, UiIcon.Info);
            CancelWorldGestureV2();
        }

        private void InspectV2(Vec2 point)
        {
            if (_worldV2.FindBuilding(point, out var b))
                ShowToast($"{BuildingCatalog.Get(b.Model).Name} · #{b.Id} · {b.ResidentCount:N0} dân", UiTheme.Active, UiIcon.Info);
            else if (_worldV2.FindRoad(point, out var edge))
                ShowToast($"{edge.Kind} · #{edge.Id} · {edge.Length:N1} m", UiTheme.Active, UiIcon.Info);
            else if (_worldV2.FindZone(point, out var zone))
                ShowToast($"{zone.Category} · #{zone.Id}", UiTheme.Active, UiIcon.Info);
        }

        private void PaintZoneV2(Vec2 p)
        {
            var zones = _worldV2.City.Zones;
            zones.SyncWithRoadNetwork();
            var category = _activeTool == BuildTool.Residential ? ZoneCategory.Residential :
                _activeTool == BuildTool.Commercial ? ZoneCategory.Commercial : ZoneCategory.Industrial;
            var density = (ZoneDensity)(FrontageZoneDensity ?? Density.Low);
            if (_fillStripV2 && _worldV2.FindZone(p, out var slot)) zones.FillEdgeSide(slot.EdgeId, slot.Side, category, density);
            else zones.AssignZoneInBrush(p, ZoneBrushDepth * 4, category, density);
        }

        private void AdjustV2Elevation(float delta)
        {
            _liftV2 = Mathf.Clamp(_liftV2 + delta, -30, 30);
            if (_endV2.HasValue) { RequoteRoadV2(); ShowRoadReviewV2(); }
        }

        private void RequoteRoadV2()
        {
            if (!_startV2.HasValue || !_endV2.HasValue) return;
            var city = _worldV2.City;
            var start = _startV2.Value;
            var end = _snapV2.Snap(city.Roads, CityWorldV2.Flat(_endV2.Value), start, _anchorTangentV2);
            Vec3 target = ResolveSnapV2(end);
            var displacement = target - start;
            if (displacement.Length < 1)
            {
                _roadPlanV2 = null;
                ClearRoadGhostV2();
                return;
            }
            var right = new Vec3(displacement.Z, 0, -displacement.X).Normalized * _bendV2 * displacement.Length;
            var kind = _activeRoadType switch
            {
                RoadType.Avenue => RoadKind.Avenue, RoadType.OneWay => RoadKind.OneWay, RoadType.Boulevard => RoadKind.Boulevard,
                RoadType.Pedestrian => RoadKind.Pedestrian, RoadType.Highway => RoadKind.Highway, _ => RoadKind.Street
            };
            float lift = _liftV2 == 0 && _activeTool != BuildTool.Road ? 6 : _liftV2;
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(start, start + displacement / 3 + right, target - displacement / 3 + right, target),
                ElevationOffset = lift, Kind = kind, Budget = city.Economy.Money,
                StartNode = lift == 0 ? _startSnapV2.TargetNode : default,
                EndNode = lift == 0 ? end.TargetNode : default,
                StartSplitEdge = lift == 0 ? _startSnapV2.TargetEdge : default,
                EndSplitEdge = lift == 0 ? end.TargetEdge : default,
                IsBlocked = (p, _) => _worldV2.FindBuilding(CityWorldV2.Flat(p), out var lot) &&
                    p.Y >= lot.Position.Y - 1 && p.Y < lot.Position.Y + lot.Height + 1
            };
            RoadBuilderV2.QuoteRoad(city.Roads, city.Terrain, request, out _roadPlanV2);
            _lastSnapKindV2 = end.Kind;
            DrawRoadGhostV2(kind, lift);
        }

        private RoadSnapKind _lastSnapKindV2;

        private void DrawRoadGhostV2(RoadKind kind, float lift)
        {
            ClearRoadGhostV2();
            if (_roadPlanV2?.IsValid != true) return;
            var city = _worldV2.City;
            var ghost = new RoadNetworkV2(city.Roads.WorldSize);
            var nodes = new Dictionary<(float, float, float), EntityId>();
            EntityId Node(Vec3 v)
            {
                var key = (v.X, v.Y, v.Z);
                if (!nodes.TryGetValue(key, out var id)) nodes.Add(key, id = ghost.AddNode(v));
                return id;
            }
            foreach (var curve in _roadPlanV2.NewEdges)
                ghost.AddEdge(Node(curve.P0), Node(curve.P3), curve, kind, _roadPlanV2.Elevation);
            _ghostRootV2 = new GameObject("V2 road quote").transform;
            _ghostRootV2.SetParent(transform, false);
            _ghostRootV2.localPosition = Vector3.up * .07f;
            _ghostMaterialV2 ??= new Material(_vertexColorMat) { color = new Color(.62f, .84f, 1) };
            _ghostV2 = new RoadRibbonRenderer(_ghostRootV2, ghost, city.Terrain, _ghostMaterialV2, _ghostMaterialV2,
                _waterMat, _waterMat, roadsOnly: true) { UndergroundOverlay = lift < 0 };
        }

        private void ShowRoadReviewV2()
        {
            if (_reviewV2 == null)
            {
                (_reviewV2, _confirmV2) = CreateUiActionArea(_safeAreaRoot, "Xây đường", ConfirmRoadV2, CancelWorldGestureV2);
                var row = _reviewV2.transform.Find("Actions");
                CreateUiSecondaryButton(row, "−2 m", () => AdjustV2Elevation(-2));
                CreateUiSecondaryButton(row, "+2 m", () => AdjustV2Elevation(2));
                CreateUiSecondaryButton(row, "Cong", () =>
                {
                    _bendV2 = _bendV2 == 0 ? .16f : _bendV2 > 0 ? -.16f : 0;
                    RequoteRoadV2();
                    ShowRoadReviewV2();
                });
                var rect = (RectTransform)_reviewV2.transform;
                rect.offsetMax += Vector2.up * 30f;
                _quoteV2 = BuildLabel(rect, "", UiTheme.SmallSize, Vector2.up, Vector2.one, new Vector2(8, -28), new Vector2(-8, -4));
            }
            _reviewV2.SetActive(true);
            _reviewV2.transform.SetAsLastSibling();
            _confirmV2.interactable = _roadPlanV2?.IsValid == true;
            _quoteV2.text = _roadPlanV2 == null ? "Kéo để chọn chiều dài." :
                _roadPlanV2.IsValid ? $"${_roadPlanV2.EstimatedCost:N0} · {_liftV2:+0;-0;0} m · {_lastSnapKindV2}" : _roadPlanV2.Failure.ToString();
        }

        private void ConfirmRoadV2()
        {
            if (_roadPlanV2?.IsValid != true) return;
            if (_worldV2.City.Economy.TryBuildRoad(_roadPlanV2))
            {
                _worldV2.City.Zones.SyncWithRoadNetwork();
                CancelWorldGestureV2();
            }
            else
            {
                RequoteRoadV2();
                ShowRoadReviewV2();
            }
        }

        private void ClearRoadGhostV2()
        {
            _ghostV2?.Dispose();
            _ghostV2 = null;
            if (_ghostRootV2 != null) { _ghostRootV2.gameObject.SetActive(false); Destroy(_ghostRootV2.gameObject); }
            _ghostRootV2 = null;
        }

        private void CancelWorldGestureV2()
        {
            _startV2 = _endV2 = null;
            _anchorTangentV2 = null;
            _roadPlanV2 = null;
            _districtPointsV2.Clear();
            _snapV2.Reset();
            if (_reviewV2 != null) _reviewV2.SetActive(false);
            ClearRoadGhostV2();
        }
    }
}
