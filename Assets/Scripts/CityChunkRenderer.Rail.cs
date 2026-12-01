using UnityEngine;

namespace XCity
{
    internal static class RailAlignment
    {
        internal static Vector3 Direction(int d) => d switch
        {
            0 => Vector3.left, 1 => Vector3.right, 2 => Vector3.back, _ => Vector3.forward
        };

        internal static void Sample(Vector3 center, Vector3 entry, Vector3 exit, float t, out Vector3 point, out Vector3 tangent)
        {
            float u = 1f - t;
            point = center + u * u * entry + t * t * exit;
            tangent = (-u * entry + t * exit).normalized;
        }

        internal static void SampleSpan(RailCurveSpan span, float size, float t, out Vector3 point, out Vector3 tangent)
        {
            var (x, z) = span.At(t);
            var (dx, dz) = span.Tangent(t);
            point = new Vector3(x * size, 0f, z * size);
            tangent = new Vector3(dx, 0f, dz).normalized;
        }

        internal static void SampleTrack(RailCurveSpan span, float size, Vector3 center, Vector3 entry, Vector3 exit,
            float t, out Vector3 point, out Vector3 tangent)
        {
            byte a = Side(entry), b = Side(exit);
            bool forward = (span.entry == a || span.entry == 0 && span.exit != a) &&
                (span.exit == b || span.exit == 0 && span.entry != b);
            bool reverse = (span.exit == a || span.exit == 0 && span.entry != a) &&
                (span.entry == b || span.entry == 0 && span.exit != b);
            if (span.IsDefault || !forward && !reverse)
            {
                Sample(center, entry, exit, t, out point, out tangent);
                return;
            }
            bool startAtCenter = (forward ? span.entry : span.exit) == 0;
            bool endAtCenter = (forward ? span.exit : span.entry) == 0;
            if (startAtCenter && t < .5f)
            {
                point = center + entry * (1f - t * 2f);
                tangent = -entry.normalized;
                return;
            }
            if (endAtCenter && t > .5f)
            {
                point = center + exit * ((t - .5f) * 2f);
                tangent = exit.normalized;
                return;
            }
            float fraction = startAtCenter ? (t - .5f) * 2f : endAtCenter ? t * 2f : t;
            SampleSpan(span, size, forward ? fraction : 1f - fraction, out point, out tangent);
            point += center;
            if (!forward) tangent = -tangent;

            static byte Side(Vector3 direction) => (byte)RailGraph.Direction(
                (int)Mathf.Sign(direction.x) * (direction.x != 0f ? 1 : 0),
                (int)Mathf.Sign(direction.z) * (direction.z != 0f ? 1 : 0));
        }
    }

    internal sealed partial class CityChunkRenderer
    {
        private static readonly Color32 Ballast = new Color32(102, 106, 108, 255);
        private static readonly Color32 Sleeper = new Color32(92, 69, 60, 255);
        private static readonly Color32 RailSteel = new Color32(189, 192, 202, 255);

        internal void AddContainerYardGhost(MeshBuilder mesh, int x, int z, bool atPort, int owner)
        {
            int size = atPort ? CitySimulation.PortYardSize : 2;
            var tile = new CityCell
            {
                Type = atPort ? CellType.PortYard : CellType.RailYard,
                PortOwner = atPort ? owner + 1 : 0,
                RailStationOwner = atPort ? 0 : owner + 1
            };
            for (int dx = 0; dx < size; dx++)
            for (int dz = 0; dz < size; dz++)
            {
                int tx = x + dx, tz = z + dz;
                if (!CitySimulation.IsInBounds(tx, tz)) continue;
                var center = new Vector3((tx + .5f) * _cellSize, WorldTerrain.GetSurface(tx, tz).MaxY + .045f,
                    (tz + .5f) * _cellSize);
                AddContainerYardTile(mesh, center, tile, tx, tz, CitySimulation.CellIndex(x, z));
            }
        }

        internal void AddThroughStationGhost(MeshBuilder mesh, int x, int z, int turns, float elevation, bool freight)
        {
            RoadConnections front = CitySimulation.ThroughStationFront(turns);
            var links = front is RoadConnections.North or RoadConnections.South ?
                RoadConnections.West | RoadConnections.East : RoadConnections.South | RoadConnections.North;
            var surface = new TerrainPatch(elevation, elevation, elevation, elevation);
            for (int i = 0; i < 6; i++)
            {
                var (tx, tz) = CitySimulation.RailStationTile(x, z, front, i);
                AddRailTile(mesh, new Vector3((tx + .5f) * _cellSize, elevation, (tz + .5f) * _cellSize),
                    links, default, surface, detailed: true);
            }
            var origin = new Vector3((x + .5f) * _cellSize, elevation, (z + .5f) * _cellSize);
            var cell = new CityCell { Model = BuildingModel.RailStation, Type = CellType.CivicService,
                RailStationFacing = front, RailStationLayout = freight ? (byte)2 : (byte)1 };
            BuildingMeshFactory.Build(mesh, x, z, cell, turns, origin);
        }

        private void AddContainerYardTile(MeshBuilder mesh, Vector3 center, CityCell tile, int x, int z,
            int previewAnchor = -1)
        {
            float half = _cellSize * .5f;
            var floor = new Color32(111, 116, 115, 255);
            var driveway = new Color32(74, 81, 85, 255);
            var marking = new Color32(225, 180, 79, 255);
            mesh.SetFrame(center, 0);
            if (previewAnchor >= 0)
                mesh.AddSimpleBox(new Vector3(0f, -.055f, 0f), new Vector3(_cellSize, .16f, _cellSize), driveway, floor);
            else
                mesh.AddFlatQuad(-half, -half, half, half, .025f, floor);
            mesh.AddFlatQuad(-.45f, -.45f, .45f, .45f, .039f, driveway);
            bool atPort = tile.Type == CellType.PortYard;
            for (int side = 0; side < 4; side++)
            {
                var (dx, dz) = RoadGraph.Offset((RoadConnections)(1 << side));
                int tx = x + dx, tz = z + dz;
                if (!CitySimulation.IsInBounds(tx, tz)) continue;
                CityCell neighbor = _city.GetCell(tx, tz);
                int owner = (atPort ? tile.PortOwner : tile.RailStationOwner) - 1;
                bool loadingDock = owner >= 0 && (atPort ? _city.BuildingAnchorIndex(tx, tz) :
                    _city.ResolveRailStation(CitySimulation.CellIndex(tx, tz))) == owner;
                bool sameYard = neighbor.Type == tile.Type && (atPort ? neighbor.PortOwner == tile.PortOwner :
                    neighbor.RailStationOwner == tile.RailStationOwner);
                if (previewAnchor >= 0)
                {
                    int size = atPort ? CitySimulation.PortYardSize : 2;
                    sameYard |= (uint)(tx - previewAnchor / CitySimulation.GridSize) < size &&
                        (uint)(tz - previewAnchor % CitySimulation.GridSize) < size;
                }
                bool connected = sameYard ||
                    loadingDock ||
                    ((int)_city.Roads.GetAccess(x, z) & (1 << side)) != 0;
                if (connected)
                {
                    mesh.AddFlatQuad(dx == 0 ? -.45f : Mathf.Min(0f, dx * half),
                        dz == 0 ? -.45f : Mathf.Min(0f, dz * half), dx == 0 ? .45f : Mathf.Max(0f, dx * half),
                        dz == 0 ? .45f : Mathf.Max(0f, dz * half), .039f, driveway);
                    if (loadingDock)
                    {
                        // Amber transfer markings face the yard that actually touches the freight station.
                        for (int i = 0; i < 3; i++)
                        {
                            float d = half - .22f - .25f * i;
                            float sx = dx * d, sz = dz * d;
                            mesh.AddFlatQuad(sx - (dx == 0 ? .67f : .05f), sz - (dz == 0 ? .67f : .05f),
                                sx + (dx == 0 ? .67f : .05f), sz + (dz == 0 ? .67f : .05f), .048f, marking);
                        }
                    }
                }
                else
                {
                    float bx = dx * (half - .08f), bz = dz * (half - .08f);
                    mesh.AddFlatQuad(bx - (dx == 0 ? half : .035f), bz - (dz == 0 ? half : .035f),
                        bx + (dx == 0 ? half : .035f), bz + (dz == 0 ? half : .035f), .038f, marking);
                }
            }
            if (!atPort || previewAnchor >= 0) return; // The forklift renderer swaps the yard model at the same instant as the carried load.
            int count = _city.PortYardTileContainers(x, z, tile);
            for (int i = 0; i < count; i++)
                IndustrialMeshFactory.AddIsoContainer(mesh, new Vector3((i & 1) == 0 ? -.88f : .88f, .32f + .56f * (i / 2), 0f), 1.36f, 1,
                    (x + z + i & 1) == 0 ? new Color32(175, 76, 60, 255) : new Color32(56, 114, 151, 255));
        }

        internal void AddBuildCardTracks(MeshBuilder mesh)
        {
            // The station model leaves these two tracks open at z=0 and z=4.
            for (int row = 0; row < 2; row++)
            for (int tile = -1; tile <= 1; tile++)
                AddRailTile(mesh, new Vector3(tile * _cellSize, 0f, row * _cellSize),
                    RoadConnections.West | RoadConnections.East, default, default, detailed: true);
        }

        private void AddRailTile(MeshBuilder mesh, Vector3 center, RoadConnections links, RailCurveSpan curve,
            TerrainPatch surface, bool detailed)
        {
            mesh.SetFrame(center, 0);
            float half = _cellSize * 0.5f;
            if (surface.IsSlope) AddSlopedGround(mesh, surface, NeutralLand);
            else Rect(mesh, -half, -half, half, half, 0.010f, NeutralLand);
            if (!curve.IsDefault)
            {
                Track(Vector3.zero, Vector3.zero, detailed ? 8 : 4, curved: true);
                for (int d = 0; d < 4; d++)
                    if (((int)(links & ~curve.Links) & (1 << d)) != 0)
                        Track(RailAlignment.Direction(d) * half, Vector3.zero, detailed ? 4 : 2);
                return;
            }
            int first = -1, second = -1, count = 0;
            // Keep a visible rail end when the adjacent tile is bulldozed.
            for (int d = 0; d < 4; d++)
                if (((int)links & (1 << d)) != 0)
                {
                    if (count == 0) first = d;
                    else if (count == 1) second = d;
                    count++;
                }
            if (count == 2)
                Track(RailAlignment.Direction(first) * half, RailAlignment.Direction(second) * half,
                    first != (second ^ 1) ? (detailed ? 8 : 4) : (detailed ? 6 : 2));
            else if (count == 4)
            {
                Track(Vector3.left * half, Vector3.right * half, detailed ? 6 : 2);
                Track(Vector3.back * half, Vector3.forward * half, detailed ? 6 : 2);
            }
            else if (count == 3)
            {
                for (int a = 0; a < 4; a++)
                for (int b = a + 1; b < 4; b++)
                    if (((int)links & ((1 << a) | (1 << b))) == ((1 << a) | (1 << b)))
                        Track(RailAlignment.Direction(a) * half, RailAlignment.Direction(b) * half, detailed ? 8 : 4);
            }
            else
                for (int d = 0; d < 4; d++)
                    if (((int)links & (1 << d)) != 0)
                        Track(RailAlignment.Direction(d) * half, Vector3.zero, detailed ? 4 : 2);

            void Track(Vector3 start, Vector3 end, int segments, bool curved = false)
            {
                Vector3 previous = default, previousSide = default;
                for (int i = 0; i <= segments; i++)
                {
                    float t = (float)i / segments;
                    Vector3 point, along;
                    if (curved) RailAlignment.SampleSpan(curve, _cellSize, t, out point, out along);
                    else RailAlignment.Sample(Vector3.zero, start, end, t, out point, out along);
                    if (along == Vector3.zero) along = (end - start).normalized;
                    Vector3 side = new Vector3(-along.z, 0f, along.x);
                    if (i > 0)
                    {
                        Strip(previous, previousSide, point, side, 0f, 0.64f, 0.038f, Ballast);
                        Strip(previous, previousSide, point, side, -0.28f, 0.043f, 0.075f, RailSteel);
                        Strip(previous, previousSide, point, side, 0.28f, 0.043f, 0.075f, RailSteel);
                    }
                    if (detailed && i > 0 && i < segments)
                        Strip(point - along * 0.084f, side, point + along * 0.084f, side, 0f, 0.49f, 0.057f, Sleeper);
                    previous = point;
                    previousSide = side;
                }
            }

            void Strip(Vector3 a, Vector3 sideA, Vector3 b, Vector3 sideB, float offset, float width, float height, Color32 color)
            {
                mesh.AddQuad(OnGround(a + sideA * (offset - width)), OnGround(a + sideA * (offset + width)),
                    OnGround(b + sideB * (offset + width)), OnGround(b + sideB * (offset - width)), Vector3.up, color);
                Vector3 OnGround(Vector3 point)
                {
                    point.y = surface.Sample(Mathf.Clamp01(point.x / _cellSize + 0.5f),
                        Mathf.Clamp01(point.z / _cellSize + 0.5f)) - center.y + height;
                    return point;
                }
            }
        }
    }
}
