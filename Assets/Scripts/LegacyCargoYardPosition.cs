using UnityEngine;

namespace XCity
{
    internal static class LegacyCargoYardPosition
    {
        internal static Vector3 YardPosition(RailYardSlot slot, float cellSize, bool port)
        {
            int x = slot.Cell / CitySimulation.GridSize, z = slot.Cell % CitySimulation.GridSize;
            return new Vector3((x + .5f) * cellSize, WorldTerrain.SurfaceY(x, z), (z + .5f) * cellSize) +
                IntermodalContainerMesh.YardOffset(slot.Layer, port);
        }
    }
}
