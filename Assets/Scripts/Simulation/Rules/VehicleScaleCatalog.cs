using System;

namespace XCity
{
    public enum VehicleModelKind : byte
    {
        Scooter,
        Sedan,
        Police,
        Suv,
        Pickup,
        DeliveryVan,
        Ambulance,
        BoxTruck,
        DumpTruck,
        GarbageTruck,
        FireTruck,
        Bus,
        TankerSemi,
        ContainerSemi,
        Forklift,
        Helicopter,
        Hatchback,
        Mpv,
        Taxi,
        TouringSedan,
        Crossover,
        Underbone,
        UrbanScooter,
        DeliveryScooter,
        SportMotorcycle,
        Hearse,
        Bicycle,
        IntercityCoach,
        ConcreteMixer,
        MaintenanceTruck,
        ElectricBus,
        Tram
    }

    public readonly struct VehicleDimensions
    {
        public readonly float Length;
        public readonly float Width;
        public readonly float Height;

        public VehicleDimensions(float length, float width, float height)
        {
            Length = length;
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// Canonical 1:1 real-world dimensions (in metres) for all road vehicles,
    /// yard forklifts, and rescue helicopters. Shared between V2 simulation and rendering.
    /// </summary>
    public static class VehicleScaleCatalog
    {
        public const float StandardLaneWidth = 3.0f;
        public const int RoadVehicleCount = 14;
        public const int ResidentVariantCount = 16;
        public const int ResidentScooterVariantStart = 8;

        private static readonly VehicleDimensions[] Dimensions =
        {
            new VehicleDimensions(2.00f, 0.75f, 1.55f),  // Scooter
            new VehicleDimensions(4.60f, 1.82f, 1.48f),  // Sedan / Taxi
            new VehicleDimensions(4.70f, 1.85f, 1.62f),  // Police
            new VehicleDimensions(4.85f, 1.90f, 1.78f),  // Suv
            new VehicleDimensions(5.35f, 1.90f, 1.85f),  // Pickup
            new VehicleDimensions(5.50f, 2.00f, 2.40f),  // DeliveryVan / MovingVan
            new VehicleDimensions(5.90f, 2.05f, 2.55f),  // Ambulance
            new VehicleDimensions(7.50f, 2.35f, 2.95f),  // BoxTruck / FarmTruck
            new VehicleDimensions(8.20f, 2.50f, 3.10f),  // DumpTruck
            new VehicleDimensions(8.50f, 2.50f, 3.20f),  // GarbageTruck
            new VehicleDimensions(9.20f, 2.50f, 3.30f),  // FireTruck
            new VehicleDimensions(11.50f, 2.55f, 3.20f), // Bus / SchoolBus
            new VehicleDimensions(13.50f, 2.55f, 3.55f), // TankerSemi
            new VehicleDimensions(15.80f, 2.55f, 3.95f), // ContainerSemi (40ft)
            new VehicleDimensions(2.60f, 1.15f, 2.10f),  // Forklift
            new VehicleDimensions(11.50f, 2.40f, 3.40f), // Helicopter
            new VehicleDimensions(4.05f, 1.74f, 1.48f), // Hatchback
            new VehicleDimensions(4.75f, 1.85f, 1.72f), // MPV
            new VehicleDimensions(4.60f, 1.82f, 1.54f), // Taxi
            new VehicleDimensions(4.65f, 1.82f, 1.46f), // Sedan exterior
            new VehicleDimensions(4.85f, 1.92f, 1.78f), // SUV exterior
            new VehicleDimensions(1.95f, 0.72f, 1.48f), // Underbone
            new VehicleDimensions(2.05f, 0.76f, 1.56f), // Urban scooter
            new VehicleDimensions(2.05f, 0.78f, 1.56f), // Delivery scooter
            new VehicleDimensions(2.15f, 0.80f, 1.52f), // Sport motorcycle
            new VehicleDimensions(5.40f, 1.90f, 2.10f), // Hearse
            new VehicleDimensions(1.75f, 0.60f, 1.45f), // Bicycle
            new VehicleDimensions(12.20f, 2.55f, 3.60f), // IntercityCoach
            new VehicleDimensions(8.60f, 2.50f, 3.45f), // ConcreteMixer
            new VehicleDimensions(7.20f, 2.35f, 2.85f), // MaintenanceTruck
            new VehicleDimensions(11.80f, 2.55f, 3.25f), // ElectricBus
            new VehicleDimensions(18.00f, 2.50f, 3.35f) // Tram (2-car articulated)
        };

        public static VehicleDimensions Get(VehicleModelKind kind)
        {
            int index = (int)kind;
            return (uint)index < (uint)Dimensions.Length ? Dimensions[index] : Dimensions[(int)VehicleModelKind.Sedan];
        }

        // The last resident slot is a bicycle: still a two-wheeler (scooter-class lane and bay rules), but slow and silent.
        public const int ResidentBicycleSlot = ResidentVariantCount - 1;
        public const byte BusVariantElectric = 1, BusVariantSchool = 2;
        public const byte OutsideCoachVariant = 8;

        public static bool IsResidentScooterVariant(byte visualVariant) =>
            (visualVariant & (ResidentVariantCount - 1)) >= ResidentScooterVariantStart;

        public static bool IsResidentBicycleVariant(byte visualVariant) =>
            (visualVariant & (ResidentVariantCount - 1)) == ResidentBicycleSlot;

        // Bus variant: bits 0-1 = kind (0 route bus, 1 electric, 2 school), bits 2-5 = electric route tint (0..15).
        public static VehicleModelKind ResolveBusKind(byte visualVariant) =>
            (visualVariant & 3) == BusVariantElectric ? VehicleModelKind.ElectricBus : VehicleModelKind.Bus;

        public static bool IsSchoolBusVariant(byte visualVariant) => (visualVariant & 3) == BusVariantSchool;

        public static byte ElectricBusVariant(int routeColorIndex) =>
            (byte)(BusVariantElectric | ((routeColorIndex & 15) << 2));

        public static int ElectricBusTintIndex(byte visualVariant) => (visualVariant >> 2) & 15;

        public static VehicleModelKind ResolveOutsideKind(byte visualVariant) =>
            visualVariant == OutsideCoachVariant ? VehicleModelKind.IntercityCoach : VehicleModelKind.Sedan;

        // Freight variant: bit 0 = container semi (legacy value 1);
        // for containers: bits 1-2 = tractor colour (0..2), bit 3 = empty trailer;
        // for rigids/tankers: bits 1-3 = FreightKinds index.
        public const byte FreightContainerEmptyBit = 1 << 3;

        private static readonly VehicleModelKind[] FreightKinds =
        {
            VehicleModelKind.BoxTruck, VehicleModelKind.DeliveryVan, VehicleModelKind.DumpTruck,
            VehicleModelKind.ConcreteMixer, VehicleModelKind.TankerSemi, VehicleModelKind.Pickup,
            VehicleModelKind.MaintenanceTruck
        };

        public static bool IsEmptyContainerVariant(byte visualVariant) =>
            (visualVariant & 1) != 0 && (visualVariant & FreightContainerEmptyBit) != 0;

        public static int ContainerTractorIndex(byte visualVariant) => ((visualVariant >> 1) & 3) % 3;

        public static VehicleModelKind ResolveFreightKind(byte visualVariant)
        {
            if ((visualVariant & 1) != 0) return VehicleModelKind.ContainerSemi;
            int index = (visualVariant >> 1) & 7;
            return index < FreightKinds.Length ? FreightKinds[index] : VehicleModelKind.BoxTruck;
        }

        public static byte FreightVariant(VehicleModelKind kind, int style = 0, bool loaded = true)
        {
            if (kind == VehicleModelKind.ContainerSemi)
            {
                int tractor = (int)((uint)style % 3u);
                return (byte)(1 | (tractor << 1) | (loaded ? 0 : FreightContainerEmptyBit));
            }
            int index = Array.IndexOf(FreightKinds, kind);
            return (byte)(index < 0 ? 0 : index << 1);
        }

        public static VehicleModelKind ResolveResidentVehicleKind(byte visualVariant)
        {
            int slot = visualVariant & (ResidentVariantCount - 1);
            if (slot == ResidentBicycleSlot) return VehicleModelKind.Bicycle;
            if (slot >= ResidentScooterVariantStart) return VehicleModelKind.Scooter;
            if (slot < 5) return VehicleModelKind.Sedan;
            if (slot < 7) return VehicleModelKind.Suv;
            return VehicleModelKind.Pickup;
        }

        public static void ComputeNonUniformScale(
            float realWidth,
            float realHeight,
            float realLength,
            float meshWidth,
            float meshHeight,
            float meshLength,
            out float scaleX,
            out float scaleY,
            out float scaleZ)
        {
            scaleX = realWidth / Math.Max(0.01f, meshWidth);
            scaleY = realHeight / Math.Max(0.01f, meshHeight);
            scaleZ = realLength / Math.Max(0.01f, meshLength);
        }
    }
}
