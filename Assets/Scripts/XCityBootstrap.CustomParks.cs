using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<int> _parkTiles = new List<int>(CitySimulation.MaxCustomParkArea + 1);
        private readonly List<LineRenderer> _parkPreview = new List<LineRenderer>(CitySimulation.MaxCustomParkArea + 1);
        private Vector2Int? _lastParkTile;
        private GameObject _parkPanel;
        private Text _parkQuote;
        private Button _parkConfirm, _parkClear;
        private LineRenderer _parkGate;

        private static bool IsCustomParkTool(BuildTool tool) => tool is BuildTool.CustomPark or BuildTool.CustomPlaza;
        private static BuildingModel CustomParkModel(BuildTool tool) =>
            tool == BuildTool.CustomPlaza ? BuildingModel.Plaza : BuildingModel.SmallPark;

        private void SampleCustomPark(Vector2 position)
        {
            if (!TryGetCell(position, out var cell, allowWater: true))
            {
                _lastParkTile = null;
                return;
            }
            Vector2Int previous = _lastParkTile ?? cell;
            _lastParkTile = cell;
            bool changed = Add(previous);
            while (previous != cell && _parkTiles.Count <= CitySimulation.MaxCustomParkArea)
            {
                int dx = cell.x - previous.x, dz = cell.y - previous.y;
                if (Mathf.Abs(dx) >= Mathf.Abs(dz)) previous.x += dx > 0 ? 1 : -1;
                else previous.y += dz > 0 ? 1 : -1;
                changed |= Add(previous);
            }
            if (changed) RefreshCustomParkPreview();

            bool Add(Vector2Int p)
            {
                int index = CitySimulation.CellIndex(p.x, p.y);
                if (_parkTiles.Count > CitySimulation.MaxCustomParkArea || _parkTiles.Contains(index)) return false;
                _parkTiles.Add(index);
                return true;
            }
        }

        private void SetupCustomParkPanel()
        {
            _parkPanel = CreatePanel(_safeAreaRoot, "CustomParkPlacement", new Vector2(.12f, 0), new Vector2(1f, 0),
                new Vector2(0, BuildBarTop + 6f), new Vector2(-BuildPanelRightInset, BuildBarTop + 120f), UiTheme.PanelSolid);
            UiTheme.Round(_parkPanel.GetComponent<Image>(), 10f);
            _parkQuote = BuildLabel(_parkPanel.transform, "", UiTheme.SmallSize, new Vector2(0, .45f), Vector2.one,
                new Vector2(10, 2), new Vector2(-10, -3));
            var row = BuildRect(_parkPanel.transform, "Buttons", Vector2.zero, new Vector2(1, .45f),
                new Vector2(8, 4), new Vector2(-8, -2));
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            _parkClear = DistrictButton(row, UiText.CustomParkClear, () =>
            {
                ClearCustomParkSelection();
                RefreshCustomParkPreview();
            });
            _parkConfirm = DistrictButton(row, UiText.CustomParkConfirm, ConfirmCustomPark);
            _parkGate = CreateMapLine("ParkGatePreview", UiTheme.MapTeal, .23f);
            _parkGate.positionCount = 4;
        }

        private void ClearCustomParkSelection()
        {
            _parkTiles.Clear();
            _lastParkTile = null;
            if (_parkPanel == null) return;
            _parkPanel.SetActive(false);
            _parkGate.enabled = false;
            foreach (var line in _parkPreview) line.enabled = false;
        }

        private void ConfirmCustomPark()
        {
            if (!IsCustomParkTool(_activeTool) || !_city.TryBuildCustomPark(_parkTiles, CustomParkModel(_activeTool)))
            {
                RefreshCustomParkPreview();
                return;
            }
            ClearCustomParkSelection();
            _cityDirty = true;
            _audio?.PlayBuild();
            RefreshHUD();
        }

        private void RefreshCustomParkPreview()
        {
            if (!IsCustomParkTool(_activeTool)) return;
            if (_parkPanel == null) SetupCustomParkPanel();
            _parkPanel.SetActive(!MainMenuOpen);
            var quote = _city.QuoteCustomPark(_parkTiles, CustomParkModel(_activeTool));
            _parkQuote.text = UiText.CustomParkPlacement(quote);
            _parkClear.interactable = _parkTiles.Count > 0;
            _parkConfirm.interactable = quote.Issue == CustomParkIssue.None;
            Color color = quote.Issue == CustomParkIssue.None ? UiTheme.Residential : UiTheme.Warning;
            for (int i = 0; i < _parkTiles.Count; i++)
            {
                if (i == _parkPreview.Count)
                {
                    var outline = CreateMapLine("ParkTilePreview", color, .13f);
                    outline.loop = true;
                    outline.positionCount = 4;
                    _parkPreview.Add(outline);
                }
                var line = _parkPreview[i];
                int x = _parkTiles[i] / GridSize, z = _parkTiles[i] % GridSize;
                line.startColor = line.endColor = color;
                line.SetPosition(0, ParkPoint(x, z, .04f, .04f));
                line.SetPosition(1, ParkPoint(x, z, .96f, .04f));
                line.SetPosition(2, ParkPoint(x, z, .96f, .96f));
                line.SetPosition(3, ParkPoint(x, z, .04f, .96f));
                line.enabled = !MainMenuOpen;
            }
            for (int i = _parkTiles.Count; i < _parkPreview.Count; i++) _parkPreview[i].enabled = false;

            _parkGate.enabled = quote.Gate >= 0 && !MainMenuOpen;
            if (!_parkGate.enabled) return;
            int gx = quote.Gate / GridSize, gz = quote.Gate % GridSize;
            var (dx, dz) = RoadGraph.Offset(quote.GateSide);
            var head = new Vector2(.5f + dx * .45f, .5f + dz * .45f);
            var wing = new Vector2(-dz, dx) * .22f;
            var stem = new Vector2(dx, dz) * .24f;
            SetGate(0, head - stem + wing);
            SetGate(1, head);
            SetGate(2, head - stem - wing);
            SetGate(3, head - stem + wing);

            void SetGate(int index, Vector2 p) => _parkGate.SetPosition(index, ParkPoint(gx, gz, p.x, p.y) + Vector3.up * .12f);
        }

        private static Vector3 ParkPoint(int x, int z, float u, float v) =>
            new Vector3((x + u) * CellSize,
                (WorldTerrain.IsLand(x, z) ? WorldTerrain.GetSurface(x, z).Sample(u, v) : BridgeProfile.WaterSurface) + .2f,
                (z + v) * CellSize);
    }
}
