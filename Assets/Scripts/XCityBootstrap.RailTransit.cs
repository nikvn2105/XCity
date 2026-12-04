using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<(int X, int Z)> _railStroke = new List<(int, int)>();
        private readonly List<(int X, int Z)> _parallelRailPreview = new List<(int, int)>();
        private TrainSystem _trains;
        private bool IsRailRouteTool => _activeTool is BuildTool.RailPassengerRoute or BuildTool.RailFreightRoute;
        private bool IsRailBuildTool => _activeTool == BuildTool.Rail;

        private void RefreshRailStroke()
        {
            HideStreetPreview();
            _railStroke.Clear();
            foreach (var point in _stroke) _railStroke.Add((point.x, point.y));
            bool valid = _city.TryQuoteRail(_railStroke, out _strokeCost);
            _strokeOverBudget = _strokeCost > _city.Money;
            if (!valid) _strokeCost = 0;
            var material = valid && !_strokeOverBudget ? _roadPreviewMat : _invalidPreviewMat;
            foreach (var cell in _stroke)
                ShowStreetPreview(_avenuePreviewCount++, cell, material, PreviewRise(cell));

        }

        private void RefreshRailStationPreview(Vector2Int anchor)
        {
            HideStreetPreview();
            bool fits = _city.TryQuoteThroughRailStation(anchor.x, anchor.y, out var facing);
            _strokeCost = fits ? CitySimulation.RailStationCost : 0;
            _strokeOverBudget = _strokeCost > _city.Money;
            if (!fits)
            {
                ShowStreetPreview(_avenuePreviewCount++, anchor, _invalidPreviewMat, PreviewRise(anchor));
                return;
            }
            for (int i = 0; i < 6; i++)
            {
                var (x, z) = CitySimulation.RailStationTile(anchor.x, anchor.y, facing, i);
                var tile = new Vector2Int(x, z);
                ShowStreetPreview(_avenuePreviewCount++, tile, _strokeOverBudget ? _invalidPreviewMat : _roadPreviewMat,
                    PreviewRise(tile));
            }
        }

        private readonly List<int> _containerYardOwners = new List<int>();
        private Vector2Int? _containerYardDraft;
        private int _containerYardOwnerChoice;
        private GameObject _containerYardChoicePanel;
        private Text _containerYardChoiceLabel;

        private bool UsingContainerYard => _activeTool is BuildTool.RailYard or BuildTool.PortYard;
        private bool UsingPortYard => _activeTool == BuildTool.PortYard;
        private int ContainerYardCost => UsingPortYard ? CitySimulation.PortYardCost : CitySimulation.RailYardCost;

        private void FindContainerYardOwners(Vector2Int anchor)
        {
            if (UsingPortYard) _city.PortYardOwners(anchor.x, anchor.y, _containerYardOwners);
            else _city.RailYardOwners(anchor.x, anchor.y, _containerYardOwners);
        }

        private void PreviewContainerYard(Vector2Int anchor, bool showOwner = false)
        {
            HideStreetPreview();
            FindContainerYardOwners(anchor);
            _strokeCost = _containerYardOwners.Count > 0 ? ContainerYardCost : 0;
            _strokeOverBudget = _strokeCost > _city.Money;
            bool valid = _containerYardOwners.Count > 0 && !_strokeOverBudget && !_city.IsBankrupt;
            int owner = _containerYardOwners.Count == 0 ? -1 :
                _containerYardOwners[showOwner ? _containerYardOwnerChoice % _containerYardOwners.Count : 0];
            ShowContainerYardGhost(anchor, valid, owner);
            if (!showOwner || owner < 0) return;
            int x = owner / GridSize, z = owner % GridSize;
            _containerYardChoiceLabel.text = UiText.ContainerYardOwner(UsingPortYard, x, z,
                _containerYardOwnerChoice % _containerYardOwners.Count + 1, _containerYardOwners.Count);
            if (UsingPortYard)
            {
                BuildingLot lot = _city.GetBuildingLot(x, z);
                for (int tx = lot.MinX; tx < lot.MinX + lot.Width; tx++)
                for (int tz = lot.MinZ; tz < lot.MinZ + lot.Depth; tz++)
                {
                    var tile = new Vector2Int(tx, tz);
                    ShowStreetPreview(_avenuePreviewCount++, tile, _roadPreviewMat, PreviewRise(tile));
                }
                return;
            }
            var facing = _city.GetCell(x, z).RailStationFacing;
            for (int i = 0; i < 6; i++)
            {
                var (tx, tz) = CitySimulation.RailStationTile(x, z, facing, i);
                var tile = new Vector2Int(tx, tz);
                ShowStreetPreview(_avenuePreviewCount++, tile, _roadPreviewMat, PreviewRise(tile));
            }
        }

        private void PlaceContainerYard(Vector2Int anchor)
        {
            FindContainerYardOwners(anchor);
            if (_containerYardOwners.Count == 0 || _city.Money < ContainerYardCost)
            {
                ShowToast(_containerYardOwners.Count == 0
                        ? UsingPortYard ? UiText.PortYardHint : UiText.RailYardHint : UiText.MetroCannotAfford,
                    UiTheme.Warning, UiIcon.Info);
                return;
            }
            if (_containerYardOwners.Count == 1)
            {
                FinishContainerYard(anchor, _containerYardOwners[0]);
                return;
            }
            _containerYardDraft = anchor;
            _containerYardOwnerChoice = 0;
            EnsureContainerYardPicker();
            _containerYardChoicePanel.SetActive(true);
            PreviewContainerYard(anchor, showOwner: true);
        }

        private void EnsureContainerYardPicker()
        {
            if (_containerYardChoicePanel != null) return;
            _containerYardChoicePanel = CreatePanel(_safeAreaRoot, "ContainerYardOwner", Vector2.one, Vector2.one,
                new Vector2(-340, -248), new Vector2(-14, -112), UiTheme.Panel);
            Transform panel = _containerYardChoicePanel.transform;
            _containerYardChoiceLabel = BuildLabel(panel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(12, 72), new Vector2(-12, -12));
            Add(UiText.ChangeYardOwner, 12, 116, () =>
            {
                if (!_containerYardDraft.HasValue) return;
                _containerYardOwnerChoice++;
                PreviewContainerYard(_containerYardDraft.Value, showOwner: true);
            });
            Add("Xây bãi", 122, 224, () =>
            {
                if (!_containerYardDraft.HasValue || _containerYardOwners.Count == 0) return;
                FinishContainerYard(_containerYardDraft.Value, _containerYardOwners[_containerYardOwnerChoice % _containerYardOwners.Count]);
                CancelContainerYardChoice();
            });
            Add("Hủy", 230, 313, CancelContainerYardChoice);

            void Add(string label, int left, int right, UnityAction action)
            {
                var button = BuildButton(panel, label, Vector2.zero, Vector2.zero,
                    new Vector2(left, 12), new Vector2(right, 12 + UiTheme.MinTouch));
                BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                button.onClick.AddListener(action);
            }
        }

        private void FinishContainerYard(Vector2Int anchor, int owner)
        {
            bool placed = UsingPortYard ? _city.TryBuildPortYard(anchor.x, anchor.y, owner) :
                _city.TryBuildRailYard(anchor.x, anchor.y, owner);
            if (!placed) return;
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void CancelContainerYardChoice()
        {
            if (!_containerYardDraft.HasValue) return;
            _containerYardDraft = null;
            if (_containerYardChoicePanel != null) _containerYardChoicePanel.SetActive(false);
            if (_constructionGhostRenderer != null) _constructionGhostRenderer.enabled = false;
            HideStreetPreview();
        }

        private bool BuildRailStroke()
        {
            if (_city.TryBuildRail(_railStroke)) return true;
            ShowToast(UiText.RailTrackBlocked, UiTheme.Warning, UiIcon.Info);
            return false;
        }
    }
}
