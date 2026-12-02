using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum BridgeQuote
    {
        Ready,
        BanksRequired,
        StraightSpanRequired,
        SpanObstructed,
        TooLong,
        InsufficientFunds,
        Slope,
        Clearance
    }

    internal readonly struct BridgeProfile
    {
        internal const float MaxRise = 3.0f;
        internal const float DeckThickness = 0.25f;
        internal const float WaterSurface = -1.05f;
        private const float WaterRampLength = 4f;
        private const float OverpassRampLength = 4f;
        internal const int OverpassSlices = 8;

        private readonly float _bankStart;
        private readonly float _bankEnd;
        private readonly float _distance, _from, _to, _channel;
        internal bool IsOverpass { get; }

        public BridgeProfile(RoadConnections axis, int index, int count, float bankStart = 0f, float bankEnd = 0f, bool overpass = false)
        {
            Axis = axis;
            Index = index;
            Count = count;
            _bankStart = bankStart;
            _bankEnd = bankEnd;
            IsOverpass = overpass;
            _distance = _from = _to = _channel = 0f;
        }

        private BridgeProfile(RoadConnections axis, float length, float from, float to, float start, float end, float channel)
            : this(axis, (int)from, (int)Math.Ceiling(length), start, end)
        {
            _distance = length;
            _from = from;
            _to = to;
            _channel = channel;
        }

        public RoadConnections Axis { get; }
        public int Index { get; }
        public int Count { get; }
        public bool HasNavigationOpening => !IsOverpass && (_distance > 0f
            ? Math.Abs((_from + _to) * .5f - _channel * _distance) <= 1.5f
            : Math.Abs(Index + 0.5f - Count * 0.5f) <= 1.5f);
        public float Start => HeightAt(0f);
        public float Middle => HeightAt(.5f);
        public float End => HeightAt(1f);

        private float Grade(float offset) => IsOverpass
            ? _bankStart + OverpassGrade(offset)
            : TerrainDeck(offset, Count, _bankStart, _bankEnd);

        internal static float OverpassGrade(float offset)
        {
            float t = OverpassRampProgress(offset);
            // Cubic smoothstep has zero slope at the road and at the level deck.
            return CitySimulation.OverpassRise * t * t * (3f - 2f * t);
        }

        private static float OverpassRampProgress(float offset) =>
            Math.Max(0f, Math.Min(1f, Math.Min(offset, CitySimulation.OverpassLength - 1 - offset) / OverpassRampLength));

        private static float OverpassSlope(float offset)
        {
            float t = OverpassRampProgress(offset);
            float direction = offset < (CitySimulation.OverpassLength - 1) * .5f ? 1f : -1f;
            return direction * CitySimulation.OverpassRise / OverpassRampLength * 6f * t * (1f - t);
        }

        internal static float TerrainDeck(float offset, float count, float start, float end)
        {
            TerrainRamp(offset, count, start, end, out float bank, out float delta, out float t, out _);
            return bank + delta * t * t * (3f - 2f * t);
        }

        private static void TerrainRamp(float offset, float count, float start, float end,
            out float bank, out float delta, out float t, out float signedRun)
        {
            bool nearStart = offset <= count * .5f;
            float run = Math.Min(WaterRampLength, count * .5f);
            bank = nearStart ? start : end;
            delta = Math.Max(start, end) + MaxRise * (run / WaterRampLength) - bank;
            t = Math.Clamp((nearStart ? offset : count - offset) / run, 0f, 1f);
            signedRun = nearStart ? run : -run;
        }

        internal static float PeakTerrainGrade(float span, float start, float end)
        {
            TerrainRamp(span * .25f, span, Math.Min(start, end), Math.Max(start, end), out _, out float delta, out _, out float run);
            return 1.5f * delta / (run * ElevatedHighway.TileSize);
        }

        internal static BridgeProfile ForDiagonal(RoadConnections axis, RoadSegment segment, RoadCurveCell cell)
        {
            var (start, end) = DiagonalBanks(segment);
            return new BridgeProfile(axis, cell.Arc.Length, cell.Start, cell.End, start, end, segment.bridgeChannel);
        }

        internal static (float Start, float End) DiagonalBanks(RoadSegment segment) =>
            (Height(segment.ax, segment.az), Height(segment.bx, segment.bz));

        private static float Height(float x, float z) => WorldTerrain.GetSurface((int)x, (int)z).Sample(x % 1f, z % 1f);

        public float HeightAt(float progress) => _distance > 0f
            ? TerrainDeck(_from + (_to - _from) * progress, _distance, _bankStart, _bankEnd)
            : Grade(Index + progress);

        public float SlopeAt(float progress)
        {
            float offset = Index + progress;
            if (IsOverpass) return OverpassSlope(offset);
            float scale = 1f, length = Count;
            if (_distance > 0f)
            {
                scale = _to - _from;
                offset = _from + scale * progress;
                length = _distance;
            }
            TerrainRamp(offset, length, _bankStart, _bankEnd, out _, out float delta, out float t, out float run);
            return 6f * t * (1f - t) * delta / run * scale;
        }
    }

    public sealed partial class CitySimulation
    {
        internal const int MaxBridgeWaterTiles = 96;
        internal const int BridgeTileCost = 180;
        internal const RoadConnections BridgeAlongX = RoadConnections.West | RoadConnections.East;
        internal const RoadConnections BridgeAlongZ = RoadConnections.South | RoadConnections.North;
        private readonly Dictionary<int, BridgeProfile> _bridgeProfiles = new Dictionary<int, BridgeProfile>();
        private int _bridgeProfilesRoadVersion = -1;
        private int _bridgeProfilesTerrainVersion = -1;

        internal bool TryGetBridgeProfile(int x, int z, out BridgeProfile profile)
        {
            RoadConnections axis = _cells[x, z].BridgeAxis;
            profile = default;
            if (axis == RoadConnections.None) return false;
            if (_cells[x, z].OverpassAxis != RoadConnections.None) return TryGetOverpassProfile(x, z, out profile);
            if (TryDiagonalBridgeSegment(x, z, out _, out var segment) && RoadCurves.TryGet(x, z, out var span))
            {
                profile = BridgeProfile.ForDiagonal(Math.Abs(segment.bx - segment.ax) >= Math.Abs(segment.bz - segment.az)
                    ? BridgeAlongX : BridgeAlongZ, segment, span);
                return true;
            }

            if (_bridgeProfilesRoadVersion != Roads.TopologyVersion || _bridgeProfilesTerrainVersion != TerrainVersion)
            {
                _bridgeProfilesRoadVersion = Roads.TopologyVersion;
                _bridgeProfilesTerrainVersion = TerrainVersion;
                _bridgeProfiles.Clear();
            }
            int index = CellIndex(x, z);
            if (_bridgeProfiles.TryGetValue(index, out profile)) return true;

            int dx = axis == BridgeAlongX ? 1 : 0;
            int dz = axis == BridgeAlongZ ? 1 : 0;
            while (IsInBounds(x - dx, z - dz) && _cells[x - dx, z - dz].BridgeAxis == axis)
            {
                x -= dx;
                z -= dz;
            }

            int count = 1;
            while (IsInBounds(x + dx * count, z + dz * count) &&
                _cells[x + dx * count, z + dz * count].BridgeAxis == axis)
                count++;
            float bankStart = BridgeBankY(x - dx, z - dz, dx, dz);
            float bankEnd = BridgeBankY(x + dx * count, z + dz * count, -dx, -dz);
            for (int i = 0; i < count; i++)
                _bridgeProfiles[CellIndex(x + dx * i, z + dz * i)] = new BridgeProfile(axis, i, count, bankStart, bankEnd);

            profile = _bridgeProfiles[index];
            return true;
        }

        internal static float BridgeBankY(int x, int z, int towardX, int towardZ) =>
            WorldTerrain.GetSurface(x, z).Sample(0.5f + towardX * 0.5f, 0.5f + towardZ * 0.5f);

        internal float RoadSurfaceY(float worldX, float worldZ, float cellSize)
        {
            float gridX = worldX / cellSize, gridZ = worldZ / cellSize;
            int x = (int)Math.Floor(gridX), z = (int)Math.Floor(gridZ);
            if (!IsInBounds(x, z)) return 0f;
            if (TryDiagonalBridgeSegment(x, z, out _, out var diagonal) && RoadCurves.TryGet(x, z, out var span))
                return DiagonalBridgeHeight(diagonal, span, new RoadPoint(gridX, gridZ));
            if (TryGetBridgeProfile(x, z, out BridgeProfile bridge))
                return bridge.HeightAt(bridge.Axis == BridgeAlongX ? gridX - x : gridZ - z);
            return WorldTerrain.GetSurface(x, z).Sample(gridX - x, gridZ - z);
        }

        internal BridgeQuote QuoteBridge(int x, int z, int endX, int endZ, out int cost, RoadType roadType = RoadType.Street)
        {
            cost = 0;
            if (roadType >= RoadType.Pedestrian) return BridgeQuote.SpanObstructed;
            if (!IsBuildable(x, z) || !IsBuildable(endX, endZ)) return BridgeQuote.BanksRequired;
            if (x != endX && z != endZ) return QuoteDiagonalBridge(x, z, endX, endZ, roadType, out cost, out _, out _);
            int distance = Math.Abs(endX - x) + Math.Abs(endZ - z);
            if (distance < 2) return BridgeQuote.BanksRequired;
            if (distance > MaxBridgeWaterTiles + 1) return BridgeQuote.TooLong;
            CellType start = _cells[x, z].Type;
            CellType end = _cells[endX, endZ].Type;
            if (_cells[x, z].AvenueOverpassStep != 0 || _cells[endX, endZ].AvenueOverpassStep != 0 ||
                _cells[x, z].OverpassAxis != RoadConnections.None || _cells[endX, endZ].OverpassAxis != RoadConnections.None ||
                !CanUseBridgeBank(start) || !CanUseBridgeBank(end)) return BridgeQuote.SpanObstructed;

            int dx = Math.Sign(endX - x);
            int dz = Math.Sign(endZ - z);
            RoadConnections axis = dx == 0 ? BridgeAlongZ : BridgeAlongX;
            for (int i = 0; i <= distance; i++)
            {
                int cx = x + i * dx, cz = z + i * dz;
                CityCell cell = _cells[cx, cz];
                bool bank = i == 0 || i == distance;
                if (TryDiagonalBridgeSegment(cx, cz, out _, out _) || !bank && (WorldTerrain.IsLand(cx, cz) || IsHarborBerth(cx, cz) ||
                    (cell.Type != CellType.Empty && cell.BridgeAxis != axis)))
                    return BridgeQuote.SpanObstructed;

                cost += cell.Type == CellType.Road
                    ? RoadCatalog.UpgradeCost(cell.RoadType, roadType)
                    : bank ? RoadCatalog.Cost(roadType) : BridgeTileCost + RoadCatalog.UpgradeCost(RoadType.Street, roadType);
            }

            return Money >= cost ? BridgeQuote.Ready : BridgeQuote.InsufficientFunds;
        }

        internal bool TryBuildBridge(int x, int z, int endX, int endZ, RoadType roadType = RoadType.Street)
        {
            if (x != endX && z != endZ) return TryBuildDiagonalBridge(x, z, endX, endZ, roadType);
            if (IsBankrupt || QuoteBridge(x, z, endX, endZ, out int cost, roadType) != BridgeQuote.Ready) return false;

            int dx = Math.Sign(endX - x);
            int dz = Math.Sign(endZ - z);
            int distance = Math.Abs(endX - x) + Math.Abs(endZ - z);
            var changed = new List<(int X, int Z, CityCell Cell)>(distance + 1);
            RoadConnections exit = RoadCatalog.ExitForStep(roadType, dx, dz, RoadConnections.None);
            for (int i = 0; i <= distance; i++)
            {
                int cx = x + i * dx;
                int cz = z + i * dz;
                CityCell previous = _cells[cx, cz];
                if (previous.Type == CellType.Road && previous.RoadType == roadType && previous.OneWayExit == exit) continue;
                RoadConnections axis = i == 0 || i == distance ? RoadConnections.None :
                    dx == 0 ? BridgeAlongZ : BridgeAlongX;
                changed.Add((cx, cz, previous));
                _cells[cx, cz] = new CityCell { Type = CellType.Road, BridgeAxis = axis, RoadType = roadType, OneWayExit = exit };
                TrackCell(cx, cz, CellType.Road, previous);
            }

            if (changed.Count == 0) return false;
            PushUndo(changed, cost);
            Money -= cost;
            _powerDirty = true;
            foreach (var entry in changed)
                CellChanged?.Invoke(entry.X, entry.Z);
            return true;
        }

        private bool RemoveBridge(int x, int z, List<(int X, int Z, CityCell Cell)> changed)
        {
            if (TryDiagonalBridgeSegment(x, z, out int id, out _))
            {
                var cells = _segmentCells[id];
                int before = changed.Count;
                foreach (int key in cells)
                {
                    int cx = key / GridSize, cz = key % GridSize;
                    if (!_cells[cx, cz].IsBridge) continue;
                    changed.Add((cx, cz, _cells[cx, cz]));
                    _cells[cx, cz] = default;
                    TrackCell(cx, cz, CellType.Empty);
                    CellChanged?.Invoke(cx, cz);
                }
                Money -= AffordableDemolition(changed.Count - before);
                _powerDirty = true;
                return true;
            }
            RoadConnections axis = _cells[x, z].BridgeAxis;
            int dx = axis == BridgeAlongX ? 1 : 0;
            int dz = axis == BridgeAlongZ ? 1 : 0;
            while (IsInBounds(x - dx, z - dz) && _cells[x - dx, z - dz].BridgeAxis == axis)
            {
                x -= dx;
                z -= dz;
            }

            int firstChange = changed.Count;
            while (IsInBounds(x, z) && _cells[x, z].BridgeAxis == axis)
            {
                changed.Add((x, z, _cells[x, z]));
                _cells[x, z] = default;
                TrackCell(x, z, CellType.Empty);
                x += dx;
                z += dz;
            }

            Money -= AffordableDemolition(changed.Count - firstChange);
            _powerDirty = true;
            for (int i = firstChange; i < changed.Count; i++)
                CellChanged?.Invoke(changed[i].X, changed[i].Z);
            return true;
        }

        internal bool TryDiagonalBridgeSegment(int x, int z, out int id, out RoadSegment segment)
        {
            id = SegmentAt(x, z);
            segment = default;
            if (id == 0) return false;
            return _segments.TryGetValue(id, out segment) && segment.diagonalBridge;
        }

        private int BridgeWaterCellCount(int id)
        {
            int count = 0;
            foreach (int index in _segmentCells[id])
                if (_cells[index / GridSize, index % GridSize].IsBridge) count++;
            return count;
        }

        internal static float DiagonalBridgeHeight(RoadSegment segment, RoadCurveCell span, RoadPoint point)
        {
            var (start, end) = BridgeProfile.DiagonalBanks(segment);
            var origin = new RoadPoint(segment.ax, segment.az);
            var axis = (new RoadPoint(segment.bx, segment.bz) - origin).Unit;
            return BridgeProfile.TerrainDeck(RoadPoint.Dot(point - origin, axis), span.Arc.Length, start, end);
        }

        internal BridgeQuote QuoteDiagonalBridge(int x, int z, int endX, int endZ, RoadType type, out int cost,
            out RoadSegment segment, out List<(int X, int Z)> path)
        {
            cost = 0;
            segment = RoadSegment.FromBend(x, z, endX, endZ, type, 0f);
            segment.wideAvenue = false;
            segment.diagonalBridge = true;
            path = RasterizeSegment(segment);
            if (!IsBuildable(x, z) || !IsBuildable(endX, endZ)) return BridgeQuote.BanksRequired;
            float length = Distance(segment.ax, segment.az, segment.bx, segment.bz);
            if (length > MaxBridgeWaterTiles + 1f || path.Count == 0) return BridgeQuote.TooLong;
            if (type >= RoadType.Pedestrian || path.Count < 3) return BridgeQuote.SpanObstructed;
            int firstWater = -1, lastWater = -1;
            bool reachedFarBank = false, sea = false;
            for (int i = 0; i < path.Count; i++)
            {
                var (cx, cz) = path[i];
                bool land = WorldTerrain.IsLand(cx, cz);
                var cell = _cells[cx, cz];
                if (SegmentAt(cx, cz) != 0 || cell.IsBridge || cell.OverpassAxis != RoadConnections.None ||
                    cell.AvenueOverpassStep != 0 || DiamondAt(cx, cz) != null || PresetRampAt(cx, cz) != null ||
                    !CanUseBridgeBank(cell.Type) || cell.Type == CellType.Road && cell.RoadType != type ||
                    !land && (reachedFarBank || IsHarborBerth(cx, cz) || cell.Type != CellType.Empty)) return BridgeQuote.SpanObstructed;
                if (!land)
                {
                    if (firstWater < 0) firstWater = i;
                    lastWater = i;
                    sea |= WorldTerrain.WaterKind(cx, cz) == WaterKind.Sea;
                }
                else if (firstWater >= 0) reachedFarBank = true;
            }
            if (firstWater < 0) return BridgeQuote.BanksRequired;
            var origin = new RoadPoint(segment.ax, segment.az);
            var axis = (new RoadPoint(segment.bx, segment.bz) - origin).Unit;
            var waterCenter = new RoadPoint((path[firstWater].X + path[lastWater].X) * .5f + .5f,
                (path[firstWater].Z + path[lastWater].Z) * .5f + .5f);
            float channel = RoadPoint.Dot(waterCenter - origin, axis);
            segment.bridgeChannel = channel / length;
            var (start, end) = BridgeProfile.DiagonalBanks(segment);
            if (BridgeProfile.PeakTerrainGrade(length, start, end) > ElevatedHighway.MaximumGrade + .002f)
                return BridgeQuote.Slope;
            if (sea && BridgeProfile.TerrainDeck(channel, length, start, end) - BridgeProfile.DeckThickness -
                    BridgeProfile.WaterSurface < FerryBridgeClearance) return BridgeQuote.Clearance;
            cost = (int)Math.Round(length * (BridgeTileCost + RoadCatalog.UpgradeCost(RoadType.Street, type)), MidpointRounding.AwayFromZero);
            return Money >= cost ? BridgeQuote.Ready : BridgeQuote.InsufficientFunds;
        }

        private bool TryBuildDiagonalBridge(int x, int z, int endX, int endZ, RoadType type)
        {
            if (IsBankrupt || QuoteDiagonalBridge(x, z, endX, endZ, type, out int cost, out var segment, out var path) != BridgeQuote.Ready)
                return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(path.Count);
            for (int i = 0; i < path.Count; i++)
            {
                var (cx, cz) = path[i];
                RoadConnections before = i > 0 ? Heading(i, i - 1) : RoadConnections.None;
                RoadConnections after = i + 1 < path.Count ? Heading(i, i + 1) : RoadGraph.Opposite(before);
                CityCell old = _cells[cx, cz];
                changed.Add((cx, cz, old));
                _cells[cx, cz] = new CityCell { Type = CellType.Road, RoadType = type,
                    OneWayExit = type == RoadType.OneWay ? after : RoadConnections.None,
                    BridgeAxis = WorldTerrain.IsLand(cx, cz) ? RoadConnections.None : before | after };
                TrackCell(cx, cz, CellType.Road, old);
            }
            Money -= cost;
            PushUndo(changed, cost);
            _undoSteps[_undoSteps.Count - 1].RoadSegmentAdded = AttachSegment(segment, path);
            _powerDirty = true;
            foreach (var entry in changed) CellChanged?.Invoke(entry.X, entry.Z);
            return true;

            RoadConnections Heading(int from, int to) =>
                RoadCatalog.Direction(path[to].X - path[from].X, path[to].Z - path[from].Z);
        }

        internal bool CanPlaceWaterfront(int x, int z, BuildingModel model) =>
            IsBuildable(x, z, CellType.CivicService) && TryHarborFacing(x, z, out _, out int waterX, out int waterZ, seaOnly: model == BuildingModel.Harbor) &&
            !_cells[waterX, waterZ].IsBridge;

        internal static bool TryHarborFacing(int x, int z, out int turn, out int waterX, out int waterZ, bool seaOnly = true)
        {
            for (turn = 0; turn < 4; turn++)
            {
                waterX = x + (turn == 1 ? 1 : turn == 3 ? -1 : 0);
                waterZ = z + (turn == 0 ? 1 : turn == 2 ? -1 : 0);
                if (!IsInBounds(waterX, waterZ)) continue;
                WaterKind kind = WorldTerrain.WaterKind(waterX, waterZ);
                if (seaOnly ? kind == WaterKind.Sea && WorldTerrain.HasPortDepth(waterX, waterZ) : kind != WaterKind.Land)
                    return true;
            }
            waterX = x;
            waterZ = z;
            return false;
        }

        private bool IsHarborBerth(int x, int z) =>
            IsPortBerth(x, z) || FacesHarborBerth(x - 1, z, x, z) || FacesHarborBerth(x + 1, z, x, z) ||
            FacesHarborBerth(x, z - 1, x, z) || FacesHarborBerth(x, z + 1, x, z);

        private bool FacesHarborBerth(int harborX, int harborZ, int x, int z) =>
            IsInBounds(harborX, harborZ) && _cells[harborX, harborZ].Model == BuildingModel.Harbor &&
            TryHarborFacing(harborX, harborZ, out _, out int berthX, out int berthZ) && berthX == x && berthZ == z;

        private static bool CanUseBridgeBank(CellType type) => type == CellType.Empty || type == CellType.Road;
    }
}
