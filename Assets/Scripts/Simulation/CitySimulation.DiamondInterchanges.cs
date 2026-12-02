using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum DiamondQuote { Ready, Highway, Alignment, Water, Slope, Obstructed, Nearby, Funds }

    [Serializable]
    public struct SavedDiamondInterchange
    {
        public int x, z;
        public byte banks;
        public bool elevated;
        public ushort crossMask;
    }

    internal sealed class DiamondRamp
    {
        internal const float HalfWidth = .37f;
        internal const float TaperCells = 3.5f;
        internal const float StreetLane = .19f;
        internal readonly bool Entrance, Forward, Elevated;
        internal readonly int Bank;
        internal readonly float HighwayDistance;
        internal readonly float GroundHeight, DeckHeight;
        private readonly RoadArc _ramp, _taper;
        private readonly DiamondInterchange _diamond;
        internal float Length => (_ramp.Length + _taper.Length) * ElevatedHighway.TileSize;
        internal float RampLength => _ramp.Length * ElevatedHighway.TileSize;
        internal float TaperLength => _taper.Length * ElevatedHighway.TileSize;

        internal DiamondRamp(bool entrance, bool forward, int bank, float highwayDistance,
            RoadArc ramp, RoadArc taper, DiamondInterchange diamond)
        {
            Entrance = entrance;
            Forward = forward;
            Elevated = diamond.Elevated;
            Bank = bank;
            HighwayDistance = highwayDistance;
            _ramp = ramp;
            _taper = taper;
            GroundHeight = diamond.Height;
            DeckHeight = diamond.DeckHeight;
            _diamond = diamond;
        }

        internal RoadPoint Sample(float distance, out RoadPoint direction, out float height, out float grade)
        {
            float clamped = Math.Max(0f, Math.Min(Length, distance));
            float s = clamped / ElevatedHighway.TileSize;
            var first = Entrance ? _ramp : _taper;
            var second = Entrance ? _taper : _ramp;
            bool inFirst = s <= first.Length;
            var arc = inFirst ? first : second;
            float offset = inFirst ? s : s - first.Length;
            RoadPoint point = arc.Sample(offset, out direction);

            if (!Elevated)
            {
                const float h = .0125f;
                height = GroundHeight + _diamond.ApronLift(point);
                grade = (_diamond.ApronLift(point + direction * h) - _diamond.ApronLift(point - direction * h)) /
                    (2f * h * ElevatedHighway.TileSize);
                return point;
            }

            float deltaH = DeckHeight - GroundHeight;
            float rampMeters = Math.Max(0.001f, _ramp.Length * ElevatedHighway.TileSize);
            if (Entrance)
            {
                if (!inFirst)
                {
                    height = DeckHeight;
                    grade = 0f;
                }
                else
                {
                    float t = Math.Max(0f, Math.Min(1f, offset / Math.Max(0.001f, _ramp.Length)));
                    height = GroundHeight + deltaH * t * t * (3f - 2f * t);
                    grade = 6f * t * (1f - t) * deltaH / rampMeters;
                }
            }
            else
            {
                if (inFirst)
                {
                    height = DeckHeight;
                    grade = 0f;
                }
                else
                {
                    float t = Math.Max(0f, Math.Min(1f, offset / Math.Max(0.001f, _ramp.Length)));
                    height = DeckHeight - deltaH * t * t * (3f - 2f * t);
                    grade = -6f * t * (1f - t) * deltaH / rampMeters;
                }
            }
            return point;
        }
    }

    internal sealed class DiamondInterchange
    {
        internal SavedDiamondInterchange Saved;
        internal readonly int Highway, Dx, Dz;
        internal readonly float Height, DeckHeight;
        internal readonly bool Elevated;
        internal readonly DiamondRamp[] Ramps;
        internal readonly Dictionary<int, List<(DiamondRamp Ramp, int Step)>> RampTiles = new Dictionary<int, List<(DiamondRamp, int)>>();
        internal readonly HashSet<int> Tiles = new HashSet<int>();
        internal readonly HashSet<int> BlockedTiles = new HashSet<int>();
        internal const int RampSteps = 72;
        internal const float ApronRim = .47f;
        internal const float ApronOpeningRise = .38f;

        internal DiamondInterchange(SavedDiamondInterchange save, int highway, int dx, int dz,
            float height, float deckHeight, bool elevated, DiamondRamp[] ramps)
        {
            Saved = save;
            Highway = highway;
            Dx = dx;
            Dz = dz;
            Height = height;
            DeckHeight = deckHeight;
            Elevated = elevated;
            Ramps = ramps;
        }

        internal RoadConnections BridgeAxis => Dx != 0 ? CitySimulation.BridgeAlongZ : CitySimulation.BridgeAlongX;

        internal (int X, int Z) CrossSection(int offset) => (Saved.x + Dz * offset, Saved.z + Dx * offset);

        internal bool IsUnderpassTile(int x, int z)
        {
            if (!Elevated) return false;
            int along = (x - Saved.x) * Dx + (z - Saved.z) * Dz;
            int across = (z - Saved.z) * Dx + (x - Saved.x) * Dz;
            return along == 0 && Math.Abs(across) <= CitySimulation.OverpassLength / 2;
        }

        internal bool TryBankOutward(int x, int z, out RoadPoint outward)
        {
            int offset = CitySimulation.OverpassLength / 2;
            if ((x, z) == CrossSection(-offset)) { outward = new RoadPoint(-Dz, -Dx); return true; }
            if ((x, z) == CrossSection(offset)) { outward = new RoadPoint(Dz, Dx); return true; }
            outward = default;
            return false;
        }

        internal bool TryBridgeProfile(int x, int z, out BridgeProfile profile)
        {
            profile = default;
            if (Elevated) return false;
            int along = (x - Saved.x) * Dx + (z - Saved.z) * Dz;
            int across = (z - Saved.z) * Dx + (x - Saved.x) * Dz;
            if (along != 0 || Math.Abs(across) >= CitySimulation.OverpassLength / 2) return false;
            profile = new BridgeProfile(BridgeAxis, across + CitySimulation.OverpassLength / 2 - 1,
                CitySimulation.OverpassLength - 1, Height, Height, overpass: true);
            return true;
        }

        internal float ApronLift(RoadPoint point)
        {
            bool alongZ = Dx != 0;
            float along = alongZ ? point.Z : point.X;
            int tile = (int)Math.Floor(along);
            int x = alongZ ? Saved.x : tile, z = alongZ ? tile : Saved.z;
            if (!TryBridgeProfile(x, z, out var profile) || profile.Index != 0 && profile.Index != profile.Count - 1)
                return 0f;
            float lateral = Math.Abs((alongZ ? point.X - Saved.x : point.Z - Saved.z) - .5f);
            float offset = (along - tile) * BridgeProfile.OverpassSlices;
            int slice = (int)offset;
            float from = profile.HeightAt(slice / (float)BridgeProfile.OverpassSlices);
            float to = profile.HeightAt((slice + 1) / (float)BridgeProfile.OverpassSlices);
            float rise = from + (to - from) * (offset - slice) - Height;
            float inside = Math.Max(profile.Start, profile.End) - Height;
            return rise * Falloff(lateral, ApronRim, ApronRim + .65f) * Falloff(rise, ApronOpeningRise, inside);

            static float Falloff(float value, float from, float to)
            {
                if (value <= from) return 1f;
                if (value >= to) return 0f;
                float t = (value - from) / (to - from);
                return 1f - t * t * (3f - 2f * t);
            }
        }
    }

    public sealed partial class CitySimulation
    {
        private const int DiamondSchemaVersion = MapGateSchemaVersion + 1;
        internal const int SmartDiamondSchemaVersion = RiceTruckSchemaVersion + 1;
        private const int DiamondDemolitionOffset = 5 * GridSize * GridSize;
        internal const int DiamondCost = 8600;
        private const int DiamondLead = 11;
        private readonly SortedDictionary<int, DiamondInterchange> _diamonds = new SortedDictionary<int, DiamondInterchange>();
        private readonly Dictionary<int, DiamondInterchange> _diamondTiles = new Dictionary<int, DiamondInterchange>();
        private List<DiamondInterchange> _removedDiamonds;
        internal event Action<int, int> DiamondTileChanged;
        internal IReadOnlyDictionary<int, DiamondInterchange> DiamondInterchanges => _diamonds;
        internal DiamondInterchange DiamondAt(int x, int z) =>
            IsInBounds(x, z) ? _diamondTiles.GetValueOrDefault(CellIndex(x, z)) : null;

        private bool HighwayHasDiamond(int parent, bool elevated)
        {
            foreach (var diamond in _diamonds.Values)
                if (diamond.Highway == parent && diamond.Elevated == elevated) return true;
            return false;
        }

        internal bool TrySnapDiamond(int x, int z, int searchRadius, int slideRadius,
            out int snapX, out int snapZ, out DiamondQuote quote, out DiamondInterchange plan)
        {
            snapX = x;
            snapZ = z;
            quote = QuoteDiamond(x, z, out plan);
            if (quote == DiamondQuote.Ready) return true;

            int bestCenterX = x, bestCenterZ = z;
            float bestDistSq = float.MaxValue;
            bool foundCenter = false;
            int bestDx = 0, bestDz = 0;

            for (int r = 0; r <= searchRadius; r++)
            {
                for (int ox = -r; ox <= r; ox++)
                for (int oz = -r; oz <= r; oz++)
                {
                    if (Math.Max(Math.Abs(ox), Math.Abs(oz)) != r) continue;
                    int tx = x + ox, tz = z + oz;
                    if (!IsInBounds(tx, tz)) continue;
                    if (!TryHighwayCenterAt(tx, tz, out int cx, out int cz, out int dx, out int dz)) continue;
                    float distSq = (cx - x) * (cx - x) + (cz - z) * (cz - z);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestCenterX = cx;
                        bestCenterZ = cz;
                        bestDx = dx;
                        bestDz = dz;
                        foundCenter = true;
                    }
                }
                if (foundCenter && r >= 2) break;
            }

            if (!foundCenter) return false;

            quote = QuoteDiamond(bestCenterX, bestCenterZ, out plan);
            snapX = bestCenterX;
            snapZ = bestCenterZ;
            if (quote == DiamondQuote.Ready) return true;

            for (int step = 1; step <= slideRadius; step++)
            {
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    int cx = bestCenterX + bestDx * dir * step;
                    int cz = bestCenterZ + bestDz * dir * step;
                    if (!IsInBounds(cx, cz)) continue;
                    DiamondQuote candidateQuote = QuoteDiamond(cx, cz, out var candidatePlan);
                    if (candidateQuote == DiamondQuote.Ready)
                    {
                        snapX = cx;
                        snapZ = cz;
                        quote = candidateQuote;
                        plan = candidatePlan;
                        return true;
                    }
                }
            }
            return true;
        }

        internal bool TrySlideDiamond(int x, int z, int step, out int nextX, out int nextZ)
        {
            nextX = x;
            nextZ = z;
            if (!TryHighwayCenterAt(x, z, out int cx, out int cz, out int dx, out int dz)) return false;
            int tx = cx + dx * step;
            int tz = cz + dz * step;
            if (!IsInBounds(tx, tz)) return false;
            if (ElevatedHighwayAt(tx, tz) == 0 && GroundHighwayAt(tx, tz) == 0) return false;
            nextX = tx;
            nextZ = tz;
            return true;
        }

        private bool TryHighwayCenterAt(int x, int z, out int cx, out int cz, out int dx, out int dz)
        {
            cx = x; cz = z; dx = 0; dz = 0;
            int elevId = ElevatedHighwayAt(x, z);
            int groundId = GroundHighwayAt(x, z);
            if (elevId == 0 && groundId == 0) return false;
            HighwayGeometry geometry = elevId != 0 ? _elevatedHighways[elevId].Geometry : _highways[groundId];
            var sample = new RoadPoint(x + .5f, z + .5f);
            float middle = geometry.Arc.ClosestDistance(sample);
            var point = geometry.Arc.Sample(middle, out var heading);
            dx = Math.Abs(heading.X) > Math.Abs(heading.Z) ? 1 : 0;
            dz = 1 - dx;
            cx = (int)Math.Floor(point.X);
            cz = (int)Math.Floor(point.Z);
            return IsInBounds(cx, cz);
        }

        internal DiamondQuote QuoteDiamond(int x, int z, out DiamondInterchange plan, bool restore = false,
            byte banks = 0, bool? forceElevated = null, ushort crossMask = 0)
        {
            plan = null;
            if (!IsInBounds(x, z)) return DiamondQuote.Highway;

            int elevId = ElevatedHighwayAt(x, z);
            int groundId = GroundHighwayAt(x, z);
            bool elevated;
            int highway;
            if (forceElevated.HasValue)
            {
                elevated = forceElevated.Value;
                highway = elevated ? elevId : groundId;
            }
            else if (elevId != 0)
            {
                elevated = true;
                highway = elevId;
            }
            else
            {
                elevated = false;
                highway = groundId;
            }

            if (highway == 0) return DiamondQuote.Highway;
            if (DiamondAt(x, z) != null) return DiamondQuote.Nearby;

            ElevatedHighway deck = elevated ? _elevatedHighways[highway] : null;
            HighwayGeometry geometry = elevated ? deck.Geometry : _highways[highway];
            var center = new RoadPoint(x + .5f, z + .5f);
            float middle = geometry.Arc.ClosestDistance(center);
            var point = geometry.Arc.Sample(middle, out var heading);
            int dx = Math.Abs(heading.X) > Math.Abs(heading.Z) ? 1 : 0, dz = 1 - dx;
            var axis = new RoadPoint(dx, dz);
            if (Math.Abs(RoadPoint.Dot(heading, axis)) < .995f || (center - point).Length > .42f ||
                middle < DiamondLead + .75f || middle + DiamondLead + .75f > geometry.Arc.Length)
                return DiamondQuote.Alignment;

            float level = WorldTerrain.SurfaceY(x, z);
            float deckHeight = level;
            if (elevated)
            {
                float middleMeters = middle * ElevatedHighway.TileSize;
                float leadMeters = DiamondLead * ElevatedHighway.TileSize;
                deckHeight = deck.HeightAtDistance(middleMeters);
                float leftHeight = deck.HeightAtDistance(middleMeters - leadMeters);
                float rightHeight = deck.HeightAtDistance(middleMeters + leadMeters);
                if (Math.Abs(leftHeight - deckHeight) > .08f || Math.Abs(rightHeight - deckHeight) > .08f)
                    return DiamondQuote.Alignment;
                if (deckHeight - ElevatedHighway.DeckThickness - level < ElevatedHighway.RoadClearance)
                    return DiamondQuote.Slope;
            }

            const int bankOffset = OverpassLength / 2;
            var ramps = new DiamondRamp[4];
            var save = new SavedDiamondInterchange { x = x, z = z, banks = banks, elevated = elevated, crossMask = crossMask };
            var diamond = new DiamondInterchange(save, highway, dx, dz, level, deckHeight, elevated, ramps);
            plan = diamond;

            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            Span<RoadPoint> clipped = stackalloc RoadPoint[8];
            for (int side = 0; side < 2; side++)
            {
                bool forward = side == 0 ? RoadPoint.Dot(heading, axis) > 0f : RoadPoint.Dot(heading, axis) < 0f;
                var travel = axis * (side == 0 ? 1f : -1f);
                var rampSide = travel.Right;
                var bankPoint = center + rampSide * bankOffset;
                int bank = CellIndex((int)bankPoint.X, (int)bankPoint.Z);
                for (int branch = 0; branch < 2; branch++)
                {
                    bool entrance = branch == 1;
                    float sign = (entrance == forward ? 1f : -1f);
                    float merge = middle + sign * DiamondLead;
                    float peel = merge - sign * DiamondRamp.TaperCells;
                    RoadPoint lane = geometry.Arc.Sample(merge, out var laneTangent);
                    RoadPoint shoulder = geometry.Arc.Sample(peel, out var shoulderTangent);
                    if (!forward) { laneTangent *= -1f; shoulderTangent *= -1f; }
                    lane += laneTangent.Right * .8f;
                    shoulder += shoulderTangent.Right * 1.27f;
                    var streetTangent = rampSide * (entrance ? -1f : 1f);
                    var streetLane = bankPoint + streetTangent.Right * DiamondRamp.StreetLane;
                    RoadArc taper = entrance ? Curve(shoulder, shoulderTangent, lane, laneTangent, 1.05f, 1.05f) :
                        Curve(lane, laneTangent, shoulder, shoulderTangent, 1.05f, 1.05f);
                    RoadArc ramp = entrance ? Curve(streetLane, streetTangent, shoulder, shoulderTangent, 1.65f, 3.15f) :
                        Curve(shoulder, shoulderTangent, streetLane, streetTangent, 3.15f, 1.65f);
                    float highwayDist = elevated
                        ? (forward ? merge * ElevatedHighway.TileSize : deck.Length - merge * ElevatedHighway.TileSize)
                        : (forward ? merge : geometry.Arc.Length - merge) * ElevatedHighway.TileSize;
                    var path = new DiamondRamp(entrance, forward, bank, highwayDist, ramp, taper, diamond);
                    ramps[side * 2 + branch] = path;
                    for (int step = 0; step < DiamondInterchange.RampSteps; step++)
                    {
                        RampQuad(path, step, DiamondRamp.HalfWidth, quad);
                        int minX = (int)Math.Floor(Math.Min(Math.Min(quad[0].X, quad[1].X), Math.Min(quad[2].X, quad[3].X)));
                        int minZ = (int)Math.Floor(Math.Min(Math.Min(quad[0].Z, quad[1].Z), Math.Min(quad[2].Z, quad[3].Z)));
                        int maxX = (int)Math.Floor(Math.Max(Math.Max(quad[0].X, quad[1].X), Math.Max(quad[2].X, quad[3].X)));
                        int maxZ = (int)Math.Floor(Math.Max(Math.Max(quad[0].Z, quad[1].Z), Math.Max(quad[2].Z, quad[3].Z)));
                        for (int xx = minX; xx <= maxX; xx++)
                        for (int zz = minZ; zz <= maxZ; zz++)
                        {
                            if (!IsInBounds(xx, zz)) return DiamondQuote.Alignment;
                            if (HighwayGeometry.ClipToTile(quad, xx, zz, clipped) < 3) continue;
                            int key = CellIndex(xx, zz);
                            diamond.Tiles.Add(key);
                            if (!diamond.RampTiles.TryGetValue(key, out var slices))
                                diamond.RampTiles.Add(key, slices = new List<(DiamondRamp, int)>());
                            slices.Add((path, step));
                        }
                    }
                }
            }

            for (int i = -bankOffset; i <= bankOffset; i++)
            {
                (int tx, int tz) = diamond.CrossSection(i);
                if (!IsInBounds(tx, tz)) return DiamondQuote.Alignment;
                diamond.Tiles.Add(CellIndex(tx, tz));
            }

            DiamondQuote error = DiamondQuote.Ready;
            foreach (int key in diamond.Tiles)
            {
                int tx = key / GridSize, tz = key % GridSize;
                DiamondQuote tileError = DiamondQuote.Ready;
                if (DiamondAt(tx, tz) != null || PresetRampAt(tx, tz) != null)
                    tileError = DiamondQuote.Nearby;
                else if (!WorldTerrain.IsLand(tx, tz))
                    tileError = DiamondQuote.Water;
                else if (WorldTerrain.IsSlope(tx, tz) || Math.Abs(WorldTerrain.SurfaceY(tx, tz) - level) > .02f)
                    tileError = DiamondQuote.Slope;
                else
                {
                    var cell = _cells[tx, tz];
                    int otherElev = ElevatedHighwayAt(tx, tz);
                    bool ownElevated = elevated && otherElev == highway;
                    bool ownGround = !elevated && cell.RoadType == RoadType.Highway && GroundHighwayAt(tx, tz) == highway;
                    bool isBank = key == ramps[0].Bank || key == ramps[2].Bank;
                    bool isUnderpass = elevated && diamond.IsUnderpassTile(tx, tz);

                    if ((otherElev != 0 && !ownElevated) || ThroughStationTrack(tx, tz) != RoadConnections.None)
                        tileError = DiamondQuote.Obstructed;
                    else if (cell.Type == CellType.Empty || ownGround)
                        tileError = DiamondQuote.Ready;
                    else if ((isBank || isUnderpass) && cell.Type == CellType.Road &&
                        (cell.RoadType == RoadType.Street || cell.RoadType == RoadType.Avenue) &&
                        !cell.IsBridge && cell.OverpassAxis == RoadConnections.None &&
                        SegmentAt(tx, tz) == 0 && Roads.GetEdit(tx, tz) == 0)
                        tileError = DiamondQuote.Ready;
                    else
                        tileError = DiamondQuote.Obstructed;
                }

                if (tileError != DiamondQuote.Ready)
                {
                    diamond.BlockedTiles.Add(key);
                    if (error == DiamondQuote.Ready) error = tileError;
                }
            }

            if (error != DiamondQuote.Ready) return error;
            return restore || !IsBankrupt && Money >= DiamondCost ? DiamondQuote.Ready : DiamondQuote.Funds;
        }

        internal bool TryBuildDiamond(int x, int z)
        {
            if (QuoteDiamond(x, z, out var plan) != DiamondQuote.Ready) return false;
            var save = plan.Saved;
            var changed = new List<(int X, int Z, CityCell Cell)>(plan.Elevated ? OverpassLength : 2);
            if (plan.Elevated)
            {
                int bankOffset = OverpassLength / 2;
                for (int i = -bankOffset; i <= bankOffset; i++)
                {
                    (int cx, int cz) = plan.CrossSection(i);
                    if (_cells[cx, cz].Type != CellType.Empty) continue;
                    int bit = i + bankOffset;
                    save.crossMask |= (ushort)(1 << bit);
                    if (i == -bankOffset) save.banks |= 1;
                    else if (i == bankOffset) save.banks |= 2;
                    SetOverpassCell(cx, cz, new CityCell { Type = CellType.Road }, changed);
                }
            }
            else
            {
                for (int side = 0; side < 2; side++)
                {
                    int bank = plan.Ramps[side * 2].Bank;
                    int bx = bank / GridSize, bz = bank % GridSize;
                    if (_cells[bx, bz].Type != CellType.Empty) continue;
                    save.banks |= (byte)(1 << side);
                    SetOverpassCell(bx, bz, new CityCell { Type = CellType.Road }, changed);
                }
            }
            plan.Saved = save;
            SetDiamond(plan, true);
            FinishOverpassChange(changed, DiamondCost);
            _undoSteps[_undoSteps.Count - 1].DiamondAdded = plan;
            return true;
        }

        private bool RemoveDiamond(DiamondInterchange diamond, int cost, List<(int X, int Z, CityCell Cell)> changed)
        {
            SetDiamond(diamond, false);
            (_removedDiamonds ??= new List<DiamondInterchange>()).Add(diamond);
            if (diamond.Elevated)
            {
                int bankOffset = OverpassLength / 2;
                for (int i = -bankOffset; i <= bankOffset; i++)
                {
                    int bit = i + bankOffset;
                    if ((diamond.Saved.crossMask & (1 << bit)) == 0) continue;
                    (int cx, int cz) = diamond.CrossSection(i);
                    SetOverpassCell(cx, cz, default, changed);
                }
            }
            else
            {
                for (int side = 0; side < 2; side++)
                {
                    if ((diamond.Saved.banks & (1 << side)) == 0) continue;
                    int bank = diamond.Ramps[side * 2].Bank;
                    SetOverpassCell(bank / GridSize, bank % GridSize, default, changed);
                }
            }
            Money -= cost;
            return true;
        }

        private void SetDiamond(DiamondInterchange diamond, bool present)
        {
            int anchor = CellIndex(diamond.Saved.x, diamond.Saved.z);
            if (present) _diamonds.Add(anchor, diamond);
            else _diamonds.Remove(anchor);
            foreach (int key in diamond.Tiles)
            {
                if (present) _diamondTiles.Add(key, diamond);
                else _diamondTiles.Remove(key);
            }
            if (!diamond.Elevated)
            {
                int bankOffset = OverpassLength / 2;
                for (int i = -bankOffset + 1; i < bankOffset; i++)
                {
                    (int x, int z) = diamond.CrossSection(i);
                    Roads.SetDiamondDeck(x, z, present);
                    Roads.SetOverpassCrossing(x, z, present ? diamond.BridgeAxis : RoadConnections.None);
                    if (present) Roads.SetRoad(x, z, true, diamond.BridgeAxis);
                    else if (_highwayTiles.TryGetValue(CellIndex(x, z), out var owners))
                        UpdateHighwayRoad(CellIndex(x, z), owners);
                    else Roads.SetRoad(x, z, false);
                }
            }
            HighwayNetworkVersion++;
            _powerDirty = _coverageDirty = true;
            InvalidateTraffic();
            foreach (int key in diamond.Tiles)
            {
                CellChanged?.Invoke(key / GridSize, key % GridSize);
                DiamondTileChanged?.Invoke(key / GridSize, key % GridSize);
            }
        }

        internal bool TryFindDiamondRoute(DiamondInterchange diamond, DiamondRamp ramp, RoadPoint highwayEndpoint,
            List<HighwayLeg> route)
        {
            route.Clear();
            if (DiamondAt(diamond.Saved.x, diamond.Saved.z) != diamond ||
                Array.IndexOf(diamond.Ramps, ramp) < 0) return false;
            HighwayGeometry shape;
            if (diamond.Elevated)
            {
                if (!_elevatedHighways.TryGetValue(diamond.Highway, out var deck)) return false;
                shape = deck.Geometry;
            }
            else if (!_highways.TryGetValue(diamond.Highway, out shape))
                return false;
            return TrySpliceHighwayRamp(shape, ramp.Entrance, ramp.Forward, ramp.HighwayDistance, highwayEndpoint,
                new HighwayLeg(diamond, ramp), route);
        }

        private bool TrySpliceHighwayRamp(HighwayGeometry shape, bool entrance, bool forward, float distance,
            RoadPoint highwayEndpoint, HighwayLeg branch, List<HighwayLeg> route)
        {
            RoadPoint seam = shape.Offset(entrance == forward ? 0f : 1f, 0f, out _);
            bool found = entrance ? TryFindHighwayRoute(seam, highwayEndpoint, route) :
                TryFindHighwayRoute(highwayEndpoint, seam, route);
            if (!found) return false;
            int legIndex = entrance ? 0 : route.Count - 1;
            var leg = route[legIndex];
            if (leg.Geometry != shape || leg.Forward != forward)
            {
                route.Clear();
                return false;
            }
            route[legIndex] = entrance ? leg.Trim(distance, leg.Length) : leg.Trim(0f, distance);
            if (entrance) route.Insert(0, branch);
            else route.Add(branch);
            return true;
        }

        private void WriteDiamonds(CitySnapshot snapshot)
        {
            if (_diamonds.Count == 0) return;
            snapshot.diamondInterchanges = new SavedDiamondInterchange[_diamonds.Count];
            int i = 0;
            foreach (var node in _diamonds.Values) snapshot.diamondInterchanges[i++] = node.Saved;
        }

        private bool RestoreDiamonds(CitySnapshot snapshot)
        {
            if (snapshot.diamondInterchanges == null || snapshot.diamondInterchanges.Length == 0) return true;
            if (snapshot.schemaVersion < DiamondSchemaVersion) return false;
            foreach (var saved in snapshot.diamondInterchanges)
            {
                if ((saved.elevated || saved.crossMask != 0) && snapshot.schemaVersion < SmartDiamondSchemaVersion)
                    return false;
                if ((saved.banks & ~3) != 0 ||
                    QuoteDiamond(saved.x, saved.z, out var plan, true, saved.banks, saved.elevated, saved.crossMask) != DiamondQuote.Ready)
                    return false;
                foreach (var ramp in plan.Ramps)
                    if (_cells[ramp.Bank / GridSize, ramp.Bank % GridSize].Type != CellType.Road) return false;
                if (saved.elevated)
                {
                    int bankOffset = OverpassLength / 2;
                    for (int i = -bankOffset; i <= bankOffset; i++)
                    {
                        (int cx, int cz) = plan.CrossSection(i);
                        if (_cells[cx, cz].Type != CellType.Road) return false;
                    }
                }
                SetDiamond(plan, true);
            }
            return true;
        }

        internal static void RampQuad(DiamondRamp ramp, int step, float width, Span<RoadPoint> quad, float offset = 0f)
        {
            RoadPoint a = ramp.Sample(ramp.Length * step / DiamondInterchange.RampSteps, out var first, out _, out _);
            RoadPoint b = ramp.Sample(ramp.Length * (step + 1) / DiamondInterchange.RampSteps, out var last, out _, out _);
            a += first.Right * offset;
            b += last.Right * offset;
            quad[0] = a - first.Right * width;
            quad[1] = a + first.Right * width;
            quad[2] = b + last.Right * width;
            quad[3] = b - last.Right * width;
        }

        private static RoadArc Curve(RoadPoint a, RoadPoint forward, RoadPoint b, RoadPoint arrival, float first, float last)
        {
            RoadPoint c = a + forward * first, d = b - arrival * last;
            return new RoadArc(new RoadSegment(a.X, a.Z, c.X, c.Z, b.X, b.Z, RoadType.OneWay)
                { starterCubic = true, c2x = d.X, c2z = d.Z });
        }
    }
}
