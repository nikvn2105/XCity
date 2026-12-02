using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct MapGate
    {
        internal readonly int Segment;
        internal readonly bool Elevated;
        internal readonly RoadPoint Position;
        internal MapGate(int segment, bool elevated, RoadPoint position)
        { Segment = segment; Elevated = elevated; Position = position; }
    }

    public sealed partial class CitySimulation
    {
        private const int MapGateSchemaVersion = ElevatedHighwaySchemaVersion + 1;
        private readonly SortedDictionary<int, MapGate> _mapGates = new SortedDictionary<int, MapGate>();
        internal IReadOnlyDictionary<int, MapGate> MapGates => _mapGates;

        internal static bool GateBoundary(RoadPoint point, RoadPoint direction)
        {
            int x = (int)Math.Floor(point.X), z = (int)Math.Floor(point.Z);
            if (!IsInBounds(x, z)) return false;
            return Math.Abs(direction.X) >= .9f && (x == 0 || x == GridSize - 1) ||
                Math.Abs(direction.Z) >= .9f && (z == 0 || z == GridSize - 1);
        }

        private void TrackMapGates(HighwayGeometry geometry, int segment, bool elevated, bool present)
        {
            foreach (float t in GateEndpoints)
            {
                RoadPoint point = geometry.Offset(t, 0f, out var direction);
                if (!GateBoundary(point, direction)) continue;
                int key = CellIndex((int)point.X, (int)point.Z);
                if (present) _mapGates.TryAdd(key, new MapGate(segment, elevated, point));
                else if (_mapGates.TryGetValue(key, out var gate) && gate.Segment == segment && gate.Elevated == elevated)
                    _mapGates.Remove(key);
            }
        }

        private static readonly float[] GateEndpoints = { 0f, 1f };

        internal bool IsGateSegment(int id, bool elevated)
        {
            foreach (var gate in _mapGates.Values)
                if (gate.Segment == id && gate.Elevated == elevated) return true;
            return false;
        }

        internal bool IsProtectedGateAt(int x, int z, int deck)
        {
            if (!IsInBounds(x, z)) return false;
            if (deck != 0) return IsGateSegment(deck, elevated: true);
            return _highwayTiles.TryGetValue(CellIndex(x, z), out var owners) &&
                IsGateSegment(owners[0], elevated: false);
        }

        internal int GroundHighwayAt(int x, int z) => IsInBounds(x, z) &&
            _highwayTiles.TryGetValue(CellIndex(x, z), out var owners) ? owners[0] : 0;

        internal bool IsStarterHighwayAt(int x, int z, int deck)
        {
            if (!IsInBounds(x, z)) return false;
            if (deck != 0) return _elevatedHighways.TryGetValue(deck, out var raised) && raised.Geometry.Segment.starterCubic;
            return GroundHighwayAt(x, z) is int id && id != 0 && _highways[id].Segment.starterCubic;
        }

        internal bool TryGenerateStarterHighway()
        {
            var flat = new bool[GridSize * GridSize];
            for (int x = 0; x < GridSize; x++) StarterHighwayPlanner.CaptureFlatLand(flat, x);
            return TryInstallStarterHighway(StarterHighwayPlanner.Select(flat, WorldTerrain.Start, Map.Seed));
        }

        internal bool TryInstallStarterHighway(RoadSegment[] route)
        {
            if (_occupied.Count != 0 || _elevatedHighways.Count != 0 || route == null || route.Length < 3) return false;
            var shapes = new HighwayGeometry[route.Length];
            var raised = new bool[route.Length];
            var decks = new ElevatedHighway[route.Length];
            var tiles = new HashSet<int>();
            for (int i = 0; i < route.Length; i++)
            {
                if (!route[i].starterCubic || !HighwayGeometry.TryCreate(route[i], out shapes[i])) return false;
                foreach (int key in shapes[i].Tiles.Keys)
                {
                    if (!tiles.Add(key)) return false;
                    if (!HighwayGround(key / GridSize, key % GridSize)) raised[i] = true;
                }
            }

            for (int i = 0; i < shapes.Length; i++)
            foreach (float t in GateEndpoints)
            {
                RoadPoint point = shapes[i].Offset(t, 0f, out var direction);
                bool isTerminus = i == 0 && t == 0f || i == shapes.Length - 1 && t == 1f;
                if (GateBoundary(point, direction) != isTerminus) return false;
            }

            // Move a transition to the next suitable dry section when its ramp would
            // dip into a shoreline, terrace or river. No city state is written until
            // the complete route is validated.
            bool ready = false;
            for (int attempt = 0; attempt <= route.Length && !ready; attempt++)
            {
                ready = true;
                for (int a = 0; a < route.Length; a++)
                {
                    if (!raised[a]) { decks[a] = null; continue; }
                    int b = a;
                    while (b + 1 < route.Length && raised[b + 1]) b++;
                    float datum = float.NegativeInfinity;
                    for (int i = a; i <= b; i++)
                    foreach (int key in shapes[i].Tiles.Keys)
                        datum = Math.Max(datum, WorldTerrain.GetSurface(key / GridSize, key % GridSize).MaxY);
                    datum += ElevatedHighway.LevelRise;
                    for (int i = a; i <= b; i++)
                    {
                        bool startHigh = i > a || i == 0;
                        bool endHigh = i < b || i == route.Length - 1;
                        byte flags = (byte)((startHigh ? ElevatedHighway.StartHigh : 0) | (endHigh ? ElevatedHighway.EndHigh : 0));
                        if (PlanElevatedHighway(route[i], 1, out decks[i], out _, datum: datum, endFlags: flags) ==
                            HighwayDeckQuote.Ready) continue;
                        ready = false;
                        if (i == a && a > 0) raised[a - 1] = true;
                        if (i == b && b + 1 < route.Length) raised[b + 1] = true;
                    }
                    a = b;
                }
            }
            if (!ready)
            {
                // Completely uneven or island-only corridors can still carry a
                // through route. Both sea gates enter on the common bridge deck.
                float datum = WorldTerrain.MaxSurfaceY + ElevatedHighway.LevelRise;
                for (int i = 0; i < route.Length; i++)
                    if (PlanElevatedHighway(route[i], 1, out decks[i], out _, datum: datum,
                        endFlags: ElevatedHighway.StartHigh | ElevatedHighway.EndHigh) != HighwayDeckQuote.Ready)
                        return false;
            }

            for (int i = 0; i < route.Length; i++)
            {
                if (decks[i] != null)
                {
                    SetElevatedHighway(_nextElevatedHighway++, decks[i], true);
                    continue;
                }

                foreach (int key in shapes[i].Tiles.Keys)
                {
                    int x = key / GridSize, z = key % GridSize;
                    _cells[x, z] = new CityCell { Type = CellType.Road, RoadType = RoadType.Highway };
                    TrackCell(x, z, CellType.Road);
                }
                AttachHighway(shapes[i]);
            }

            TryInstallStarterDiamond();
            return true;
        }

        private bool TryInstallStarterDiamond()
        {
            var (startX, startZ) = WorldTerrain.Start;
            int bestKey = -1;
            long bestDistSq = long.MaxValue;
            DiamondInterchange bestPlan = null;

            foreach (var shape in _highways.Values)
            foreach (int key in shape.Tiles.Keys)
            {
                int x = key / GridSize, z = key % GridSize;
                long dx = x - startX, dz = z - startZ;
                long distSq = dx * dx + dz * dz;
                if (distSq > bestDistSq || (distSq == bestDistSq && bestKey >= 0 && key >= bestKey)) continue;
                if (QuoteDiamond(x, z, out var plan) != DiamondQuote.Ready) continue;
                bestDistSq = distSq;
                bestKey = key;
                bestPlan = plan;
            }

            if (bestPlan == null) return false;

            var save = bestPlan.Saved;
            for (int side = 0; side < 2; side++)
            {
                int bank = bestPlan.Ramps[side * 2].Bank;
                int bx = bank / GridSize, bz = bank % GridSize;
                if (_cells[bx, bz].Type != CellType.Empty) continue;
                save.banks |= (byte)(1 << side);
                _cells[bx, bz] = new CityCell { Type = CellType.Road };
                TrackCell(bx, bz, CellType.Road);
            }
            bestPlan.Saved = save;
            SetDiamond(bestPlan, true);
            return true;
        }

        private bool IsStarterDiamondBank(int x, int z)
        {
            if (_diamonds.Count == 0) return false;
            int cell = CellIndex(x, z);
            foreach (var diamond in _diamonds.Values)
            {
                if (!IsStarterHighwayAt(diamond.Saved.x, diamond.Saved.z, 0)) continue;
                for (int side = 0; side < 2; side++)
                    if ((diamond.Saved.banks & (1 << side)) != 0 && diamond.Ramps[side * 2].Bank == cell)
                        return true;
            }
            return false;
        }
    }
}
