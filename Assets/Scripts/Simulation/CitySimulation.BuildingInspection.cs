using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum BuildingGrowth
    {
        None, Development, Upgrade, Construction
    }

    internal enum GrowthBlocker
    {
        None, Road, Power, Water, Sewage, Garbage, Demand, Qualifications, Services, LandValue
    }

    internal enum ResidentialGrowthStatus
    {
        None, NeedsRoad, NoPowerSource, PowerCapacity, NeedsWater, WaitingForDemand, NeedsLandValue, Ready, Building
    }

    internal enum InspectionEducation
    {
        None, Secondary, University
    }

    [Flags]
    internal enum NearbyTransit
    {
        None = 0, Bus = 1, Metro = 2, PassengerRail = 4
    }

    internal struct BuildingInspection
    {
        internal BuildingGrowth Growth;
        internal GrowthBlocker Blocker;
        internal int Level, Services, LandValue, RequiredLandValue, ConstructionStep;
        internal int JobCapacity, MatchedJobs, EstimatedStaff;
        internal bool StaffingPending;
        internal InspectionEducation Education;
        internal NearbyTransit Stops, ActiveService, DirectServiceToJobs;
    }

    public sealed partial class CitySimulation
    {
        internal BuildingInspection InspectBuilding(int x, int z)
        {
            if (!IsInBounds(x, z)) return default;
            int anchor = BuildingAnchorIndex(x, z);
            x = anchor / GridSize;
            z = anchor % GridSize;
            CityCell cell = _cells[x, z];
            if (!IsZoneBuildingType(cell.Type)) return default;

            var facts = new BuildingInspection { Level = cell.Level, ConstructionStep = cell.ZoneConstruction };
            ZoneStatus status = GetZoneStatus(x, z);
            if (cell.Level == 0)
                facts.Growth = cell.ZoneConstruction > 0 ? BuildingGrowth.Construction : BuildingGrowth.Development;
            else if (cell.Type == CellType.Residential && !cell.HasBuildingLot && cell.Level < MaxResidentialLevel)
                facts.Growth = BuildingGrowth.Upgrade;

            if (facts.Growth != BuildingGrowth.None)
                InspectGrowth(x, z, cell, status, ref facts);

            if (cell.Level > 0)
            {
                if (status == ZoneStatus.Developed && cell.Type != CellType.Residential)
                    InspectStaffing(x, z, cell, ref facts);
                InspectTransit(x, z, cell, ref facts);
            }
            return facts;
        }

        internal ResidentialGrowthStatus GetResidentialGrowthStatus(int x, int z)
        {
            if (!IsInBounds(x, z)) return ResidentialGrowthStatus.None;
            int anchor = BuildingAnchorIndex(x, z);
            x = anchor / GridSize;
            z = anchor % GridSize;
            CityCell cell = _cells[x, z];
            if (cell.Type != CellType.Residential || cell.Level != 0) return ResidentialGrowthStatus.None;

            switch (GetZoneStatus(x, z))
            {
                case ZoneStatus.NeedsRoad: return ResidentialGrowthStatus.NeedsRoad;
                case ZoneStatus.NeedsPower:
                    return HasSupplierOnNetwork(x, z, UtilityKind.Power)
                        ? ResidentialGrowthStatus.PowerCapacity : ResidentialGrowthStatus.NoPowerSource;
                case ZoneStatus.NeedsWater: return ResidentialGrowthStatus.NeedsWater;
                case ZoneStatus.UnderConstruction: return ResidentialGrowthStatus.Building;
                case ZoneStatus.WaitingForDevelopment:
                    if (DevelopmentChance(cell, IncentiveDemandBonus(x, z, cell.Type)) <= 0f)
                        return ResidentialGrowthStatus.WaitingForDemand;
                    return !cell.IsPlannedZone && LandValueBlocksGrowth(x, z)
                        ? ResidentialGrowthStatus.NeedsLandValue : ResidentialGrowthStatus.Ready;
                default: return ResidentialGrowthStatus.None;
            }
        }

        private void InspectGrowth(int x, int z, CityCell cell, ZoneStatus status, ref BuildingInspection facts)
        {
            facts.Blocker = status switch
            {
                ZoneStatus.NeedsRoad or ZoneStatus.DevelopedWithoutRoad => GrowthBlocker.Road,
                ZoneStatus.NeedsPower or ZoneStatus.DevelopedWithoutPower => GrowthBlocker.Power,
                ZoneStatus.NeedsWater => GrowthBlocker.Water,
                _ => GrowthBlocker.None
            };
            if (facts.Blocker != GrowthBlocker.None || facts.Growth == BuildingGrowth.Construction) return;

            if (facts.Growth == BuildingGrowth.Upgrade)
            {
                facts.Blocker = ResidenceUpgradeBlocker(x, z, cell.Level);
                if (facts.Blocker == GrowthBlocker.Services)
                    facts.Services = ServiceCatalog.Count(GetCoverage(x, z));
            }
            else if (DevelopmentChance(cell, IncentiveDemandBonus(x, z, cell.Type)) <= 0f)
                facts.Blocker = IsOffice(cell.Model) && _officeWorkerSurplus == 0
                    ? GrowthBlocker.Qualifications : GrowthBlocker.Demand;

            if (facts.Blocker == GrowthBlocker.None && LandValueBlocksGrowth(x, z))
            {
                facts.Blocker = GrowthBlocker.LandValue;
                facts.LandValue = GetLandValue(x, z);
                facts.RequiredLandValue = BuildingCatalog.MinLandValue(BuildingCatalog.DensityOf(cell.Model));
            }
        }

        private void InspectStaffing(int x, int z, CityCell cell, ref BuildingInspection facts)
        {
            facts.JobCapacity = ServiceCatalog.Jobs(cell);
            int education = JobEducation(cell);
            facts.Education = education switch
            {
                SecondaryJobs => InspectionEducation.Secondary,
                UniversityJobs => InspectionEducation.University,
                _ => InspectionEducation.None
            };

            facts.StaffingPending = _trafficResult == null || _trafficDirty || _staffingTrafficVersion != TrafficVersion;
            if (facts.StaffingPending) return;
            facts.MatchedJobs = Math.Clamp(ReachableJobsAt(x, z, facts.JobCapacity, cell), 0, facts.JobCapacity);
            int reachable = _reachableJobsByEducation[education];
            // Qualification is allocated citywide. Estimate the building's share from the same pool as tax.
            facts.EstimatedStaff = reachable == 0 ? 0 :
                Math.Min(facts.MatchedJobs, (int)(((long)facts.MatchedJobs * _qualifiedFilled[education] + reachable / 2) / reachable));
        }

        private void InspectTransit(int x, int z, CityCell cell, ref BuildingInspection facts)
        {
            bool splitCommutes = IsZoneLot(cell) && !cell.IsPlannedZone;
            BuildingLot lot = splitCommutes ? GetBuildingLot(x, z) : default;
            int left = splitCommutes ? lot.MinX : x, right = splitCommutes ? lot.MaxX : x;
            int bottom = splitCommutes ? lot.MinZ : z, top = splitCommutes ? lot.MaxZ : z;
            int maxDistance = Math.Max(BusCatchment, Math.Max(MetroCatchment, RailCatchment));
            NearbyTransit nearby = NearbyTransit.None;
            for (int sx = Math.Max(0, left - maxDistance); sx <= Math.Min(GridSize - 1, right + maxDistance); sx++)
            for (int sz = Math.Max(0, bottom - maxDistance); sz <= Math.Min(GridSize - 1, top + maxDistance); sz++)
            {
                BuildingModel model = _cells[sx, sz].Model;
                if (!IsTransitStop(model)) continue;
                int distance = Distance(sx, sz);
                nearby |= model switch
                {
                    BuildingModel.BusStop when distance <= BusCatchment => NearbyTransit.Bus,
                    BuildingModel.MetroStation when distance <= MetroCatchment => NearbyTransit.Metro,
                    BuildingModel.RailStation when distance <= RailCatchment => NearbyTransit.PassengerRail,
                    _ => NearbyTransit.None
                };
            }

            bool checkJobs = cell.Type == CellType.Residential;
            NearbyTransit active = NearbyTransit.None, toJobs = NearbyTransit.None;
            if ((nearby & NearbyTransit.Bus) != 0)
                foreach (BusRoute line in BusRoutes)
                    if (line.Active && InspectLine(line.Stops, BusCatchment, NearbyTransit.Bus)) break;
            if ((nearby & NearbyTransit.Metro) != 0)
                foreach (MetroRoute line in MetroRoutes)
                    if (line.Active && InspectLine(line.Stations, MetroCatchment, NearbyTransit.Metro)) break;
            if ((nearby & NearbyTransit.PassengerRail) != 0)
                foreach (RailRoute line in RailRoutes)
                    if (!line.Freight && line.Active && InspectLine(line.Stations, RailCatchment, NearbyTransit.PassengerRail))
                        break;

            facts.Stops = nearby;
            facts.ActiveService = active;
            facts.DirectServiceToJobs = toJobs;

            bool InspectLine(IReadOnlyList<int> stops, int radius, NearbyTransit mode)
            {
                bool inReach = false;
                for (int i = 0; i < stops.Count && !inReach; i++)
                    inReach = Distance(stops[i] / GridSize, stops[i] % GridSize) <= radius;
                if (!inReach) return false;

                active |= mode;
                if (!checkJobs) return true;
                for (int i = 0; i < stops.Count; i++)
                {
                    int sx = stops[i] / GridSize, sz = stops[i] % GridSize;
                    if (Distance(sx, sz) <= radius || !HasJobsNearStop(sx, sz, radius)) continue;
                    toJobs |= mode;
                    return true;
                }
                return false;
            }

            int Distance(int sx, int sz) =>
                Math.Max(0, Math.Max(left - sx, sx - right)) + Math.Max(0, Math.Max(bottom - sz, sz - top));
        }

        private bool HasJobsNearStop(int sx, int sz, int radius)
        {
            for (int x = Math.Max(0, sx - radius); x <= Math.Min(GridSize - 1, sx + radius); x++)
            {
                int remaining = radius - Math.Abs(x - sx);
                for (int z = Math.Max(0, sz - remaining); z <= Math.Min(GridSize - 1, sz + remaining); z++)
                {
                    int ax = x, az = z;
                    CityCell cell = _cells[x, z];
                    if (cell.IsBuildingPart)
                    {
                        ax = cell.LotAnchor / GridSize;
                        az = cell.LotAnchor % GridSize;
                        cell = _cells[ax, az];
                        // Merged lots can use this tile for commutes. Planned lots only use their anchor.
                        if (!IsZoneLot(cell) || cell.IsPlannedZone) continue;
                    }
                    if ((IsFarm(cell.Model) || ServiceCatalog.Jobs(cell) > 0) && OperatingJobs(ax, az, cell) > 0) return true;
                }
            }
            return false;
        }
    }
}
