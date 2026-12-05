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
        Helicopter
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
            new VehicleDimensions(11.50f, 2.40f, 3.40f)  // Helicopter
        };

        public static VehicleDimensions Get(VehicleModelKind kind)
        {
            int index = (int)kind;
            return (uint)index < (uint)Dimensions.Length ? Dimensions[index] : Dimensions[(int)VehicleModelKind.Sedan];
        }

        public static bool IsResidentScooterVariant(byte visualVariant) =>
            (visualVariant & (ResidentVariantCount - 1)) >= ResidentScooterVariantStart;

        public static VehicleModelKind ResolveResidentVehicleKind(byte visualVariant)
        {
            int slot = visualVariant & (ResidentVariantCount - 1);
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
