using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private float _terrainBrushSizeV2 = 12f;
        private float _terrainStrengthV2 = 1f;
        private float? _terrainLevelTargetV2;
        private readonly List<Vec2> _terrainPointsV2 = new List<Vec2>(128);
        private TerrainGhostPreviewV2 _terrainGhostV2;
        private Vec2? _terrainSlopeEndV2;
        private bool _terrainStrokeMovedV2;
        private bool _terrainSampledLevelV2;

        private Glass _terrainControlsV2;
        private VisualElement _terrainLevelRowV2;
        private Button _terrainLevelUpV2, _terrainLevelDownV2;
        private Label _terrainLevelLabelV2, _terrainLiveLabelV2;
        private (int Height, int Delta, int Grade, int Rise, int Target, BuildTool Tool)? _terrainReadingV2;
        private ToolReview _terrainReviewV2;
        private (bool Changes, int Price, bool Affordable)? _terrainReviewReadingV2;

        private void RefreshTerrainControlsV2()
        {
            bool show = IsTerraformAction(_activeTool) && !ViewingMap && ToolControlsVisible;
            if (show) _terrainGhostV2 ??= new TerrainGhostPreviewV2(transform, _vertexColorMat);
            if (show && _terrainControlsV2 == null)
            {
                _terrainControlsV2 = XUi.Panel();
                _terrainControlsV2.AddToClassList("x-terrain-controls");
                var size = new Slider(UiText.TerrainBrushSize(_terrainBrushSizeV2), 8f, 40f)
                    { value = _terrainBrushSizeV2 };
                size.AddToClassList("x-tool-review__curve");
                size.RegisterValueChangedCallback(change =>
                {
                    float snapped = Mathf.Round(change.newValue);
                    size.SetValueWithoutNotify(snapped);
                    if (snapped == _terrainBrushSizeV2) return;
                    _terrainBrushSizeV2 = snapped;
                    size.label = UiText.TerrainBrushSize(snapped);
                    RequoteTerrainStrokeV2();
                });
                _terrainControlsV2.Add(size);
                var strength = new Slider(UiText.TerrainStrength(_terrainStrengthV2), .25f, 2f)
                    { value = _terrainStrengthV2 };
                strength.AddToClassList("x-tool-review__curve");
                strength.RegisterValueChangedCallback(change =>
                {
                    float snapped = Mathf.Round(change.newValue * 4f) * .25f;
                    strength.SetValueWithoutNotify(snapped);
                    if (snapped == _terrainStrengthV2) return;
                    _terrainStrengthV2 = snapped;
                    strength.label = UiText.TerrainStrength(snapped);
                    RequoteTerrainStrokeV2();
                });
                _terrainControlsV2.Add(strength);

                _terrainLevelRowV2 = HudBox("x-terrain-level");
                _terrainLevelRowV2.AddToClassList("x-tool-review__row");
                _terrainLevelLabelV2 = HudText("", XUi.Caption, "x-terrain-level__target");
                _terrainLevelRowV2.Add(_terrainLevelLabelV2);
                _terrainLevelDownV2 = XUi.Button(UiText.TerrainLevelDown, () => AdjustTerrainLevelV2(-1), ButtonKind.Secondary);
                _terrainLevelUpV2 = XUi.Button(UiText.TerrainLevelUp, () => AdjustTerrainLevelV2(1), ButtonKind.Secondary);
                _terrainLevelDownV2.tooltip = UiText.TerrainLevelStep(-TerrainToolRules.LevelStep);
                _terrainLevelUpV2.tooltip = UiText.TerrainLevelStep(TerrainToolRules.LevelStep);
                _terrainLevelRowV2.Add(_terrainLevelDownV2);
                _terrainLevelRowV2.Add(_terrainLevelUpV2);
                _terrainControlsV2.Add(_terrainLevelRowV2);
                _hud.Add(_terrainControlsV2);
                UpdateTerrainLevelLabelV2();
            }

            SetShown(_terrainControlsV2, show);
            SetShown(_terrainLevelRowV2, show && _activeTool == BuildTool.LevelTerrain);
        }

        private void UpdateTerrainLevelLabelV2()
        {
            if (_terrainLevelLabelV2 == null) return;
            bool hasTarget = _terrainLevelTargetV2.HasValue;
            _terrainLevelLabelV2.text = hasTarget
                ? UiText.TerrainLevelTarget(_terrainLevelTargetV2.Value) : UiText.TerrainSampleTarget;
            _terrainLevelUpV2.SetEnabled(hasTarget);
            _terrainLevelDownV2.SetEnabled(hasTarget);
        }

        private void AdjustTerrainLevelV2(int steps)
        {
            if (!_terrainLevelTargetV2.HasValue) return;
            _terrainLevelTargetV2 = TerrainToolRules.AdjustLevelTarget(_terrainLevelTargetV2.Value, steps);
            UpdateTerrainLevelLabelV2();
            RequoteTerrainStrokeV2();
        }

        private void BeginTerrainStrokeV2(Vec3 point, Vector2 screen)
        {
            var center = CityWorldV2.Flat(point);
            if (_activeTool == BuildTool.LevelTerrain && !_terrainLevelTargetV2.HasValue)
            {
                _terrainLevelTargetV2 = point.Y;
                UpdateTerrainLevelLabelV2();
            }

            _terrainPointsV2.Add(center);
            RequoteTerrainStrokeV2();
            UpdateTerrainLiveLabelV2(point, screen);
        }

        private void ContinueTerrainStrokeV2(Vector2 screen)
        {
            if (screen == _lastPointerPos) return;
            _lastPointerPos = screen;
            _terrainStrokeMovedV2 |= IsPanMovement(screen);
            if (IsPointerOverUI(screen) || !GroundV2(screen, out var point))
            {
                SetShown(_terrainLiveLabelV2, false);
                return;
            }

            var center = CityWorldV2.Flat(point);
            bool newSample = Vec2.DistanceSq(_terrainPointsV2[_terrainPointsV2.Count - 1], center) > 16f;
            if (newSample)
                _terrainPointsV2.Add(center);
            if (newSample || _activeTool == BuildTool.SlopeTerrain)
            {
                _terrainSlopeEndV2 = newSample ? null : center;
                RequoteTerrainStrokeV2();
            }
            UpdateTerrainLiveLabelV2(point, screen);
        }

        private void EndTerrainStrokeV2(Vector2 screen)
        {
            _terrainStrokeMovedV2 |= IsPanMovement(screen);
            TrySampleTerrainLevelV2();
            SetShown(_terrainLiveLabelV2, false);
            if (_terrainPointsV2.Count == 0 || (_terrainSampledLevelV2 && !_terrainStrokeMovedV2) ||
                !GroundV2(screen, out var point))
            {
                ClearTerrainStrokeV2();
                return;
            }
            var center = CityWorldV2.Flat(point);
            _terrainSlopeEndV2 = null;
            if (Vec2.DistanceSq(_terrainPointsV2[_terrainPointsV2.Count - 1], center) > 0f)
                _terrainPointsV2.Add(center);
            RequoteTerrainStrokeV2();
            ShowTerrainReviewV2();
        }

        private bool TrySampleTerrainLevelV2()
        {
            if (_activeTool != BuildTool.LevelTerrain || _terrainSampledLevelV2 || _terrainStrokeMovedV2 ||
                _terrainPointsV2.Count == 0 || Time.unscaledTime - _gestureBeginTime < LongPressSeconds) return false;
            _terrainLevelTargetV2 = TerrainToolRules.SampleTargetHeight(_worldV2.City.Terrain, _terrainPointsV2[0]);
            _terrainSampledLevelV2 = true;
            UpdateTerrainLevelLabelV2();
            RequoteTerrainStrokeV2();
            return true;
        }

        private void RequoteTerrainStrokeV2()
        {
            if (_terrainPointsV2.Count == 0) return;
            _terrainGhostV2 ??= new TerrainGhostPreviewV2(transform, _vertexColorMat);
            var terrain = _worldV2.City.Terrain;
            var first = _terrainPointsV2[0];
            float start = _startV2?.Y ?? TerrainToolRules.SampleTargetHeight(terrain, first);
            float target = _activeTool == BuildTool.LevelTerrain ? _terrainLevelTargetV2 ?? start : start;
            if (_terrainSlopeEndV2.HasValue) _terrainPointsV2.Add(_terrainSlopeEndV2.Value);
            _terrainGhostV2.UpdatePreview(terrain, _terrainPointsV2, _terrainBrushSizeV2,
                CityWorldV2.ToTerraformMode(_activeTool), target, strengthScale: _terrainStrengthV2);
            if (_terrainSlopeEndV2.HasValue) _terrainPointsV2.RemoveAt(_terrainPointsV2.Count - 1);
            if (_terrainReviewV2?.Open == true) RefreshTerrainReviewV2();
        }

        private void UpdateTerrainLiveLabelV2(Vec3 point, Vector2 screen)
        {
            if (_terrainLiveLabelV2 == null)
            {
                _terrainLiveLabelV2 = HudText("", XUi.Caption, "x-terrain-live");
                _hud.Add(_terrainLiveLabelV2);
            }

            float height = _terrainGhostV2.Buffer.SamplePredictedHeight(_worldV2.City.Terrain, point.X, point.Z);
            float rise = _startV2.HasValue ? point.Y - _startV2.Value.Y : 0f;
            float distance = (CityWorldV2.Flat(point) - _terrainPointsV2[0]).Length;
            var reading = (Height: Mathf.RoundToInt(height * 10f), Delta: Mathf.RoundToInt((height - point.Y) * 10f),
                Grade: _activeTool == BuildTool.SlopeTerrain ? Mathf.RoundToInt(TerrainToolRules.SlopePercent(rise, distance) * 10f) : 0,
                Rise: _activeTool == BuildTool.SlopeTerrain ? Mathf.RoundToInt(rise * 10f) : 0,
                Target: _activeTool == BuildTool.LevelTerrain ? Mathf.RoundToInt(_terrainLevelTargetV2.GetValueOrDefault() * 100f) : 0,
                Tool: _activeTool);
            if (_terrainReadingV2 != reading)
            {
                _terrainReadingV2 = reading;
                string heightText = UiText.TerrainLiveHeight(reading.Height, reading.Delta);
                _terrainLiveLabelV2.text = _activeTool switch
                {
                    BuildTool.LevelTerrain => heightText + "\n" + UiText.TerrainLevelTarget(reading.Target * .01f),
                    BuildTool.SlopeTerrain => heightText + "\n" + UiText.TerrainLiveSlope(reading.Grade, reading.Rise),
                    _ => heightText
                };
            }

            var panel = _hud.panel;
            if (panel == null) return;
            var anchor = _hud.WorldToLocal(RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y)));
            float width = _hud.layout.width;
            float heightLimit = _hud.layout.height;
            const float badgeWidth = 198f;
            float left = anchor.x + 20f;
            if (left + badgeWidth > width) left = anchor.x - badgeWidth - 20f;
            _terrainLiveLabelV2.transform.position = new Vector3(
                Mathf.Clamp(left, 4f, Mathf.Max(4f, width - badgeWidth - 4f)),
                Mathf.Clamp(anchor.y - 58f, 4f, Mathf.Max(4f, heightLimit - 48f)), 0f);
            SetShown(_terrainLiveLabelV2, true);
        }

        private void ShowTerrainReviewV2()
        {
            if (_terrainReviewV2 == null)
            {
                _terrainReviewV2 = new ToolReview(_hud, UiText.UiKitApply, ConfirmTerrainV2, CancelWorldGestureV2);
                _terrainReviewV2.Root.AddToClassList("x-terrain-review");
            }
            RefreshTerrainReviewV2();
        }

        private void RefreshTerrainReviewV2()
        {
            var preview = _terrainGhostV2.Buffer;
            var economy = _worldV2.City.Economy;
            int price = economy.TerraformPrice(preview);
            var reading = (Changes: preview.HasChanges, Price: price, Affordable: price <= economy.AvailableFunds);
            if (_terrainReviewReadingV2 == reading) return;
            _terrainReviewReadingV2 = reading;
            _terrainReviewV2.Show(reading.Changes ? UiText.TerrainReviewPrice(reading.Price, reading.Affordable) : UiText.TerrainNoChanges,
                reading.Changes && reading.Affordable);
        }

        private void UpdateTerrainToolV2()
        {
            if (_activeTool == BuildTool.LevelTerrain && _isDragging && !_waitForTouchRelease &&
                !WorldInputModalOpen && TrySampleTerrainLevelV2() && _startV2.HasValue)
                UpdateTerrainLiveLabelV2(_startV2.Value, _lastPointerPos);
            if (_terrainReviewV2?.Open != true) return;
            if (!_terrainGhostV2.Buffer.IsCurrentFor(_worldV2.City.Terrain)) RequoteTerrainStrokeV2();
            else RefreshTerrainReviewV2();
        }

        private void ConfirmTerrainV2()
        {
            if (!_terrainGhostV2.Buffer.IsCurrentFor(_worldV2.City.Terrain))
            {
                RequoteTerrainStrokeV2();
                return;
            }
            if (!_worldV2.Terraform(_terrainGhostV2.Buffer))
            {
                RefreshTerrainReviewV2();
                return;
            }
            CancelWorldGestureV2();
        }

        private void ClearTerrainStrokeV2()
        {
            _terrainPointsV2.Clear();
            _terrainSlopeEndV2 = null;
            _terrainStrokeMovedV2 = _terrainSampledLevelV2 = false;
            _terrainGhostV2?.Clear();
            SetShown(_terrainLiveLabelV2, false);
            _terrainReviewV2?.Hide();
            _terrainReviewReadingV2 = null;
        }
    }
}
