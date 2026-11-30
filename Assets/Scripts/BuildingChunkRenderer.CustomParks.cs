using System;
using UnityEngine;

namespace XCity
{
    internal sealed partial class BuildingChunkRenderer
    {
        private static readonly Color32 ParkTurf = new Color32(110, 151, 85, 255);
        private static readonly Color32 ParkTurfLight = new Color32(122, 161, 94, 255);
        private static readonly Color32 ParkGravel = new Color32(213, 191, 147, 255);
        private static readonly Color32 PlazaPaving = new Color32(185, 180, 170, 255);
        private static readonly Color32 PlazaLight = new Color32(215, 208, 192, 255);
        private static readonly Color32 PlazaBand = new Color32(143, 145, 138, 255);
        private static readonly Color32 ParkWood = new Color32(120, 76, 49, 255);
        private static readonly Color32 ParkMetal = new Color32(57, 79, 75, 255);
        private static readonly Color32 PlaySurface = new Color32(201, 135, 86, 255);
        private static readonly Color32 PlaySlide = new Color32(61, 148, 142, 255);

        private static uint CustomParkSeed(CustomPark park, int tile, int mapSeed) =>
            unchecked((uint)(tile * 73856093 ^ park.Gate * 19349663 ^ mapSeed));

        internal static (float X, float Z) CustomParkDecoration(CustomPark park, int tile, int mapSeed)
        {
            uint seed = CustomParkSeed(park, tile, mapSeed);
            return ((seed & 2u) == 0u ? 1f : -1f, (seed & 4u) == 0u ? 1f : -1f);
        }

        private bool AppendCustomParkTile(MeshBuilder mesh, CityCell cell, int x, int z, int originX, int originZ, bool detail)
        {
            if (!cell.IsBuildingPart && !ParkCatalog.IsPark(cell.Model)) return false;
            CustomPark park = _city.CustomParkAt(x, z);
            if (park == null) return false;
            int tile = CitySimulation.CellIndex(x, z);
            int offset = Array.BinarySearch(park.Tiles, tile);
            bool plaza = park.Model == BuildingModel.Plaza;
            uint seed = CustomParkSeed(park, tile, _city.Map.Seed);
            float edge = _cellSize * .5f;
            mesh.SetFrame(new Vector3((x - originX + .5f) * _cellSize, WorldTerrain.SurfaceY(x, z) + .025f,
                (z - originZ + .5f) * _cellSize), 0);

            if (plaza)
            {
                Ground(-edge, -edge, edge, edge, 0, PlazaPaving);
                // Two crossing joints per cell carry the paving grid across chunk edges.
                Ground(-edge, -.018f, edge, .018f, .012f, PlazaBand);
                Ground(-.018f, -edge, .018f, edge, .012f, PlazaBand);
                Ground(-.56f, -.56f, .56f, .56f, .02f, PlazaLight);
            }
            else Ground(-edge, -edge, edge, edge, 0, (seed & 1u) == 0 ? ParkTurf : ParkTurfLight);

            float halfPath = plaza ? .45f : .50f;
            Color32 path = plaza ? PlazaLight : ParkGravel;
            if (!plaza || tile != park.FeatureTile)
                Ground(-halfPath, -halfPath, halfPath, halfPath, .026f, path);
            RoadConnections connections = park.Paths[offset];
            if ((connections & RoadConnections.West) != 0) Ground(-edge, -halfPath, -halfPath, halfPath, .026f, path);
            if ((connections & RoadConnections.East) != 0) Ground(halfPath, -halfPath, edge, halfPath, .026f, path);
            if ((connections & RoadConnections.South) != 0) Ground(-halfPath, -edge, halfPath, -halfPath, .026f, path);
            if ((connections & RoadConnections.North) != 0) Ground(-halfPath, halfPath, halfPath, edge, .026f, path);

            if (tile == park.Gate) Gate(park.GateSide);
            if (detail && (!plaza || tile != park.FeatureTile || park.Tiles.Length == 1))
            {
                // Corners sit beyond the cross of possible path arms, including on a one-cell strip.
                var (sx, sz) = CustomParkDecoration(park, tile, _city.Map.Seed);
                float position = edge * .62f;
                var corner = new Vector3(sx * position, .03f, sz * position);
                if (plaza) TreeMeshFactory.AddStreetTree(mesh, corner, .80f, seed);
                else TreeMeshFactory.AddWildTree(mesh, corner, .38f, seed, .5f);
                float bx = -sx * position, bz = sz * position;
                mesh.AddBox(new Vector3(bx, .28f, bz), new Vector3(.95f, .11f, .31f), ParkWood, ParkWood);
                mesh.AddBox(new Vector3(bx, .46f, bz + sz * .12f), new Vector3(.95f, .28f, .08f), ParkWood, ParkWood);
                if (tile == park.FeatureTile)
                {
                    float cx = sx * position, cz = -sz * position;
                    Ground(cx - .50f, cz - .50f, cx + .50f, cz + .50f, .02f, PlaySurface);
                    mesh.AddBox(new Vector3(cx, .27f, cz - .12f), new Vector3(.48f, .54f, .46f), PlaySurface, ParkWood);
                    mesh.AddBox(new Vector3(cx, .63f, cz - .12f), new Vector3(.58f, .12f, .51f), PlaySlide, PlaySlide);
                    mesh.AddQuad(new Vector3(cx - .18f, .48f, cz + .09f), new Vector3(cx + .18f, .48f, cz + .09f),
                        new Vector3(cx + .18f, .06f, cz + .48f), new Vector3(cx - .18f, .06f, cz + .48f), Vector3.up, PlaySlide);
                }
            }

            mesh.SetFrame(Vector3.zero, 0);
            return true;

            void Ground(float x0, float z0, float x1, float z1, float y, Color32 color) =>
                mesh.AddQuad(new Vector3(x0, y, z0), new Vector3(x0, y, z1),
                    new Vector3(x1, y, z1), new Vector3(x1, y, z0), Vector3.up, color);

            void Gate(RoadConnections side)
            {
                var (dx, dz) = RoadGraph.Offset(side);
                var edgeCenter = new Vector3(dx * (edge - .17f), 0, dz * (edge - .17f));
                var across = new Vector3(-dz, 0, dx);
                var posts = across * .66f;
                var height = Vector3.up * .52f;
                var size = new Vector3(.14f, 1.04f, .14f);
                mesh.AddBox(edgeCenter + posts + height, size, ParkMetal, PlazaLight);
                mesh.AddBox(edgeCenter - posts + height, size, ParkMetal, PlazaLight);
                mesh.AddBox(edgeCenter + Vector3.up * 1.08f,
                    dx != 0 ? new Vector3(.14f, .12f, 1.46f) : new Vector3(1.46f, .12f, .14f), ParkMetal, ParkMetal);
            }
        }
    }
}
