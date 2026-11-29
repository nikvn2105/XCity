using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly Dictionary<int, byte> _plannedTerraform = new Dictionary<int, byte>(PreviewPoolCapacity);

        private static bool IsTerraformAction(BuildTool tool) =>
            tool is BuildTool.RaiseTerrain or BuildTool.LowerTerrain or BuildTool.LevelTerrain;

        private TerrainTool SelectedTerrainTool => _activeTool switch
        {
            BuildTool.RaiseTerrain => TerrainTool.Raise,
            BuildTool.LowerTerrain => TerrainTool.Lower,
            _ => TerrainTool.Level
        };

        // Terrain tools work on the rectangle between the first touch and the finger, not on the drag path,
        // so a whole building pad can be raised, lowered or levelled in one stroke. The first cell stays
        // first: Level flattens everything to its tier.
        private const int MaxTerraformSide = 16; // 16 x 16 = the preview pool size

        private void AddTerraformRectangle(Vector2Int origin, Vector2Int corner)
        {
            corner.x = Mathf.Clamp(corner.x, origin.x - MaxTerraformSide + 1, origin.x + MaxTerraformSide - 1);
            corner.y = Mathf.Clamp(corner.y, origin.y - MaxTerraformSide + 1, origin.y + MaxTerraformSide - 1);
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _plannedTerraform.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            _strokeBudget = _city.Money;
            AddStrokeCell(origin);
            int stepX = corner.x >= origin.x ? 1 : -1, stepZ = corner.y >= origin.y ? 1 : -1;
            for (int x = origin.x; x != corner.x + stepX; x += stepX)
            for (int z = origin.y; z != corner.y + stepZ; z += stepZ)
                if (x >= 0 && z >= 0 && x < GridSize && z < GridSize) AddStrokeCell(new Vector2Int(x, z));
            _lastStrokeSample = corner;
            UpdateStrokeCost();
        }

        // After the drag the selection waits for the player: ▲/▼ move the target tier for the whole area,
        // Xong applies it (one undo step), Hủy drops it. The default target follows the chosen tool from the
        // first cell's tier: Level keeps it, Raise is one above, Lower one below.
        private bool _terrainPending;
        private byte _terrainTarget;
        private readonly List<Vector2Int> _terrainSelection = new List<Vector2Int>();
        private RectTransform _terrainPanel;
        private Text _terrainLabel;

        private void BeginTerrainSelection()
        {
            if (_stroke.Count == 0) return;
            _terrainSelection.Clear();
            _terrainSelection.AddRange(_stroke);
            Vector2Int first = _stroke[0];
            byte tier = WorldTerrain.Tier(first.x, first.y);
            _terrainTarget = CitySimulation.TerraformTarget(SelectedTerrainTool, tier, tier);
            _terrainPending = true;
        }

        private void RefreshTerrainSelection()
        {
            HideStreetPreview();
            _stroke.Clear();
            _strokeCells.Clear();
            _plannedTerraform.Clear();
            _strokeCost = 0;
            _strokeOverBudget = false;
            _strokeBudget = _city.Money;
            foreach (Vector2Int cell in _terrainSelection) AddStrokeCell(cell);
            if (_terrainPanel == null) SetupTerrainPanel();
            _terrainPanel.gameObject.SetActive(true);
            _terrainLabel.text = UiText.TerrainTierLabel(_terrainTarget, _strokeCost);
        }

        private void StepTerrainTarget(int delta)
        {
            int next = Mathf.Clamp(_terrainTarget + delta, 0, 3);
            if (next == _terrainTarget) return;
            _terrainTarget = (byte)next;
            RefreshTerrainSelection();
        }

        private void ApplyTerrainSelection()
        {
            var cells = new List<(int X, int Z)>(_terrainSelection.Count);
            foreach (Vector2Int cell in _terrainSelection) cells.Add((cell.x, cell.y));
            if (_city.TryTerraform(cells, TerrainTool.Level, _terrainTarget))
            {
                _cityDirty = true;
                _audio?.PlayTerrain();
            }
            EndTerrainSelection();
        }

        private void EndTerrainSelection()
        {
            if (!_terrainPending) return;
            _terrainPending = false;
            _terrainSelection.Clear();
            if (_terrainPanel != null) _terrainPanel.gameObject.SetActive(false);
            CancelGesture();
        }

        private void SetupTerrainPanel()
        {
            var panel = CreatePanel(_safeAreaRoot, "TerrainPanel", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-260f, BuildBarTop + 12f), new Vector2(260f, BuildBarTop + 12f + UiTheme.MinTouch + 16f),
                UiTheme.PanelSolid).GetComponent<Image>();
            UiTheme.Float(panel);
            _terrainPanel = panel.rectTransform;
            var row = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(8, 8, 8, 8);
            row.spacing = 6f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            DistrictButton(_terrainPanel, "▼", () => StepTerrainTarget(-1));
            _terrainLabel = BuildLabel(_terrainPanel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var labelLayout = _terrainLabel.gameObject.AddComponent<LayoutElement>();
            labelLayout.minWidth = 150f;
            labelLayout.flexibleWidth = 2f;
            DistrictButton(_terrainPanel, "▲", () => StepTerrainTarget(1));
            DistrictButton(_terrainPanel, UiText.Cancel, EndTerrainSelection);
            Button done = DistrictButton(_terrainPanel, UiText.TerrainApply, ApplyTerrainSelection);
            done.image.color = UiTheme.Active;
        }

        private Material QuoteTerraformMarker(Vector2Int cell)
        {
            if (_strokeOverBudget) return _invalidPreviewMat;
            Vector2Int start = _stroke[0];
            if (_activeTool == BuildTool.LevelTerrain && !WorldTerrain.IsLand(start.x, start.y))
                return _invalidPreviewMat;

            byte target = _terrainPending ? _terrainTarget : CitySimulation.TerraformTarget(SelectedTerrainTool,
                WorldTerrain.Tier(cell.x, cell.y), WorldTerrain.Tier(start.x, start.y));
            if (target == WorldTerrain.Tier(cell.x, cell.y)) return _roadPreviewMat; // already at the target, free
            if (!_city.TryQuoteTerraform(cell.x, cell.y, target, out int cost, _plannedTerraform))
                return _invalidPreviewMat;
            if (cost > _strokeBudget)
            {
                _strokeOverBudget = true;
                return _invalidPreviewMat;
            }

            _strokeCost += cost;
            _strokeBudget -= cost;
            _plannedTerraform.Add(CitySimulation.CellIndex(cell.x, cell.y), target);
            return _roadPreviewMat;
        }
    }
}
