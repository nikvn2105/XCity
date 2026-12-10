using System;

namespace XCity.V2
{
    internal enum PollutionTier { None, Toxic, Heavy, Light, Sensitive }

    internal static class PollutionSeparationRules
    {
        internal const float MaximumBuffer = 220f;
        internal const float UpgradeAirLimit = 22f;
        internal const float SevereAirLimit = 35f;

        private static (PollutionTier Tier, float Hard, float Soft) Rule(BuildingModel model, CellType type, bool small) =>
            model switch
            {
                BuildingModel.Landfill => (PollutionTier.Toxic, 140, 220),
                BuildingModel.Incinerator => (PollutionTier.Toxic, 130, 210),
                BuildingModel.CoalPlant or BuildingModel.DieselPlant => (PollutionTier.Toxic, 120, 200),
                BuildingModel.SewagePlant or BuildingModel.WastewaterWorks => (PollutionTier.Toxic, 110, 180),
                BuildingModel.Crematorium => (PollutionTier.Toxic, 100, 150),
                BuildingModel.GasPlant => (PollutionTier.Heavy, 70, 130),
                BuildingModel.RegionalAirport => (PollutionTier.Heavy, 120, 220),
                _ when IsProtectedSensitive(model, type) => (PollutionTier.Sensitive, 0, 0),
                _ when type == CellType.Industrial && !small => (PollutionTier.Heavy, 75, 140),
                BuildingModel.RecyclingCentre => (PollutionTier.Light, 0, 45),
                _ when small || type == CellType.Commercial => (PollutionTier.Light, 0, 35),
                _ => default
            };

        internal static PollutionTier GetTier(BuildingModel model, CellType type, bool isSmallWorkshop) =>
            Rule(model, type, isSmallWorkshop).Tier;

        internal static bool IsWaterSource(BuildingModel model) =>
            model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump;

        internal static bool IsProtectedSensitive(BuildingModel model, CellType type) =>
            type is CellType.Residential or CellType.School || SchoolCatalog.TryGet(model, out _) ||
            model is BuildingModel.Clinic or BuildingModel.Hospital or BuildingModel.ProvincialHospital ||
            IsWaterSource(model);

        internal static float GetHardBufferRadius(BuildingModel model, CellType type) => Rule(model, type, false).Hard;
        internal static float GetSoftBufferRadius(BuildingModel model, CellType type) => Rule(model, type, false).Soft;

        internal static float GetHardBufferRadius(in BuildingEntity b, BuildingManagerV2 buildings, DistrictManagerV2 districts) =>
            Buffer(b, buildings, districts, false, b.Id, b.IsSmallIndustrialWorkshop);

        internal static float GetSoftBufferRadius(in BuildingEntity b, BuildingManagerV2 buildings, DistrictManagerV2 districts) =>
            Buffer(b, buildings, districts, true, b.Id, b.IsSmallIndustrialWorkshop);

        internal static (float Hard, float Soft) PreviewBuffers(in BuildingEntity building,
            BuildingManagerV2 buildings, DistrictManagerV2 districts, EntityId extensionOwner) =>
            (Buffer(building, buildings, districts, false, extensionOwner, building.IsSmallIndustrialWorkshop),
             Buffer(building, buildings, districts, true, extensionOwner, building.IsSmallIndustrialWorkshop));

        internal static float FootprintRadius(in Obb2D box) =>
            MathF.Sqrt(box.HalfWidth * box.HalfWidth + box.HalfDepth * box.HalfDepth);

        private static float Buffer(in BuildingEntity b, BuildingManagerV2 buildings, DistrictManagerV2 districts,
            bool soft, EntityId extensionOwner, bool small)
        {
            var rule = Rule(b.Model, b.Type, small);
            float radius = soft ? rule.Soft : rule.Hard;
            if (rule.Tier != PollutionTier.Heavy || b.Type != CellType.Industrial) return radius;
            int wings = extensionOwner.IsValid ? buildings.CountExtensions(extensionOwner, BuildingExtensionKind.EcoTreatmentWing) : 0;
            radius *= 1 - Math.Min(.4f, wings * (soft ? .15f : .10f));
            if (districts != null && districts.TryFindDistrictAt(b.Footprint.Center, out var district) &&
                districts.SpecializationAt(district) is DistrictSpecialization.HighTechIndustry or DistrictSpecialization.EcoUrban)
                radius *= .75f;
            return radius;
        }

        internal static bool FindNearestViolation(Vec2 candidatePos, float candidateFootprintRadius, BuildingModel candidateModel,
            CellType candidateType, BuildingManagerV2 buildings, DistrictManagerV2 districts,
            out EntityId blockingId, out float requiredDist, out BuildingPlacementFailure reason)
        {
            var candidate = new BuildingEntity { Model = candidateModel, Type = candidateType,
                Footprint = new Obb2D(candidatePos, 0, 0, 1, 0) };
            return FindNearestViolation(candidate, candidateFootprintRadius, buildings, districts, default, default, false,
                out blockingId, out requiredDist, out reason);
        }

        internal static bool FindNearestViolation(in BuildingEntity candidate, float candidateRadius,
            BuildingManagerV2 buildings, DistrictManagerV2 districts, EntityId ignore, EntityId extensionOwner, bool small,
            out EntityId blockingId, out float requiredDist, out BuildingPlacementFailure reason)
        {
            blockingId = default;
            requiredDist = 0;
            reason = BuildingPlacementFailure.InvalidSite;
            if (buildings.BypassPollutionSeparation) return false;
            bool sensitive = IsProtectedSensitive(candidate.Model, candidate.Type);
            float hard = Buffer(candidate, buildings, districts, false, extensionOwner, small);
            if (!sensitive && hard <= 0) return false;

            var point = candidate.Footprint.Center;
            var hits = buildings.PollutionQueryScratch;
            // A sensitive site is represented by its enclosing circle in either direction.
            float reach = sensitive ? MaximumBuffer + candidateRadius : hard + MaximumBuffer;
            buildings.QueryBuildings(new Bounds2D(point.X, point.Z, point.X, point.Z).Expand(reach), hits);
            float nearest = float.PositiveInfinity;
            foreach (var id in hits)
            {
                if (id == ignore || !buildings.TryGet(id, out var other) || buildings.IsRuined(in other) ||
                    (ignore.IsValid && other.ParentBuildingId == ignore)) continue;
                float radius;
                if (sensitive)
                {
                    if (other.ParentBuildingId.IsValid) continue;
                    radius = GetHardBufferRadius(other, buildings, districts);
                }
                else
                {
                    if (!IsProtectedSensitive(other.Model, other.Type)) continue;
                    radius = hard;
                }
                if (radius <= 0) continue;
                float protectedRadius = sensitive ? candidateRadius : FootprintRadius(other.Footprint);
                float distance = Math.Max(0f, Vec2.Distance(point, other.Footprint.Center) - protectedRadius);
                if (distance >= radius || distance > nearest ||
                    distance == nearest && blockingId.IsValid && id.CompareTo(blockingId) >= 0) continue;
                nearest = distance;
                blockingId = id;
                requiredDist = radius;
                reason = sensitive ? BuildingPlacementFailure.PollutedSite :
                    IsWaterSource(other.Model) ? BuildingPlacementFailure.TooCloseToWaterSource : BuildingPlacementFailure.TooCloseToResidential;
            }
            return blockingId.IsValid;
        }

        internal static bool FindNearestSource(Vec2 point, BuildingManagerV2 buildings, out BuildingEntity source, out float distance)
        {
            source = default;
            distance = float.PositiveInfinity;
            var hits = buildings.PollutionQueryScratch;
            buildings.QueryBuildings(new Bounds2D(point.X, point.Z, point.X, point.Z).Expand(MaximumBuffer), hits);
            foreach (var id in hits)
            {
                if (!buildings.TryGet(id, out var b) || b.Collapsed || b.ParentBuildingId.IsValid) continue;
                var tier = GetTier(b.Model, b.Type, b.IsSmallIndustrialWorkshop);
                if (tier is not (PollutionTier.Toxic or PollutionTier.Heavy) && b.Type != CellType.Industrial) continue;
                float d = Vec2.Distance(point, b.Footprint.Center);
                if (d >= distance || d > GetSoftBufferRadius(b, buildings, buildings.Districts)) continue;
                source = b;
                distance = d;
            }
            return source.Id.IsValid;
        }
    }
}
