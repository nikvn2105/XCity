using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class CityChunkRenderer
    {
        internal void BuildCardDiamond(Mesh mesh, DiamondInterchange diamond)
        {
            _surface.Clear();
            for (int dx = -14; dx <= 14; dx++)
            for (int dz = -9; dz <= 9; dz++)
            {
                int x = diamond.Saved.x + dx, z = diamond.Saved.z + dz;
                CityCell cell = _city.GetCell(x, z);
                var center = new Vector3(dx * _cellSize, WorldTerrain.SurfaceY(x, z), dz * _cellSize);
                AddDiamondRamps(_surface, x, z, center);
                bool hasDeck = _city.TryGetOverpassProfile(x, z, out var deck);
                if (hasDeck)
                {
                    var bridgeCenter = new Vector3(center.x, 0f, center.z);
                    AddBridge(bridgeCenter, deck, full: false, emitScenery: false, x, z);
                    AddRoadDetails(_surface, bridgeCenter, x, z, cell, deck);
                }
                if (cell.Type != CellType.Road) continue;
                if (cell.RoadType == RoadType.Highway)
                    AddHighwaySurface(_surface, x, z, center, near: true, lamps: false);
                else if (!hasDeck)
                    AddStreet(_surface, center, WorldTerrain.GetSurface(x, z), x, z, false);
            }
            _surface.ApplyTo(mesh);
            _surface.Clear();
        }

        private void AddDiamondRamps(MeshBuilder mesh, int x, int z, Vector3 center)
        {
            var diamond = _city.DiamondAt(x, z);
            if (diamond == null || !diamond.RampTiles.TryGetValue(CitySimulation.CellIndex(x, z), out var slices)) return;
            mesh.SetFrame(center, 0);
            mesh.WetSurface = true;
            foreach (var (ramp, step) in slices)
            {
                var asphalt = new Color32(68, 75, 78, 255);
                Draw(ramp, step, DiamondRamp.HalfWidth, 0f, RoadY + .009f, asphalt);
                if (_infoView) continue;
                for (int side = -1; side <= 1; side += 2)
                    Draw(ramp, step, .012f, side * .336f, PaintY + .012f, Paint);
            }
            mesh.WetSurface = false;

            void Draw(DiamondRamp ramp, int step, float halfWidth, float offset, float rise, Color32 color)
            {
                Span<RoadPoint> quad = stackalloc RoadPoint[4];
                Span<RoadPoint> clip = stackalloc RoadPoint[8];
                CitySimulation.RampQuad(ramp, step, halfWidth, quad, offset);
                int count = HighwayGeometry.ClipToTile(quad, x, z, clip);
                if (count < 3) return;
                Vector3 origin = Vertex(clip[0], rise);
                for (int i = 2; i < count; i++)
                    mesh.AddTriangle(origin, Vertex(clip[i - 1], rise), Vertex(clip[i], rise), Vector3.up, color);
            }

            Vector3 Vertex(RoadPoint p, float rise) =>
                new Vector3((p.X - x - .5f) * _cellSize, rise, (p.Z - z - .5f) * _cellSize);
        }
    }
}
