using System;

namespace XCity
{
    internal readonly struct AgeGroups
    {
        internal readonly int Children, Workers, Seniors;

        internal AgeGroups(int children, int workers, int seniors)
        {
            Children = children;
            Workers = workers;
            Seniors = seniors;
        }
    }

    internal readonly struct ResidentialFloorPlan
    {
        internal readonly int MainStoreys, SetbackStoreys;
        internal readonly float SetbackPlate;

        private ResidentialFloorPlan(int mainStoreys, int setbackStoreys, float setbackPlate)
        {
            MainStoreys = mainStoreys;
            SetbackStoreys = setbackStoreys;
            SetbackPlate = setbackPlate;
        }

        internal float FloorPlates => MainStoreys + SetbackStoreys * SetbackPlate;
        internal int TotalStoreys => MainStoreys + SetbackStoreys;

        internal static int TowerBaseStoreys(float height, int preferred)
        {
            int maximum = Math.Max(1, (int)Math.Floor(height / 3f));
            int minimum = Math.Min(maximum, (int)Math.Ceiling(height / 3.4f));
            return Math.Clamp(preferred, minimum, maximum);
        }

        internal static float TowerShellHeight(float baseHeight, int preferred, byte level)
        {
            int storeys = TowerBaseStoreys(baseHeight, preferred);
            return baseHeight / storeys * ForLevel(storeys, level).TotalStoreys;
        }

        internal static int LegacyBaseStoreys(BuildingModel model, Density density)
        {
            if (model == BuildingModel.Default) return density == Density.High ? 6 : density == Density.Medium ? 5 : 2;
            return model == BuildingModel.Apartment ? 5 : model == BuildingModel.RowHouse ? 3 : 2;
        }

        internal static (float X, float Z, float Width, float Depth) Shaft(float x, float z, float width, float depth, int style)
        {
            int layout = style % 3;
            float w = width * (layout == 0 ? .84f : layout == 1 ? 1f : .92f);
            float d = depth * (.84f * .88f) * width / w;
            float dx = layout == 0 ? (width - w) * (style == 3 ? -.35f : .35f) : 0f;
            return (x + dx, z - (depth - d) * (layout == 1 ? .46f : .20f), w, d);
        }

        internal (float X, float Z, float Width, float Depth) Setback(
            (float X, float Z, float Width, float Depth) shaft, int style)
        {
            if (SetbackStoreys == 0) return shaft;
            int layout = style % 3;
            if (layout == 0)
            {
                float width = shaft.Width * SetbackPlate;
                return (shaft.X - (shaft.Width - width) * .5f, shaft.Z, width, shaft.Depth);
            }
            float depth = shaft.Depth * SetbackPlate;
            return (shaft.X, shaft.Z - (shaft.Depth - depth) * (layout == 1 ? .5f : .1f), shaft.Width, depth);
        }

        internal static ResidentialFloorPlan ForLevel(int baseStoreys, byte level, float originalSetbackPlate = 0)
        {
            int areaPercent = BuildingCatalog.LevelScale(100, level);
            float addedPlates = (baseStoreys + originalSetbackPlate) * (areaPercent - 100) / 100f + originalSetbackPlate;
            int storeys = addedPlates > 0 ? (int)Math.Ceiling(addedPlates / .85f - .00001f) : 0;
            return new ResidentialFloorPlan(baseStoreys, storeys, storeys == 0 ? 0 : addedPlates / storeys);
        }
    }

    internal static class HousingRules
    {
        internal static int Capacity(BuildingFacts building) =>
            building.Type == CellType.Residential ? BuildingCatalog.Residents(building) : 0;

        internal const int HousingInterval = 20;

        internal const int MissingSchoolPenalty = 6;

        internal const int MissingHealthcarePenalty = 6;

        internal const int BaseHappiness = 40;

        internal const int HappinessPerService = 15;

        internal const int MissingUtilityPenalty = 10;

        internal const int StudentPercent = 25;

        public const int ResidentsPerLevel = 8;

        internal static AgeGroups DivideAges(BuildingModel model, int residents, bool healthcare) =>
            DivideAges(model, residents, healthcare, 0);

        internal static AgeGroups DivideAges(BuildingModel model, int residents, bool healthcare, int ageShiftPercent)
        {
            if (residents <= 0) return default;
            int baseChildPercent = model switch
            {
                BuildingModel.RowHouse or BuildingModel.Villa or BuildingModel.TubeHouse or
                    BuildingModel.VnRuralHome or BuildingModel.VnTownhouseRow or BuildingModel.VnVillaCompound => 30,
                BuildingModel.VnMiniApartment => 12,
                BuildingModel.VnSocialHousing or BuildingModel.VnMidriseCondo => 24,
                BuildingModel.VnLuxuryCondo or BuildingModel.VnMegaUrban => 22,
                BuildingModel.Apartment => 18,
                _ => StudentPercent
            };
            int childPercent = Math.Clamp(baseChildPercent - ageShiftPercent, 4, 45);
            int seniorPercent = Math.Clamp((healthcare ? 20 : 15) + ageShiftPercent, 5, 45);
            // The remaining residents make up the workforce, so small homes still add up exactly.
            int children = residents * childPercent / 100;
            int seniors = (residents * seniorPercent + 50) / 100;
            if (children + seniors > residents) seniors = Math.Max(0, residents - children);
            return new AgeGroups(children, residents - children - seniors, seniors);
        }

        internal static int BirthWeightPercent(BuildingModel model) => model switch
        {
            BuildingModel.VnRuralHome or BuildingModel.VnTownhouseRow or BuildingModel.VnSocialHousing or
                BuildingModel.VnMidriseCondo or BuildingModel.RowHouse or BuildingModel.Villa or
                BuildingModel.TubeHouse or BuildingModel.VnVillaCompound => 135,
            BuildingModel.VnMiniApartment => 55,
            _ => 100
        };

        /// <summary>
        /// Deterministic per-building phase offset (0..23) hashed from building index so buildings
        /// settled on the same day never suffer synchronized death waves.
        /// </summary>
        internal static uint BuildingPhaseHash(int buildingIndex) => BuildingHash(buildingIndex) % 24u;

        internal static uint BuildingHash(int buildingIndex)
        {
            uint x = unchecked((uint)buildingIndex + 1u);
            x ^= x >> 16;
            x = unchecked(x * 0x7FEB352Du);
            x ^= x >> 15;
            x = unchecked(x * 0x846CA68Bu);
            x ^= x >> 16;
            return x;
        }

        /// <summary>
        /// 0-alloc deterministic natural births per housing interval for an occupied residential building.
        /// </summary>
        internal static int ComputeNaturalBirths(
            BuildingModel model,
            int workers,
            int residents,
            int capacity,
            bool hasHealth,
            bool hasEducation,
            int happiness,
            int residentialTaxRate,
            bool utilitiesOk,
            float airPollution,
            uint phaseHash,
            long cycleIndex)
        {
            if (workers <= 0 || residents <= 0 || residents >= capacity || !utilitiesOk || happiness < 30)
                return 0;

            int weight = BirthWeightPercent(model);
            int mod = 100;
            if (hasHealth) mod += 30;
            if (hasEducation) mod += 20;
            if (happiness >= 65) mod += 25;
            if (happiness >= 80) mod += 10;

            int taxAbove = residentialTaxRate - TaxRules.DefaultTaxRate;
            if (taxAbove > 0) mod -= taxAbove * 8;
            if (airPollution > 10f) mod -= (int)((airPollution - 10f) * 1.5f);
            mod = Math.Clamp(mod, 15, 220);

            // Scaled milli-births per housing interval (denominator 40000 keeps steady realistic growth).
            long score = (long)workers * weight * mod / 100L;
            const long Scale = 40000L;
            int guaranteed = (int)(score / Scale);
            long remainder = score % Scale;
            // Deterministic phase-staggered fractional trigger (24-step phase wheel).
            int phaseSlot = (int)((cycleIndex + phaseHash) % 24L);
            if (remainder * 24L > (long)phaseSlot * Scale) guaranteed++;

            int room = capacity - residents;
            return guaranteed > room ? room : guaranteed;
        }

        /// <summary>
        /// 0-alloc deterministic natural deaths per housing interval, staggered by per-building phase
        /// to prevent death waves. Healthcare significantly reduces mortality; dirty water/pollution raise it.
        /// </summary>
        internal static int ComputeNaturalDeaths(
            int seniors,
            int residents,
            bool hasHealth,
            bool dirtyWater,
            float airPollution,
            int housingStress,
            uint phaseHash,
            long cycleIndex)
        {
            if (residents <= 0) return 0;
            int vulnerable = seniors > 0 ? seniors : (dirtyWater ? 1 : 0);
            if (vulnerable <= 0) return 0;

            int mod = hasHealth ? 55 : 100;
            if (!hasHealth && housingStress >= 2) mod += 25;
            if (dirtyWater) mod += 85;
            if (airPollution > 15f) mod += (int)((airPollution - 15f) * 1.2f);
            mod = Math.Clamp(mod, 35, 320);

            // Keep routine mortality within the throughput of local deathcare. Use a phased
            // cumulative rate so even very small probabilities retain their expected frequency.
            const long Scale = 72000L;
            long score = (long)vulnerable * mod;
            long progress = (phaseHash % Scale + (cycleIndex % Scale) * (score % Scale)) % Scale;
            int guaranteed = (int)((progress + score) / Scale);

            return guaranteed > residents ? residents : guaranteed;
        }
    }
}
