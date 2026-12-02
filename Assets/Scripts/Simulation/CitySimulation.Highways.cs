using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private const int HighwaySchemaVersion = ResidentialBrushSchemaVersion + 1;
        private const int HighwayDemolitionOffset = 4 * GridSize * GridSize;
        private readonly SortedDictionary<int, HighwayGeometry> _highways = new SortedDictionary<int, HighwayGeometry>();
        private readonly Dictionary<int, List<int>> _highwayTiles = new Dictionary<int, List<int>>();
        private List<(int Id, HighwayGeometry Geometry)> _removedHighways;
        private int _nextHighway = 1;

        internal IReadOnlyDictionary<int, HighwayGeometry> Highways => _highways;

        internal bool QuoteHighway(RoadSegment segment, out HighwayGeometry geometry, out int cost) =>
            QuoteHighway(segment, out geometry, out cost, null, out _);

        internal bool QuoteHighway(RoadSegment segment, out HighwayGeometry geometry, out int cost,
            HashSet<int> blocked, out LotIssue issue)
        {
            cost = 0;
            issue = LotIssue.Unavailable;
            if (!HighwayGeometry.TryCreate(segment, out geometry)) return false;
            if (IsBankrupt) { issue = LotIssue.Funds; return false; }
            if (PeakPopulation < RoadCatalog.HighwayUnlock) { issue = LotIssue.Locked; return false; }
            issue = LotIssue.None;
            foreach (int key in geometry.Tiles.Keys)
            {
                LotIssue tile = HighwayTileIssue(key, geometry);
                if (tile != LotIssue.None)
                {
                    if (issue == LotIssue.None) issue = tile;
                    if (blocked == null) return false;
                    blocked.Add(key);
                }
                else if (_cells[key / GridSize, key % GridSize].Type == CellType.Empty)
                    cost += RoadCatalog.Cost(RoadType.Highway);
            }
            if (issue != LotIssue.None) return false;
            issue = cost == 0 ? LotIssue.Unavailable : Money < cost ? LotIssue.Funds : LotIssue.None;
            return issue == LotIssue.None;
        }

        private LotIssue HighwayTileIssue(int key, HighwayGeometry geometry)
        {
            int x = key / GridSize, z = key % GridSize;
            if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
            if (WorldTerrain.IsSlope(x, z)) return LotIssue.Slope;
            if (DiamondAt(x, z) != null || PresetRampAt(x, z) != null) return LotIssue.Occupied;
            int deck = ElevatedHighwayAt(x, z);
            if (deck != 0 && !geometry.SharesEndpoint(_elevatedHighways[deck].Geometry, key) &&
                !CanBuildUnderHighway(x, z, CellType.Road)) return LotIssue.Occupied;
            return _cells[x, z].Type == CellType.Empty || HighwayCanShare(key, geometry)
                ? LotIssue.None : LotIssue.Occupied;
        }

        private static bool HighwayGround(int x, int z) =>
            WorldTerrain.IsLand(x, z) && !WorldTerrain.IsSlope(x, z);

        private bool HighwayCanShare(int key, HighwayGeometry geometry) =>
            _highwayTiles.TryGetValue(key, out var owners) && owners.Count == 1 &&
            geometry.SharesEndpoint(_highways[owners[0]], key);

        private bool TryBuildHighway(RoadSegment segment, out int id)
        {
            id = 0;
            if (!QuoteHighway(segment, out HighwayGeometry geometry, out int cost)) return false;
            var changed = new List<(int X, int Z, CityCell Cell)>(geometry.Tiles.Count);
            foreach (int key in geometry.Tiles.Keys)
            {
                int x = key / GridSize, z = key % GridSize;
                if (_cells[x, z].Type == CellType.Empty)
                    SetOverpassCell(x, z, new CityCell { Type = CellType.Road, RoadType = RoadType.Highway }, changed);
            }
            id = AttachHighway(geometry);
            FinishOverpassChange(changed, cost);
            _undoSteps[_undoSteps.Count - 1].HighwayAdded = id;
            return true;
        }

        private bool TryBuildHighwayPath(IEnumerable<(int X, int Z)> path) =>
            TryHighwayPath(path, out var segment) && TryBuildHighway(segment, out _);

        internal static bool TryHighwayPath(IEnumerable<(int X, int Z)> path, out RoadSegment segment)
        {
            segment = default;
            using var points = path.GetEnumerator();
            if (!points.MoveNext()) return false;
            var start = points.Current;
            if (!IsInBounds(start.X, start.Z)) return false;
            var last = start;
            RoadConnections heading = RoadConnections.None;
            while (points.MoveNext())
            {
                var next = points.Current;
                if (!IsInBounds(next.X, next.Z)) return false;
                if (next == last) continue;
                if (next.X != start.X && next.Z != start.Z) return false;
                var current = RoadCatalog.Direction(Math.Sign(next.X - last.X), Math.Sign(next.Z - last.Z));
                if (current == RoadConnections.None || heading != RoadConnections.None && current != heading) return false;
                heading = current;
                last = next;
            }
            if (heading == RoadConnections.None) return false;
            segment = new RoadSegment(start.X + .5f, start.Z + .5f, (start.X + last.X + 1f) * .5f,
                (start.Z + last.Z + 1f) * .5f, last.X + .5f, last.Z + .5f, RoadType.Highway);
            return true;
        }

        private int AttachHighway(HighwayGeometry geometry, int id = 0)
        {
            if (id == 0) id = _nextHighway++;
            _highways.Add(id, geometry);
            HighwayNetworkVersion++;
            TrackMapGates(geometry, id, elevated: false, present: true);
            foreach (int key in geometry.Tiles.Keys)
            {
                if (!_highwayTiles.TryGetValue(key, out var owners))
                    _highwayTiles[key] = owners = new List<int>(2);
                owners.Add(id);
                UpdateHighwayRoad(key, owners);
            }
            return id;
        }

        private HighwayGeometry DetachHighway(int id)
        {
            HighwayGeometry geometry = _highways[id];
            _highways.Remove(id);
            HighwayNetworkVersion++;
            TrackMapGates(geometry, id, elevated: false, present: false);
            foreach (int key in geometry.Tiles.Keys)
            {
                var owners = _highwayTiles[key];
                owners.Remove(id);
                if (owners.Count == 0) _highwayTiles.Remove(key);
                UpdateHighwayRoad(key, owners);
            }
            return geometry;
        }

        private void UpdateHighwayRoad(int key, List<int> owners)
        {
            RoadConnections inbound = RoadConnections.None, outbound = RoadConnections.None;
            foreach (int owner in owners)
            {
                if (!_highways[owner].Lanes.TryGetValue(key, out var lane)) continue;
                inbound |= lane.Entry;
                outbound |= lane.Exit;
            }
            Roads.SetRoad(key / GridSize, key % GridSize, true, inbound | outbound, outbound, highway: true);
            CellChanged?.Invoke(key / GridSize, key % GridSize);
        }

        internal bool TryHighwayMotion(int x, int z, int inDir, int outDir, float progress, bool outer,
            out RoadPoint position, out RoadPoint tangent, out float length)
        {
            position = tangent = default;
            length = 0f;
            if (!IsInBounds(x, z) || !_highwayTiles.TryGetValue(CellIndex(x, z), out var owners)) return false;
            HighwayGeometry.LaneCell incoming = default, outgoing = default;
            foreach (int id in owners)
            {
                if (!_highways[id].Lanes.TryGetValue(CellIndex(x, z), out var lane)) continue;
                if ((int)lane.Entry == (1 << (inDir ^ 1))) incoming = lane;
                if ((int)lane.Exit == (1 << outDir)) outgoing = lane;
                if (owners.Count == 1) incoming = outgoing = lane;
            }

            if (incoming.Geometry == null) incoming = outgoing;
            if (outgoing.Geometry == null) outgoing = incoming;
            if (incoming.Geometry == null) return false;
            if (incoming.Geometry == outgoing.Geometry)
            {
                position = incoming.Position(progress, outer, out tangent);
                length = LaneLength(incoming);
            }
            else
            {
                float a = LaneLength(incoming), b = LaneLength(outgoing);
                float s = progress * (a + b);
                position = s <= a ? incoming.Position(s / a, outer, out tangent) :
                    outgoing.Position((s - a) / b, outer, out tangent);
                length = a + b;
            }
            return true;

            static float LaneLength(HighwayGeometry.LaneCell lane) =>
                Math.Max(.035f, (lane.Position(1f, false, out _) - lane.Position(0f, false, out _)).Length);
        }

        internal IReadOnlyList<int> HighwayOwners(int x, int z) => _highwayTiles.GetValueOrDefault(CellIndex(x, z));

        private bool QuoteHighwayDemolition(int x, int z, out int id, out int tiles)
        {
            id = tiles = 0;
            if (!_highwayTiles.TryGetValue(CellIndex(x, z), out var owners)) return false;
            id = owners[0];
            if (IsGateSegment(id, elevated: false) || HighwayHasPresetRamp(id, elevated: false)) return false;
            foreach (var diamond in _diamonds.Values)
                if (!diamond.Elevated && diamond.Highway == id) return false;
            foreach (int tile in _highways[id].Tiles.Keys)
                if (_highwayTiles[tile].Count == 1) tiles++;
            return true;
        }

        private bool RemoveHighway(int id, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            HighwayGeometry geometry = DetachHighway(id);
            (_removedHighways ??= new List<(int, HighwayGeometry)>()).Add((id, geometry));
            foreach (int key in geometry.Tiles.Keys)
                if (!_highwayTiles.ContainsKey(key)) SetOverpassCell(key / GridSize, key % GridSize, default, changed);
            Money -= cost;
            return true;
        }

        private void WriteHighways(CitySnapshot snapshot)
        {
            if (_highways.Count == 0) return;
            snapshot.highways = new RoadSegment[_highways.Count];
            int index = 0;
            foreach (var geometry in _highways.Values) snapshot.highways[index++] = geometry.Segment;
        }

        private bool RestoreHighways(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < HighwaySchemaVersion) return snapshot.highways == null;
            if (snapshot.highways != null)
                foreach (var segment in snapshot.highways)
                {
                    if (segment.starterCubic && snapshot.schemaVersion < MapGateSchemaVersion ||
                        !HighwayGeometry.TryCreate(segment, out var geometry)) return false;
                    foreach (int key in geometry.Tiles.Keys)
                    {
                        int x = key / GridSize, z = key % GridSize;
                        if (_cells[x, z].RoadType != RoadType.Highway || !HighwayGround(x, z) ||
                            _highwayTiles.ContainsKey(key) && !HighwayCanShare(key, geometry)) return false;
                    }
                    AttachHighway(geometry);
                }

            foreach (int key in _occupied)
                if (_cells[key / GridSize, key % GridSize].RoadType == RoadType.Highway &&
                    !_highwayTiles.ContainsKey(key)) return false;
            return true;
        }
    }
}
