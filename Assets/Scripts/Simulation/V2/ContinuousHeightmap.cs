using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public readonly struct HeightEdit
    {
        public readonly int VertexIndex;
        public readonly float OldHeight, NewHeight;
        public HeightEdit(int vertexIndex, float oldHeight, float newHeight) =>
            (VertexIndex, OldHeight, NewHeight) = (vertexIndex, oldHeight, newHeight);
    }

    // Own the edits so the tool can immediately reuse its scratch list.
    public sealed class TerrainPatchDiff
    {
        private readonly HeightEdit[] _edits;
        private readonly int _lastIndex = -1;

        public TerrainPatchDiff(List<HeightEdit> edits)
        {
            _edits = edits.ToArray();
            foreach (var edit in _edits)
            {
                if (edit.VertexIndex < 0) throw new ArgumentOutOfRangeException(nameof(edits));
                _lastIndex = Math.Max(_lastIndex, edit.VertexIndex);
            }
        }

        private void CheckSize(ContinuousHeightmap terrain)
        {
            if (_lastIndex >= terrain.VertexResolution * terrain.VertexResolution)
                throw new ArgumentException("Terrain does not contain every vertex in this patch.", nameof(terrain));
        }

        internal bool Matches(ContinuousHeightmap terrain, bool applied)
        {
            foreach (var edit in _edits)
                if (terrain.Height(edit.VertexIndex) != (applied ? edit.NewHeight : edit.OldHeight)) return false;
            return true;
        }

        public void Apply(ContinuousHeightmap terrain)
        {
            CheckSize(terrain);
            foreach (var e in _edits) terrain.SetHeight(e.VertexIndex, e.NewHeight);
        }
        public void Revert(ContinuousHeightmap terrain)
        {
            CheckSize(terrain);
            for (int i = _edits.Length - 1; i >= 0; i--)
                terrain.SetHeight(_edits[i].VertexIndex, _edits[i].OldHeight);
        }
    }

    public sealed class ContinuousHeightmap
    {
        private readonly float[] _baseHeights, _editedHeights;
        private readonly WaterKind[] _waterKinds;
        private readonly byte[] _sand;
        public int VertexResolution { get; }
        public float VertexSpacing { get; }
        public float WorldSize => (VertexResolution - 1) * VertexSpacing;
        internal bool UsesMapGenerator { get; private set; }
        public Vec2 StartPosition { get; private set; }

        public ContinuousHeightmap(int vertexResolution = 513, float vertexSpacing = 4f)
        {
            if (vertexResolution < 2) throw new ArgumentOutOfRangeException(nameof(vertexResolution));
            if (!(vertexSpacing > 0) || float.IsInfinity(vertexSpacing * (vertexResolution - 1)))
                throw new ArgumentOutOfRangeException(nameof(vertexSpacing));
            VertexResolution = vertexResolution;
            VertexSpacing = vertexSpacing;
            int count = checked(vertexResolution * vertexResolution);
            _baseHeights = new float[count];
            _editedHeights = new float[count];
            _waterKinds = new WaterKind[count];
            _sand = new byte[count];
        }

        public static ContinuousHeightmap FromMapSpec(MapSpec spec)
        {
            var cells = MapGenerator.Generate(spec, out var start, out var water, out _, out _, out var sand);
            const int size = CitySimulation.GridSize;
            var map = new ContinuousHeightmap(size + 1) { UsesMapGenerator = true };
            map.StartPosition = new Vec2(start.X + .5f, start.Z + .5f) * map.VertexSpacing;
            for (int x = 0; x <= size; x++)
                for (int z = 0; z <= size; z++)
                {
                    float height = 0, lowest = float.PositiveInfinity;
                    int count = 0, coverage = 0;
                    var kind = WaterKind.Land;
                    for (int cx = Math.Max(0, x - 1); cx <= Math.Min(size - 1, x); cx++)
                        for (int cz = Math.Max(0, z - 1); cz <= Math.Min(size - 1, z); cz++)
                        {
                            int cell = cx * size + cz;
                            height += cells[cell];
                            coverage += sand == null ? 0 : sand[cell];
                            count++;
                            // Preserve banks shared with water. At a confluence use the deepest wet cell.
                            if (water[cell] != WaterKind.Land && cells[cell] < lowest)
                            {
                                lowest = cells[cell];
                                kind = water[cell];
                            }
                        }
                    int i = x * map.VertexResolution + z;
                    map._baseHeights[i] = map._editedHeights[i] = height / count;
                    map._waterKinds[i] = kind;
                    map._sand[i] = (byte)((coverage + count / 2) / count);
                }
            return map;
        }

        internal float Height(int index) => _editedHeights[index];
        public int Version { get; private set; }
        public event Action<int> VertexChanged;

        internal void SetHeight(int index, float value)
        {
            if (_editedHeights[index] == value) return;
            _editedHeights[index] = value;
            Version++;
            VertexChanged?.Invoke(index);
        }
        public WaterKind VertexWaterKind(int index) => _waterKinds[index];
        public byte VertexSandCoverage(int index) => _sand[index];

        public void ExtractHeightDeltas(List<HeightEdit> results)
        {
            results.Clear();
            for (int i = 0; i < _editedHeights.Length; i++)
                if (_editedHeights[i] != _baseHeights[i])
                    results.Add(new HeightEdit(i, _baseHeights[i], _editedHeights[i]));
        }

        // Shared minmod tangents stop at extrema. The two independent corner tangents are
        // bounded by their incident edges; the bicubic Bezier controls stay in the cell range.
        private float Tangent(int i, int stride, int coord)
        {
            if (coord == 0 || coord == VertexResolution - 1) return 0;
            float left = Height(i) - Height(i - stride), right = Height(i + stride) - Height(i);
            return left > 0 ? Math.Max(0, Math.Min(left, right)) : Math.Min(0, Math.Max(left, right));
        }

        private static float Hermite(float a, float b, float da, float db, float t)
        {
            float u = 1 - t;
            if (t == 1f) return b;
            return a + (b - a) * (t * t * (3 - 2 * t)) + da * t * u * u - db * t * t * u;
        }

        public float SampleHeight(float worldX, float worldZ)
        {
            int n = VertexResolution;
            float gx = Math.Clamp(worldX / VertexSpacing, 0, n - 1);
            float gz = Math.Clamp(worldZ / VertexSpacing, 0, n - 1);
            int x = Math.Min((int)gx, n - 2), z = Math.Min((int)gz, n - 2);
            int a = x * n + z, b = a + n;
            float u = gx - x, v = gz - z;
            float near = Hermite(Height(a), Height(b), Tangent(a, n, x), Tangent(b, n, x + 1), u);
            float far = Hermite(Height(a + 1), Height(b + 1), Tangent(a + 1, n, x), Tangent(b + 1, n, x + 1), u);
            float dzNear = Hermite(Tangent(a, 1, z), Tangent(b, 1, z), 0, 0, u);
            float dzFar = Hermite(Tangent(a + 1, 1, z + 1), Tangent(b + 1, 1, z + 1), 0, 0, u);
            return Hermite(near, far, dzNear, dzFar, v);
        }

        private Vec2 Gradient(float x, float z)
        {
            x = Math.Clamp(x, 0, WorldSize);
            z = Math.Clamp(z, 0, WorldSize);
            float h = VertexSpacing / 64;
            return new Vec2(SampleHeight(x + h, z) - SampleHeight(x - h, z), SampleHeight(x, z + h) - SampleHeight(x, z - h)) / (2 * h);
        }
        public Vec3 SampleNormal(float worldX, float worldZ)
        {
            var g = Gradient(worldX, worldZ);
            return new Vec3(-g.X, 1, -g.Z).Normalized;
        }
        public float SampleSlope(float worldX, float worldZ) => Gradient(worldX, worldZ).Length;
        public bool IsLand(float worldX, float worldZ) => SampleHeight(worldX, worldZ) >= 0;
        public float WaterDepth(float worldX, float worldZ) => Math.Max(0, -SampleHeight(worldX, worldZ));
    }
}
