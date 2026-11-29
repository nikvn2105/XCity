using System.Collections.Generic;
using UnityEngine;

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

        private Material QuoteTerraformMarker(Vector2Int cell)
        {
            if (_strokeOverBudget) return _invalidPreviewMat;
            Vector2Int start = _stroke[0];
            if (_activeTool == BuildTool.LevelTerrain && !WorldTerrain.IsLand(start.x, start.y))
                return _invalidPreviewMat;

            byte target = CitySimulation.TerraformTarget(SelectedTerrainTool, WorldTerrain.Tier(cell.x, cell.y),
                WorldTerrain.Tier(start.x, start.y));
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
