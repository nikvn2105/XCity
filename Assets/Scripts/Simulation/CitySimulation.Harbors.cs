using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct HarborWater
    {
        internal readonly int MinX, MinZ, MaxX, MaxZ;
        internal HarborWater(int x, int z, int otherX, int otherZ)
        {
            MinX = Math.Min(x, otherX);
            MinZ = Math.Min(z, otherZ);
            MaxX = Math.Max(x, otherX);
            MaxZ = Math.Max(z, otherZ);
        }

        internal bool Contains(int x, int z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
    }

    internal readonly struct HarborTrade
    {
        internal readonly int Imported, Exported;
        internal HarborTrade(int imported, int exported) { Imported = imported; Exported = exported; }
    }

    [Serializable]
    internal struct SavedHarborManifest
    {
        public int anchor, remaining;
    }

    internal readonly struct HarborManifest
    {
        internal readonly int Remaining, StandardVisits, SuperVisits;

        internal HarborManifest(int remaining, int standardVisits, int superVisits)
        {
            Remaining = remaining;
            StandardVisits = standardVisits;
            SuperVisits = superVisits;
        }
    }

    public sealed partial class CitySimulation
    {
        private const int HarborSchemaVersion = 40;
        internal const int CargoPortRate = 24, ContainerShipCapacity = 8, SuperContainerShipCapacity = 16;
        private readonly SortedSet<int> _marinePorts = new SortedSet<int>();
        private readonly Dictionary<int, HarborManifest> _harborManifests = new Dictionary<int, HarborManifest>();
        internal IEnumerable<int> MarinePorts => _marinePorts;
        internal int MarineVersion { get; private set; }

        internal static bool IsMarinePort(BuildingModel model) =>
            model is BuildingModel.CargoPort or BuildingModel.FerryTerminal or BuildingModel.Marina;

        private void TrackMarinePort(int index, BuildingModel previous, BuildingModel current)
        {
            if (previous == current) return;
            bool changed = IsMarinePort(current) ? _marinePorts.Add(index) : _marinePorts.Remove(index);
            if (changed) MarineVersion++;
            if (previous == BuildingModel.CargoPort) _harborManifests.Remove(index);
        }

        internal static (int x, int z) PortFacing(int turns) => RoadGraph.Offset(BuildingFronts[turns]);

        internal HarborWater PortWater(int x, int z, BuildingModel model, int turns, bool super = false)
        {
            var size = BuildingCatalog.Footprint(model);
            int width = model == BuildingModel.CargoPort ? super ? 9 : 6 : model == BuildingModel.FerryTerminal ? 4 : 3;
            int depth = model == BuildingModel.CargoPort ? 3 : 2;
            int start = (size.Width - width) / 2;
            var (dx, dz) = RoadGraph.Offset(BuildingFronts[turns]);
            return new HarborWater(x + dx + dz * start, z + dz - dx * start,
                x + dx * depth + dz * (start + width - 1), z + dz * depth - dx * (start + width - 1));
        }

        internal bool IsSeaNavigationCell(int x, int z) =>
            IsInBounds(x, z) && WorldTerrain.WaterKind(x, z) == WaterKind.Sea &&
            (!TryGetBridgeProfile(x, z, out BridgeProfile bridge) || bridge.HasNavigationOpening);

        private bool ClearPortWater(HarborWater water)
        {
            for (int x = water.MinX; x <= water.MaxX; x++)
            for (int z = water.MinZ; z <= water.MaxZ; z++)
                if (!IsSeaNavigationCell(x, z) || !WorldTerrain.HasPortDepth(x, z) || _cells[x, z].IsBridge) return false;
            return true;
        }

        private bool FreePortWater(HarborWater water, int except = -1)
        {
            if (!ClearPortWater(water)) return false;
            foreach (int other in _marinePorts)
            {
                if (other == except) continue;
                int x = other / GridSize, z = other % GridSize;
                CityCell cell = _cells[x, z];
                HarborWater area = PortWater(x, z, cell.Model, cell.LotTurns);
                if (water.MinX <= area.MaxX && water.MaxX >= area.MinX && water.MinZ <= area.MaxZ && water.MaxZ >= area.MinZ)
                    return false;
            }
            return true;
        }

        internal bool TryPortApproach(int x, int z, BuildingModel model, int turns, bool super,
            out HarborWater water, out int direction)
        {
            water = PortWater(x, z, model, turns, super);
            direction = 0;
            if (!FreePortWater(water, CellIndex(x, z))) return false;
            var (dx, dz) = RoadGraph.Offset(BuildingFronts[turns]);
            // Cargo ships enter and leave along the quay. A ferry or yacht enters offshore.
            if (model != BuildingModel.CargoPort)
            {
                for (int step = 1; step <= 3; step++)
                {
                    int wx = x + dx * (2 + step) + dz, wz = z + dz * (2 + step) - dx;
                    if (!IsSeaNavigationCell(wx, wz) || !WorldTerrain.HasPortDepth(wx, wz) ||
                        IsOtherPortBerth(wx, wz, CellIndex(x, z))) return false;
                }
                return true;
            }

            int span = super ? 9 : 6, first = (4 - span) / 2;
            int clearance = super ? 5 : 4;
            for (int side = -1; side <= 1; side += 2)
            {
                int edge = side < 0 ? first : first + span - 1;
                bool clear = true;
                for (int step = 1; step <= clearance && clear; step++)
                for (int depth = 1; depth <= 3; depth++)
                    {
                    int wx = x + dx * depth + dz * (edge + side * step);
                    int wz = z + dz * depth - dx * (edge + side * step);
                    if (!IsSeaNavigationCell(wx, wz) || !WorldTerrain.HasPortDepth(wx, wz) ||
                        _cells[wx, wz].IsBridge || IsOtherPortBerth(wx, wz, CellIndex(x, z)))
                    { clear = false; break; }
                }
                if (!clear) continue;
                direction = side;
                return true;
            }
            return false;
        }

        internal bool PortAcceptsSuperShip(int anchor)
        {
            int x = anchor / GridSize, z = anchor % GridSize;
            CityCell cell = _cells[x, z];
            return cell.Model == BuildingModel.CargoPort &&
                TryPortApproach(x, z, cell.Model, cell.LotTurns, true, out _, out _);
        }

        private LotIssue QuoteMarinePort(int x, int z, BuildingModel model, BuildingFootprint size,
            out BuildingLot lot, int cost, int facing = -1)
        {
            lot = new BuildingLot(x, z, size, 0);
            LotIssue failure = LotIssue.Water;
            int best = -1, failureScore = 0;
            for (int turns = 0; turns < BuildingFronts.Length; turns++)
            {
                if (facing >= 0 && turns != facing) continue;
                var candidate = new BuildingLot(x, z, size, turns);
                LotIssue ground = CheckLotGround(candidate, true);
                if (ground != LotIssue.None)
                {
                    if (turns == 0 || turns == facing) failure = ground;
                    continue;
                }
                LotIssue issue;
                if (!FreePortWater(PortWater(x, z, model, turns), CellIndex(x, z))) issue = LotIssue.HarborBerth;
                else if (!TryPortApproach(x, z, model, turns, false, out _, out _)) issue = LotIssue.HarborChannel;
                else if (PortRoad(candidate) < 0) issue = LotIssue.Road;
                else
                {
                    int score = model == BuildingModel.CargoPort &&
                        TryPortApproach(x, z, model, turns, true, out _, out _) ? 4 : 3;
                    if (score <= best) continue;
                    best = score;
                    lot = candidate;
                    continue;
                }
                int rank = issue == LotIssue.Road ? 3 : issue == LotIssue.HarborChannel ? 2 : 1;
                if (best < 0 && rank > failureScore)
                {
                    lot = candidate;
                    failure = issue;
                    failureScore = rank;
                }
            }
            return best < 0 ? failure : Money < cost ? LotIssue.Funds : LotIssue.None;
        }

        private int PortRoad(BuildingLot lot, int network = 0) =>
            FirstLotRoad(lot, RoadGraph.Opposite(BuildingFronts[lot.QuarterTurns]), network, vehicleRoad: true);

        private bool IsPortBerth(int x, int z) => IsOtherPortBerth(x, z, -1);

        private bool IsOtherPortBerth(int x, int z, int except)
        {
            foreach (int index in _marinePorts)
            {
                if (index == except) continue;
                int px = index / GridSize, pz = index % GridSize;
                CityCell cell = _cells[px, pz];
                if (PortWater(px, pz, cell.Model, cell.LotTurns).Contains(x, z)) return true;
            }
            return false;
        }

        internal HarborTrade GetHarborTrade(int anchor)
        {
            RefreshTraffic();
            if (HasPortYards(anchor)) return _portSeaTrade.GetValueOrDefault(anchor);
            return _trafficResult != null && _trafficResult.HarborTrades.TryGetValue(anchor, out HarborTrade trade)
                ? trade : default;
        }

        internal int GetHarborWaiting(int anchor) => _trafficResult?.HarborWaiting.GetValueOrDefault(anchor) ?? 0;
        internal HarborManifest GetHarborManifest(int anchor) => _harborManifests.GetValueOrDefault(anchor);

        private void UpdateHarborManifests()
        {
            _freightPortHandoffs.Clear();
            _portExportsBySea = 0;
            _portRoadDeliveries = 0;
            foreach (int anchor in _marinePorts)
            {
                int x = anchor / GridSize, z = anchor % GridSize;
                CityCell cell = _cells[x, z];
                if (cell.Model != BuildingModel.CargoPort) continue;
                HarborTrade handled = _trafficResult?.HarborTrades.GetValueOrDefault(anchor) ?? default;
                bool hasYard = HasPortYards(anchor);
                if (hasYard || handled.Imported != 0 || handled.Exported != 0)
                {
                    bool berthOpen = TryPortApproach(x, z, cell.Model, cell.LotTurns, false, out _, out _);
                    if (hasYard) handled = AdvancePortYard(anchor, handled, berthOpen);
                    else if (berthOpen) _portExportsBySea += handled.Exported;
                    else handled = default;
                }
                HarborManifest previous = GetHarborManifest(anchor);
                _harborManifests[anchor] = PlanHarborManifest(
                    handled.Imported + handled.Exported, GetHarborWaiting(anchor), PortAcceptsSuperShip(anchor), previous.Remaining);
            }
        }

        // Consume the unfinished visit before allocating the rest of this turn's work to new ships.
        // A new ship is booked only against reachable cargo, including any excess for the next turn.
        internal static HarborManifest PlanHarborManifest(int handled, int waiting, bool acceptsSuper, int previous)
        {
            int remaining = Math.Clamp(handled, 0, CargoPortRate);
            int standardVisits = 0, superVisits = 0;
            if (previous > 0)
            {
                int served = Math.Min(previous, remaining);
                previous -= served;
                remaining -= served;
                if (served != 0)
                {
                    if (acceptsSuper) superVisits++;
                    else standardVisits += (served + ContainerShipCapacity - 1) / ContainerShipCapacity;
                }
                if (previous > 0) return new HarborManifest(previous, standardVisits, superVisits);
            }

            while (remaining > 0)
            {
                bool large = acceptsSuper && remaining + waiting > ContainerShipCapacity;
                int limit = large ? SuperContainerShipCapacity : ContainerShipCapacity;
                int transfer = Math.Min(remaining, limit);
                if (large) superVisits++;
                else standardVisits++;
                remaining -= transfer;
                if (remaining == 0) previous = Math.Min(waiting, limit - transfer);
            }
            return new HarborManifest(previous, standardVisits, superVisits);
        }

        private void WriteHarborManifests(CitySnapshot snapshot)
        {
            var saved = new List<SavedHarborManifest>();
            foreach (int port in _marinePorts)
            {
                int remaining = GetHarborManifest(port).Remaining;
                if (remaining != 0) saved.Add(new SavedHarborManifest { anchor = port, remaining = remaining });
            }
            if (saved.Count != 0) snapshot.harborManifests = saved.ToArray();
        }

        private bool RestoreHarborManifests(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < HarborSchemaVersion || snapshot.harborManifests == null) return true;
            foreach (SavedHarborManifest saved in snapshot.harborManifests)
            {
                if (!_marinePorts.Contains(saved.anchor) || saved.remaining <= 0 || saved.remaining >= SuperContainerShipCapacity ||
                    _cells[saved.anchor / GridSize, saved.anchor % GridSize].Model != BuildingModel.CargoPort ||
                    !_harborManifests.TryAdd(saved.anchor, new HarborManifest(saved.remaining, 0, 0)))
                    return false;
            }
            return true;
        }
    }
}
