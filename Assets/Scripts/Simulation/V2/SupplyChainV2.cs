using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum SupplySectorKind : byte
    {
        AgriFood = 0,
        TextileConsumer = 1,
        MachineryElectronics = 2
    }

    public readonly struct SupplySectorReport
    {
        public readonly SupplySectorKind Kind;
        public readonly int InputUnits;
        public readonly int OutputUnits;
        public readonly int DemandUnits;
        public readonly int SelfSufficiencyPercent;
        public readonly int ValueAddedBonus;
        public readonly bool IsSelfSufficient;

        public SupplySectorReport(
            SupplySectorKind kind,
            int inputUnits,
            int outputUnits,
            int demandUnits,
            int selfSufficiencyPercent,
            int valueAddedBonus,
            bool isSelfSufficient)
        {
            Kind = kind;
            InputUnits = inputUnits;
            OutputUnits = outputUnits;
            DemandUnits = demandUnits;
            SelfSufficiencyPercent = selfSufficiencyPercent;
            ValueAddedBonus = valueAddedBonus;
            IsSelfSufficient = isSelfSufficient;
        }
    }

    /// <summary>
    /// Immutable snapshot of the 4-stage city supply chain and external trade balance for a single economy tick:
    /// Stage 1 (Farms/Raw) -> Stage 2 (Industry/RiceMill Processing) -> Stage 3 (Commercial Demand) ->
    /// Stage 4 (External Export/Import via CargoPort, Freight RailStation, or Highway Gates).
    /// </summary>
    public readonly struct SupplyChainReport
    {
        public const int SectorCount = 3;

        public readonly int RawProduced;
        public readonly int GoodsProduced;
        public readonly int GoodsDemand;
        public readonly int ExportedUnits;
        public readonly int ImportedUnits;
        public readonly int ExportRevenue;
        public readonly int ImportCost;
        public readonly int NetTradeBalance;
        public readonly int SelfSufficiencyPercent;
        public readonly bool HasPortOrRailTradeHub;
        public readonly int FarmExportRevenue;
        public readonly int GoodsExportRevenue;
        public readonly SupplySectorReport AgriFood;
        public readonly SupplySectorReport TextileConsumer;
        public readonly SupplySectorReport MachineryElectronics;
        public readonly int DomesticValueAddedBonus;
        public readonly bool HasAirTradeHub;
        public readonly int AirFreightBonus;

        public SupplySectorReport GetSector(SupplySectorKind kind) => kind switch
        {
            SupplySectorKind.AgriFood => AgriFood,
            SupplySectorKind.TextileConsumer => TextileConsumer,
            SupplySectorKind.MachineryElectronics => MachineryElectronics,
            _ => default
        };

        public SupplySectorReport GetSector(int index) => index switch
        {
            0 => AgriFood,
            1 => TextileConsumer,
            2 => MachineryElectronics,
            _ => default
        };

        public SupplyChainReport(
            int rawProduced,
            int goodsProduced,
            int goodsDemand,
            int exportedUnits,
            int importedUnits,
            int exportRevenue,
            int importCost,
            int netTradeBalance,
            int selfSufficiencyPercent,
            bool hasPortOrRailTradeHub,
            int farmExportRevenue = 0,
            int goodsExportRevenue = 0,
            SupplySectorReport agriFood = default,
            SupplySectorReport textileConsumer = default,
            SupplySectorReport machineryElectronics = default,
            int domesticValueAddedBonus = 0,
            bool hasAirTradeHub = false,
            int airFreightBonus = 0)
        {
            RawProduced = rawProduced;
            GoodsProduced = goodsProduced;
            GoodsDemand = goodsDemand;
            ExportedUnits = exportedUnits;
            ImportedUnits = importedUnits;
            ExportRevenue = exportRevenue;
            ImportCost = importCost;
            NetTradeBalance = netTradeBalance;
            SelfSufficiencyPercent = selfSufficiencyPercent;
            HasPortOrRailTradeHub = hasPortOrRailTradeHub;
            FarmExportRevenue = farmExportRevenue;
            GoodsExportRevenue = goodsExportRevenue;
            AgriFood = agriFood;
            TextileConsumer = textileConsumer;
            MachineryElectronics = machineryElectronics;
            DomesticValueAddedBonus = domesticValueAddedBonus;
            HasAirTradeHub = hasAirTradeHub;
            AirFreightBonus = airFreightBonus;
        }
    }

    /// <summary>
    /// Deterministic, zero-allocation 4-stage supply chain and import/export simulator.
    /// Synchronizes with physical <see cref="FarmLogisticsV2"/> and <see cref="FreightLogisticsV2"/> deliveries
    /// when bound, and scales trade throughput and margins when a <see cref="BuildingModel.CargoPort"/> or
    /// freight <see cref="BuildingModel.RailStation"/> / <see cref="BuildingModel.LargeRailStation"/> is active.
    /// </summary>
    public sealed class SupplyChainV2
    {
        public const int HighwayBaseExportCap = 40;
        public const int CargoPortExportBonus = 120;
        public const int CargoPortYardBonus = 40;
        public const int FreightRailExportBonus = 80;
        public const int RegionalAirportExportBonus = CityBuildRules.RegionalAirportCargoCapacity;
        public const int AirFreightHighValueBonusPerUnit = 2;
        public const int HighwayGoodsExportPrice = 2;
        public const int HubGoodsExportPrice = 3;
        public const int HighwayRawExportPrice = 1;
        public const int HubRawExportPrice = 2;
        public const int HighwayImportUnitCost = 2;
        public const int HubImportUnitCost = 1;
        private const int MaxPhysicalDeltaPerTick = 200;

        private int _lastFarmDeliveredUnits;
        private int _lastFreightExportedUnits;
        private int _lastFreightCommercialUnits;
        private bool _hasFarmBaseline;
        private bool _hasFreightBaseline;

        public SupplyChainReport Latest { get; private set; }
        public long CumulativeExportRevenue { get; private set; }
        public long CumulativeImportCost { get; private set; }

        internal void Restore(SupplyChainReport report, long cumulativeExportRevenue, long cumulativeImportCost)
        {
            Latest = report;
            CumulativeExportRevenue = Math.Max(0L, cumulativeExportRevenue);
            CumulativeImportCost = Math.Max(0L, cumulativeImportCost);
            _hasFarmBaseline = false;
            _hasFreightBaseline = false;
        }

        public SupplyChainReport Evaluate(
            BuildingManagerV2 buildings,
            List<EntityId> sortedIds,
            FarmLogisticsV2 farmLogistics,
            FreightLogisticsV2 freightLogistics,
            bool starterTown,
            int extraRailFreightExportUnits = 0,
            int extraRailFreightCommercialUnits = 0,
            DistrictManagerV2 districts = null,
            ScalarFieldsV2 fields = null)
        {
            int rawProduced = 0;
            int processingCapacity = 0;
            int warehouseBonusPercent = 0;
            int goodsDemand = 0;
            int hubThroughputBonus = 0;
            bool hasPortOrRailHub = false;
            bool hasAirTradeHub = false;
            bool hasDistricts = districts != null && districts.HasDistricts;

            // 3 Vietnamese supply chain sectors (stack-only, 0-alloc):
            // 1. Agri-Food: RiceFarm/VegetableFarm -> RiceMill/VnFoodFactory -> Market/VnSupermarket
            // 2. Textile-Consumer: VnGarmentFactory -> VnShoppingPlaza/VnMegaMall
            // 3. Machinery-Electronics: VnMechanicalPlant/VnElectronicsPlant/VnIndustrialComplex -> CargoPort/LargeRailStation
            int agriInput = 0, agriProcessCap = 0, agriDemand = 0;
            int textileOutput = 0, textileDemand = 0;
            int machineryOutput = 0, machineryExportCap = 0;

            if (buildings != null && sortedIds != null)
            {
                int count = sortedIds.Count;
                for (int i = 0; i < count; i++)
                {
                    ref var b = ref buildings.GetSimulationRef(sortedIds[i]);
                    if (buildings.IsRuined(in b) || b.ParentBuildingId.IsValid && b.Type != CellType.FarmField) continue;

                    bool connected = b.NetworkId != 0 || b.Access.IsValid;
                    bool ready = b.NetworkId != 0 && b.Powered && b.Watered && b.Sewered && !b.DirtyWater;

                    // Stage 1: Raw agricultural production (Farms & farm fields).
                    if (BuildingRules.IsFarm(b.Model))
                    {
                        int farmBonusPercent = 0;
                        float fertility = buildings.Terrain.Resources != null
                            ? buildings.Terrain.FarmSuitability(b.Footprint, b.CustomPolygon)
                            : fields?.SampleFertility(b.Footprint.Center) ?? 0f;
                        if (fertility > .01f) farmBonusPercent = (int)MathF.Round(fertility * 35f);
                        if (hasDistricts && districts.SpecializationAt(b.DistrictId) == DistrictSpecialization.Agriculture)
                            farmBonusPercent += 25;

                        if (b.Type == CellType.FarmField)
                        {
                            int fieldOut = farmBonusPercent > 0 ? Math.Max(2, (2 * (100 + farmBonusPercent) + 50) / 100) : 2;
                            rawProduced += fieldOut;
                            agriInput += fieldOut;
                        }
                        else if (connected)
                        {
                            int output = (b.Powered && b.Watered && !b.DirtyWater) ? 16 : 10;
                            if ((b.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
                                output = (output * 120 + 50) / 100;
                            if (farmBonusPercent > 0)
                                output = (output * (100 + farmBonusPercent) + 50) / 100;
                            rawProduced += output;
                            agriInput += output;
                        }
                        continue;
                    }

                    // Stage 2: Agricultural storage & milling + Industrial processing.
                    if (b.Model == BuildingModel.RiceMill)
                    {
                        if (connected)
                        {
                            int millCap = ready ? 24 : 18;
                            processingCapacity += millCap;
                            agriProcessCap += millCap;
                        }
                        continue;
                    }

                    if (b.Model == BuildingModel.FarmWarehouse)
                    {
                        if (connected && warehouseBonusPercent < 30)
                            warehouseBonusPercent = Math.Min(30, warehouseBonusPercent + 10);
                        continue;
                    }

                    if (b.Type == CellType.Industrial)
                    {
                        if (!ready) continue;
                        var cell = UtilitiesV2.Facts(b);
                        int jobs = ServiceCatalog.Jobs(cell);
                        int cap = Math.Max(6, (jobs * Math.Max(1, (int)b.Level) + 1) / 2);
                        int indAnnex = buildings.CountExtensions(b.Id, BuildingExtensionKind.FactoryAnnex) +
                            buildings.CountExtensions(b.Id, BuildingExtensionKind.LogisticsYard);
                        if (indAnnex > 0)
                            cap = (cap * (100 + 25 * indAnnex) + 50) / 100;
                        if ((b.UpgradeFlags & BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
                            cap = (cap * 120 + 50) / 100;
                        if ((b.UpgradeFlags & BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
                            cap = (cap * 115 + 50) / 100;
                        processingCapacity += cap;
                        bool workshop = b.IsSmallIndustrialWorkshop;
                        if (b.Model == BuildingModel.VnFoodFactory || (workshop && b.Model == BuildingModel.Factory))
                            agriProcessCap += cap;
                        else if (b.Model == BuildingModel.VnGarmentFactory || (workshop && b.Model == BuildingModel.Warehouse))
                            textileOutput += cap;
                        else if (b.Model is BuildingModel.VnMechanicalPlant or BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex ||
                            (workshop && b.Model == BuildingModel.Workshop))
                            machineryOutput += cap;
                        continue;
                    }

                    // Stage 3: Commercial retail demand.
                    if (b.Model == BuildingModel.Market)
                    {
                        if (connected)
                        {
                            goodsDemand += 10;
                            agriDemand += 10;
                        }
                        continue;
                    }

                    if (b.Type == CellType.Commercial)
                    {
                        if (!ready) continue;
                        var cell = UtilitiesV2.Facts(b);
                        int jobs = ServiceCatalog.Jobs(cell);
                        bool isOffice = b.Model == BuildingModel.Office ||
                            b.Model == BuildingModel.OfficeTower ||
                            b.Model == BuildingModel.VnGradeATower;
                        int demand = isOffice
                            ? Math.Max(2, jobs / 6)
                            : Math.Max(5, (jobs * Math.Max(1, (int)b.Level) + 1) / 2);
                        goodsDemand += demand;
                        if (b.Model == BuildingModel.VnSupermarket)
                            agriDemand += demand;
                        else if (b.Model is BuildingModel.VnShoppingPlaza or BuildingModel.VnMegaMall)
                            textileDemand += demand;
                        continue;
                    }

                    // Stage 4: External trade hubs (CargoPort, RegionalAirport & Freight RailStation).
                    if (b.Model == BuildingModel.RegionalAirport && connected)
                    {
                        hasPortOrRailHub = true;
                        hasAirTradeHub = true;
                        hubThroughputBonus += RegionalAirportExportBonus;
                        machineryExportCap += RegionalAirportExportBonus;
                        continue;
                    }

                    if (b.Model == BuildingModel.CargoPort && connected &&
                        (buildings.Terrain.Resources == null || freightLogistics?.HasSeaTradeRoute(b.Id) == true))
                    {
                        hasPortOrRailHub = true;
                        int yards = buildings.CountExtensions(b.Id, BuildingExtensionKind.ContainerYard);
                        int portCap = CargoPortExportBonus + yards * CargoPortYardBonus;
                        hubThroughputBonus += portCap;
                        machineryExportCap += portCap;
                        continue;
                    }

                    if (BuildingRules.IsRailStation(b.Model) && connected)
                    {
                        bool handlesFreight = b.FreightStation ||
                            b.Model == BuildingModel.LargeRailStation ||
                            buildings.CountExtensions(b.Id, BuildingExtensionKind.FreightPlatformWing) > 0 ||
                            buildings.CountExtensions(b.Id, BuildingExtensionKind.ContainerYard) > 0;
                        if (handlesFreight && (buildings.Terrain.Resources == null ||
                            freightLogistics?.HasRailTradeRoute(b.Id) == true))
                        {
                            hasPortOrRailHub = true;
                            int wings = buildings.CountExtensions(b.Id, BuildingExtensionKind.FreightPlatformWing);
                            int railCap = FreightRailExportBonus + wings * 25;
                            hubThroughputBonus += railCap;
                            if (b.Model == BuildingModel.LargeRailStation || b.FreightStation)
                                machineryExportCap += railCap;
                        }
                    }
                }
            }

            // Sync physical farm deliveries from FarmLogisticsV2 (delta since last tick).
            int farmDeliveryBoost = 0;
            if (farmLogistics != null)
            {
                int currentFarmUnits = farmLogistics.DeliveredUnits;
                if (_hasFarmBaseline && currentFarmUnits >= _lastFarmDeliveredUnits)
                    farmDeliveryBoost = Math.Min(MaxPhysicalDeltaPerTick, currentFarmUnits - _lastFarmDeliveredUnits);
                else if (!_hasFarmBaseline && currentFarmUnits > 0)
                    farmDeliveryBoost = Math.Min(MaxPhysicalDeltaPerTick, currentFarmUnits);
                _lastFarmDeliveredUnits = currentFarmUnits;
                _hasFarmBaseline = true;
            }
            rawProduced += farmDeliveryBoost;
            agriInput += farmDeliveryBoost;

            // Sync physical freight deliveries from FreightLogisticsV2 (delta since last tick).
            int freightExportBoost = 0;
            int freightCommercialBoost = 0;
            if (freightLogistics != null)
            {
                int currentExported = freightLogistics.ExportedUnits;
                int currentCommercial = freightLogistics.DeliveredCommercialUnits;
                if (_hasFreightBaseline)
                {
                    if (currentExported >= _lastFreightExportedUnits)
                        freightExportBoost = Math.Min(MaxPhysicalDeltaPerTick, currentExported - _lastFreightExportedUnits);
                    if (currentCommercial >= _lastFreightCommercialUnits)
                        freightCommercialBoost = Math.Min(MaxPhysicalDeltaPerTick, currentCommercial - _lastFreightCommercialUnits);
                }
                else
                {
                    if (currentExported > 0)
                        freightExportBoost = Math.Min(MaxPhysicalDeltaPerTick, currentExported);
                    if (currentCommercial > 0)
                        freightCommercialBoost = Math.Min(MaxPhysicalDeltaPerTick, currentCommercial);
                }
                _lastFreightExportedUnits = currentExported;
                _lastFreightCommercialUnits = currentCommercial;
                _hasFreightBaseline = true;
            }
            if (extraRailFreightExportUnits > 0)
                freightExportBoost = Math.Min(MaxPhysicalDeltaPerTick, freightExportBoost + extraRailFreightExportUnits);
            if (extraRailFreightCommercialUnits > 0)
                freightCommercialBoost = Math.Min(MaxPhysicalDeltaPerTick, freightCommercialBoost + extraRailFreightCommercialUnits);

            // Evaluate 3 Vietnamese sectors & domestic value-added bonuses.
            int agriLocalUsed = Math.Min(agriInput, agriProcessCap);
            int agriOutput = (agriLocalUsed * (120 + warehouseBonusPercent) + 50) / 100
                + ((agriProcessCap - agriLocalUsed) * 75 + 50) / 100;
            int agriSufficiency = agriDemand > 0
                ? Math.Clamp(Math.Min(agriOutput, agriDemand) * 100 / agriDemand, 0, 100)
                : (agriOutput > 0 && agriInput > 0 ? 100 : 0);
            bool agriSelfSufficient = agriDemand > 0 && agriInput > 0 && agriOutput >= agriDemand;
            int agriBonus = agriSelfSufficient ? Math.Max(10, Math.Min(agriOutput, agriDemand) / 2) : 0;
            var agriReport = new SupplySectorReport(
                SupplySectorKind.AgriFood, agriInput, agriOutput, agriDemand, agriSufficiency, agriBonus, agriSelfSufficient);

            int textileSufficiency = textileDemand > 0
                ? Math.Clamp(Math.Min(textileOutput, textileDemand) * 100 / textileDemand, 0, 100)
                : (textileOutput > 0 ? 100 : 0);
            bool textileSelfSufficient = textileDemand > 0 && textileOutput >= textileDemand;
            int textileBonus = textileSelfSufficient ? Math.Max(15, Math.Min(textileOutput, textileDemand) / 2) : 0;
            var textileReport = new SupplySectorReport(
                SupplySectorKind.TextileConsumer, textileOutput, textileOutput, textileDemand, textileSufficiency, textileBonus, textileSelfSufficient);

            int machineryMatched = Math.Min(machineryOutput, machineryExportCap);
            int machinerySufficiency = machineryOutput > 0
                ? Math.Clamp(machineryMatched * 100 / machineryOutput, 0, 100)
                : 0;
            bool machinerySelfSufficient = machineryOutput > 0 && machineryExportCap >= machineryOutput;
            int machineryBonus = machinerySelfSufficient ? Math.Max(20, machineryMatched / 2) : 0;
            var machineryReport = new SupplySectorReport(
                SupplySectorKind.MachineryElectronics, machineryOutput, machineryMatched, machineryExportCap, machinerySufficiency, machineryBonus, machinerySelfSufficient);

            int domesticValueAddedBonus = agriBonus + textileBonus + machineryBonus;

            // Stage 2 conversion: local raw inputs convert at 120%..150% efficiency;
            // remaining industrial capacity uses external raw inputs at 75% efficiency.
            int localRawUsed = Math.Min(rawProduced, processingCapacity);
            int surplusRaw = rawProduced - localRawUsed;
            int externalRawCap = processingCapacity - localRawUsed;
            int goodsFromLocalRaw = (localRawUsed * (120 + warehouseBonusPercent) + 50) / 100;
            int goodsFromExternalRaw = (externalRawCap * 75 + 50) / 100;
            int goodsProduced = goodsFromLocalRaw + goodsFromExternalRaw + freightCommercialBoost;

            // Stage 3 local satisfaction & self-sufficiency.
            int localSatisfied = Math.Min(goodsProduced, goodsDemand);
            int selfSufficiencyPercent = goodsDemand > 0
                ? Math.Clamp(localSatisfied * 100 / goodsDemand, 0, 100)
                : (goodsProduced > 0 || rawProduced > 0 ? 100 : 0);

            // Stage 4 external export & import.
            int surplusGoods = Math.Max(0, goodsProduced - goodsDemand);
            int maxExportThroughput = HighwayBaseExportCap + hubThroughputBonus;
            int totalExportCandidate = surplusGoods + surplusRaw + freightExportBoost;
            int exportedUnits = Math.Min(totalExportCandidate, maxExportThroughput);
            int exportedGoods = Math.Min(exportedUnits, surplusGoods + freightExportBoost);
            int exportedRaw = Math.Max(0, exportedUnits - exportedGoods);

            int goodsExportPrice = hasPortOrRailHub ? HubGoodsExportPrice : HighwayGoodsExportPrice;
            int rawExportPrice = hasPortOrRailHub ? HubRawExportPrice : HighwayRawExportPrice;
            int airCargoUnits = hasAirTradeHub ? Math.Min(exportedGoods, Math.Max(machineryMatched, RegionalAirportExportBonus / 2)) : 0;
            int airFreightBonus = airCargoUnits * AirFreightHighValueBonusPerUnit;
            int goodsExportRevenue = exportedGoods * goodsExportPrice + domesticValueAddedBonus + airFreightBonus;
            int farmExportRevenue = exportedRaw * rawExportPrice;
            int exportRevenue = goodsExportRevenue + farmExportRevenue;

            int importedUnits = Math.Max(0, goodsDemand - goodsProduced);
            int importUnitCost = hasPortOrRailHub ? HubImportUnitCost : HighwayImportUnitCost;
            int importCost = 0;
            if (importedUnits > 0)
            {
                int rawImportCost = importedUnits * importUnitCost;
                importCost = starterTown ? Math.Max(1, rawImportCost / 2) : rawImportCost;
            }

            importCost -= buildings?.Terrain.Resources?.TakeWoodCredit(importCost) ?? 0;
            int netTradeBalance = exportRevenue - importCost;
            CumulativeExportRevenue += exportRevenue;
            CumulativeImportCost += importCost;

            var report = new SupplyChainReport(
                rawProduced: rawProduced,
                goodsProduced: goodsProduced,
                goodsDemand: goodsDemand,
                exportedUnits: exportedUnits,
                importedUnits: importedUnits,
                exportRevenue: exportRevenue,
                importCost: importCost,
                netTradeBalance: netTradeBalance,
                selfSufficiencyPercent: selfSufficiencyPercent,
                hasPortOrRailTradeHub: hasPortOrRailHub,
                farmExportRevenue: farmExportRevenue,
                goodsExportRevenue: goodsExportRevenue,
                agriFood: agriReport,
                textileConsumer: textileReport,
                machineryElectronics: machineryReport,
                domesticValueAddedBonus: domesticValueAddedBonus,
                hasAirTradeHub: hasAirTradeHub,
                airFreightBonus: airFreightBonus);

            Latest = report;
            return report;
        }
    }
}
