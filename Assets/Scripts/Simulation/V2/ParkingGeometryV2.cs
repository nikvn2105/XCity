namespace XCity.V2
{
    internal readonly struct ParkingManeuverV2
    {
        internal readonly Vec3 GateIn, GateOut, AisleIn, AisleBay, AisleOut, Bay, BayForward;
        internal readonly bool Sheltered;

        internal ParkingManeuverV2(Vec3 gateIn, Vec3 gateOut, Vec3 aisleIn, Vec3 aisleBay, Vec3 aisleOut,
            Vec3 bay, Vec3 forward, bool sheltered = false)
        {
            GateIn = gateIn;
            GateOut = gateOut;
            AisleIn = aisleIn;
            AisleBay = aisleBay;
            AisleOut = aisleOut;
            Bay = bay;
            BayForward = forward;
            Sheltered = sheltered;
        }
    }

    internal static class ParkingGeometryV2
    {
        internal const int GarageCapacity = CityBuildRules.ParkingGarageCapacity;
        internal const int GarageBaysPerLevel = 12;
        internal const float GarageFloorHeight = 3.45f;

        internal static int CarCapacity(in BuildingEntity building)
        {
            if (building.Model == BuildingModel.ParkingGarage) return GarageCapacity;
            if (building.Model == BuildingModel.ParkingLot) return LargeLot(building.Width, building.Depth) ? 12 : 6;
            if (building.ExtensionKind == BuildingExtensionKind.ParkingTowerAnnex && building.Access.IsValid) return 8;
            return IntegratedParkingLayout.TryCreate(building.Model, building.Width, building.Depth, out var layout)
                ? layout.Capacity : 0;
        }

        internal static int Capacity(in BuildingEntity building) =>
            CarCapacity(building) + (building.Model == BuildingModel.ParkingLot && LargeLot(building.Width, building.Depth) ? 6 : 0);

        private static bool LargeLot(float width, float depth) => width >= 23.9f && depth >= 23.9f;

        internal static bool TryGetLocal(bool garage, int bay, out ParkingManeuverV2 plan,
            float width = 0, float depth = 0)
        {
            if (width <= 0) width = garage ? 32 : 24;
            if (depth <= 0) depth = garage ? 20 : 24;
            plan = default;
            bool largeLot = LargeLot(width, depth);
            int cars = largeLot ? 12 : 6;
            if ((uint)bay >= (uint)(garage ? GarageCapacity : cars + (largeLot ? 6 : 0))) return false;

            float front = depth * .5f;
            if (garage)
            {
                // Vehicles cross the ground-floor portal before being concealed. Floor
                // and bay IDs remain distinct even when their portals are shared.
                plan = new ParkingManeuverV2(P(-5 * width / 32, front), P(5 * width / 32, front), P(-5 * width / 32, front - 3),
                    P(0, front - 5), P(5 * width / 32, front - 3), P(0, front - 7), P(0, -1), true);
                return true;
            }

            float gate = width * .5f - 2;
            float aisle = largeLot ? 0 : 1.5f;
            bool bike = bay >= cars;
            if (bike && largeLot) aisle = -8.9f;
            float x = bike ? (bay - cars - 2.5f) * (largeLot ? 2 : .85f) : (bay % 6 - 2.5f) * 2.5f;
            float z = bike ? -10f : largeLot ? (bay < 6 ? -5.5f : 5.5f) : -3.5f;
            plan = new ParkingManeuverV2(P(-gate, front), P(gate, front), P(-gate, aisle),
                P(x, aisle), P(gate, aisle), P(x, z), P(0, z < aisle ? -1 : 1));
            return true;
        }

        internal static bool TryGet(in BuildingEntity building, int bay, out ParkingManeuverV2 plan)
        {
            plan = default;
            ParkingManeuverV2 local;
            if (building.Model == BuildingModel.ParkingLot || building.Model == BuildingModel.ParkingGarage ||
                building.ExtensionKind == BuildingExtensionKind.ParkingTowerAnnex)
            {
                if ((uint)bay >= (uint)Capacity(building) ||
                    !TryGetLocal(building.Model != BuildingModel.ParkingLot, bay, out local, building.Width, building.Depth))
                    return false;
            }
            else
            {
                if (!IntegratedParkingLayout.TryCreate(building.Model, building.Width, building.Depth, out var layout) ||
                    (uint)bay >= (uint)layout.Capacity) return false;
                local = new ParkingManeuverV2(P(layout.GateIn), P(layout.GateOut), P(layout.EntryAisle),
                    P(layout.BayAisle(bay)), P(layout.ExitAisle), P(layout.BayPosition(bay)), P(layout.BayForward));
            }

            var right = building.Footprint.Axis;
            var front = right.PerpLeft;
            var origin = building.Position;
            plan = new ParkingManeuverV2(origin + Rotate(local.GateIn), origin + Rotate(local.GateOut),
                origin + Rotate(local.AisleIn), origin + Rotate(local.AisleBay), origin + Rotate(local.AisleOut),
                origin + Rotate(local.Bay), Rotate(local.BayForward), local.Sheltered);
            return true;

            Vec3 Rotate(Vec3 p) => new Vec3(right.X * p.X + front.X * p.Z, p.Y, right.Z * p.X + front.Z * p.Z);
        }

        internal static Vec3 RoofBay(int index) =>
            new Vec3((index % 6 - 2.5f) * 2.5f, 4 * GarageFloorHeight + .10f, index < 6 ? -5.5f : 5.5f);

        internal static Vec3 RoofBayWorld(in BuildingEntity building, int index)
        {
            var center = RoofBay(index);
            var right = building.Footprint.Axis;
            var front = right.PerpLeft;
            return building.Position + new Vec3(right.X * center.X + front.X * center.Z, center.Y,
                right.Z * center.X + front.Z * center.Z);
        }

        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);
        private static Vec3 P(Vec2 p) => P(p.X, p.Z);
    }
}
