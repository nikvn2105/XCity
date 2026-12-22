#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureWaterEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnTransferException;
            const int n = 513, bank = 400;
            var terrain = new ContinuousHeightmap(n, 2);
            for (int x = 0; x < n; x++)
                for (int z = 0; z < n; z++) terrain.SetHeight(x * n + z, (2 * z - bank) * .03f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100000, districts: districts);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            var sites = new EntityId[5];
            var names = new[] { "sewage16", "sewage24", "works48", "pump16", "pump32" };
            sites[1] = Place(BuildingModel.SewagePlant, 260);
            sites[2] = Place(BuildingModel.WastewaterWorks, 405);
            sites[3] = Place(BuildingModel.WaterPump, 740);
            sites[4] = Place(BuildingModel.LargeWaterPump, 860);
            var legacy = Place(BuildingModel.SewagePlant, 535);
            Expect(buildings.TryGet(legacy, out var old), "Legacy owner missing");
            var child = new EntityId(20, 1);
            var oldCenter = old.Footprint.Center + new Vec2(14, 6);
            buildings.GetSimulationRef(legacy).HasUtilityModule = true;
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = child, Type = CellType.BuildingPart, Model = old.Model, ParentBuildingId = legacy,
                SlotName = "P", ExtensionKind = BuildingExtensionKind.PumpModule, Width = 4, Depth = 4, Height = 4,
                Level = 1, Footprint = Obb2D.FromAngle(oldCenter, 2, 2, 0),
                Position = new Vec3(oldCenter.X, terrain.SampleHeight(oldCenter.X, oldCenter.Z), oldCenter.Z)
            });
            int peak = HasTerrainArg("-xcityWaterUnlocked") ? 2000 : HasTerrainArg("-xcityWaterLocked") ? 1999 : 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var snapshot = JsonUtility.FromJson<CitySnapshotV2>(JsonUtility.ToJson(CitySnapshotV2.Capture(city)));
                snapshot.PeakPopulation = peak;
                Expect(CitySnapshotV2.Restore(snapshot, out city) == SnapshotLoadResult.Success, "V5 reload failed");
                buildings = city.Buildings;
                Expect(buildings.TryGet(child, out var saved) && saved.Width == 4 && saved.Depth == 4 &&
                    saved.ParentBuildingId == legacy && !buildings.InstallUtilityModule(legacy), "Legacy annex changed");
            }
            Expect(TryEnterV2(city, 0, "Water", false), "Failed to enter water fixture");
            _simSpeed = 0;
            _weatherPreview = WeatherKind.Sunny;
            _dayNight.SetMode(LightingMode.Day);
            _camPitch = 53;
            _camYaw = 180;
            _camDistance = 50;
            _camTarget = new Vector3(135, .21f, bank + 7);
            UpdateCameraTransform();
            yield return null;
            Expect(FindBuildOptionV2(o => o.Model == BuildingModel.SewagePlant, out var category, out var option),
                "Sewage tool missing");
            Expect(System.Array.FindAll(category.Options, o => o.Model == option.Model).Length == 1,
                "Duplicate treatment cards");
            OpenBuildPicker(category);
            yield return WaterFrame("detail-menu", true);
            int pumpIndex = System.Array.FindIndex(category.Options, o => o.Model == BuildingModel.LargeWaterPump);
            var pumpCard = category.Cards[pumpIndex];
            CheckPumpCard("menu");
            var card = category.Cards[System.Array.IndexOf(category.Options, option)];
            var info = card.Root.Q<Button>(className: "x-build-card__info");
            SubmitToolPreview(info);
            yield return WaterFrame("detail-capacity", true);
            CheckPumpCard("capacity");
            SubmitToolPreview(info);
            if (peak > 0)
            {
                if (peak == 2000)
                {
                    SubmitToolPreview(pumpCard.Button);
                    Expect(_activeBuildingModel == BuildingModel.LargeWaterPump, "Unlocked pump cannot be selected");
                }
                Debug.Log($"XCITY_CARDS pass peak={peak}");
                Application.logMessageReceived -= StopOnTransferException;
                Application.Quit();
                yield break;
            }
            SubmitToolPreview(card.Button);
            yield return null;
            Expect(UsingSewageTool && _starterSewage && Shown(_sewageSizeRow), "Wrong default tool or lot");
            yield return WaterFrame("detail-card16", true);
            SubmitToolPreview(_sewageStandard);
            yield return WaterFrame("detail-card24", true);
            Review(bank + 9, 24);
            yield return WaterFrame("detail-ghost24", true);
            CancelWorldGestureV2();
            RefreshBuildingStylePicker();
            SubmitToolPreview(_sewageSmall);
            yield return null;
            var dry = (Vector2)_cam.WorldToScreenPoint(new Vector3(135, .72f, bank + 24));
            BeginWorldGestureV2(dry);
            EndWorldGestureV2(dry);
            Expect(_buildPlacementV2.Open && !_buildPlacementV2.Confirm.enabledSelf, "Dry site incorrectly allowed");
            yield return WaterFrame("detail-invalid-bank", true);
            CancelWorldGestureV2();
            Review(bank + 7, 16);
            yield return WaterFrame("detail-ghost16", true);
            int before = buildings.Money;
            SubmitToolPreview(_buildPlacementV2.Confirm);
            ExitActiveToolV2();
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            foreach (var id in ids)
                if (buildings.TryGet(id, out var candidate) && BuildingCatalog.IsStarterSewage(candidate.Model,
                    candidate.Width, candidate.Depth)) sites[0] = id;
            Expect(sites[0].IsValid && city.Roads.EdgeCount == 0 && before - buildings.Money == 1000,
                "Starter cost or lot changed");
            yield return WaterFrame("detail-placed16", true);
            Finish(sites[0]);
            Expect(buildings.TryGet(sites[1], out var standard) && TryPickBuildingToolV2(standard) &&
                !_starterSewage, "Eyedropper changed standard lot");
            ExitActiveToolV2();
            Expect(buildings.TryGet(sites[0], out var starter) && TryPickBuildingToolV2(starter) &&
                _starterSewage, "Eyedropper changed small lot");
            ExitActiveToolV2();
            yield return WaterViews(legacy, "legacy4");
            for (int i = 0; i < sites.Length; i++)
            {
                var owner = sites[i];
                yield return WaterViews(owner, names[i] + "-bare");
                Expect(buildings.TryAttachExtension(owner, "P", BuildingExtensionKind.PumpModule, out var purchase),
                    "No space for " + names[i]);
                Finish(purchase.BuildingId);
                Expect(buildings.TryGet(purchase.BuildingId, out var annex) && annex.Width == 8 && annex.Depth == 8 &&
                    !buildings.InstallUtilityModule(owner), "Module size or uniqueness failed");
                yield return WaterViews(owner, names[i] + "-module8");
                if (i == 4)
                {
                    CheckEntrance(city, true);
                    Expect(buildings.TryRemoveBuilding(purchase.BuildingId, out var undo, out var redo), "Cannot remove annex");
                    CheckEntrance(city, false);
                    yield return new WaitForSecondsRealtime(.6f);
                    yield return WaterFrame("pump32-removed-close", false);
                    Expect(undo(), "Cannot restore annex");
                    CheckEntrance(city, true);
                    yield return new WaitForSecondsRealtime(.6f);
                    yield return WaterFrame("pump32-undo-close", false);
                    Expect(redo(), "Cannot repeat annex removal");
                    CheckEntrance(city, false);
                    Expect(undo(), "Cannot undo repeated removal");
                    var restored = city;
                    for (int load = 0; load < 2; load++)
                    {
                        var saved = JsonUtility.FromJson<CitySnapshotV2>(JsonUtility.ToJson(CitySnapshotV2.Capture(restored)));
                        Expect(CitySnapshotV2.Restore(saved, out restored) == SnapshotLoadResult.Success, "Annex reload failed");
                        CheckEntrance(restored, true);
                    }
                    var target = _camTarget;
                    Expect(TryEnterV2(restored, 0, "Water", false), "Cannot display reloaded city");
                    _simSpeed = 0;
                    _dayNight.SetMode(LightingMode.Day);
                    _camTarget = target;
                    _camYaw = 235;
                    _camPitch = 36;
                    _camDistance = 14;
                    UpdateCameraTransform();
                    yield return new WaitForSecondsRealtime(.6f);
                    yield return WaterFrame("pump32-reloaded-close", false);
                }
            }
            Expect(city.Roads.EdgeCount == 0 && city.Roads.NodeCount == 0, "Unexpected frontage");
            Debug.Log("XCITY_WATER pass models=5 legacy=4 module=8 loads=2 roads=0");
            Application.logMessageReceived -= StopOnTransferException;
            Application.Quit();

            void CheckPumpCard(string view)
            {
                var root = pumpCard.Root;
                var price = root.Q<Label>(className: "x-build-card__price");
                var infoBounds = root.Q<Button>(className: "x-build-card__info").worldBound;
                var p = price.worldBound;
                var r = pumpCard.Lock.worldBound;
                bool locked = peak < 2000;
                Debug.Log($"XCITY_LABEL {view} peak={peak} {price.text} {p} {pumpCard.Lock.text} {r} info={infoBounds} overlap={p.Overlaps(r)}");
                Expect(BuildUnlockPopulation == peak && pumpCard.Button.enabledSelf != locked &&
                    Shown(pumpCard.Lock) == locked, "Incorrect pump lock");
                Expect(p.width > 0 && p.height > 0 && price.text == UiText.Price(4000, false).Substring(UiText.PricePrefix.Length) &&
                    !p.Overlaps(infoBounds) && Inside(p), "Pump price clipped or obscured");
                if (locked)
                    Expect(pumpCard.Lock.text == UiText.UnlockAt(2000) && r.height > 0 && p.yMax < r.yMin &&
                        !r.Overlaps(infoBounds) && Inside(r), "Pump lock overlaps another label");

                bool Inside(Rect box) => box.xMin >= root.worldBound.xMin && box.xMax <= root.worldBound.xMax &&
                    box.yMin >= root.worldBound.yMin && box.yMax <= root.worldBound.yMax;
            }

            void CheckEntrance(RestoredCityV2 sample, bool attached)
            {
                // The Full mesh of tile (27,13) has exactly one natural tree on this bank.
                using var renderer = new TerrainChunkRendererV2(sample.Terrain, null, sample.Buildings);
                using var pages = new RibbonChunkPages(transform, null, null, null, null);
                var mesh = pages.Reserve(0);
                var entrance = new Vec2(881.1859f, 424.0502f);
                Expect(renderer.Occupied(entrance) == attached, "Unexpected N5 parcel");
                int ground = Count(ChunkDetail.Overview);
                int full = Count(ChunkDetail.Full);
                Expect(attached ? full == ground : full > ground, "Unexpected N5 tree geometry");
                long start = System.GC.GetAllocatedBytesForCurrentThread();
                int occupied = 0;
                for (int i = 0; i < 2048; i++)
                    if (renderer.Occupied(entrance)) occupied++;
                long bytes = System.GC.GetAllocatedBytesForCurrentThread() - start;
                Debug.Log($"XCITY_TREE attached={attached} treeVertices={full - ground} hits={occupied} queries=2048 bytes={bytes}");
                Expect(bytes == 0 && occupied == (attached ? 2048 : 0), "Tree query regression");

                int Count(ChunkDetail detail)
                {
                    mesh.Clear();
                    renderer.Build(27, 13, detail, pages, sample.Roads);
                    return mesh.VertexCount;
                }
            }

            EntityId Place(BuildingModel model, float x)
            {
                float depth = BuildingManagerV2.ManualDimensions(model).Depth;
                Expect(buildings.TryPlaceManual(model, new Vec2(x, bank + 1 + depth * .5f), 0, 1, out var command),
                    "Placement failed for " + model);
                return command.BuildingId;
            }

            void Review(float z, float width)
            {
                var screen = (Vector2)_cam.WorldToScreenPoint(new Vector3(135, terrain.SampleHeight(135, z), z));
                BeginWorldGestureV2(screen);
                EndWorldGestureV2(screen);
                Expect(_buildPlacementV2.Open && _buildPlacementV2.Confirm.enabledSelf &&
                    _campusPreview.Width == width && !_campusPreview.Access.IsValid, "Failed shore review " + width);
            }

            void Finish(EntityId id)
            {
                for (int tick = 0; tick < 180 && _worldV2.IsBuildingUnderConstruction(id); tick++)
                {
                    _worldV2.Step(.5f);
                    DrawWorldV2();
                }
                Expect(!_worldV2.IsBuildingUnderConstruction(id), "Unfinished water facility");
            }
        }

        private IEnumerator WaterViews(EntityId id, string prefix)
        {
            Expect(_worldV2.City.Buildings.TryGet(id, out var b), "Missing water facility");
            var views = new[] { "front", "right", "bank", "left", "roof", "diagonal", "far" };
            var yaw = new[] { 180f, 270f, 0f, 90f, 180f, 225f, 225f };
            var center = b.Footprint.Center + b.Footprint.Axis * 4 + b.Footprint.Axis.PerpRight * 2;
            _camTarget = new Vector3(center.X, b.Position.Y + b.Height * .3f, center.Z);
            for (int night = 0; night < 2; night++)
            {
                _dayNight.SetMode(night == 0 ? LightingMode.Day : LightingMode.Night);
                for (int v = 0; v < views.Length; v++)
                {
                    _camYaw = yaw[v] + b.YawRadians * Mathf.Rad2Deg;
                    _camPitch = v == 4 ? 89 : v >= 5 ? 35 : 16;
                    _camDistance = v == 6 ? 190 : (b.Width + 8) * (v < 4 ? 1.08f : 1.22f);
                    UpdateCameraTransform();
                    string name = prefix + (night == 0 ? "-day-" : "-night-") + views[v];
                    Debug.Log($"XCITY_WATER {name} id={id} width={b.Width} depth={b.Depth} yaw={_camYaw} pitch={_camPitch} distance={_camDistance}");
                    yield return WaterFrame(name, false);
                    if (name == "sewage16-bare-day-roof")
                    {
                        yield return WaterFrame("detail-scraper-t0", false);
                        yield return new WaitForSecondsRealtime(2);
                        yield return WaterFrame("detail-scraper-t1", false);
                    }
                }
            }
            if (prefix == "legacy4" || prefix == "pump32-bare" || prefix.EndsWith("-module8", System.StringComparison.Ordinal))
            {
                _dayNight.SetMode(LightingMode.Day);
                float half = prefix == "legacy4" ? 2 : 4;
                var pump = b.Footprint.Center + b.Footprint.Axis * (b.Width * .5f + half)
                    + b.Footprint.Axis.PerpLeft * (b.Depth * .5f - half);
                _camTarget = new Vector3(pump.X, b.Position.Y + 1.2f, pump.Z);
                _camYaw = 235;
                _camPitch = 36;
                _camDistance = 14;
                UpdateCameraTransform();
                yield return WaterFrame(prefix + "-close", false);
            }
        }

        private IEnumerator WaterFrame(string name, bool includeUi)
        {
            DrawWorldV2();
            yield return null;
            yield return new WaitForEndOfFrame();
            using (var capture = new StarterPreviewCapture(_cam))
                capture.Write(Path.Combine(_previewOutput, name + ".png"));
            if (includeUi) yield return CapturePanelEvidence(name);
        }
    }
}
#endif
