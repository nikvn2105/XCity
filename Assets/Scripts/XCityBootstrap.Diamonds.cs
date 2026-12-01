using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector2Int? _diamondAnchor;
        private DiamondQuote _diamondQuote;
        private int _diamondPreviewCount;

        private void PreviewDiamond(Vector2 screen)
        {
            if (!TryGetCell(screen, out var cell, allowWater: true)) { ClearDiamondPreview(); return; }
            if (_diamondAnchor == cell) return;
            ClearDiamondPreview();
            _diamondAnchor = cell;
            _diamondQuote = _city.QuoteDiamond(cell.x, cell.y, out var plan);
            Material material = _diamondQuote == DiamondQuote.Ready ? _roadPreviewMat : _invalidPreviewMat;
            if (plan == null)
                ShowStreetPreview(_diamondPreviewCount++, cell, material, PreviewRise(cell));
            else
                foreach (int key in plan.Tiles)
                {
                    var tile = new Vector2Int(key / GridSize, key % GridSize);
                    float height = plan.TryBridgeProfile(tile.x, tile.y, out var deck) ? deck.Middle : PreviewRise(tile);
                    ShowStreetPreview(_diamondPreviewCount++, tile, material, height);
                }
            RefreshHUD();
        }

        private void ClearDiamondPreview()
        {
            if (_diamondPreviewCount != 0) HideStreetPreview();
            _diamondPreviewCount = 0;
            _diamondAnchor = null;
        }

        private void FinishDiamond(Vector2 position)
        {
            if (!_isDragging || IsPointerOverUI(position)) return;
            PreviewDiamond(position);
            if (!_diamondAnchor.HasValue) return;
            var cell = _diamondAnchor.Value;
            if (_diamondQuote != DiamondQuote.Ready || !_city.TryBuildDiamond(cell.x, cell.y))
            {
                ShowToast(UiText.DiamondError(_city.QuoteDiamond(cell.x, cell.y, out _)), UiTheme.Warning, UiIcon.Info);
                return;
            }
            _cityDirty = true;
            _audio?.PlayBridge();
        }
    }
}
