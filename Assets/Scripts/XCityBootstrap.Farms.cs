using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private readonly List<int> _farmSelection = new List<int>(CitySimulation.MaxFarmFields);
        private Vector2Int? _farmOwner, _farmStart, _farmEnd;
        private GameObject _farmPanel;
        private LineRenderer _farmOutline;

        private void CancelFarmPlacement()
        {
            if (!_farmOwner.HasValue) return;
            _farmOwner = _farmStart = _farmEnd = null;
            _farmPanel.SetActive(false);
            _farmOutline.enabled = false;
        }

        private static Vector3 Corner(int x, int z, float u, float v) =>
            new Vector3((x + u) * CellSize, WorldTerrain.GetSurface(x, z).Sample(u, v) + .25f, (z + v) * CellSize);
    }
}
