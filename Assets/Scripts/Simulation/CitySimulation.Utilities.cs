using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum UtilityKind { None, Power, Water, Sewage, Garbage }
    internal enum UtilityIssue { None, Road, Power, Intake, PollutedWater, Capacity }

    [Serializable]
    internal struct SavedUtilityOutput
    {
        public int index;
        public byte percent;
        public bool module;
    }

    internal static class UtilityCatalog
    {
        internal const int MinOutput = 50, DefaultOutput = 100, MaxOutput = 200, OutputStep = 10;

        internal static int ClampOutput(int percent) =>
            (Math.Max(MinOutput, Math.Min(MaxOutput, percent)) + OutputStep / 2) / OutputStep * OutputStep;

        internal static UtilityKind Kind(CityCell cell) =>
            cell.Type == CellType.PowerPlant ? UtilityKind.Power :
            cell.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump ? UtilityKind.Water :
            cell.Model is BuildingModel.SewagePlant or BuildingModel.WastewaterWorks ? UtilityKind.Sewage :
            GarbageCatalog.IsFacility(cell.Model) ? UtilityKind.Garbage : UtilityKind.None;

        internal static bool IsNewModel(BuildingModel model) => model is BuildingModel.DieselPlant or BuildingModel.CoalPlant or
            BuildingModel.FusionPlant or BuildingModel.LargeWaterPump or BuildingModel.WastewaterWorks;

        internal static int BaseCapacity(CityCell cell) => Kind(cell) switch
        {
            UtilityKind.Power => CitySimulation.PowerCapacity(cell.Model),
            UtilityKind.Water => cell.Model == BuildingModel.LargeWaterPump ? 1080 : CitySimulation.UtilityCapacity,
            UtilityKind.Sewage => cell.Model == BuildingModel.WastewaterWorks ? 1080 : CitySimulation.UtilityCapacity,
            UtilityKind.Garbage => GarbageCatalog.Get(cell.Model).Capacity,
            _ => 0
        };

        internal const int ModuleCapacity = 360;
        internal const int ModuleUpkeep = 25;

        internal static int ModuleCost(BuildingModel model) => model switch
        {
            BuildingModel.LargeWaterPump => 1600,
            BuildingModel.WastewaterWorks => 1150,
            _ => 0
        };

        internal static int Output(CityCell cell) => cell.UtilityOutput == 0 ? DefaultOutput : cell.UtilityOutput;
        internal static int Capacity(CityCell cell) =>
            (BaseCapacity(cell) + (cell.HasUtilityModule ? ModuleCapacity : 0)) * Output(cell) / DefaultOutput;

        internal static int WindEfficiencyPercent(int x, int z)
        {
            float elev = WorldTerrain.SurfaceY(x, z);
            float frac = Math.Max(0f, Math.Min(1f, elev / Math.Max(0.1f, WorldTerrain.MaxSurfaceY)));
            return 100 + (int)Math.Round(frac * 30f);
        }

        internal static int CapacityAt(CityCell cell, int x, int z)
        {
            int cap = Capacity(cell);
            if (cell.Type == CellType.PowerPlant && cell.Model == BuildingModel.WindPlant)
                return Math.Max(1, (cap * WindEfficiencyPercent(x, z) + 50) / 100);
            return cap;
        }

        internal static int HourlyPowerPercent(CellType type, int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            return type switch
            {
                CellType.Residential => h < 5 ? 75 : h < 8 ? 105 : h < 17 ? 85 : h < 22 ? 120 : 90,
                CellType.Commercial => h < 6 ? 60 : h < 18 ? 100 : h < 22 ? 115 : 75,
                CellType.Industrial => h < 6 ? 85 : h < 20 ? 105 : 90,
                CellType.School => h >= 7 && h < 17 ? 100 : 60,
                CellType.CivicService => h < 6 ? 90 : 100,
                _ => 100
            };
        }

        internal static int HourlyWaterPercent(CellType type, int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            return type switch
            {
                CellType.Residential => h < 5 ? 65 : h < 8 ? 115 : h < 17 ? 85 : h < 22 ? 115 : 80,
                CellType.Commercial => h < 6 ? 60 : h < 18 ? 100 : h < 22 ? 110 : 70,
                CellType.Industrial => h < 6 ? 85 : h < 20 ? 105 : 90,
                _ => 100
            };
        }

        internal static int PriorityTier(CityCell cell)
        {
            UtilityKind kind = Kind(cell);
            if (kind is UtilityKind.Water or UtilityKind.Sewage) return 0;
            if (cell.Type is CellType.School or CellType.CivicService) return 1;
            if (cell.Type == CellType.Residential) return cell.Level > 0 ? 2 : 3;
            return cell.Level > 0 ? 4 : 5;
        }

        internal static int PowerDemandKw(CityCell cell, int hour)
        {
            UtilityKind kind = Kind(cell);
            if (kind == UtilityKind.Power) return 0;
            if (kind == UtilityKind.Water)
            {
                int baseKw = cell.Model == BuildingModel.LargeWaterPump
                    ? (cell.HasUtilityModule ? 135 : 100)
                    : 30;
                return Math.Max(10, baseKw * Output(cell) / DefaultOutput);
            }
            if (kind == UtilityKind.Sewage)
            {
                int baseKw = cell.Model == BuildingModel.WastewaterWorks
                    ? (cell.HasUtilityModule ? 145 : 110)
                    : 25;
                return Math.Max(10, baseKw * Output(cell) / DefaultOutput);
            }
            if (kind == UtilityKind.Garbage)
                return GarbageCatalog.NeedsPower(cell.Model) ? Math.Max(15, 50 * Output(cell) / DefaultOutput) : 0;

            int lotTiles = cell.HasBuildingLot ? Math.Max(1, cell.LotWidth * cell.LotDepth) : 1;
            int hourly = HourlyPowerPercent(cell.Type, hour);

            if (cell.Type == CellType.Residential)
            {
                if (cell.Level == 0) return 20;
                int residents = Math.Max(6, BuildingCatalog.Residents(cell));
                int baseKw = (residents * 65 + 50) / 100;
                if (CitySimulation.ZoneLotDensity(cell) == Density.High) baseKw = baseKw * 85 / 100;
                return Math.Max(6, (baseKw * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Commercial)
            {
                if (cell.Level == 0) return 20;
                int jobs = Math.Max(4, ServiceCatalog.Jobs(cell));
                int baseKw = jobs + lotTiles * 5;
                return Math.Max(8, (baseKw * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Industrial)
            {
                if (cell.Level == 0) return 20;
                int jobs = Math.Max(6, ServiceCatalog.Jobs(cell));
                int baseKw = jobs * 2 + lotTiles * 8;
                return Math.Max(12, (baseKw * hourly + 50) / 100);
            }
            if (CitySimulation.IsFarm(cell.Model)) return 20;
            if (cell.Model == BuildingModel.RiceMill) return 55;
            if (cell.Model == BuildingModel.FarmWarehouse) return 20;
            if (ParkCatalog.IsPark(cell.Model) || cell.Model == BuildingModel.ParkingLot) return 6 * lotTiles;
            if (cell.Type == CellType.School)
            {
                int baseKw = cell.Model == BuildingModel.University ? 120 :
                    cell.Model == BuildingModel.HighSchool ? 65 : 35;
                return Math.Max(15, (baseKw * hourly + 50) / 100);
            }
            if (cell.Type == CellType.CivicService)
            {
                int baseKw = cell.Model switch
                {
                    BuildingModel.Hospital or BuildingModel.Harbor or BuildingModel.RailStation or BuildingModel.MetroStation => 110,
                    BuildingModel.FireStation or BuildingModel.PoliceStation or BuildingModel.ShoppingMall => 75,
                    _ => 30 * Math.Min(lotTiles, 4)
                };
                return Math.Max(12, (baseKw * hourly + 50) / 100);
            }
            return 10;
        }

        internal static int WaterDemandM3h(CityCell cell, int hour)
        {
            UtilityKind kind = Kind(cell);
            if (kind is UtilityKind.Power or UtilityKind.Water or UtilityKind.Sewage) return 0;
            if (kind == UtilityKind.Garbage) return GarbageCatalog.NeedsPower(cell.Model) ? 4 : 1;

            int lotTiles = cell.HasBuildingLot ? Math.Max(1, cell.LotWidth * cell.LotDepth) : 1;
            int hourly = HourlyWaterPercent(cell.Type, hour);

            if (cell.Type == CellType.Residential)
            {
                if (cell.Level == 0) return 3;
                int residents = Math.Max(6, BuildingCatalog.Residents(cell));
                int baseM3 = Math.Max(1, (residents + 15) / 16);
                return Math.Max(1, (baseM3 * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Commercial)
            {
                if (cell.Level == 0) return 3;
                int jobs = Math.Max(4, ServiceCatalog.Jobs(cell));
                int baseM3 = Math.Max(1, (jobs + 9) / 10);
                return Math.Max(1, (baseM3 * hourly + 50) / 100);
            }
            if (cell.Type == CellType.Industrial)
            {
                if (cell.Level == 0) return 3;
                int jobs = Math.Max(6, ServiceCatalog.Jobs(cell));
                int baseM3 = Math.Max(2, (jobs + 4) / 5);
                return Math.Max(1, (baseM3 * hourly + 50) / 100);
            }
            if (CitySimulation.IsFarm(cell.Model)) return 10;
            if (cell.Model == BuildingModel.RiceMill) return 6;
            if (cell.Model == BuildingModel.FarmWarehouse) return 2;
            if (ParkCatalog.IsPark(cell.Model)) return 2 * lotTiles;
            if (cell.Model == BuildingModel.ParkingLot) return 0;
            if (cell.Type == CellType.School)
            {
                return cell.Model == BuildingModel.University ? 24 :
                    cell.Model == BuildingModel.HighSchool ? 12 : 6;
            }
            if (cell.Type == CellType.CivicService)
            {
                return cell.Model switch
                {
                    BuildingModel.Hospital => 28,
                    BuildingModel.Harbor or BuildingModel.RailStation or BuildingModel.MetroStation => 18,
                    BuildingModel.FireStation or BuildingModel.PoliceStation or BuildingModel.ShoppingMall => 12,
                    _ => 4 * Math.Min(lotTiles, 4)
                };
            }
            return 1;
        }

        internal static int SewageDemandM3h(CityCell cell, int waterM3h)
        {
            if (waterM3h <= 0) return 0;
            if (CitySimulation.IsFarm(cell.Model)) return Math.Max(1, (waterM3h * 20 + 50) / 100);
            if (ParkCatalog.IsPark(cell.Model)) return 0;
            int pct = cell.Type == CellType.Industrial ? 95 : 85;
            return Math.Max(1, (waterM3h * pct + 50) / 100);
        }

        internal static int Upkeep(CityCell cell, int baseUpkeep)
        {
            int output = Output(cell), excess = Math.Max(output - DefaultOutput, 0);
            if (cell.HasUtilityModule) baseUpkeep += ModuleUpkeep;
            // 30% fixed costs, 70% proportional operation, and a quadratic surcharge above rated output.
            return (int)((baseUpkeep * (30000L + 700L * output + 13L * excess * excess) + 50000) / 100000);
        }
    }

    internal readonly struct UtilityReport
    {
        internal readonly UtilityKind Kind;
        internal readonly UtilityIssue Issue;
        internal readonly int Output, Used, Capacity, Upkeep;

        internal UtilityReport(UtilityKind kind, UtilityIssue issue, int output, int used, int capacity, int upkeep)
        {
            Kind = kind;
            Issue = issue;
            Output = output;
            Used = used;
            Capacity = capacity;
            Upkeep = upkeep;
        }
    }

    public sealed partial class CitySimulation
    {
        // Schema 46 is reserved by the civic service tiers PR.
        internal const int UtilitySchemaVersion = 48;
        internal const int UtilityModuleSchemaVersion = 49;

        internal bool TryInstallUtilityModule(int x, int z)
        {
            if (!IsInBounds(x, z) || IsBankrupt) return false;
            int anchor = BuildingAnchorIndex(x, z);
            x = anchor / GridSize;
            z = anchor % GridSize;
            ref CityCell cell = ref _cells[x, z];
            int cost = UtilityCatalog.ModuleCost(cell.Model);
            if (cost == 0 || cell.HasUtilityModule || Money < cost) return false;

            var previous = new List<(int X, int Z, CityCell Cell)>(1) { (x, z, cell) };
            cell.HasUtilityModule = true;
            Money -= cost;
            _powerDirty = true;
            CellChanged?.Invoke(x, z);
            PushUndo(previous, cost);
            return true;
        }

        internal bool TrySetUtilityOutput(int x, int z, int percent)
        {
            if (!IsInBounds(x, z) || IsBankrupt) return false;
            int anchor = BuildingAnchorIndex(x, z);
            ref CityCell cell = ref _cells[anchor / GridSize, anchor % GridSize];
            UtilityKind kind = UtilityCatalog.Kind(cell);
            if (kind == UtilityKind.None) return false;
            return SetUtilityOutput(ref cell, kind, UtilityCatalog.ClampOutput(percent));
        }

        private bool SetUtilityOutput(ref CityCell cell, UtilityKind kind, int percent)
        {
            if (UtilityCatalog.Output(cell) == percent) return false;
            cell.UtilityOutput = percent == UtilityCatalog.DefaultOutput ? (byte)0 : (byte)percent;
            if (kind == UtilityKind.Garbage) _garbageDirty = true;
            else _powerDirty = true;
            return true;
        }

        private void SetGarbageOutput(int percent)
        {
            foreach (int index in _garbageFacilities)
                SetUtilityOutput(ref _cells[index / GridSize, index % GridSize], UtilityKind.Garbage, percent);
        }

        private bool RestoreUtilityOutputs(CitySnapshot snapshot)
        {
            if (snapshot.utilityOutputs == null || snapshot.utilityOutputs.Length == 0) return true;
            if (snapshot.schemaVersion < UtilitySchemaVersion || snapshot.utilityOutputs.Length > snapshot.cells.Length) return false;
            int previous = -1;
            foreach (SavedUtilityOutput entry in snapshot.utilityOutputs)
            {
                int index = entry.index;
                if (index <= previous || index >= GridSize * GridSize ||
                    entry.percent < UtilityCatalog.MinOutput || entry.percent > UtilityCatalog.MaxOutput ||
                    entry.percent % UtilityCatalog.OutputStep != 0 ||
                    (entry.module && snapshot.schemaVersion < UtilityModuleSchemaVersion)) return false;
                previous = index;
                ref CityCell cell = ref _cells[index / GridSize, index % GridSize];
                UtilityKind kind = UtilityCatalog.Kind(cell);
                if (kind == UtilityKind.None)
                {
                    int original = Array.BinarySearch(snapshot.cellIndices, index);
                    if (cell.Type != CellType.Empty || original < 0 ||
                        UtilityCatalog.Kind(snapshot.cells[original]) == UtilityKind.None) return false;
                    continue;
                }
                if (entry.module && UtilityCatalog.ModuleCost(cell.Model) == 0) return false;
                cell.HasUtilityModule = entry.module;
                SetUtilityOutput(ref cell, kind, entry.percent);
            }
            return true;
        }

        internal UtilityReport GetUtilityReport(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            int anchor = BuildingAnchorIndex(x, z);
            x = anchor / GridSize;
            z = anchor % GridSize;
            CityCell cell = _cells[x, z];
            UtilityKind kind = UtilityCatalog.Kind(cell);
            if (kind == UtilityKind.None) return default;

            RefreshPower();
            int capacity = UtilityCatalog.CapacityAt(cell, x, z);
            int baseUpkeep = kind == UtilityKind.Power ? PowerUpkeep(cell.Model) : BuildingCatalog.ServiceUpkeep(cell.Model);
            int road = BuildingAccessRoad(x, z);
            UtilityIssue issue = (kind == UtilityKind.Garbage ? GarbageRoad(x, z) : road) < 0
                ? UtilityIssue.Road : UtilityIssue.None;
            if (issue == UtilityIssue.None && kind != UtilityKind.Power &&
                (kind != UtilityKind.Garbage || GarbageCatalog.NeedsPower(cell.Model)) && !_powered[anchor])
                issue = UtilityIssue.Power;

            int used = 0;
            if (kind == UtilityKind.Garbage)
                used = GarbageFacilityAt(x, z).Used;
            else if (issue == UtilityIssue.None)
            {
                bool dirty = kind == UtilityKind.Water && PumpDrawsPollutedWater(anchor);
                if (kind == UtilityKind.Water && cell.Model == BuildingModel.LargeWaterPump && !TryUtilityIntake(GetBuildingLot(x, z), out _))
                    issue = UtilityIssue.Intake;
                else
                {
                    int network = kind == UtilityKind.Power ? _roadComponent[road] : _cellComponent[anchor];
                    int[] available = kind == UtilityKind.Power ? _powerCapacity : kind == UtilityKind.Sewage ? _sewageCapacity :
                        dirty ? _dirtyWaterCapacity : _waterCapacity;
                    int remaining = available[network];
                    // Attribute shared demand to sources in the same stable order used by the network.
                    foreach (int other in _utilitySources)
                    {
                        if (other <= anchor || remaining <= 0) continue;
                        CityCell source = _cells[other / GridSize, other % GridSize];
                        if (UtilityCatalog.Kind(source) != kind) continue;
                        if (kind == UtilityKind.Power ? AdjacentComponent(other) != network :
                            !_powered[other] || _cellComponent[other] != network) continue;
                        if (kind == UtilityKind.Water && (dirty != PumpDrawsPollutedWater(other) ||
                            source.Model == BuildingModel.LargeWaterPump && !TryUtilityIntake(GetBuildingLot(other / GridSize, other % GridSize), out _))) continue;
                        remaining -= UtilityCatalog.CapacityAt(source, other / GridSize, other % GridSize);
                    }
                    used = capacity - Math.Max(0, Math.Min(capacity, remaining));
                    if (dirty) issue = UtilityIssue.PollutedWater;
                }
            }
            if (issue == UtilityIssue.None && used >= capacity) issue = UtilityIssue.Capacity;
            return new UtilityReport(kind, issue, UtilityCatalog.Output(cell), used, capacity, UtilityCatalog.Upkeep(cell, baseUpkeep));
        }

        internal (bool Connected, int Power, int PowerSpare, int Water, int WaterSpare,
            int Sewage, int SewageSpare, bool PollutedSource) UtilityNetworkAt(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            RefreshPower();
            int anchor = BuildingAnchorIndex(x, z);
            int network = _roadComponent[anchor];
            if (network == 0) network = _cellComponent[anchor];
            if (network == 0) network = AdjacentComponent(anchor);
            if (network == 0) return default;

            int power = 0, water = 0, sewage = 0;
            bool polluted = false;
            foreach (int index in _utilitySources)
            {
                int sx = index / GridSize, sz = index % GridSize;
                CityCell source = _cells[sx, sz];
                var kind = UtilityCatalog.Kind(source);
                if (kind == UtilityKind.Power)
                {
                    if (AdjacentComponent(index) == network) power += UtilityCatalog.CapacityAt(source, sx, sz);
                    continue;
                }
                if (!_powered[index] || _cellComponent[index] != network) continue;
                if (kind == UtilityKind.Sewage) sewage += UtilityCatalog.Capacity(source);
                else if (kind == UtilityKind.Water)
                {
                    if (source.Model == BuildingModel.LargeWaterPump &&
                        !TryUtilityIntake(GetBuildingLot(sx, sz), out _)) continue;
                    if (PumpDrawsPollutedWater(index)) polluted = true;
                    else water += UtilityCatalog.Capacity(source);
                }
            }
            return (true, power, _powerCapacity[network], water, _waterCapacity[network],
                sewage, _sewageCapacity[network], polluted);
        }

        internal (int Used, int Capacity) PowerNetworkTotals()
        {
            RefreshPower();
            int capacity = 0, unused = 0;
            foreach (int index in _utilitySources)
                if (_cells[index / GridSize, index % GridSize].Type == CellType.PowerPlant && AdjacentComponent(index) != 0)
                    capacity += UtilityCatalog.CapacityAt(_cells[index / GridSize, index % GridSize], index / GridSize, index % GridSize);
            for (int i = 1; i < _componentRoadCapacity.Count; i++) unused += _powerCapacity[i];
            return (capacity - unused, capacity);
        }

        internal (int PowerKw, int WaterM3h, int SewageM3h) GetCellUtilityDemand(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            int anchor = BuildingAnchorIndex(x, z);
            CityCell cell = _cells[anchor / GridSize, anchor % GridSize];
            int hour = GameClock.ClockHourAt(TickCount);
            int power = UtilityCatalog.PowerDemandKw(cell, hour);
            int water = UtilityCatalog.WaterDemandM3h(cell, hour);
            int sewage = UtilityCatalog.SewageDemandM3h(cell, water);
            return (power, water, sewage);
        }

        internal int CurrentUtilityHour => GameClock.ClockHourAt(TickCount);

        internal bool HasPowerSupply(int x, int z)
        {
            RefreshPower();
            return IsInBounds(x, z) && _powered[BuildingAnchorIndex(x, z)];
        }

        // Zero remaining capacity can mean an exhausted network or a separate road network with no supplier.
        internal bool HasSupplierOnNetwork(int x, int z, UtilityKind kind)
        {
            RefreshPower();
            int anchor = BuildingAnchorIndex(x, z);
            x = anchor / GridSize;
            z = anchor % GridSize;
            CityCell consumer = _cells[x, z];
            bool multipleFronts = IsZoneLot(consumer) && !consumer.IsPlannedZone;
            int currentNetwork = _cellComponent[anchor];
            if (currentNetwork == 0)
            {
                int road = IsFarm(consumer.Model) ? FarmRoad(anchor) : BuildingAccessRoad(x, z);
                if (road >= 0) currentNetwork = _roadComponent[road];
            }

            foreach (int index in _utilitySources)
            {
                CityCell source = _cells[index / GridSize, index % GridSize];
                if (UtilityCatalog.Kind(source) != kind) continue;
                int network = kind == UtilityKind.Power ? AdjacentComponent(index) : _cellComponent[index];
                if (network == 0 || (network != currentNetwork && (!multipleFronts || BuildingAccessRoad(x, z, network) < 0)))
                    continue;
                if (kind != UtilityKind.Power && !_powered[index]) continue;
                if (kind == UtilityKind.Water && source.Model == BuildingModel.LargeWaterPump &&
                    !TryUtilityIntake(GetBuildingLot(index / GridSize, index % GridSize), out _)) continue;
                return true;
            }
            return false;
        }

        internal (int CleanUsed, int CleanCapacity, int SewageUsed, int SewageCapacity) WaterNetworkTotals()
        {
            RefreshPower();
            int clean = 0, sewage = 0, unusedClean = 0, unusedSewage = 0;
            foreach (int index in _utilitySources)
            {
                if (!_powered[index]) continue;
                int x = index / GridSize, z = index % GridSize;
                CityCell source = _cells[x, z];
                UtilityKind kind = UtilityCatalog.Kind(source);
                if (kind == UtilityKind.Sewage) sewage += UtilityCatalog.Capacity(source);
                if (kind == UtilityKind.Water && !PumpDrawsPollutedWater(index) &&
                    (source.Model != BuildingModel.LargeWaterPump || TryUtilityIntake(GetBuildingLot(x, z), out _)))
                    clean += UtilityCatalog.Capacity(source);
            }
            for (int i = 1; i < _componentRoadCapacity.Count; i++)
            {
                unusedClean += _waterCapacity[i];
                unusedSewage += _sewageCapacity[i];
            }
            return (clean - unusedClean, clean, sewage - unusedSewage, sewage);
        }

        private LotIssue QuoteLargeWaterPump(int x, int z, BuildingFootprint size, out BuildingLot lot, int cost,
            int facing = -1)
        {
            lot = new BuildingLot(x, z, size, 0);
            if (size.Width != 2 || size.Depth != 2) return LotIssue.Unavailable;
            LotIssue failure = LotIssue.UtilityIntake;
            for (int turns = 0; turns < BuildingFronts.Length; turns++)
            {
                if (facing >= 0 && turns != facing) continue;
                var candidate = new BuildingLot(x, z, size, turns);
                if (!TryUtilityIntake(candidate, out _)) continue;
                lot = candidate;
                failure = CheckLotGround(candidate, true);
                if (failure != LotIssue.None) continue;
                if (FirstLotRoad(candidate, BuildingFronts[turns]) >= 0)
                    return Money < cost ? LotIssue.Funds : LotIssue.None;
                failure = LotIssue.Road;
            }
            return failure;
        }

        private static bool TryUtilityIntake(BuildingLot lot, out int intake)
        {
            var (dx, dz) = RoadGraph.Offset(BuildingFronts[lot.QuarterTurns]);
            for (int x = lot.MinX; x <= lot.MaxX; x++)
            for (int z = lot.MinZ; z <= lot.MaxZ; z++)
            {
                int wx = x - dx, wz = z - dz;
                if (!IsInBounds(wx, wz) || (wx >= lot.MinX && wx <= lot.MaxX && wz >= lot.MinZ && wz <= lot.MaxZ) ||
                    WorldTerrain.WaterKind(wx, wz) == WaterKind.Land) continue;
                intake = CellIndex(wx, wz);
                return true;
            }
            intake = -1;
            return false;
        }
    }
}
