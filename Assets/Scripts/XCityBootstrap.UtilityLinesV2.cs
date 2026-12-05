using UnityEngine;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private UtilityAnchor _utilityStartV2, _utilityEndV2;
        private readonly Vec3[] _utilityPathV2 = new Vec3[2];
        private bool UtilityLineToolV2 => _activeTool is BuildTool.WaterPipe or BuildTool.PowerLine;
        private UtilityLineKind ActiveUtilityLineV2 => _activeTool == BuildTool.WaterPipe ? UtilityLineKind.WaterPipe : UtilityLineKind.PowerLine;

        private bool SnapUtilityLineV2(Vec3 point, out UtilityAnchor anchor, out Vec3 snapped) =>
            _worldV2.City.Economy.Utilities.TrySnapLine(ActiveUtilityLineV2, point, 8, out anchor, out snapped);

        private void PreviewUtilityLineV2(Vec3 point)
        {
            bool wasSnapped = _utilityEndV2.Kind != UtilityAnchorKind.None;
            bool snapped = SnapUtilityLineV2(point, out _utilityEndV2, out var end);
            if (_endV2.HasValue && Vec3.DistanceSq(_endV2.Value, end) == 0 && snapped == wasSnapped) return;
            _endV2 = end;
            SetUtilityGuideV2(null, snapped ? UtilityGuideColor(ActiveUtilityLineV2) : MapPresentationColors.Danger);
        }

        private void EndUtilityLineGestureV2(Vector2 screenPoint)
        {
            if (!_startV2.HasValue)
            {
                ShowToast(UiText.UtilityLineNeedsAnchor, ChipKind.Warning, UiIcon.Info);
                CancelWorldGestureV2();
                return;
            }
            if (!_waitingForEndV2 && !IsPanMovement(screenPoint))
            {
                WaitForUtilityEndV2();
                return;
            }
            if (!GroundV2(screenPoint, out var point) || !SnapUtilityLineV2(point, out _utilityEndV2, out var end))
            {
                ShowToast(UiText.UtilityLineNeedsAnchor, ChipKind.Warning, UiIcon.Info);
                WaitForUtilityEndV2();
                return;
            }
            _endV2 = end;
            _utilityPathV2[0] = _startV2.Value;
            _utilityPathV2[1] = end;
            var economy = _worldV2.City.Economy;
            var kind = ActiveUtilityLineV2;
            var line = economy.Utilities.QuoteLine(kind, _utilityStartV2, _utilityEndV2, _utilityPathV2);
            if (line == null)
            {
                string message = UtilityLineV2.Distance(_utilityPathV2[0], end) < UtilityLineV2.MinimumLength
                    ? UiText.UtilityLineTooShort : UiText.UtilityLineNeedsAnchor;
                ShowToast(message, ChipKind.Warning, UiIcon.Info);
                WaitForUtilityEndV2();
                return;
            }
            _waitingForEndV2 = false;
            SetShown(_cancelAnchorV2, false);
            int price = UtilityLineV2.Price(kind, line.Length);
            bool affordable = price <= economy.AvailableFunds;
            SetUtilityGuideV2(line, affordable ? UtilityGuideColor(kind) : MapPresentationColors.Danger);
            string label = UiText.UtilityLineReview(line.Length, price, DescribeUtilityAnchorV2(line.Start, kind), DescribeUtilityAnchorV2(line.End, kind));
            if (!affordable) label += " · " + UiText.RoadFailure(RoadBuildFailure.InsufficientFunds);
            ShowSiteReviewV2(label, affordable, ConfirmUtilityLineV2);
        }

        private void WaitForUtilityEndV2()
        {
            _waitingForEndV2 = true;
            _endV2 = null;
            ShowAnchorV2();
            RefreshHudV2();
        }

        private void ConfirmUtilityLineV2()
        {
            var economy = _worldV2.City.Economy;
            if (economy.TryBuildUtilityLine(ActiveUtilityLineV2, _utilityStartV2, _utilityEndV2, _utilityPathV2,
                out _, out var undo, out var redo))
            {
                _worldV2.RememberUtilityChange(undo, redo);
                XCityHaptics.Build();
                _cityDirty = true;
                CancelWorldGestureV2();
                RefreshHudV2();
                return;
            }
            var line = economy.Utilities.QuoteLine(ActiveUtilityLineV2, _utilityStartV2, _utilityEndV2, _utilityPathV2);
            string message = line == null ? UiText.UtilityLineNeedsAnchor : UiText.RoadFailure(RoadBuildFailure.InsufficientFunds);
            ShowToast(message, ChipKind.Warning, UiIcon.Info);
            CancelWorldGestureV2();
        }

        private string DescribeUtilityAnchorV2(UtilityAnchor anchor, UtilityLineKind kind)
        {
            var city = _worldV2.City;
            string name = anchor.Kind switch
            {
                UtilityAnchorKind.RoadEdge when city.Roads.TryGetEdge(anchor.Entity, out var edge) => UiText.RoadKind(edge.Kind),
                UtilityAnchorKind.Building when city.Buildings.TryGet(anchor.Entity, out var building) => BuildingCatalog.Get(building.Model).Name,
                _ => UiText.UtilityLineName(kind)
            };
            return UiText.UtilityAnchorLabel(anchor, name);
        }

        private static Color UtilityGuideColor(UtilityLineKind kind) => kind == UtilityLineKind.WaterPipe ? MapPresentationColors.MapTeal : MapPresentationColors.Warning;

        private void SetUtilityGuideV2(UtilityLineV2 path, Color color)
        {
            var guide = ReviewGuideV2(color);
            guide.loop = false;
            int spans = path == null ? 1 : path.PointCount - 1;
            int count = 1;
            for (int i = 0; i < spans; i++) count += SampleCount(i);
            if (guide.positionCount != count) guide.positionCount = count;
            int vertex = 0;
            Add(Point(0));
            for (int i = 0; i < spans; i++)
            {
                int samples = SampleCount(i);
                for (int p = 1; p <= samples; p++) Add(Vec3.Lerp(Point(i), Point(i + 1), p / (float)samples));
            }

            Vec3 Point(int index) => path != null ? path.Point(index) : (index == 0 ? _startV2.Value : _endV2.Value);
            int SampleCount(int index) => path == null ? 64 : Mathf.Max(1, Mathf.CeilToInt(UtilityLineV2.Distance(Point(index), Point(index + 1)) / 5));
            void Add(Vec3 p)
            {
                float ground = _worldV2.City.Terrain.SampleHeight(p.X, p.Z);
                guide.SetPosition(vertex++, new Vector3(p.X, Mathf.Max(0, ground) + .45f, p.Z));
            }
        }

        private void ReviewUtilityLineRemovalV2(UtilityLineV2 line)
        {
            SetUtilityGuideV2(line, MapPresentationColors.Danger);
            ReviewDemolitionV2(UiText.UtilityLineTarget(line), () => _worldV2.RemoveUtilityLine(line.Id));
        }
    }
}
