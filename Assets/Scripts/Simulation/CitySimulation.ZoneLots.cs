using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private const int ZoneLotSchemaVersion = 33;
        internal const int ZoneLotBonusPercent = 10;
        private const int ZoneLotRollPercent = 3;
        private const int ZoneRegionSize = 16;
        private const int ZoneRegionStride = GridSize / ZoneRegionSize;
        private readonly int[] _zoneRegionCounts = new int[ZoneRegionStride * ZoneRegionStride];
        private int _zoneLotCandidates, _activeZoneRegions;

        internal static bool IsZoneLot(CityCell cell) =>
            (cell.LotWidth > 1 || cell.LotDepth > 1) && cell.Model == BuildingModel.Default && IsZoneBuildingType(cell.Type);

        internal static int WithZoneLotBonus(int amount) => amount + amount * ZoneLotBonusPercent / 100;

        internal static Density ZoneLotDensity(CityCell cell) => cell.IsPlannedZone ? (Density)(cell.PlannedZoneDensity - 1) :
            cell.Type == CellType.Industrial
            ? cell.Height >= 3.27f ? Density.High : cell.Height >= 2.73f ? Density.Medium : Density.Low
            : BuildingStyleCatalog.DensityFor(cell);

        // Visual only: a merged lot must read taller than the 1×1 buildings it replaced (1×1 = 1).
        internal static float ZoneLotHeightScale(CellType type, Density density, int size)
        {
            float perTile = type == CellType.Industrial ? .3f : density == Density.Low ? .45f : .8f;
            return 1f + perTile * (Math.Max(1, size) - 1);
        }

        private static int ZoneMaxLevel(CellType type, Density density) => type == CellType.Residential ? (int)density + 1 : 1;

        internal static bool IsZoneLotSize(CellType type, Density density, int size) => (type, density) switch
        {
            (CellType.Residential or CellType.Commercial, Density.Low) => size == 2,
            (CellType.Residential or CellType.Commercial, Density.Medium) => size is 2 or 3,
            (CellType.Industrial, Density.Low) => size is 2 or 3,
            (CellType.Residential or CellType.Commercial or CellType.Industrial, Density.Medium or Density.High) => size is 3 or 4,
            _ => false
        };

        private static bool IsZoneLotCandidate(CityCell cell) =>
            cell.Type != CellType.Residential && BuildingStyleCatalog.Applies(cell) && !cell.HasBuildingLot && !cell.IsPlannedZone &&
            cell.Level == ZoneMaxLevel(cell.Type, ZoneLotDensity(cell));

        private void TrackZoneLotCandidate(int x, int z, CityCell previous, CityCell current)
        {
            bool wasReady = IsZoneLotCandidate(previous);
            bool isReady = IsZoneLotCandidate(current);
            if (wasReady == isReady) return;
            int difference = isReady ? 1 : -1;
            ref int count = ref _zoneRegionCounts[x / ZoneRegionSize * ZoneRegionStride + z / ZoneRegionSize];
            if ((count == 0 && isReady) || (count == 1 && wasReady)) _activeZoneRegions += difference;
            count += difference;
            _zoneLotCandidates += difference;
        }

        private static uint ZoneLotHash(long tick, int x, int z, int seed = 0)
        {
            unchecked
            {
                uint hash = (uint)tick ^ (uint)(tick >> 32) * 0xc2b2ae35u ^
                    (uint)x * 0x9e3779b9u ^ (uint)z * 0x85ebca6bu ^ (uint)seed * 0x27d4eb2du;
                hash = (hash ^ (hash >> 16)) * 0x7feb352du;
                hash = (hash ^ (hash >> 15)) * 0x846ca68bu;
                return hash ^ (hash >> 16);
            }
        }

        private void ConsiderZoneLot(long tick)
        {
            if (_zoneLotCandidates < 4 || ZoneLotHash(tick, 0, 0, Map.Seed) % 100 >= ZoneLotRollPercent) return;
            int target = (int)(ZoneLotHash(tick, 1, 0, Map.Seed) % (uint)_activeZoneRegions);
            // Only one occupied region is inspected. Candidates on its border may form lots across regions.
            for (int region = 0; region < _zoneRegionCounts.Length; region++)
            {
                if (_zoneRegionCounts[region] == 0 || target-- != 0) continue;
                int x0 = region / ZoneRegionStride * ZoneRegionSize, z0 = region % ZoneRegionStride * ZoneRegionSize;
                int bestSize = 0, bestX = 0, bestZ = 0;
                uint bestRoll = uint.MaxValue;
                BuildingLot bestLot = default;
                for (int x = x0; x < x0 + ZoneRegionSize; x++)
                for (int z = z0; z < z0 + ZoneRegionSize; z++)
                {
                    CityCell cell = _cells[x, z];
                    if (!IsZoneLotCandidate(cell)) continue;
                    uint roll = ZoneLotHash(tick, x, z, Map.Seed);
                    for (int size = 4; size >= Math.Max(2, bestSize); size--)
                    {
                        if ((size == bestSize && roll >= bestRoll) ||
                            !TryFindZoneLot(x, z, size, cell, out BuildingLot lot, out int ax, out int az)) continue;
                        bestSize = size;
                        bestX = ax;
                        bestZ = az;
                        bestLot = lot;
                        bestRoll = roll;
                        break;
                    }
                }

                if (bestSize != 0) MergeZoneLot(bestX, bestZ, bestLot);
                return;
            }
        }

        private bool TryFindZoneLot(int x, int z, int size, CityCell first, out BuildingLot lot,
            out int anchorX, out int anchorZ)
        {
            lot = default;
            anchorX = anchorZ = 0;
            Density density = ZoneLotDensity(first);
            int farX = x + size - 1, farZ = z + size - 1;
            if (!IsZoneLotSize(first.Type, density, size) || !IsInBounds(farX, farZ)) return false;

            for (int tx = x; tx <= farX; tx++)
            for (int tz = z; tz <= farZ; tz++)
            {
                CityCell cell = _cells[tx, tz];
                if (cell.Type != first.Type || cell.Level != first.Level || cell.Style != first.Style ||
                    !IsZoneLotCandidate(cell) || ZoneLotDensity(cell) != density) return false;
            }

            var footprint = new BuildingFootprint(size, size);
            for (int pass = 0; pass < 2; pass++)
            for (int turns = 0; turns < BuildingFronts.Length; turns++)
            {
                int ax = turns is 1 or 2 ? farX : x, az = turns is 0 or 1 ? farZ : z;
                if (pass == 0 && FindAdjacentBuildingFacing(ax, az) != turns) continue;
                var candidate = new BuildingLot(ax, az, footprint, turns);
                if (FirstLotRoad(candidate, BuildingFronts[turns]) < 0) continue;
                if (CheckLotGround(candidate, false) != LotIssue.None) return false;
                lot = candidate;
                anchorX = ax;
                anchorZ = az;
                return true;
            }
            return false;
        }

        private void MergeZoneLot(int x, int z, BuildingLot lot)
        {
            // A pre-merge build step can contain only part of the new footprint.
            for (int i = _undoSteps.Count - 1; i >= 0; i--)
            {
                var cells = _undoSteps[i].Cells;
                if (cells == null) continue;
                foreach (var entry in cells)
                {
                    if (entry.X < lot.MinX || entry.X > lot.MaxX || entry.Z < lot.MinZ || entry.Z > lot.MaxZ) continue;
                    _undoSteps.RemoveAt(i);
                    break;
                }
            }

            CityCell cell = _cells[x, z];
            cell.LotWidth = (byte)lot.Width;
            cell.LotDepth = (byte)lot.Depth;
            cell.LotTurns = (byte)lot.QuarterTurns;
            if (cell.Style == 0 && cell.Type == CellType.Industrial)
                cell.Style = PickIndustrialLotStyle(x, z, lot.Width);
            SetBuildingLot(x, z, cell, lot, null, notify: true);
            TakeDroppedEducation();
        }

        private byte PickIndustrialLotStyle(int x, int z, int size)
        {
            int count = BuildingStyleCatalog.ZoneLotStyleCount(CellType.Industrial, size);
            int choice = 1 + (int)(ZoneLotHash(1741, x, z, Map.Seed) % (uint)count);
            return BuildingStyleCatalog.ZoneLotStyleId(CellType.Industrial, size, choice);
        }

        internal static CityCell ZoneLotModel(CellType type, Density density)
        {
            int level = ZoneMaxLevel(type, density);
            float height = type switch
            {
                CellType.Residential => 2.8f + (int)density * 1.4f,
                CellType.Commercial => 4.6f + (int)density * 1.2f,
                _ => 2.45f + (int)density * 0.55f
            };
            return new CityCell { Type = type, Level = level, Height = height };
        }

        private static bool IsValidZoneLot(CityCell cell, int version) =>
            version >= ZoneLotSchemaVersion && (cell.Level > 0 || cell.IsPlannedZone) &&
            (cell.LotWidth == cell.LotDepth ? IsZoneLotSize(cell.Type, ZoneLotDensity(cell), cell.LotWidth) :
                version >= ResidentialBrushSchemaVersion && cell.Type == CellType.Residential && cell.IsPlannedZone &&
                cell.LotWidth == 1 && cell.LotDepth == 2 && SupportsResidentialFootprint(1, 2, ZoneLotDensity(cell)));

        private int LotUtilityNetwork(int x, int z, int preferred, long[] capacity, int required)
        {
            if (preferred != 0 && capacity[preferred] >= required) return preferred;
            BuildingLot lot = GetBuildingLot(x, z);
            for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
            for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
            {
                RoadConnections edge = LotEdgeAccess(lot, tx, tz) & Roads.GetFrontageAccess(tx, tz);
                foreach (RoadConnections side in BuildingFronts)
                {
                    if ((edge & side) == 0) continue;
                    int road = Roads.FrontageRoad(tx, tz, side);
                    if (road < 0) continue;
                    int network = _roadComponent[road];
                    if (network != 0 && capacity[network] >= required) return network;
                }
            }
            return preferred;
        }

        private int ResidentialTaxBase(int x, int z, CityCell cell)
        {
            int residents = OccupiedResidents(cell);
            if (residents == 0) return 0;
            if (!IsZoneLot(cell)) return residents * 5 / 4 * LandValueTaxPercent(x, z) / 100;
            int tileBase = cell.Level * ResidentsPerLevel * 5 / 4;
            BuildingLot lot = GetBuildingLot(x, z);
            int total = 0;
            for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
            for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
                total += tileBase * LandValueTaxPercent(tx, tz) / 100;
            return WithZoneLotBonus(total) * residents / HousingCapacity(cell);
        }

        private int BusinessTaxBase(int x, int z, CityCell cell, out int parkingBase)
        {
            parkingBase = 0;
            int taxable = 15 * cell.Level * EmploymentAt(x, z) * QualificationFill(cell.Model, cell.Type) / 10000;
            if (!IsZoneLot(cell))
            {
                if (cell.Type == CellType.Commercial) taxable = taxable * LandValueTaxPercent(x, z) / 100;
                if (NeedsGarbageCollection(x, z)) taxable = taxable * 80 / 100;
                if (cell.Model == BuildingModel.NightMarket) taxable = taxable * 120 / 100;
                taxable = taxable * CargoTaxPercent(x, z) / 100;
                if (cell.Type == CellType.Commercial && HasParking(x, z)) parkingBase = taxable;
                return taxable;
            }

            BuildingLot lot = GetBuildingLot(x, z);
            int total = 0;
            bool garbage = NeedsGarbageCollection(x, z);
            int cargo = CargoTaxPercent(x, z);
            for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
            for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
            {
                int tile = cell.Type == CellType.Commercial ? taxable * LandValueTaxPercent(tx, tz) / 100 : taxable;
                if (garbage) tile = tile * 80 / 100;
                tile = tile * cargo / 100;
                total += tile;
                if (cell.Type == CellType.Commercial && HasParking(tx, tz)) parkingBase += tile;
            }
            parkingBase = WithZoneLotBonus(parkingBase);
            return WithZoneLotBonus(total);
        }

        private ServiceCoverage ZoneLotCoverage(int x, int z)
        {
            CityCell cell = _cells[x, z];
            int index = cell.IsBuildingPart ? cell.LotAnchor : CellIndex(x, z);
            if (cell.IsBuildingPart) cell = _cells[index / GridSize, index % GridSize];
            if (!IsZoneLot(cell)) return _coverage[CellIndex(x, z)];
            BuildingLot lot = GetBuildingLot(index / GridSize, index % GridSize);
            ServiceCoverage coverage = ServiceCoverage.None;
            for (int tx = lot.MinX; tx <= lot.MaxX; tx++)
            for (int tz = lot.MinZ; tz <= lot.MaxZ; tz++)
                coverage |= _coverage[CellIndex(tx, tz)];
            return coverage;
        }
    }
}
