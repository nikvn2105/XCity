#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureFreePlacementEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnTransferException;
            var terrain = new ContinuousHeightmap(129, 4);
            for (int i = 0; i < terrain.VertexResolution * terrain.VertexResolution; i++) terrain.SetHeight(i, 1);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100000, districts: districts);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            Expect(TryEnterV2(city, 0, "Street frontage", false), "Could not open the placement fixture.");
            _simSpeed = 0;
            _camPitch = 56;
            _camYaw = 180;
            _camDistance = 42;
            _weatherPreview = WeatherKind.Sunny;
            _camTarget = new Vector3(256, 1, 256);
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            yield return null;
            var zones = System.Array.Find(_buildGroups, group => group.Name == UiText.BuildingZones);
            OpenBuildPicker(zones.Categories[0].Manual);
            yield return Frame("01-cards");
            CloseBuildPicker();
            const BuildingModel model = BuildingModel.TubeHouse;
            var screen = (Vector2)_cam.WorldToScreenPoint(_camTarget);
            var ids = new System.Collections.Generic.List<V2.EntityId>();
            int cash = buildings.Money;
            Review(BuildTool.Residential, model);
            Expect(!_buildPlacementV2.Confirm.enabledSelf && _buildPlacementV2.Quote == UiText.BuildingNeedsRoad &&
                !_campusPreview.Access.IsValid, "A house without a street should be rejected.");
            Expect(!_worldV2.PlaceBuilding(model, _placementPointV2, withoutRoad: true) && !_worldV2.UndoTerrain(),
                "Forced placement or its history bypassed the road rule.");
            yield return Frame("02-rejected");
            ExitActiveToolV2();
            Review(BuildTool.PowerPlant, BuildingModel.WindPlant);
            Expect(_buildPlacementV2.Confirm.enabledSelf && !_campusPreview.Access.IsValid, "Wind preview needs no street.");
            yield return Frame("03-exempt");
            SubmitToolPreview(_buildPlacementV2.Confirm);
            ExitActiveToolV2();
            Expect(buildings.Money == cash - BuildingCatalog.Get(BuildingModel.WindPlant).Cost &&
                roads.EdgeCount == 0 && roads.NodeCount == 0, "Incorrect turbine charge or street created.");
            yield return Frame("04-turbine");
            Expect(_worldV2.UndoTerrain() && buildings.Money == cash, "Turbine undo failed.");

            float z = 256 + BuildingManagerV2.ManualDimensions(model).Depth / 2 + RoadProfile.Get(RoadKind.Street).HalfWidth + 1;
            var request = new RoadBuildRequest
            {
                Kind = RoadKind.Street, IsBlocked = buildings.OverlapsRoadSite,
                Curve = CubicBezier3D.Line(new Vec3(210, 1, z), new Vec3(302, 1, z))
            };
            Expect(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Expect(city.Economy.TryBuildRoad(plan, out var undo, out var redo), "Could not add the street.");
            int streetCash = buildings.Money;
            Review(BuildTool.Residential, model);
            Expect(_buildPlacementV2.Confirm.enabledSelf && _campusPreview.Access.IsValid, "No roadside preview.");
            Expect(undo(), "Could not undo the street.");
            SubmitToolPreview(_buildPlacementV2.Confirm);
            buildings.CopyIds(ids);
            Expect(ids.Count == 0 && buildings.Money == cash && roads.EdgeCount == 0 && roads.NodeCount == 0 &&
                !_buildPlacementV2.Confirm.enabledSelf && !_worldV2.UndoTerrain(), "Stale preview was accepted.");
            ExitActiveToolV2();
            Expect(redo() && buildings.Money == streetCash, "Could not restore the street.");
            yield return Frame("05-street");
            Review(BuildTool.Residential, model);
            var preview = _campusPreview;
            Expect(preview.Access.IsValid && _buildPlacementV2.Confirm.enabledSelf, "Missing real frontage.");
            yield return Frame("06-allowed");
            SubmitToolPreview(_buildPlacementV2.Confirm);
            ExitActiveToolV2();
            buildings.CopyIds(ids);
            Expect(ids.Count == 1 && buildings.Money == streetCash - BuildingCatalog.Get(model).Cost, "Incorrect house charge.");
            Expect(_worldV2.UndoTerrain() && buildings.Money == streetCash && roads.EdgeCount == 1 &&
                _worldV2.RedoBuild(), "House history changed the road or budget.");
            city.Economy.Utilities.RefreshUtilities(12);
            Expect(buildings.TryGet(ids[0], out var home) && home.Footprint.Equals(preview.Footprint) &&
                home.Style == preview.Style && home.Access.EdgeId == preview.Access.EdgeId && home.NetworkId != 0 &&
                roads.EdgeCount == 1 && roads.NodeCount == 2, "House differs from its preview.");
            yield return Frame("07-placed");
            // The simulation is paused for capture. Advance the real construction animation to the finished facade.
            const float step = .5f;
            for (float elapsed = 0; elapsed <= BuildingRules.StarterMaxConstructionDurationSeconds &&
                _worldV2.IsBuildingUnderConstruction(home.Id); elapsed += step)
            {
                _worldV2.Step(step);
                DrawWorldV2();
            }
            Expect(!_worldV2.IsBuildingUnderConstruction(home.Id), "House construction did not finish.");
            yield return Frame("08-finished");
            Expect(undo(), "Could not remove the street.");
            city.Economy.Utilities.RefreshUtilities(12);
            Expect(buildings.TryGet(ids[0], out home) && !home.Access.IsValid && home.NetworkId == 0 &&
                roads.EdgeCount == 0 && roads.NodeCount == 0, "The house stayed connected.");
            yield return Frame("09-disconnected");
            Expect(redo(), "Could not reconnect the street.");
            city.Economy.Utilities.RefreshUtilities(12);
            Expect(buildings.TryGet(ids[0], out home) && home.Access.IsValid && home.NetworkId != 0, "No reconnection.");
            yield return Frame("10-reconnected");
            Debug.Log($"XCITY_FRONTAGE pass price={BuildingCatalog.Get(model).Cost} cash={buildings.Money} street={home.Access.EdgeId}");
            Application.logMessageReceived -= StopOnTransferException;
            Application.Quit();

            void Review(BuildTool tool, BuildingModel selected)
            {
                SelectTool(tool);
                _activeBuildingModel = selected;
                _gestureToolV2 = tool;
                BeginWorldGestureV2(screen);
                EndWorldGestureV2(screen);
                Expect(_buildPlacementV2.Open && _buildingGhostV2.activeSelf, "Missing placement review.");
                Debug.Log($"XCITY_FRONTAGE {selected} allowed={_buildPlacementV2.Confirm.enabledSelf} quote={_buildPlacementV2.Quote}");
            }

            IEnumerator Frame(string name)
            {
                // Batch players can have a black backbuffer. Read both actual rendering targets instead.
                DrawWorldV2();
                yield return null;
                yield return new WaitForEndOfFrame();
                using (var capture = new StarterPreviewCapture(_cam))
                    capture.Write(System.IO.Path.Combine(_previewOutput, name + ".png"));

                if (name != "01-cards" && name != "02-rejected" && name != "03-exempt" && name != "06-allowed") yield break;
                yield return CapturePanelEvidence(name);
            }
        }

        private IEnumerator CapturePanelEvidence(string name)
        {
            var panel = _ui.GetComponent<UIDocument>().panelSettings;
            var previous = panel.targetTexture;
            bool clear = panel.clearColor;
            var target = new RenderTexture(Screen.width, Screen.height, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                panel.clearColor = true;
                panel.targetTexture = target;
                yield return null;
                yield return new WaitForEndOfFrame();
                var active = RenderTexture.active;
                RenderTexture.active = target;
                try { pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); }
                finally { RenderTexture.active = active; }
                pixels.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(_previewOutput, name + "-ui.png"), pixels.EncodeToPNG());
            }
            finally
            {
                panel.targetTexture = previous;
                panel.clearColor = clear;
                Destroy(pixels);
                Destroy(target);
            }
        }

        private IEnumerator CaptureBuildingTransferEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnTransferException;
            bool baseline = HasTerrainArg("-xcityBuildingTransferBaseline");
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(30, 0, 220);
            var end = new Vec3(470, 0, 220);
            roads.AddEdge(roads.AddNode(start), roads.AddNode(end), CubicBezier3D.Line(start, end), RoadKind.Street);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 100000, districts: districts);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            Expect(buildings.TryPlaceManual(BuildingModel.PolicePost, new Vec2(195, 232), 0, 1, out var original),
                "Could not place the transfer fixture.");
            buildings.TryGet(original.BuildingId, out var station);
            Expect(TryEnterV2(city, 0, "Building transfer evidence", false), "The transfer scene did not open.");
            _simSpeed = 0f;
            _camPitch = 65f;
            _camYaw = 0f;
            _camDistance = 115f;
            _camTarget = new Vector3(230f, 0, 232f);
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            InspectV2(station.Footprint.Center);
            yield return null;
            Click("inspector-more");
            yield return new WaitForEndOfFrame();
            WriteUiKitPreviewFrame("inspector-actions.png");

            if (!baseline)
            {
                int money = buildings.Money;
                Click("inspector-move");
                Aim(229, 232);
                yield return new WaitForEndOfFrame();
                Expect(_hud.Q<Button>("building-transfer-confirm").enabledInHierarchy, "A clear move is not confirmable.");
                WriteUiKitPreviewFrame("move-preview.png");
                Click("building-transfer-cancel");
                Expect(buildings.TryGet(station.Id, out var stillThere) && stillThere.Position.Equals(station.Position) &&
                    buildings.Money == money, "Cancel changed money or location.");

                InspectV2(station.Footprint.Center);
                Click("inspector-more");
                Click("inspector-move");
                Aim(229, 232);
                Click("building-transfer-confirm");
                Expect(buildings.TryGet(station.Id, out var moved) && moved.Position.X > station.Position.X,
                    "Confirm did not move the existing building.");
                InspectV2(moved.Footprint.Center);
                Click("inspector-more");
                Click("inspector-duplicate");
                Aim(273, 232);
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("duplicate-preview.png");
                Click("building-transfer-confirm");
                Aim(300, 232);
                Click("building-transfer-confirm");
                Click("building-transfer-cancel");
                var ids = new System.Collections.Generic.List<V2.EntityId>();
                buildings.CopyIds(ids);
                Expect(ids.Count == 3, "Repeat placement did not keep the copy tool active.");
                Expect(_worldV2.UndoTerrain(), "The last copy has no standalone undo.");
                Expect(_worldV2.UndoTerrain(), "The first copy has no standalone undo.");
                Expect(_worldV2.UndoTerrain(), "The move has no standalone undo.");
                Expect(buildings.TryGet(station.Id, out var restored) && restored.Position.Equals(station.Position) &&
                    buildings.Money == money, "Undo did not restore the original location and money.");
            }
            Application.logMessageReceived -= StopOnTransferException;
            Debug.Log("XCITY_TRANSFER_EVIDENCE pass");
            Application.Quit();

            void Click(string name)
            {
                var button = _hud.Q<Button>(name);
                Expect(Shown(button) && button.enabledInHierarchy, $"Missing or disabled transfer control {name}.");
                SubmitToolPreview(button);
            }

            void Aim(float x, float z)
            {
                Vector2 screen = _cam.WorldToScreenPoint(new Vector3(x, 0, z));
                Expect(!IsPointerOverUI(screen), $"Transfer fixture target is over UI at {screen}.");
                BeginWorldGestureV2(screen);
                EndWorldGestureV2(screen);
            }
        }

        private static void StopOnTransferException(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Exception) Application.Quit(1);
        }
    }
}
#endif
