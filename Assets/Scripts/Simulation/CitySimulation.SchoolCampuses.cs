using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct SchoolWingSpec
    {
        internal readonly int Length, Seats, Cost;
        internal int Upkeep => Seats / 15;

        internal SchoolWingSpec(int length, int seats, int cost)
        {
            Length = length;
            Seats = seats;
            Cost = cost;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int SchoolCampusSchemaVersion = 35;

        internal static SchoolWingSpec SchoolWing(BuildingModel model) => model switch
        {
            BuildingModel.Preschool => new SchoolWingSpec(1, 20, 160),
            BuildingModel.PrimarySchool => new SchoolWingSpec(2, 60, 320),
            BuildingModel.HighSchool => new SchoolWingSpec(3, 120, 550),
            BuildingModel.University => new SchoolWingSpec(4, 240, 1000),
            _ => default
        };

        internal static int SchoolSeats(CityCell cell) =>
            BuildingCatalog.Get(cell.Model).Seats + (cell.HasSchoolWing ? SchoolWing(cell.Model).Seats : 0);

        internal int BuildingServiceUpkeep(CityCell cell)
        {
            int upkeep = BuildingCatalog.ServiceUpkeep(cell.Model) + (cell.HasSchoolWing ? SchoolWing(cell.Model).Upkeep : 0);
            return UtilityCatalog.Kind(cell) == UtilityKind.None ? FundedUpkeep(cell.Model, upkeep) : UtilityCatalog.Upkeep(cell, upkeep);
        }

        private HashSet<int> _unplacedSchoolHomes;

        internal int GetSchoolUnplacedStudents(int x, int z)
        {
            if (!IsInBounds(x, z)) return 0;
            CityCell school = _cells[x, z];
            if (school.Type != CellType.School) return 0;
            RefreshCoverage();

            int radius = FundedRadius(school.Model, ServiceCatalog.Get(school.Model).Radius);
            var homes = _unplacedSchoolHomes ??= new HashSet<int>();
            homes.Clear();
            int unplaced = 0;
            for (int tx = Math.Max(0, x - radius); tx <= Math.Min(GridSize - 1, x + radius); tx++)
            for (int tz = Math.Max(0, z - radius); tz <= Math.Min(GridSize - 1, z + radius); tz++)
            {
                int dx = tx - x, dz = tz - z;
                if (dx * dx + dz * dz > radius * radius) continue;
                int home = BuildingAnchorIndex(tx, tz);
                CityCell cell = _cells[home / GridSize, home % GridSize];
                if (cell.Type == CellType.Residential && cell.Level > 0 && _homeSchool[home] == 0 && homes.Add(home))
                    unplaced += AgesAt(home, cell).Children;
            }
            return unplaced;
        }

        internal static bool IsSchoolWingTile(CityCell school, int x, int z) =>
            school.HasSchoolWing && Contains(SchoolWingLot(school), x, z);

        internal int CoreSchoolDemolitionCost(int x, int z, int budget)
        {
            BuildingLot campus = GetBuildingLot(x, z);
            return AffordableDemolition(campus.Width * campus.Depth, budget);
        }

        internal int SchoolFacing(int x, int z, CityCell cell)
        {
            if (cell.HasBuildingLot || HasManualFacing(cell)) return cell.LotTurns;
            if (cell.SchoolFront != 0) return cell.SchoolFront - 1;
            int adjacent = FindAdjacentBuildingFacing(x, z);
            return adjacent >= 0 ? adjacent : 0;
        }

        internal static BuildingLot SchoolWingLot(CityCell cell)
        {
            int origin = cell.SchoolWingOrigin - 1;
            int length = SchoolWing(cell.Model).Length;
            return WingBounds(origin / GridSize, origin % GridSize, length, cell.SchoolWingAlongX);
        }

        private static BuildingLot WingBounds(int x, int z, int length, bool alongX) => alongX
            ? new BuildingLot(x, z, new BuildingFootprint(length, 1), 0)
            : new BuildingLot(x, z + length - 1, new BuildingFootprint(1, length), 0);

        private static bool Contains(BuildingLot lot, int x, int z) =>
            lot.MinX <= x && x <= lot.MaxX && lot.MinZ <= z && z <= lot.MaxZ;

        internal LotIssue QuoteSchoolWing(int schoolX, int schoolZ, int x, int z, out BuildingLot wing, out bool alongX)
        {
            wing = default;
            alongX = false;
            if (IsBankrupt || !IsInBounds(schoolX, schoolZ)) return LotIssue.Unavailable;
            CityCell cell = _cells[schoolX, schoolZ];
            SchoolWingSpec spec = SchoolWing(cell.Model);
            if (cell.Type != CellType.School || spec.Length == 0 || cell.HasSchoolWing) return LotIssue.Unavailable;
            if (!IsInBounds(x, z)) return LotIssue.OutsideMap;
            BuildingLot campus = GetBuildingLot(schoolX, schoolZ);
            alongX = (z == campus.MinZ - 1 || z == campus.MaxZ + 1) && x >= campus.MinX && x <= campus.MaxX;
            bool alongZ = (x == campus.MinX - 1 || x == campus.MaxX + 1) && z >= campus.MinZ && z <= campus.MaxZ;
            if (!alongX && !alongZ) return LotIssue.Adjacent;
            if (IsSchoolFrontEdge(campus, x, z, SchoolFacing(schoolX, schoolZ, cell))) return LotIssue.Frontage;

            // Pick the layout with the longest shared edge. The touched cell can be anywhere in the wing.
            int bestContact = 0;
            LotIssue issue = LotIssue.OutsideMap;
            for (int offset = 0; offset < spec.Length; offset++)
            {
                var candidate = WingBounds(alongX ? x - offset : x, alongX ? z : z - offset, spec.Length, alongX);
                int contact = alongX ? Overlap(campus.MinX, campus.MaxX, candidate.MinX, candidate.MaxX) :
                    Overlap(campus.MinZ, campus.MaxZ, candidate.MinZ, candidate.MaxZ);
                if (contact <= bestContact) continue;
                LotIssue fit = CheckLotGround(candidate, true);
                if (fit == LotIssue.None) fit = CheckLotGround(campus, false, extra: candidate);
                if (fit == LotIssue.None)
                {
                    bestContact = contact;
                    wing = candidate;
                }
                else if (bestContact == 0 && (offset == 0 || issue == LotIssue.OutsideMap))
                {
                    issue = fit;
                    wing = candidate;
                }
            }
            if (bestContact == 0) return issue;
            return Money >= spec.Cost ? LotIssue.None : LotIssue.Funds;
        }

        private static bool IsSchoolFrontEdge(BuildingLot campus, int x, int z, int turns) => turns switch
        {
            1 => x == campus.MaxX + 1,
            2 => z == campus.MinZ - 1,
            3 => x == campus.MinX - 1,
            _ => z == campus.MaxZ + 1
        };

        private static bool IsWingOnSchoolFront(BuildingLot campus, BuildingLot wing, bool alongX, int turns) =>
            alongX == ((turns & 1) == 0) && IsSchoolFrontEdge(campus, wing.MinX, wing.MinZ, turns);

        private static int Overlap(int aMin, int aMax, int bMin, int bMax) =>
            Math.Min(aMax, bMax) - Math.Max(aMin, bMin) + 1;

        private static bool SharesSchoolEdge(BuildingLot campus, BuildingLot wing, bool alongX) => alongX
            ? (wing.MinZ == campus.MinZ - 1 || wing.MinZ == campus.MaxZ + 1) &&
                Overlap(campus.MinX, campus.MaxX, wing.MinX, wing.MaxX) > 0
            : (wing.MinX == campus.MinX - 1 || wing.MinX == campus.MaxX + 1) &&
                Overlap(campus.MinZ, campus.MaxZ, wing.MinZ, wing.MaxZ) > 0;

        internal bool TryExtendSchool(int schoolX, int schoolZ, int x, int z)
        {
            if (QuoteSchoolWing(schoolX, schoolZ, x, z, out BuildingLot wing, out bool alongX) != LotIssue.None)
                return false;
            int owner = CellIndex(schoolX, schoolZ);
            ref CityCell cell = ref _cells[schoolX, schoolZ];
            int cost = SchoolWing(cell.Model).Cost;
            var changed = new List<(int X, int Z, CityCell Cell)>(1 + wing.Width * wing.Depth)
                { (schoolX, schoolZ, cell) };
            cell.SchoolFront = (byte)(SchoolFacing(schoolX, schoolZ, cell) + 1);
            cell.SchoolWingOrigin = CellIndex(wing.MinX, wing.MinZ) + 1;
            cell.SchoolWingAlongX = alongX;
            SetSchoolWingTiles(owner, wing, true, changed);
            _coverageDirty = true;
            Money -= cost;
            NotifySchoolWing(owner, wing);
            PushUndo(changed, cost);
            return true;
        }

        private void SetSchoolWingTiles(int owner, BuildingLot wing, bool build, List<(int X, int Z, CityCell Cell)> changed)
        {
            CityCell next = build ? new CityCell { Type = CellType.BuildingPart, LotAnchor = owner } : default;
            for (int x = wing.MinX; x <= wing.MaxX; x++)
            for (int z = wing.MinZ; z <= wing.MaxZ; z++)
            {
                CityCell previous = _cells[x, z];
                changed?.Add((x, z, previous));
                _cells[x, z] = next;
                TrackCell(x, z, next.Type, previous);
            }
        }

        private void NotifySchoolWing(int owner, BuildingLot wing)
        {
            CellChanged?.Invoke(owner / GridSize, owner % GridSize);
            for (int x = wing.MinX; x <= wing.MaxX; x++)
            for (int z = wing.MinZ; z <= wing.MaxZ; z++)
                CellChanged?.Invoke(x, z);
        }

        private void ClearSchoolWing(int owner, BuildingLot wing, bool onlyWing, List<(int X, int Z, CityCell Cell)> changed)
        {
            int x = owner / GridSize, z = owner % GridSize;
            if (onlyWing)
            {
                ref CityCell cell = ref _cells[x, z];
                changed.Add((x, z, cell));
                cell.SchoolWingOrigin = 0;
                cell.SchoolWingAlongX = false;
            }
            SetSchoolWingTiles(owner, wing, false, changed);
            _coverageDirty = true;
        }

        private static bool ValidSavedSchoolWing(CityCell cell, int version)
        {
            if (cell.SchoolFront == 0 && !cell.HasSchoolWing && !cell.SchoolWingAlongX) return true;
            return version >= SchoolCampusSchemaVersion && cell.Type == CellType.School &&
                SchoolWing(cell.Model).Length != 0 && cell.SchoolFront is >= 1 and <= 4 &&
                (!cell.HasBuildingLot || cell.SchoolFront == cell.LotTurns + 1) &&
                cell.SchoolWingOrigin >= 0 && cell.SchoolWingOrigin <= GridSize * GridSize &&
                (cell.HasSchoolWing || !cell.SchoolWingAlongX);
        }

        private bool RestoreSchoolWings(List<int> owners)
        {
            if (owners == null) return true;
            foreach (int owner in owners)
            {
                int x = owner / GridSize, z = owner % GridSize;
                ref CityCell cell = ref _cells[x, z];
                if (!cell.HasSchoolWing) continue;
                BuildingLot campus = GetBuildingLot(x, z), wing = SchoolWingLot(cell);
                if (!SharesSchoolEdge(campus, wing, cell.SchoolWingAlongX) ||
                    IsWingOnSchoolFront(campus, wing, cell.SchoolWingAlongX, cell.SchoolFront - 1)) return false;
                LotIssue issue = CheckLotGround(wing, true);
                if (issue is LotIssue.Occupied or LotIssue.OutsideMap) return false;
                if (issue == LotIssue.None) issue = CheckLotGround(campus, false, extra: wing);
                if (issue == LotIssue.None) SetSchoolWingTiles(owner, wing, true, null);
                else
                {
                    DroppedCellsOnLoad += wing.Width * wing.Depth;
                    cell.SchoolWingOrigin = 0;
                    cell.SchoolWingAlongX = false;
                }
            }
            return true;
        }
    }
}
