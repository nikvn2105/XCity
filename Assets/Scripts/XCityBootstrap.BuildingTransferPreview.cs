#if XCITY_CAPTURE_PREVIEW
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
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
