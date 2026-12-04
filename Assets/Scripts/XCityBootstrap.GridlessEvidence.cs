#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureGridlessCity()
        {
            Application.runInBackground = true;
            var asset = Resources.Load<TextAsset>("XCityDemoCityV2");
            var snapshot = JsonUtility.FromJson<CitySnapshotV2>(asset.text);
            if (CitySnapshotV2.Restore(snapshot, out var city) != SnapshotLoadResult.Success || city.Economy.Population < 10000)
                throw new InvalidOperationException("Unity JsonUtility could not restore the V2 demo.");
            var canonical = JsonUtility.ToJson(CitySnapshotV2.Capture(city));
            if (CitySnapshotV2.Restore(JsonUtility.FromJson<CitySnapshotV2>(canonical), out var clone) != SnapshotLoadResult.Success ||
                canonical != JsonUtility.ToJson(CitySnapshotV2.Capture(clone)))
                throw new InvalidOperationException("Unity snapshot round trip changed the city.");
            TryEnterV2(city, 0, "V2 preview", false);
            _simSpeed = 0;
            _camTarget = new Vector3(515, 0, 550);
            _camDistance = 115;
            UpdateCameraTransform();
            yield return CaptureSize(1280, 590, "v2-phone");
            yield return CaptureSize(1120, 840, "v2-tablet");
            ToggleBudget();
            yield return CaptureSize(1120, 840, "v2-budget");
            ShowBudgetTab(policies: true);
            if (_policyIds.Count > 0)
            {
                var manager = city.Districts;
                manager.TryGetSummary(_selectedPolicyDistrict, out var districtBefore);
                _policyToggles[0].onClick.Invoke();
                if (!manager.TryGetSummary(_selectedPolicyDistrict, out var changed) ||
                    changed.PolicyFlags != (districtBefore.PolicyFlags ^ (uint)Policies[0]))
                    throw new InvalidOperationException("The district policy toggle did not update V2.");
                _policyToggles[0].onClick.Invoke();
            }
            yield return CaptureSize(1120, 840, "v2-district-policies");
            ShowStatisticsTab();
            yield return CaptureSize(1120, 840, "v2-statistics");
            ToggleBudget();

            foreach (var group in _buildGroups)
            {
                foreach (var category in group.Categories)
                    CheckCardsVisible(category);
            }
            CheckCardsVisible(_overlayCategory);
            yield return CaptureSize(1280, 590, "v2-overlay-tools-phone");
            yield return CaptureSize(1120, 840, "v2-overlay-tools-tablet");

            foreach (var option in _overlayCategory.Options)
            {
                if (option.WorldMap) continue;
                PickBuildOption(_overlayCategory, option);
                if (_worldV2.Overlay != option.Overlay)
                    throw new InvalidOperationException($"Could not select V2 overlay {option.Name}.");
                yield return null;
            }
            SetBuildBarOverlay(CityOverlayMode.None);
            var railMenu = _buildGroups[0].Categories[2];
            OpenBuildPicker(railMenu);
            yield return CaptureSize(1280, 590, "v2-transport-tools-phone");
            yield return CaptureSize(1120, 840, "v2-transport-tools");
            CloseBuildPicker();

            OpenWorldMap();
            if (!_worldMapPanel.activeInHierarchy || _worldMapTexture == null)
                throw new InvalidOperationException("V2 regional map did not open.");
            yield return CaptureSize(1120, 840, "v2-regional-map");
            _worldMapPanel.SetActive(false);

            var start = new Vec3(810, 0, 1290);
            var end = new Vec3(965, 0, 1310);
            SelectTool(BuildTool.Road);
            _gestureToolV2 = _activeTool;
            _activeRoadType = RoadType.Street;
            _roadSnapToggle.onClick.Invoke();
            var freePoint = SnapRoadV2(start);
            if (freePoint.Kind != RoadSnapKind.None || Vec3.DistanceSq(freePoint.Position, start) != 0)
                throw new InvalidOperationException("Disabling road snap changed the cursor position.");
            _roadSnapToggle.onClick.Invoke();
            _startV2 = start;
            _endV2 = end;
            _bendV2 = .13f;
            RequoteRoadV2();
            if (_roadPlanV2?.IsValid != true) throw new InvalidOperationException($"V2 road quote failed: {_roadPlanV2?.Failure}");
            ShowRoadReviewV2();
            _camTarget = new Vector3(890, 0, 1320);
            _camDistance = 80;
            UpdateCameraTransform();
            yield return CaptureSize(1280, 590, "v2-road-review-phone");
            yield return CaptureSize(1120, 840, "v2-road-review");
            var roadMiddle = CityWorldV2.Flat(_roadPlanV2.NewEdges[0].Evaluate(.5f));
            int before = city.Roads.EdgeCount;
            int cash = city.Economy.Money;
            SelectTool(BuildTool.Pan);
            if (_ghostV2 != null || _roadPlanV2 != null || _reviewV2.activeSelf ||
                city.Roads.EdgeCount != before || city.Economy.Money != cash)
                throw new InvalidOperationException("Changing tools did not discard the road preview.");
            SelectTool(BuildTool.Road);
            _gestureToolV2 = BuildTool.Road;
            _startV2 = start;
            _endV2 = end;
            _bendV2 = .13f;
            RequoteRoadV2();
            ShowRoadReviewV2();
            int roadCost = _roadPlanV2.EstimatedCost;
            _confirmV2.onClick.Invoke();
            if (city.Roads.EdgeCount <= before || city.Economy.Money != cash - roadCost)
                throw new InvalidOperationException("V2 build review did not commit at the quoted price.");
            yield return CaptureSize(1280, 590, "v2-road-built-phone");
            yield return CaptureSize(1120, 840, "v2-road-built-tablet");
            _undoButton.onClick.Invoke();
            if (city.Roads.EdgeCount != before || city.Economy.Money != cash)
                throw new InvalidOperationException("V2 road undo did not restore the road network and balance.");
            yield return CaptureSize(1280, 590, "v2-road-undo-phone");
            yield return CaptureSize(1120, 840, "v2-road-undo-tablet");
            _gestureToolV2 = BuildTool.Road;
            _startV2 = start;
            _endV2 = end;
            _bendV2 = .13f;
            RequoteRoadV2();
            ShowRoadReviewV2();
            _confirmV2.onClick.Invoke();
            var point = new Vec2(970, 1320);
            var previous = city.Terrain.SampleHeight(point.X, point.Z);
            _worldV2.Terraform(point, 14, BuildTool.RaiseTerrain, 0);
            if (city.Terrain.SampleHeight(point.X, point.Z) <= previous || !_worldV2.UndoTerrain() ||
                city.Terrain.SampleHeight(point.X, point.Z) != previous)
                throw new InvalidOperationException("V2 continuous terrain undo changed the field.");
            var placement = city.Buildings.TryPlaceManual(BuildingModel.SmallPark, new Vec2(885, 1355), .23f, 1, out var park);
            if (!placement || !city.Buildings.TryGet(park.BuildingId, out var builtPark) ||
                !_worldV2.FindBuilding(CityWorldV2.Flat(builtPark.Position), out var picked) || picked.Id != park.BuildingId)
                throw new InvalidOperationException("V2 spatial building selection failed.");
            _activeTool = BuildTool.Pan;
            _gestureToolV2 = _activeTool;
            InspectV2(CityWorldV2.Flat(builtPark.Position));
            if (!_infoOpen) throw new InvalidOperationException("V2 inspector did not open for the selected entity.");
            yield return CaptureSize(1120, 840, "inspector-building");
            _pinControlV2.onClick.Invoke();
            InspectV2(roadMiddle);
            _pinControlV2.onClick.Invoke();
            if (_inspectBuildingV2 != park.BuildingId) throw new InvalidOperationException("The pinned building was not restored.");
            CloseInfoView();
            InspectV2(roadMiddle);
            if (!_inspectRoadV2.IsValid || !_infoOpen || _infoTitle.text != UiText.RoadKind(RoadKind.Street))
                throw new InvalidOperationException("Road inspector selection failed.");
            yield return CaptureSize(1120, 840, "inspector-road");
            CloseInfoView();
            _activeTool = _gestureToolV2 = BuildTool.Road;
            _startV2 = builtPark.Position;
            _endV2 = builtPark.Position + new Vec3(52, 0, 0);
            _bendV2 = 0;
            RequoteRoadV2();
            ShowRoadReviewV2();
            if (_roadPlanV2?.Failure != RoadBuildFailure.ObstacleBlocked || _confirmV2.interactable)
                throw new InvalidOperationException("Expected an obstructed road at the park.");
            yield return CaptureSize(1120, 840, "road-obstructed");
            CancelWorldGestureV2();
            InspectV2(CityWorldV2.Flat(builtPark.Position));
            _demolishControlV2.onClick.Invoke();
            if (!city.Buildings.TryGet(park.BuildingId, out _)) throw new InvalidOperationException("Demolition skipped confirmation.");
            _demolishControlV2.onClick.Invoke();
            if (city.Buildings.TryGet(park.BuildingId, out _)) throw new InvalidOperationException("Confirmed demolition did not remove the park.");
            var slots = new System.Collections.Generic.List<V2.EntityId>();
            city.Zones.QuerySlots(new Bounds2D(820, 1290, 985, 1340), slots);
            bool painted = false;
            foreach (var id in slots)
            {
                if (!city.Zones.TryGetSlot(id, out var zone) || zone.Blocked) continue;
                _activeTool = BuildTool.Residential;
                _fillStripV2 = true;
                PaintZoneV2(zone.Footprint.Center);
                city.Zones.TryGetSlot(id, out zone);
                painted = zone.Category == ZoneCategory.Residential;
                if (painted) break;
            }
            if (!painted) throw new InvalidOperationException("V2 zone brush could not fill a road strip.");
            var district = city.Districts.CreateDistrict("Kiểm định", 3, new[] { new Vec2(805, 1280),
                new Vec2(984, 1298), new Vec2(984, 1370), new Vec2(877, 1350), new Vec2(810, 1360) });
            if (!city.Districts.TryFindDistrictAt(new Vec2(900, 1328), out var selected) || selected != district)
                throw new InvalidOperationException("V2 polygon selection failed.");
            Directory.CreateDirectory(SlotDirectory);
            File.WriteAllText(Path.Combine(SlotDirectory, "slot-1.json"), "{");
            ShowMainMenu();
            ShowSlots(false);
            ChooseSaveSlot(1);
            if (_menuDialog == null) throw new InvalidOperationException("Missing legacy slot confirmation.");
            yield return CaptureSize(1120, 840, "legacy-slot");
            MenuPreviewButton(_menuDialog.transform, UiText.DeleteCity).onClick.Invoke();
            if (LegacyStore(1).Exists) throw new InvalidOperationException("Legacy deletion failed.");

            _newMapStyle = MapStyle.Classic;
            _newMapSeed = 0;
            StartNewCity(2, "Kiểm định V2");
            var fresh = _worldV2.City;
            if (ReferenceEquals(city, fresh) || !StoreV2(2).Exists)
                throw new InvalidOperationException("New city was not created in its selected slot.");
            _simSpeed = 0;
            var origin = fresh.Terrain.StartPosition;
            bool built = false;
            for (int step = 0; step < 24 && !built; step++)
            {
                float z = origin.Z + (step % 2 == 0 ? step : -step) * 8;
                Vec3 Ground(float x) => new Vec3(x, fresh.Terrain.SampleHeight(x, z), z);
                var a = Ground(origin.X - 20);
                var b = Ground(origin.X + 20);
                var req = new RoadBuildRequest { Curve = CubicBezier3D.Line(a, b), Kind = RoadKind.Street, Budget = fresh.Economy.Money };
                if (!RoadBuilderV2.QuoteRoad(fresh.Roads, fresh.Terrain, req, out var plan) || !fresh.Economy.TryBuildRoad(plan)) continue;
                for (int side = -1; side <= 1 && !built; side += 2)
                    built = fresh.Buildings.TryPlaceManual(BuildingModel.RowHouse, new Vec2(origin.X, z + side * 10), 0, 1, out _);
                if (built)
                {
                    _camTarget = new Vector3(origin.X, a.Y, z);
                    _camDistance = 36;
                    UpdateCameraTransform();
                }
            }
            if (!built) throw new InvalidOperationException("Fresh city road and house fixture failed.");
            yield return CaptureSize(1120, 840, "new-city-road-house");
            if (!WriteV2(StoreV2(2), fresh, _activeCityName)) throw new InvalidOperationException("Saving the new city failed.");
            ShowMainMenu();
            ShowSlots(false);
            ChooseSaveSlot(2);
            if (ReferenceEquals(fresh, _worldV2.City) || fresh.Roads.EdgeCount != _worldV2.City.Roads.EdgeCount ||
                fresh.Economy.Money != _worldV2.City.Economy.Money || _activeCityName != "Kiểm định V2")
                throw new InvalidOperationException("Reopening the newly built city failed.");
            var testCity = _worldV2.City;
            _simSpeed = 0;
            var stationA = AddPassengerStation(8100, origin.X + 100);
            var stationB = AddPassengerStation(8101, origin.X + 220);
            var railA = testCity.Rails.AddNode(stationA.Position);
            var railB = testCity.Rails.AddNode(stationB.Position);
            testCity.Rails.AddEdge(railA, railB, CubicBezier3D.Line(stationA.Position, stationB.Position));
            InspectV2(stationA.Footprint.Center);
            _entityActionV2.onClick.Invoke();
            ReviewEntityActionV2(stationB.Footprint.Center);
            if (_railOrderPanel == null || !_railOrderPanel.activeSelf || !_railOrderBuy.interactable)
                throw new InvalidOperationException("The selected passenger stations did not open a valid purchase.");
            _railOrderEngine = RailEngine.Heavy;
            _railOrderWagons = TransportRules.RailWagonLimit(_railOrderEngine);
            RefreshRailPurchase();
            yield return CaptureSize(1280, 590, "passenger-train-purchase-phone");
            yield return CaptureSize(1120, 840, "passenger-train-purchase");
            _railOrderEngine = RailEngine.Light;
            _railOrderWagons = 2;
            RefreshRailPurchase();
            cash = testCity.Economy.Money;
            _railOrderBuy.onClick.Invoke();
            if (testCity.Economy.Money != cash - TransportRules.RailTrainCost(RailEngine.Light, 2, false) ||
                testCity.Rails.Trains.Count != 1 || _railOrderPanel.activeSelf)
                throw new InvalidOperationException("Inspector train purchase did not dispatch and charge exactly once.");
            Debug.Log("XCITY_GRIDLESS_SAVE_EVIDENCE pass");

            BuildingEntity AddPassengerStation(int index, float x)
            {
                float z = origin.Z + 90;
                var building = new BuildingEntity { Id = new V2.EntityId(index, 1), Model = BuildingModel.RailStation,
                    Width = 12, Depth = 8, Position = new Vec3(x, testCity.Terrain.SampleHeight(x, z), z),
                    Footprint = Obb2D.FromAngle(new Vec2(x, z), 6, 4, 0) };
                testCity.Buildings.RestoreBuilding(building);
                return building;
            }
            Application.Quit();

            void CheckCardsVisible(BuildCategory category)
            {
                OpenBuildPicker(category);
                for (int i = 0; i < category.Options.Length; i++)
                    if (!category.Cards[i].Button.gameObject.activeInHierarchy)
                        throw new InvalidOperationException($"Missing V2 build card: {category.Options[i].Name}.");
            }

            IEnumerator CaptureSize(int width, int height, string name)
            {
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
                for (int i = 0; i < 20; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_previewOutput, name + ".png"), image.EncodeToPNG());
                Destroy(image);
            }
        }
    }
}
#endif
