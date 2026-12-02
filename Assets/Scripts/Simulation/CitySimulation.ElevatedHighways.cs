using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        internal const int ElevatedHighwaySchemaVersion = HighwaySchemaVersion + 1;
        internal const int ElevatedTileCost = 540, ElevatedUpkeep = 8;
        private readonly SortedDictionary<int, ElevatedHighway> _elevatedHighways = new SortedDictionary<int, ElevatedHighway>();
        private readonly Dictionary<int, int> _elevatedTiles = new Dictionary<int, int>();
        private int _nextElevatedHighway = 1, _starterDeckTiles;

        internal IReadOnlyDictionary<int, ElevatedHighway> ElevatedHighways => _elevatedHighways;

        internal HighwayDeckQuote QuoteElevatedHighway(RoadSegment segment, byte level,
            out ElevatedHighway deck, out HighwayGeometry geometry, out int cost, HashSet<int> blocked = null)
        {
            HighwayDeckQuote quote = PlanElevatedHighway(segment, level, out deck, out geometry, blocked: blocked);
            cost = quote == HighwayDeckQuote.Ready ? geometry.Tiles.Count * ElevatedTileCost : 0;
            return quote == HighwayDeckQuote.Ready && (IsBankrupt || Money < cost || PeakPopulation < RoadCatalog.HighwayUnlock)
                ? HighwayDeckQuote.Funds : quote;
        }

        private HighwayDeckQuote PlanElevatedHighway(RoadSegment segment, byte level,
            out ElevatedHighway deck, out HighwayGeometry geometry, float[] savedPiers = null, float datum = 0f, byte endFlags = 0,
            HashSet<int> blocked = null)
        {
            deck = null;
            if (!HighwayGeometry.TryCreate(segment, out geometry) || level < 1 || level > 3) return HighwayDeckQuote.Geometry;
            if (!(datum >= 0f && datum <= WorldTerrain.MaxSurfaceY + 3f * ElevatedHighway.LevelRise) ||
                (endFlags & ~(ElevatedHighway.StartHigh | ElevatedHighway.EndHigh)) != 0)
                return HighwayDeckQuote.Geometry;
            bool startLand = Bank(geometry, 0f, out float start);
            bool endLand = Bank(geometry, 1f, out float end);
            RoadPoint a = geometry.Offset(0f, 0f, out var aForward), b = geometry.Offset(1f, 0f, out var bForward);
            bool startGate = GateBoundary(a, aForward), endGate = GateBoundary(b, bForward);
            if (!startLand && (endFlags & ElevatedHighway.StartHigh) == 0)
            {
                if (!startGate) return HighwayDeckQuote.Banks;
                endFlags |= ElevatedHighway.StartHigh;
                start = 0f;
            }
            if (!endLand && (endFlags & ElevatedHighway.EndHigh) == 0)
            {
                if (!endGate) return HighwayDeckQuote.Banks;
                endFlags |= ElevatedHighway.EndHigh;
                end = 0f;
            }
            if (!segment.starterCubic &&
                ((endFlags & ElevatedHighway.StartHigh) != 0 && !startGate ||
                 (endFlags & ElevatedHighway.EndHigh) != 0 && !endGate))
                return HighwayDeckQuote.Banks;
            if (datum == 0f && endFlags != 0) datum = Math.Max(start, end) + level * ElevatedHighway.LevelRise;
            if (datum > 0f && ((endFlags & ElevatedHighway.StartHigh) == 0 && datum < start ||
                (endFlags & ElevatedHighway.EndHigh) == 0 && datum < end)) return HighwayDeckQuote.Banks;
            deck = new ElevatedHighway(geometry, level, start, end, datum, endFlags);
            if (!deck.FitsRamps) return HighwayDeckQuote.Ramp;

            foreach (var (key, slice) in geometry.Tiles)
            {
                if (HasDeckClearance(key, slice, deck)) continue;
                if (blocked == null) return HighwayDeckQuote.Clearance;
                blocked.Add(key);
            }
            if (blocked != null && blocked.Count > 0) return HighwayDeckQuote.Clearance;

            bool supports = savedPiers is { Length: > 0 } ? RestoreHighwayPiers(deck, savedPiers) : PlaceHighwayPiers(deck);
            if (supports && segment.starterCubic && (endFlags & ElevatedHighway.EndHigh) != 0 && !endGate &&
                savedPiers is not { Length: > 0 })
            {
                // A high seam between generated pieces has its own support in the
                // previous piece; the next piece starts on that same support.
                float parameter = 1f - 1e-4f;
                RoadPoint point = deck.Geometry.Offset(parameter, 0f, out _);
                int key = CellIndex((int)point.X, (int)point.Z);
                if (!deck.Piers.ContainsKey(key)) supports = TryAddHighwayPier(deck, parameter);
            }
            return supports ? HighwayDeckQuote.Ready : HighwayDeckQuote.Supports;

            static bool Bank(HighwayGeometry shape, float t, out float height)
            {
                height = 0f;
                for (int side = -1; side <= 1; side++)
                {
                    RoadPoint p = shape.Offset(t, side * 1.25f, out _);
                    int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z);
                    if (!HighwayGround(x, z)) return false;
                    if (side == -1) height = WorldTerrain.SurfaceY(x, z);
                    else if (Math.Abs(height - WorldTerrain.SurfaceY(x, z)) > .02f) return false;
                }
                return true;
            }
        }

        private bool HasDeckClearance(int key, HighwayGeometry.Slice slice, ElevatedHighway deck)
        {
            int x = key / GridSize, z = key % GridSize;
            CityCell cell = _cells[x, z];
            if (DiamondAt(x, z) != null || PresetRampAt(x, z) != null || _elevatedTiles.ContainsKey(key) ||
                cell.AvenueOverpassStep != 0 || cell.OverpassAxis != RoadConnections.None ||
                cell.IsBridge || cell.Type is CellType.PortYard or CellType.RailYard)
                return false;
            float clearance = deck.Clearance(x, z, slice);
            if (cell.RoadType == RoadType.Highway && SharesHighwayBank(key, deck.Geometry)) return true;
            if (!WorldTerrain.IsLand(x, z)) return clearance >= .6f;
            float needed = ClearanceNeeded(cell.Type);
            if (cell.Type != CellType.Empty)
            {
                int anchor = cell.IsBuildingPart ? BuildingAnchorIndex(x, z) : key;
                needed = Math.Max(needed, _cells[anchor / GridSize, anchor % GridSize].Height + .35f);
            }
            else if (ThroughStationTrack(x, z) != RoadConnections.None) needed = ElevatedHighway.RailClearance;
            return clearance >= needed;
        }

        private bool SharesHighwayBank(int key, HighwayGeometry geometry)
        {
            if (!_highwayTiles.TryGetValue(key, out var owners)) return false;
            foreach (int id in owners)
                if (geometry.SharesEndpoint(_highways[id], key)) return true;
            return false;
        }

        private static float ClearanceNeeded(CellType type) => type switch
        {
            CellType.Road or CellType.Sidewalk => ElevatedHighway.RoadClearance,
            CellType.Rail or CellType.RailPlatform => ElevatedHighway.RailClearance,
            CellType.Empty => -ElevatedHighway.DeckThickness - .03f,
            _ => ElevatedHighway.BuildingClearance
        };

        private bool PlaceHighwayPiers(ElevatedHighway deck)
        {
            // Search back from the longest permissible span. Abutments at both ends
            // count as supports. Water sites are candidates just like bare land.
            float from = 0f;
            while (deck.Length - from > ElevatedHighway.MaxPierSpacing)
            {
                bool placed = false;
                for (float distance = from + ElevatedHighway.MaxPierSpacing; distance >= from + ElevatedHighway.TileSize * .5f;
                    distance -= ElevatedHighway.TileSize * .25f)
                {
                    float parameter = deck.ParameterAt(distance);
                    if (!TryAddHighwayPier(deck, parameter)) continue;
                    from = distance;
                    placed = true;
                    break;
                }
                if (!placed) return false;
            }
            return true;
        }

        private bool RestoreHighwayPiers(ElevatedHighway deck, float[] parameters)
        {
            float prior = 0f;
            foreach (float parameter in parameters)
            {
                if (!(parameter > 0f && parameter < 1f)) return false;
                float distance = deck.DistanceAt(parameter);
                float span = distance - prior;
                if (span <= 0f || span > ElevatedHighway.MaxPierSpacing + .005f || !TryAddHighwayPier(deck, parameter))
                    return false;
                prior = distance;
            }
            return deck.Length - prior <= ElevatedHighway.MaxPierSpacing + .005f;
        }

        private bool TryAddHighwayPier(ElevatedHighway deck, float parameter)
        {
            RoadPoint point = deck.Geometry.Offset(parameter, 0f, out _);
            int x = (int)point.X, z = (int)point.Z, key = CellIndex(x, z);
            if (!deck.Geometry.Tiles.ContainsKey(key) || deck.Piers.ContainsKey(key) ||
                _cells[x, z].Type != CellType.Empty || ThroughStationTrack(x, z) != RoadConnections.None ||
                deck.Height(parameter) - WorldTerrain.SurfaceY(x, z) < .65f) return false;
            deck.Piers.Add(key, parameter);
            return true;
        }

        internal bool TryBuildElevatedHighway(RoadSegment segment, byte level, out int id)
        {
            id = 0;
            if (QuoteElevatedHighway(segment, level, out var deck, out _, out int cost) != HighwayDeckQuote.Ready) return false;
            id = _nextElevatedHighway++;
            SetElevatedHighway(id, deck, true);
            Money -= cost;
            PushUndo(new List<(int, int, CityCell)>(0), cost);
            _undoSteps[_undoSteps.Count - 1].DeckAdded = id;
            return true;
        }

        internal bool RemoveElevatedHighway(int id)
        {
            if (IsBankrupt || IsGateSegment(id, elevated: true) || HighwayHasPresetRamp(id, elevated: true) || HighwayHasDiamond(id, elevated: true) || !_elevatedHighways.TryGetValue(id, out var deck)) return false;
            int cost = AffordableDemolition(deck.Geometry.Tiles.Count);
            SetElevatedHighway(id, deck, false);
            Money -= cost;
            PushUndo(new List<(int, int, CityCell)>(0), cost);
            _undoSteps[_undoSteps.Count - 1].DeckRemoved = (id, deck);
            return true;
        }

        private void SetElevatedHighway(int id, ElevatedHighway deck, bool present)
        {
            HighwayNetworkVersion++;
            if (deck.Geometry.Segment.starterCubic)
                _starterDeckTiles += present ? deck.Geometry.Tiles.Count : -deck.Geometry.Tiles.Count;
            TrackMapGates(deck.Geometry, id, elevated: true, present);
            if (present) _elevatedHighways.Add(id, deck);
            else _elevatedHighways.Remove(id);
            foreach (int key in deck.Geometry.Tiles.Keys)
            {
                if (present) _elevatedTiles.Add(key, id);
                else _elevatedTiles.Remove(key);
                CellChanged?.Invoke(key / GridSize, key % GridSize);
            }
        }

        internal int ElevatedHighwayAt(int x, int z) => IsInBounds(x, z) && _elevatedTiles.Count != 0
            ? _elevatedTiles.GetValueOrDefault(CellIndex(x, z)) : 0;

        internal bool CanBuildUnderHighway(int x, int z, CellType type, BuildingModel model = BuildingModel.Default)
        {
            if (type != CellType.Empty && (DiamondAt(x, z) != null || PresetRampAt(x, z) != null)) return false;
            int id = ElevatedHighwayAt(x, z);
            if (id == 0 || type == CellType.Empty) return true;
            int key = CellIndex(x, z);
            ElevatedHighway deck = _elevatedHighways[id];
            return !deck.Piers.ContainsKey(key) &&
                deck.Clearance(x, z, deck.Geometry.Tiles[key]) >=
                Math.Max(ClearanceNeeded(type), model == BuildingModel.Default ? 0f : BuildingCatalog.Get(model).Height + .35f);
        }

        private void WriteElevatedHighways(CitySnapshot snapshot)
        {
            if (_elevatedHighways.Count == 0) return;
            snapshot.elevatedHighways = new SavedElevatedHighway[_elevatedHighways.Count];
            int i = 0;
            foreach (var deck in _elevatedHighways.Values)
            {
                var piers = new float[deck.Piers.Count];
                deck.Piers.Values.CopyTo(piers, 0);
                Array.Sort(piers);
                snapshot.elevatedHighways[i++] = new SavedElevatedHighway
                    { segment = deck.Geometry.Segment, level = deck.Level, piers = piers,
                        datum = deck.Datum, endFlags = deck.EndFlags };
            }
        }

        private bool RestoreElevatedHighways(CitySnapshot snapshot)
        {
            if (snapshot.elevatedHighways == null) return true;
            if (snapshot.schemaVersion < ElevatedHighwaySchemaVersion) return false;
            foreach (var saved in snapshot.elevatedHighways)
            {
                if (snapshot.schemaVersion < MapGateSchemaVersion && (saved.segment.starterCubic || saved.datum != 0f || saved.endFlags != 0))
                    return false;
                if (PlanElevatedHighway(saved.segment, saved.level, out var deck, out _, saved.piers,
                    saved.datum, saved.endFlags) != HighwayDeckQuote.Ready)
                    return false;
                SetElevatedHighway(_nextElevatedHighway++, deck, true);
            }
            return true;
        }
    }
}
