using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        // The economy scenarios represent existing cities with 1×1 schools on narrow streets.
        // Use the legacy parcel to preserve their service locations and calibrated budgets.
        internal bool TryPlaceLegacySchoolForEconomy(int x, int z, BuildingModel model) =>
            TrySetCell(x, z, CellType.School, model, new List<(int X, int Z, CityCell Cell)>());

        // Narrow one-tile service parcels belong to the historical economy layouts as well.
        internal bool TryPlaceLegacyCivicServiceForEconomy(int x, int z, BuildingModel model) =>
            TrySetCell(x, z, CellType.CivicService, model, new List<(int X, int Z, CityCell Cell)>());
    }
}
