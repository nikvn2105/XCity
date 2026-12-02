using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct BuildingFootprint
    {
        internal const int MaxSize = 8;
        internal readonly int Width, Depth;

        internal BuildingFootprint(int width, int depth)
        {
            if (width < 1 || width > MaxSize) throw new ArgumentOutOfRangeException(nameof(width));
            if (depth < 1 || depth > MaxSize) throw new ArgumentOutOfRangeException(nameof(depth));
            Width = width;
            Depth = depth;
        }

        internal bool IsMultiTile => Width > 1 || Depth > 1;
    }

    internal readonly struct BuildingLot
    {
        internal readonly int MinX, MinZ, Width, Depth, QuarterTurns;
        internal int MaxX => MinX + Width - 1;
        internal int MaxZ => MinZ + Depth - 1;

        internal BuildingLot(int x, int z, BuildingFootprint size, int turns)
        {
            QuarterTurns = turns;
            Width = (turns & 1) == 0 ? size.Width : size.Depth;
            Depth = (turns & 1) == 0 ? size.Depth : size.Width;
            MinX = turns is 1 or 2 ? x - Width + 1 : x;
            MinZ = turns is 0 or 1 ? z - Depth + 1 : z;
        }

        internal float SurfaceTop()
        {
            float top = float.NegativeInfinity;
            for (int x = MinX; x <= MaxX; x++)
            for (int z = MinZ; z <= MaxZ; z++)
                top = Math.Max(top, WorldTerrain.GetSurface(x, z).MaxY);
            return top;
        }
    }

    internal enum LotIssue { None, OutsideMap, Water, Slope, Occupied, Road, Funds, Unavailable, Adjacent, Frontage, Disconnected, FarmLimit, NoFarmFields, HarborBerth, HarborChannel, UtilityIntake, Leftover, Locked, Density }

    public sealed partial class CitySimulation
    {
        internal const int BuildingLotSchemaVersion = 29;

        // Clockwise from +Z. Both the lot and the model turn around the same front corner.
        private static readonly RoadConnections[] BuildingFronts =
            { RoadConnections.North, RoadConnections.East, RoadConnections.South, RoadConnections.West };

        internal int FindAdjacentBuildingFacing(int x, int z)
        {
            for (int turns = 0; turns < BuildingFronts.Length; turns++)
            {
                var (dx, dz) = RoadGraph.Offset(BuildingFronts[turns]);
                if (IsInBounds(x + dx, z + dz) && (_cells[x + dx, z + dz].Type == CellType.Road ||
                    Roads.IsSidewalk(x + dx, z + dz) && Roads.FrontageRoad(x, z, BuildingFronts[turns]) >= 0))
                    return turns;
            }
            return -1;
        }

        internal int BuildingAnchorIndex(int x, int z) =>
            _cells[x, z].IsBuildingPart ? _cells[x, z].LotAnchor : CellIndex(x, z);

        internal BuildingLot GetBuildingLot(int x, int z)
        {
            int anchor = BuildingAnchorIndex(x, z);
            CityCell cell = _cells[anchor / GridSize, anchor % GridSize];
            if (cell.Roadside.Exists) return cell.Roadside.Lot();
            var size = cell.HasBuildingLot ? new BuildingFootprint(cell.LotWidth, cell.LotDepth) : new BuildingFootprint(1, 1);
            return new BuildingLot(anchor / GridSize, anchor % GridSize, size, cell.LotTurns);
        }

        internal LotIssue QuoteBuildingLot(int x, int z, CellType type, BuildingModel model,
            BuildingFootprint size, out BuildingLot lot, out int cost, Density density = Density.Low, int facing = -1)
        {
            var option = BuildingCatalog.Get(model);
            bool zoned = model == BuildingModel.Default && IsZoneBuildingType(type);
            bool utilityLot = UtilityCatalog.IsNewModel(model);
            bool civicFacility = ServiceCatalog.CivicTier(model) >= 2;
            bool faceFrontage = zoned || type == CellType.School || IsFarmFreightBuilding(model) ||
                utilityLot || civicFacility;
            cost = zoned ? ZoneCost * size.Width * size.Depth : option.Cost;
            int adjacentFacing = FindAdjacentBuildingFacing(x, z);
            int firstFacing = adjacentFacing < 0 ? 0 : adjacentFacing;
            lot = new BuildingLot(x, z, size, firstFacing);
            if (!IsInBounds(x, z)) return LotIssue.OutsideMap;
            bool valid = zoned ? size.Width == size.Depth && IsZoneLotSize(type, density, size.Width) : option.Type == type;
            if (IsBankrupt || cost == 0 || !valid || BuildingCatalog.UnlockPopulation(model) > PeakPopulation ||
                IsLandmarkBuilt(model) || BuildingCatalog.NeedsShore(model) || IsTransitStop(model))
                return LotIssue.Unavailable;

            if (IsMarinePort(model))
            {
                var footprint = BuildingCatalog.Footprint(model);
                if (size.Width != footprint.Width || size.Depth != footprint.Depth) return LotIssue.Unavailable;
                return QuoteMarinePort(x, z, model, size, out lot, cost, facing);
            }
            bool vehicleRoad = IsFarmFreightBuilding(model);
            if (IsFarm(model)) return LotIssue.Unavailable;
            if (model == BuildingModel.LargeWaterPump) return QuoteLargeWaterPump(x, z, size, out lot, cost, facing);
            if (vehicleRoad || utilityLot || civicFacility)
            {
                BuildingFootprint required = BuildingCatalog.Footprint(model);
                if (size.Width != required.Width || size.Depth != required.Depth) return LotIssue.Unavailable;
            }

            LotIssue issue = CheckLotGround(lot, true);
            if ((uint)facing < BuildingFronts.Length)
            {
                var chosen = new BuildingLot(x, z, size, facing);
                if (CheckLotGround(chosen, true) == LotIssue.None &&
                    FirstLotRoad(chosen, BuildingFronts[facing], vehicleRoad: vehicleRoad) >= 0)
                {
                    lot = chosen;
                    return Money < cost ? LotIssue.Funds : LotIssue.None;
                }
            }
            if (issue == LotIssue.None && adjacentFacing >= 0 &&
                FirstLotRoad(lot, faceFrontage ? BuildingFronts[adjacentFacing] : RoadConnections.All, vehicleRoad: vehicleRoad) >= 0)
                return Money < cost ? LotIssue.Funds : LotIssue.None;

            // With no road beside the anchor, a road along the frontage can still orient the lot.
            for (int turns = 0; turns < BuildingFronts.Length; turns++)
            {
                if (!faceFrontage && adjacentFacing >= 0 && turns != adjacentFacing) continue;
                var candidate = new BuildingLot(x, z, size, turns);
                if (CheckLotGround(candidate, true) != LotIssue.None || FirstLotRoad(candidate, BuildingFronts[turns], vehicleRoad: vehicleRoad) < 0)
                    continue;
                lot = candidate;
                return Money < cost ? LotIssue.Funds : LotIssue.None;
            }

            if (!faceFrontage && issue == LotIssue.None && FirstLotRoad(lot, vehicleRoad: vehicleRoad) >= 0)
                return Money < cost ? LotIssue.Funds : LotIssue.None;
            return issue == LotIssue.None ? LotIssue.Road : issue;
        }

        private LotIssue CheckLotGround(BuildingLot lot, bool checkOccupied, int edited = -1, byte tier = 0,
            IReadOnlyDictionary<int, byte> planned = null, BuildingLot? extra = null)
        {
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            LotIssue issue = Check(lot);
            if (issue == LotIssue.None && extra.HasValue) issue = Check(extra.Value);
            return issue != LotIssue.None ? issue : CanSupportLot(top - bottom) ? LotIssue.None : LotIssue.Slope;

            LotIssue Check(BuildingLot area)
            {
                if (!IsInBounds(area.MinX, area.MinZ) || !IsInBounds(area.MaxX, area.MaxZ)) return LotIssue.OutsideMap;
                for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    if (!WorldTerrain.IsLand(x, z)) return LotIssue.Water;
                    if (checkOccupied && (_cells[x, z].Type != CellType.Empty ||
                        !CanBuildUnderHighway(x, z, CellType.Residential))) return LotIssue.Occupied;
                    var patch = edited < 0 ? WorldTerrain.GetSurface(x, z) : WorldTerrain.SurfaceAfterEdit(x, z, edited, tier, planned);
                    bottom = Math.Min(bottom, patch.MinY);
                    top = Math.Max(top, patch.MaxY);
                }
                return LotIssue.None;
            }
        }

        private static RoadConnections LotEdgeAccess(BuildingLot lot, int x, int z)
        {
            RoadConnections access = RoadConnections.None;
            if (x == lot.MinX) access |= RoadConnections.West;
            if (x == lot.MaxX) access |= RoadConnections.East;
            if (z == lot.MinZ) access |= RoadConnections.South;
            if (z == lot.MaxZ) access |= RoadConnections.North;
            return access;
        }

        private int FirstLotRoad(BuildingLot lot, RoadConnections sides = RoadConnections.All, int network = 0, bool vehicleRoad = false, bool sidewalkOnly = false)
        {
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
            {
                RoadConnections edge = LotEdgeAccess(lot, x, z) & sides;
                if (edge == RoadConnections.None) continue;
                RoadConnections access = (vehicleRoad ? Roads.GetAccess(x, z) : Roads.GetFrontageAccess(x, z)) & edge;
                if (network == 0 && !vehicleRoad && !sidewalkOnly)
                {
                    int road = FirstAccessRoad(x, z, access);
                    if (road >= 0) return road;
                    continue;
                }
                foreach (RoadConnections side in BuildingFronts)
                {
                    int road = FirstAccessRoad(x, z, access & side);
                    if (road >= 0 && (!sidewalkOnly || (Roads.GetAccess(x, z) & side) == 0) &&
                        (network == 0 || _roadComponent[road] == network) &&
                        (!vehicleRoad || IsFarmRoad(road))) return road;
                }
            }
            return -1;
        }

        private int FirstAccessRoad(int x, int z, RoadConnections access)
        {
            RoadConnections direct = Roads.HasSidewalks ? Roads.GetAccess(x, z) & access : access;
            if ((direct & RoadConnections.West) != 0) return CellIndex(x - 1, z);
            if ((direct & RoadConnections.East) != 0) return CellIndex(x + 1, z);
            if ((direct & RoadConnections.South) != 0) return CellIndex(x, z - 1);
            if ((direct & RoadConnections.North) != 0) return CellIndex(x, z + 1);
            for (int d = 0; access != 0 && d < 4; d++)
            {
                var side = (RoadConnections)(1 << d);
                if ((access & side) != 0) return Roads.FrontageRoad(x, z, side);
            }
            return -1;
        }

        internal int BuildingAccessRoad(int x, int z, int network = 0)
        {
            CityCell cell = _cells[x, z];
            if (cell.Roadside.Exists)
            {
                int index = cell.Roadside.roadPlusOne - 1;
                int roadX = index / GridSize, roadZ = index % GridSize;
                CityCell roadCell = _cells[roadX, roadZ];
                if (RoadCurveGeometry.HasFrontage(roadCell) &&
                    (cell.Roadside.HasFrontage || roadCell.RoadType == RoadType.Street && SegmentAt(roadX, roadZ) != 0) &&
                    (network == 0 || _roadComponent[index] == network)) return index;
                return TryDrivewayRoad(cell.Roadside, out int replacement) &&
                    (network == 0 || _roadComponent[replacement] == network) ? replacement : -1;
            }
            if (!cell.HasBuildingLot) return FirstAccessRoad(x, z, Roads.GetFrontageAccess(x, z));
            BuildingLot lot = GetBuildingLot(x, z);
            if (IsMarinePort(cell.Model))
            {
                int portRoad = PortRoad(lot, network);
                return portRoad < 0 && cell.Model == BuildingModel.CargoPort
                    ? PortYardRoad(CellIndex(x, z), network) : portRoad;
            }
            int road = FirstLotRoad(lot, BuildingFronts[cell.LotTurns], network);
            if (road >= 0) return road;
            if (!cell.IsPlannedZone) return FirstLotRoad(lot, network: network);
            return Roads.HasSidewalks ? FirstLotRoad(lot, network: network, sidewalkOnly: true) : -1;
        }

        internal bool TryDrivewayRoad(RoadsideStation pose, out int index)
        {
            index = -1;
            return pose.HasFrontage && RoadCurves.TryProjectFrontage(DrivewayTarget(pose), .15f, default,
                out _, out _, out index);
        }

        internal static RoadPoint DrivewayTarget(RoadsideStation pose) =>
            pose.Center + pose.Facing * (pose.Length * .5f + .12f);

        internal bool TrySnapBuildingEntrance(RoadPoint point, RoadPoint start, float range, out RoadPoint entrance)
        {
            entrance = default;
            float best = range * range;
            const int reach = 6;
            for (int x = Math.Max(0, (int)point.X - reach); x <= Math.Min(GridSize - 1, (int)point.X + reach); x++)
            for (int z = Math.Max(0, (int)point.Z - reach); z <= Math.Min(GridSize - 1, (int)point.Z + reach); z++)
            {
                CityCell cell = _cells[x, z];
                if (!cell.Roadside.HasFrontage && (cell.Height <= 0f || !UsesPower(cell.Type) || IsMarinePort(cell.Model))) continue;
                RoadPoint target, front;
                if (cell.Roadside.HasFrontage)
                {
                    target = DrivewayTarget(cell.Roadside);
                    front = cell.Roadside.Facing;
                    if (BuildingAccessRoad(x, z) >= 0) continue;
                }
                else
                {
                    BuildingLot lot = GetBuildingLot(x, z);
                    var (dx, dz) = RoadGraph.Offset(BuildingFronts[lot.QuarterTurns]);
                    front = new RoadPoint(dx, dz);
                    target = new RoadPoint(lot.MinX + lot.Width * .5f, lot.MinZ + lot.Depth * .5f) +
                        front * ((dx == 0 ? lot.Depth : lot.Width) * .5f + .02f);
                }
                float distance = (point - target).LengthSquared;
                if (distance >= best || RoadPoint.Dot((start - target).Unit, front) < .94f ||
                    !WorldTerrain.IsLand((int)target.X, (int)target.Z)) continue;
                best = distance;
                entrance = target;
            }
            return best < range * range;
        }

        internal bool TryBuildLot(int x, int z, CellType type, BuildingModel model, BuildingFootprint size, byte style = 0,
            Density density = Density.Low)
        {
            if (!size.IsMultiTile) return TrySetCell(x, z, type, model);
            var changed = new List<(int X, int Z, CityCell Cell)>();
            int before = Money;
            if (!TryBuildLot(x, z, type, model, size, changed, style, density)) return false;
            PushUndo(changed, before - Money);
            return true;
        }

        private bool TryBuildLot(int x, int z, CellType type, BuildingModel model, BuildingFootprint size,
            List<(int X, int Z, CityCell Cell)> changed, byte style = 0, Density density = Density.Low, int facing = -1)
        {
            if (QuoteBuildingLot(x, z, type, model, size, out var lot, out int cost, density, facing) != LotIssue.None) return false;
            var option = BuildingCatalog.Get(model);
            CityCell cell = model == BuildingModel.Default ? ZoneLotModel(type, density) : MakeBuildingCell(type, model, option.Height);
            cell.Style = style;
            cell.LotWidth = (byte)size.Width;
            cell.LotDepth = (byte)size.Depth;
            cell.LotTurns = (byte)lot.QuarterTurns;
            if (BuildingStyleCatalog.NormalizeStyle(cell, style) != style) return false;
            if (style == 0 && cell.Type == CellType.Industrial && cell.Model == BuildingModel.Default)
                cell.Style = PickIndustrialLotStyle(x, z, size.Width);
            if (cell.Type == CellType.Residential) SetResidentCount(ref cell, 0);
            Money -= cost;
            SetBuildingLot(x, z, cell, lot, changed);
            return true;
        }

        private void SetBuildingLot(int anchorX, int anchorZ, CityCell anchor, BuildingLot lot,
            List<(int X, int Z, CityCell Cell)> changed, bool notify = false)
        {
            int anchorIndex = CellIndex(anchorX, anchorZ);
            var oldPose = _cells[anchorX, anchorZ].Roadside;
            bool clearing = anchor.Type == CellType.Empty ||
                (IsZoneBuildingType(anchor.Type) && !anchor.HasBuildingLot && anchor.Level == 0);
            var part = new CityCell { Type = CellType.BuildingPart, LotAnchor = anchorIndex };
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
            {
                CityCell previous = _cells[x, z];
                if (x != anchorX || z != anchorZ)
                {
                    if (oldPose.HasFrontage && clearing &&
                        (!previous.IsBuildingPart || previous.LotAnchor != anchorIndex)) continue;
                    if (anchor.Roadside.HasFrontage &&
                        (!anchor.Roadside.OverlapsCell(x, z) || previous.Type != CellType.Empty)) continue;
                }
                CityCell next = clearing || (x == anchorX && z == anchorZ) ? anchor : part;
                if (oldPose.HasFrontage && clearing)
                {
                    int other = OtherFrontageClaim(x, z, anchorIndex);
                    if (other >= 0) next = new CityCell { Type = CellType.BuildingPart, LotAnchor = other };
                }
                changed?.Add((x, z, previous));
                _cells[x, z] = next;
                TrackCell(x, z, next.Type, previous);
            }
            if (IsZoneLot(anchor) || clearing) _powerDirty = true;
            if (changed == null && !notify) return;
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
                CellChanged?.Invoke(x, z);
        }

        private bool RestoreBuildingLot(int x, int z, CityCell cell)
        {
            var lot = cell.Roadside.Exists ? cell.Roadside.Lot() :
                new BuildingLot(x, z, new BuildingFootprint(cell.LotWidth, cell.LotDepth), cell.LotTurns);
            LotIssue issue = CheckLotGround(lot, !cell.Roadside.HasFrontage);
            if (issue is LotIssue.Occupied or LotIssue.OutsideMap) return false;
            if (issue != LotIssue.None)
            {
                DroppedCellsOnLoad += lot.Width * lot.Depth;
                return true;
            }
            if (cell.Roadside.HasFrontage)
            {
                // Load each actual anchor first, then assign the spatial claims together.
                _cells[x, z] = cell;
                TrackCell(x, z, cell.Type);
            }
            else SetBuildingLot(x, z, cell, lot, null);
            if (cell.Type == CellType.Residential) Population += BuildingCatalog.Residents(cell);
            return true;
        }

        private int OtherFrontageClaim(int x, int z, int excluded)
        {
            const int reach = MaxZoneBrushDepth + 2;
            for (int tx = Math.Max(0, x - reach); tx <= Math.Min(GridSize - 1, x + reach); tx++)
            for (int tz = Math.Max(0, z - reach); tz <= Math.Min(GridSize - 1, z + reach); tz++)
            {
                var pose = _cells[tx, tz].Roadside;
                if (pose.HasFrontage && pose.anchorPlusOne - 1 != excluded && pose.OverlapsCell(x, z))
                    return pose.anchorPlusOne - 1;
            }
            return -1;
        }
    }
}
