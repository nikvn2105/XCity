using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private EntityId _transferSourceV2;
        private bool _transferMovingV2, _transferPinnedV2, _transferOppositeSideV2;
        private float _transferYawV2;
        private Vec3? _transferPointV2;
        private int _transferQuoteBuildingVersionV2, _transferQuoteRoadVersionV2, _transferQuoteTerrainVersionV2, _transferQuoteDistrictVersionV2;
        private ToolReview _transferReviewV2;
        private Button _transferRotateV2;
        private readonly List<BuildingEntity> _transferGhostPartsV2 = new List<BuildingEntity>();
        private readonly List<(GameObject Object, Mesh Mesh)> _transferGhostMeshesV2 = new List<(GameObject, Mesh)>();
        private int _transferMeshVersionV2 = -1;

        private void StartBuildingTransferV2(bool move)
        {
            var id = _inspectBuildingV2;
            var manager = _worldV2.City.Buildings;
            if (!manager.SupportsTransfer(id) || !manager.TryGet(id, out var building) ||
                (!move && BuildingCatalog.IsUnique(building.Model))) return;
            SelectTool(BuildTool.Pan);
            CloseInfoView();
            EnsureBuildingGhostV2();
            if (_transferReviewV2 == null)
            {
                _transferReviewV2 = new ToolReview(_hud, UiText.ZoneConfirm, ConfirmBuildingTransferV2, CancelWorldGestureV2);
                _transferReviewV2.Root.name = "building-transfer";
                _transferReviewV2.Confirm.name = "building-transfer-confirm";
                _transferReviewV2.Cancel.name = "building-transfer-cancel";
                _transferRotateV2 = _transferReviewV2.AddAction(UiText.UiKitRotate, RotateBuildingTransferV2);
            }
            _transferSourceV2 = building.Id;
            _transferMovingV2 = move;
            _transferYawV2 = building.YawRadians;
            _transferOppositeSideV2 = _transferPinnedV2 = false;
            _transferMeshVersionV2 = -1;
            _transferReviewV2.Cancel.text = move ? UiText.Cancel : UiText.InspectorTransferExit;
            _transferRotateV2.text = TransferUsesRoadSideV2(building.Model)
                ? UiText.InspectorTransferOtherSide : UiText.InterchangeRotate90;
            PreviewBuildingTransferV2(building.Position);
            _transferReviewV2.Show(UiText.InspectorTransferChooseSite, false);
        }

        private static bool TransferUsesRoadSideV2(BuildingModel model) =>
            BuildingManagerV2.NeedsRoad(model) && !BuildingManagerV2.NeedsShore(model);

        private void PreviewTransferAtScreenV2(Vector2 screen)
        {
            if (GroundV2(screen, out var hit)) PreviewBuildingTransferV2(hit);
        }

        private void RotateBuildingTransferV2()
        {
            if (!_transferPointV2.HasValue || !_worldV2.City.Buildings.TryGet(_transferSourceV2, out var source)) return;
            if (TransferUsesRoadSideV2(source.Model)) _transferOppositeSideV2 = !_transferOppositeSideV2;
            else _transferYawV2 += Mathf.PI * .5f;
            PreviewBuildingTransferV2(_transferPointV2.Value, force: true);
            _transferPinnedV2 = true;
        }

        private void PreviewBuildingTransferV2(Vec3 point, bool force = false)
        {
            var city = _worldV2.City;
            var manager = city.Buildings;
            if (!force && _transferPointV2.HasValue && Vec3.DistanceSq(_transferPointV2.Value, point) < .0025f &&
                _transferQuoteBuildingVersionV2 == manager.Version && _transferQuoteRoadVersionV2 == city.Roads.Version &&
                _transferQuoteTerrainVersionV2 == city.Terrain.Version && _transferQuoteDistrictVersionV2 == city.Districts.Version) return;
            _transferPointV2 = point;
            _transferQuoteBuildingVersionV2 = manager.Version;
            _transferQuoteRoadVersionV2 = city.Roads.Version;
            _transferQuoteTerrainVersionV2 = city.Terrain.Version;
            _transferQuoteDistrictVersionV2 = city.Districts.Version;
            bool valid = manager.QuoteTransfer(_transferSourceV2, CityWorldV2.Flat(point), _transferYawV2, _transferMovingV2,
                out var quote, _transferGhostPartsV2, oppositeSide: _transferOppositeSideV2);
            if (quote.Failure == BuildingPlacementFailure.Unsupported)
            {
                CancelWorldGestureV2();
                return;
            }

            var building = quote.Building;
            _pollutionPreviewV2 = building;
            bool tubeHouse = building.Model == BuildingModel.TubeHouse;
            bool rebuild = TubeSite.Applies(building.Model) || _transferMeshVersionV2 != manager.Version;
            if (rebuild)
            {
                _transferMeshVersionV2 = manager.Version;
                _lastBuildingGhostModel = BuildingModel.Default;
                _buildingGhostMaterialV2.DisableKeyword("XCITY_ARCHITECTURE");
                _buildingPreviewMeshBuilder.Clear();
                BuildingRendererV2.BuildAtSite(_buildingPreviewMeshBuilder, building, true, manager, _previewNeighbours,
                    includePlatformTails: false,
                    roads: tubeHouse ? city.Roads : null, terrain: city.Terrain);
                _buildingPreviewMeshBuilder.ApplyTo(_buildingGhostMeshV2);
            }
            SetTransferGhostPoseV2(_buildingGhostV2, building);
            DrawTransferPartsV2(rebuild);
            TintBuildingGhostV2(valid);
            _transferReviewV2.Show(valid ? UiText.InspectorTransferPrice(_transferMovingV2, quote.Cost)
                : PollutionPlacementFeedbackV2(quote.Failure, building, _transferMovingV2 ? _transferSourceV2 : default, _transferSourceV2), valid);
        }

        private static void SetTransferGhostPoseV2(GameObject ghost, in BuildingEntity building)
        {
            ghost.transform.position = RoadRibbonRenderer.Vector(building.Position);
            ghost.transform.rotation = Quaternion.Euler(0f, building.YawRadians * Mathf.Rad2Deg, 0f);
            ghost.SetActive(true);
        }

        private void DrawTransferPartsV2(bool rebuild)
        {
            for (int i = 0; i < _transferGhostPartsV2.Count; i++)
            {
                var part = _transferGhostPartsV2[i];
                if (i == _transferGhostMeshesV2.Count)
                {
                    var obj = new GameObject("Building extension preview");
                    obj.transform.SetParent(transform, false);
                    var mesh = new Mesh { name = "Extension preview" };
                    obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = obj.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = _buildingGhostMaterialV2;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _transferGhostMeshesV2.Add((obj, mesh));
                }
                var preview = _transferGhostMeshesV2[i];
                if (rebuild)
                {
                    _buildingPreviewMeshBuilder.Clear();
                    if (part.CustomPolygon == null)
                        BuildingRendererV2.BuildLocal(_buildingPreviewMeshBuilder, part, true, includePlatformTails: false);
                    else
                        BuildTransferPolygonV2(part);
                    _buildingPreviewMeshBuilder.ApplyTo(preview.Mesh);
                }
                SetTransferGhostPoseV2(preview.Object, part);
            }
            for (int i = _transferGhostPartsV2.Count; i < _transferGhostMeshesV2.Count; i++)
                _transferGhostMeshesV2[i].Object.SetActive(false);
        }

        private readonly List<int> _transferPolygonTrianglesV2 = new List<int>();

        private void BuildTransferPolygonV2(in BuildingEntity part)
        {
            var ring = part.CustomPolygon;
            if (!JunctionSolver.TriangulatePolygon(ring, _transferPolygonTrianglesV2)) return;
            var box = part.Footprint;
            var color = new Color32(147, 176, 86, 255);
            for (int i = 0; i < _transferPolygonTrianglesV2.Count; i += 3)
                _buildingPreviewMeshBuilder.AddTriangle(Local(ring[_transferPolygonTrianglesV2[i]]),
                    Local(ring[_transferPolygonTrianglesV2[i + 1]]), Local(ring[_transferPolygonTrianglesV2[i + 2]]),
                    Vector3.up, color);

            Vector3 Local(Vec2 world)
            {
                Vec2 delta = world - box.Center;
                return new Vector3(Vec2.Dot(delta, box.Axis), .06f, Vec2.Dot(delta, box.Axis.PerpLeft));
            }
        }

        private void DisposeBuildingTransferV2()
        {
            foreach (var part in _transferGhostMeshesV2) Destroy(part.Mesh);
            _transferGhostMeshesV2.Clear();
        }

        private void ConfirmBuildingTransferV2()
        {
            if (!_transferPointV2.HasValue || !_worldV2.City.Buildings.TryGet(_transferSourceV2, out var source)) return;
            var point = _transferPointV2.Value;
            if (!_worldV2.City.Buildings.TryTransfer(source.Id, CityWorldV2.Flat(point), _transferYawV2, _transferMovingV2,
                out var command, oppositeSide: _transferOppositeSideV2))
            {
                PreviewBuildingTransferV2(point, force: true);
                return;
            }
            _worldV2.RememberChange(command.Undo, command.Redo);
            _audio?.PlayBuild(ClassifyBuildMaterial(source.Model));
            XCityHaptics.Build();
            if (_transferMovingV2)
            {
                CancelWorldGestureV2();
                _inspectBuildingV2 = source.Id;
                RefreshInspectorV2();
                return;
            }
            _transferPinnedV2 = false;
            _transferPointV2 = null;
            _buildingGhostV2.SetActive(false);
            foreach (var part in _transferGhostMeshesV2) part.Object.SetActive(false);
            _transferReviewV2.Show(UiText.InspectorTransferChooseSite, false);
        }

        private void ClearBuildingTransferV2()
        {
            if (!_transferSourceV2.IsValid) return;
            _transferSourceV2 = default;
            _transferPointV2 = null;
            _transferPinnedV2 = false;
            _transferReviewV2.Hide();
            foreach (var part in _transferGhostMeshesV2) part.Object.SetActive(false);
        }
    }
}
