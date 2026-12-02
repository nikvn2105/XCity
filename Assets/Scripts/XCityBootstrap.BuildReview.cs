using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private enum PendingBuild { None, Stroke, Curve, Bridge, Building, Yard, Signal, Ramp, Diamond, Terrain, RoadUpgrade, RoadsideStation }

        private PendingBuild _pendingBuild;
        private Vector2Int _pendingBuildCell;
        private Vector2Int? _pendingRoadEnd;
        private int _placementTurns = -1, _placementFacings, _quotedTurns;
        private int _presentedBuildCost;
        private RoadPoint _roadsidePointer;
        private RoadsideStation _quotedStation;
        private GameObject _buildReview;
        private Button _confirmBuild, _adjustBuild, _diamondPrevButton, _diamondNextButton;
        private Text _buildReviewText, _confirmBuildText, _adjustBuildText;
        private readonly MeshBuilder _constructionGhost = new MeshBuilder();
        private Mesh _constructionGhostMesh;
        private MeshRenderer _constructionGhostRenderer;

        private void StageStroke(Vector2Int? continueFrom)
        {
            _pendingRoadEnd = continueFrom;
            StageBuild(PendingBuild.Stroke);
            if (_quickBuild && _activeTool == BuildTool.Road && !UsingCurveTool && IsStraightPreview())
                ConfirmBuildReview();
        }

        private bool IsStraightPreview()
        {
            if (_stroke.Count < 2) return false;
            Vector2Int start = _stroke[0];
            bool alongX = true, alongZ = true;
            foreach (Vector2Int cell in _stroke)
            {
                alongX &= cell.y == start.y;
                alongZ &= cell.x == start.x;
            }
            return alongX || alongZ;
        }

        private void StageBuild(PendingBuild kind)
        {
            _pendingBuild = kind;
            _isDragging = false;
            _activeFingerId = -1;
            if (_buildReview == null)
            {
                var actions = CreateUiActionArea(_safeAreaRoot, UiText.UnifiedRampBuild, ConfirmBuildReview,
                    CancelBuildReview, UiText.BuildTurn, UiIcon.RotateRight, AdjustBuildReview);
                (_buildReview, _confirmBuild) = actions;
                var actionsRow = _buildReview.transform.Find("Actions");
                _adjustBuild = actionsRow.Find("IconAction").GetComponent<Button>();
                _adjustBuildText = _adjustBuild.GetComponentsInChildren<Text>()[1];
                _confirmBuildText = _confirmBuild.GetComponentInChildren<Text>();
                _diamondPrevButton = CreateUiSecondaryButton(actionsRow, "←", () => NudgeDiamond(-1));
                _diamondNextButton = CreateUiSecondaryButton(actionsRow, "→", () => NudgeDiamond(1));
                _diamondPrevButton.transform.SetSiblingIndex(1);
                _diamondNextButton.transform.SetSiblingIndex(2);
                _diamondPrevButton.gameObject.SetActive(false);
                _diamondNextButton.gameObject.SetActive(false);
                var rect = (RectTransform)_buildReview.transform;
                rect.offsetMax += Vector2.up * 35f;
                _buildReviewText = BuildLabel(rect, "", UiTheme.SmallSize, Vector2.up, Vector2.one,
                    new Vector2(8f, -38f), new Vector2(-8f, -4f));
            }
            _buildReview.SetActive(true);
            _buildReview.transform.SetAsLastSibling();
            RefreshBuildReview();
            RefreshHUD();
        }

        private void CancelBuildReview()
        {
            if (_buildViewOnly) return;
            if (_pendingBuild == PendingBuild.Terrain) EndTerrainSelection();
            else CancelGesture();
            ClearRoadAnchor();
            RefreshHUD();
        }

        private void ClearBuildReview()
        {
            _pendingBuild = PendingBuild.None;
            HideTerrainGhost();
            _pendingRoadEnd = null;
            _placementTurns = -1;
            if (_buildReview != null) _buildReview.SetActive(false);
            if (_constructionGhostRenderer != null) _constructionGhostRenderer.enabled = false;
        }

        private void AdjustBuildReview()
        {
            if (_buildViewOnly || _pendingBuild != PendingBuild.Building || _placementFacings == 0) return;
            int next = _quotedTurns;
            do next = (next + 1) & 3; while ((_placementFacings & (1 << next)) == 0);
            _placementTurns = next;
            RefreshBuildReview();
        }

        private bool RefreshBuildReview()
        {
            bool valid;
            string message;
            int cost = _strokeCost;
            bool rotate = false;
            switch (_pendingBuild)
            {
                case PendingBuild.Stroke:
                    if (IsZoneBuildTool(_activeTool) && ActiveFootprint.IsMultiTile && !UsingDeepZoning)
                    {
                        if (_stroke.Count == 0) _stroke.Add(_pendingBuildCell);
                        else _stroke[0] = _pendingBuildCell;
                    }
                    RefreshStrokePreview();
                    LotIssue issue = QuoteStrokeReview();
                    cost = _strokeCost;
                    valid = issue == LotIssue.None;
                    message = valid ? null : UiText.BuildingLotIssue(issue);
                    break;
                case PendingBuild.Curve:
                    valid = _curvePreviewEnd.HasValue && RefreshCurvePreview();
                    cost = _strokeCost;
                    message = valid ? null : _strokeOverBudget ? UiText.BuildingLotIssue(LotIssue.Funds) :
                        _activeTool == BuildTool.Rail ? UiText.RailCurveFailed :
                        _curveIssue ?? UiText.CurveFailed;
                    break;
                case PendingBuild.Bridge:
                    UpdateBridgePreview(_bridgeEnd);
                    cost = _strokeCost;
                    valid = _bridgeStart.HasValue &&
                        (BuildingOverpass ? _overpassQuote == OverpassQuote.Ready : _bridgeQuote == BridgeQuote.Ready);
                    message = valid ? null : BuildingOverpass ? UiText.OverpassStatus(_overpassQuote) : GetBridgeHint();
                    break;
                case PendingBuild.Building:
                    HideStreetPreview();
                    var cell = _pendingBuildCell;
                    var lotIssue = _city.QuoteManualPlacement(cell.x, cell.y, StrokeType, _activeBuildingModel, _placementTurns,
                        out var lot, out cost, out _placementFacings);
                    _quotedTurns = lot.QuarterTurns;
                    rotate = (_placementFacings & (_placementFacings - 1)) != 0;
                    valid = lotIssue == LotIssue.None;
                    message = valid ? null : UiText.BuildingLotIssue(lotIssue);
                    ShowPlacementGhost(lot, valid);
                    break;
                case PendingBuild.RoadsideStation:
                    var stationIssue = _city.QuoteRoadsideStation(_roadsidePointer, out _quotedStation, out var stationLot, out cost);
                    valid = stationIssue == LotIssue.None;
                    message = valid ? null : UiText.BuildingLotIssue(stationIssue);
                    ShowRoadsideStationGhost(_quotedStation, stationLot, valid);
                    break;
                case PendingBuild.Yard:
                    PreviewContainerYard(_pendingBuildCell);
                    cost = _strokeCost;
                    valid = _containerYardOwners.Count > 0 && !_strokeOverBudget;
                    message = valid ? null : UiText.BuildingLotIssue(_strokeOverBudget ? LotIssue.Funds : LotIssue.Disconnected);
                    break;
                case PendingBuild.Signal:
                    var signal = _city.QuoteTrafficLight(_pendingBuildCell.x, _pendingBuildCell.y);
                    valid = signal is SignalQuote.Install or SignalQuote.Remove;
                    cost = signal == SignalQuote.Install ? CitySimulation.TrafficLightCost : 0;
                    message = valid ? null : signal == SignalQuote.InsufficientFunds ? UiText.TrafficLightNeedsMoney : UiText.TrafficLightNeedsJunction;
                    ShowStreetPreview(0, _pendingBuildCell, valid ? _roadPreviewMat : _invalidPreviewMat, PreviewRise(_pendingBuildCell));
                    _lotPreviewMarkers = 1;
                    break;
                case PendingBuild.Ramp:
                    valid = _rampAnchor.HasValue && _rampQuote == RampQuote.Ready;
                    cost = _rampCost;
                    message = valid ? null : UiText.RampError(_rampQuote);
                    break;
                case PendingBuild.Diamond:
                    valid = _diamondAnchor.HasValue && _diamondQuote == DiamondQuote.Ready;
                    cost = CitySimulation.DiamondCost;
                    message = valid
                        ? (_diamondPlan != null && _diamondPlan.Elevated
                            ? "Cao tốc trên cao · Đường chui gầm"
                            : "Cao tốc mặt đất · Cầu vượt")
                        : UiText.DiamondError(_diamondQuote);
                    break;
                case PendingBuild.RoadUpgrade:
                    RoadUpgradeIssue upgrade = _city.QuoteRoadUpgrade(_roadEditSelection.Targets, _roadUpgradeType, out cost);
                    valid = upgrade == RoadUpgradeIssue.None;
                    message = valid ? UiText.RoadUpgradeSummary(_roadUpgradeType, _roadEditSelection.Targets.Count) :
                        UiText.RoadUpgradeMessage(upgrade);
                    break;
                case PendingBuild.Terrain:
                    RequoteTerrainSelection();
                    ShowTerrainGhost();
                    cost = _terrainPlan.Cost;
                    _terrainLabel.text = UiText.TerrainTierLabel(_terrainTarget);
                    valid = _terrainPlan.Tiers.Count > 0;
                    message = UiText.TerraformIssue(_terrainPlan.Issue, valid);
                    break;
                default:
                    return false;
            }
            _confirmBuild.interactable = valid && !_buildViewOnly && !_city.IsBankrupt;
            _confirmBuildText.text = _pendingBuild is PendingBuild.Signal or PendingBuild.Terrain or PendingBuild.RoadUpgrade ? UiText.UiKitApply : UiText.UnifiedRampBuild;
            _adjustBuild.gameObject.SetActive(rotate);
            bool nudgeDiamond = _pendingBuild == PendingBuild.Diamond && _diamondAnchor.HasValue;
            if (_diamondPrevButton != null) _diamondPrevButton.gameObject.SetActive(nudgeDiamond);
            if (_diamondNextButton != null) _diamondNextButton.gameObject.SetActive(nudgeDiamond);
            _adjustBuildText.text = _placementFacings == 15 ? UiText.BuildTurn : UiText.BuildFront;
            _presentedBuildCost = cost;
            string price = UiText.Price(cost, false);
            _buildReviewText.text = message == null ? price : cost == 0 ? message : $"{message} · {price}";
            if (UsingDeepZoning && _pendingBuild == PendingBuild.Stroke) _buildReviewText.text += "\n" + UiText.BuildZoneLegend;
            if (_pendingBuild is PendingBuild.Stroke or PendingBuild.Curve or PendingBuild.Bridge)
                ShowConstructionDirections(valid);
            return _confirmBuild.interactable;
        }

        private LotIssue QuoteStrokeReview()
        {
            if (_stroke.Count == 0) return LotIssue.Unavailable;
            if (UsingDeepZoning)
                return _zoneBrushPlan.Count == 0 ? LotIssue.Road : _strokeOverBudget ? LotIssue.Funds : LotIssue.None;
            if (_strokeOverBudget && _activeTool == BuildTool.Road) return LotIssue.Funds;
            if (IsRailBuildTool)
                return !_city.TryQuoteRail(_railStroke, out _) ? LotIssue.Disconnected :
                    _strokeOverBudget ? LotIssue.Funds : LotIssue.None;
            if (IsZoneBuildTool(_activeTool) && ActiveFootprint.IsMultiTile) return _lotIssue;
            if (UsingWideAvenueTool)
                return _strokeOverBudget ? LotIssue.Funds :
                    _avenueBlocked ? LotIssue.Occupied : LotIssue.None;

            if (_activeTool == BuildTool.Road)
            {
                for (int i = 0; i < _stroke.Count; i++)
                {
                    Vector2Int tile = _stroke[i];
                    var existing = _city.GetCell(tile.x, tile.y);
                    if (existing.Type is not (CellType.Empty or CellType.Road)) return LotIssue.Occupied;
                    if (!CitySimulation.IsBuildable(tile.x, tile.y, CellType.Road)) return LotIssue.Slope;
                    if (_roadMarkers[i].sharedMaterial == _invalidPreviewMat &&
                        (existing.Type != CellType.Road || existing.RoadType != _activeRoadType ||
                            existing.IsBridge || existing.OverpassAxis != RoadConnections.None))
                        return LotIssue.Occupied;
                }
            }
            for (int i = 0; i < _stroke.Count; i++)
                if (_roadMarkers[i].sharedMaterial == _roadPreviewMat) return LotIssue.None;
            return _strokeOverBudget ? LotIssue.Funds : LotIssue.Occupied;
        }

        private bool CanPreviewRoadTile(int x, int z) =>
            _city.GetCell(x, z).Type is CellType.Empty or CellType.Road &&
            CitySimulation.IsBuildable(x, z, CellType.Road);

        private void ConfirmBuildReview()
        {
            int price = _presentedBuildCost, facing = _quotedTurns, terrainRevision = _terrainQuoteRevision;
            var station = _quotedStation;
            if (_buildViewOnly || !RefreshBuildReview()) return;
            var kind = _pendingBuild;
            if (price != _presentedBuildCost || kind == PendingBuild.Building && facing != _quotedTurns ||
                kind == PendingBuild.RoadsideStation && !station.Equals(_quotedStation) ||
                kind == PendingBuild.Terrain && terrainRevision != _terrainQuoteRevision)
            {
                ShowToast(UiText.BuildQuoteChanged, UiTheme.Warning, UiIcon.Info);
                return;
            }
            var nextAnchor = _pendingRoadEnd;
            var cell = _pendingBuildCell;
            bool success = kind switch
            {
                PendingBuild.Stroke => ApplyBuildStroke(),
                PendingBuild.Curve => ApplyReviewedCurve(out nextAnchor),
                PendingBuild.RoadUpgrade => ApplyReviewedRoadUpgrade(_presentedBuildCost),
                PendingBuild.Bridge => ApplyReviewedBridge(),
                PendingBuild.Building => _city.TryPlaceManualBuilding(cell.x, cell.y, StrokeType, _activeBuildingModel,
                    _quotedTurns, _activeTool == BuildTool.RailFreightStation, _activeBuildingStyle),
                PendingBuild.RoadsideStation => _city.TryPlaceRoadsideStation(_roadsidePointer),
                PendingBuild.Ramp => _rampAnchor is Vector2Int ramp &&
                    _city.TryBuildPresetRamp(ramp.x, ramp.y, _rampOnDeck, _activeTool == BuildTool.EntranceRamp),
                PendingBuild.Diamond => _diamondAnchor is Vector2Int diamond && _city.TryBuildDiamond(diamond.x, diamond.y),
                _ => false
            };
            if (kind == PendingBuild.Signal)
            {
                ToggleTrafficLight(cell);
                success = true;
            }
            if (kind == PendingBuild.Yard)
            {
                CancelGesture();
                PlaceContainerYard(cell);
                return;
            }
            if (kind == PendingBuild.Terrain)
            {
                ApplyTerrainSelection();
                return;
            }
            if (!success) return;
            RoadPoint? nextStreet = kind == PendingBuild.Curve && UsingFreeStreet ? _streetEnd : null;
            _cityDirty = true;
            if (kind is PendingBuild.Bridge or PendingBuild.Ramp or PendingBuild.Diamond) _audio?.PlayBridge();
            else if (kind is PendingBuild.Building or PendingBuild.RoadUpgrade or PendingBuild.RoadsideStation) _audio?.PlayBuild();
            CancelGesture();
            if (nextAnchor.HasValue) SetRoadAnchor(nextAnchor.Value, nextStreet);
            else ClearRoadAnchor();
            RefreshHUD();
        }

        private bool ApplyReviewedCurve(out Vector2Int? next)
        {
            Vector2Int end = _curvePreviewEnd.Value;
            var segment = RoadCurve(_roadAnchor.Value, end);
            bool built = _activeTool == BuildTool.Rail ? _city.TryBuildRailCurve(segment) :
                BuildingElevatedHighway ? _city.TryBuildElevatedHighway(segment, _highwayLevel, out _) :
                BuildRoadWithSlopeHint(() => _city.TryBuildSliderRoad(segment));
            next = built ? end : null;
            if (built)
            {
                ClearRoadBend();
                _audio?.PlayRoad();
            }
            return built;
        }

        private bool ApplyReviewedBridge()
        {
            Vector2Int start = _bridgeStart.Value;
            return BuildingAvenueOverpass ? _city.TryBuildAvenueOverpass(start.x, start.y, _bridgeEnd.x, _bridgeEnd.y) :
                BuildingOverpass ? _city.TryBuildOverpass(start.x, start.y, _bridgeEnd.x, _bridgeEnd.y) :
                _city.TryBuildBridge(start.x, start.y, _bridgeEnd.x, _bridgeEnd.y, _activeRoadType);
        }
    }
}
