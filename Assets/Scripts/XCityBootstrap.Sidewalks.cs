using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<(int X, int Z)> _sidewalkTiles = new List<(int, int)>(CitySimulation.MaxSidewalkStroke + 1);
        private readonly HashSet<(int X, int Z)> _blockedSidewalkLots = new HashSet<(int, int)>();
        private readonly List<LineRenderer> _sidewalkPreview = new List<LineRenderer>();
        private readonly Button[] _sidewalkSideButtons = new Button[3];
        private GameObject _sidewalkPanel, _sidewalkSideRow;
        private Text _sidewalkHint;
        private Button _sidewalkConfirm;
        private Vector2Int? _sidewalkRoad, _lastSidewalkTile;
        private int _sidewalkEnd;
        private bool _sidewalkAlongX;
        private SidewalkSides _sidewalkSides;
        private bool UsingSidewalkTool => _activeTool == BuildTool.Sidewalk ||
            _activeTool == BuildTool.RoadEdit && _sidewalkRoad.HasValue;

        private void BeginSidewalkWidening()
        {
            if (_roadEditCity != _city || _roadEditSelection.Targets.Count != 1 ||
                !_city.RoadEditTargetsCurrent(_roadEditSelection.Targets)) return;
            int index = _roadEditSelection.Targets[0].Index;
            var tile = new Vector2Int(index / GridSize, index % GridSize);
            if (!_city.CanWidenSidewalk(tile.x, tile.y))
            {
                ShowToast(UiText.SidewalkRoad, UiTheme.Warning, UiIcon.Road);
                return;
            }
            CloseRoadEdit();
            ClearSidewalkSelection();
            _sidewalkRoad = tile;
            _sidewalkAlongX = _city.SidewalkRoadRunsAlongX(tile.x, tile.y);
            _sidewalkEnd = _sidewalkAlongX ? tile.x : tile.y;
            _sidewalkSides = SidewalkSides.Left;
            RefreshSidewalkPreview();
        }

        private void SampleSidewalk(Vector2 pointer)
        {
            if (!TryGetCell(pointer, out Vector2Int tile, allowWater: true))
            {
                _lastSidewalkTile = null;
                return;
            }

            if (_sidewalkRoad.HasValue)
            {
                int end = _sidewalkAlongX ? tile.x : tile.y;
                if (_sidewalkEnd == end) return;
                _sidewalkEnd = end;
                RefreshSidewalkPreview();
                return;
            }

            Vector2Int previous = _lastSidewalkTile ?? tile;
            _lastSidewalkTile = tile;
            bool changed = Add(previous);
            while (previous != tile && _sidewalkTiles.Count <= CitySimulation.MaxSidewalkStroke)
            {
                int dx = tile.x - previous.x, dz = tile.y - previous.y;
                if (Mathf.Abs(dx) >= Mathf.Abs(dz)) previous.x += dx > 0 ? 1 : -1;
                else previous.y += dz > 0 ? 1 : -1;
                changed |= Add(previous);
            }
            if (changed) RefreshSidewalkPreview();

            bool Add(Vector2Int p)
            {
                if (_sidewalkTiles.Count > CitySimulation.MaxSidewalkStroke || _sidewalkTiles.Contains((p.x, p.y)))
                    return false;
                _sidewalkTiles.Add((p.x, p.y));
                return true;
            }
        }

        private void SetupSidewalkPanel()
        {
            _sidewalkPanel = CreatePanel(_safeAreaRoot, "SidewalkPlacement", new Vector2(.12f, 0), new Vector2(1f, 0),
                new Vector2(0, BuildBarTop + 6), new Vector2(-BuildPanelRightInset, BuildBarTop + 158), UiTheme.PanelSolid);
            UiTheme.Round(_sidewalkPanel.GetComponent<Image>(), 10f);
            var controls = _sidewalkPanel.AddComponent<VerticalLayoutGroup>();
            controls.padding = new RectOffset(8, 8, 5, 5);
            controls.spacing = 4f;
            controls.childForceExpandHeight = false;
            controls.childForceExpandWidth = true;
            _sidewalkHint = BuildLabel(_sidewalkPanel.transform, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            _sidewalkHint.gameObject.AddComponent<LayoutElement>().minHeight = 42f;
            var choice = AddRow("Sides");
            _sidewalkSideRow = choice.gameObject;
            string[] labels = { UiText.SidewalkLeft, UiText.SidewalkRight, UiText.SidewalkBoth };
            for (int i = 0; i < _sidewalkSideButtons.Length; i++)
            {
                SidewalkSides side = (SidewalkSides)(i + 1);
                _sidewalkSideButtons[i] = DistrictButton(choice, labels[i], () =>
                {
                    _sidewalkSides = side;
                    RefreshSidewalkPreview();
                });
            }
            var actions = AddRow("Actions");
            DistrictButton(actions, UiText.Cancel, CancelSidewalkPlacement);
            _sidewalkConfirm = DistrictButton(actions, UiText.SidewalkConfirm, ConfirmSidewalkPlacement);

            RectTransform AddRow(string name)
            {
                var row = BuildRect(_sidewalkPanel.transform, name, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.spacing = 6f;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = layout.childForceExpandHeight = true;
                row.gameObject.AddComponent<LayoutElement>().minHeight = UiTheme.MinTouch;
                return row;
            }
        }

        private void ClearSidewalkSelection()
        {
            _sidewalkRoad = _lastSidewalkTile = null;
            _sidewalkTiles.Clear();
            _blockedSidewalkLots.Clear();
            if (_sidewalkPanel != null) _sidewalkPanel.SetActive(false);
            foreach (LineRenderer line in _sidewalkPreview) line.enabled = false;
        }

        private void CancelSidewalkPlacement()
        {
            Vector2Int? road = _sidewalkRoad;
            ClearSidewalkSelection();
            if (!road.HasValue)
            {
                RefreshSidewalkPreview();
                return;
            }
            if (_city.GetCell(road.Value.x, road.Value.y).Type != CellType.Road) return;
            _roadEditStroke.Clear();
            _roadEditStroke.Visit(_city, CitySimulation.CellIndex(road.Value.x, road.Value.y));
            EndRoadEditSweep();
        }

        private void ConfirmSidewalkPlacement()
        {
            if (!UsingSidewalkTool || SidewalkPlacementQuote(out _) != SidewalkIssue.None ||
                !_city.TryBuildSidewalks(_sidewalkTiles))
            {
                RefreshSidewalkPreview();
                return;
            }
            _cityDirty = true;
            _audio?.PlayBuild();
            CancelSidewalkPlacement();
            RefreshHUD();
        }

        private SidewalkIssue SidewalkPlacementQuote(out int cost)
        {
            cost = 0;
            if (_sidewalkRoad is Vector2Int road)
            {
                SidewalkIssue issue = _city.PlanSidewalkWidening(road.x, road.y, _sidewalkEnd, _sidewalkAlongX,
                    _sidewalkSides, _sidewalkTiles);
                if (issue != SidewalkIssue.None) return issue;
            }
            return _city.QuoteSidewalks(_sidewalkTiles, out cost);
        }

        private void RefreshSidewalkPreview()
        {
            if (!UsingSidewalkTool) return;
            if (_sidewalkPanel == null) SetupSidewalkPanel();
            _sidewalkPanel.SetActive(!MainMenuOpen);
            _sidewalkSideRow.SetActive(_sidewalkRoad.HasValue);
            var rect = (RectTransform)_sidewalkPanel.transform;
            rect.offsetMax = new Vector2(rect.offsetMax.x, BuildBarTop + (_sidewalkRoad.HasValue ? 158f : 108f));
            for (int i = 0; i < _sidewalkSideButtons.Length; i++)
                _sidewalkSideButtons[i].targetGraphic.color = i + 1 == (int)_sidewalkSides ? UiTheme.Active : UiTheme.Button;

            SidewalkIssue issue = SidewalkPlacementQuote(out int cost);
            _sidewalkConfirm.interactable = issue == SidewalkIssue.None;
            _sidewalkHint.text = UiText.SidewalkPlacement(issue, _sidewalkRoad.HasValue, cost / CitySimulation.SidewalkCost, cost);
            int count = 0;
            _blockedSidewalkLots.Clear();
            foreach (var (x, z) in _sidewalkTiles)
            {
                if ((uint)x >= GridSize || (uint)z >= GridSize) continue;
                SidewalkIssue tile = _city.SidewalkTileIssue(x, z);
                Draw(x, z, issue == SidewalkIssue.None ? tile == SidewalkIssue.AlreadyBuilt ? UiTheme.MapTeal : UiTheme.Residential : UiTheme.Warning);
                if (tile != SidewalkIssue.Occupied) continue;
                BuildingLot lot = _city.GetBuildingLot(x, z);
                for (int lx = lot.MinX; lx <= lot.MaxX; lx++)
                for (int lz = lot.MinZ; lz <= lot.MaxZ; lz++)
                    if (_blockedSidewalkLots.Add((lx, lz))) Draw(lx, lz, UiTheme.Danger);
            }
            for (int i = count; i < _sidewalkPreview.Count; i++) _sidewalkPreview[i].enabled = false;

            void Draw(int x, int z, Color color)
            {
                if (count == _sidewalkPreview.Count)
                {
                    LineRenderer created = CreateMapLine("SidewalkPreview", color, .15f);
                    created.loop = true;
                    created.positionCount = 4;
                    _sidewalkPreview.Add(created);
                }
                LineRenderer line = _sidewalkPreview[count++];
                line.startColor = line.endColor = color;
                line.SetPosition(0, ParkPoint(x, z, .04f, .04f));
                line.SetPosition(1, ParkPoint(x, z, .96f, .04f));
                line.SetPosition(2, ParkPoint(x, z, .96f, .96f));
                line.SetPosition(3, ParkPoint(x, z, .04f, .96f));
                line.enabled = !MainMenuOpen;
            }
        }
    }
}
