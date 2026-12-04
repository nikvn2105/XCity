using UnityEngine;
using XCity.V2;

namespace XCity
{
    // The existing factories still accept the legacy visual fields until step 14.3.
    internal static class LegacyBuildingMeshInput
    {
        internal static void BuildLocal(MeshBuilder mesh, BuildingEntity b, bool full)
        {
            var cell = new CityCell
            {
                Type = b.Type,
                Model = b.Model,
                Level = b.Level,
                Height = b.Height,
                Style = (byte)(b.Style + 1),
                PlannedZoneDensity = b.OwnerParcel.IsValid ? (byte)(1 + (int)b.Density) : (byte)0,
                LotWidth = (byte)(b.Width / 4),
                LotDepth = (byte)(b.Depth / 4),
                UtilityOutput = b.UtilityOutput,
                HasUtilityModule = b.HasUtilityModule
            };
            if (b.Model == BuildingModel.RailStation)
            {
                cell.RailStationLayout = 1;
                cell.RailStationFacing = RoadConnections.North;
                var platformOrigin = new Vector3(0, 0, -2);
                if (full) BuildingMeshFactory.Build(mesh, 0, 0, cell, 0, platformOrigin);
                else BuildingMeshFactory.BuildOverview(mesh, cell, 0, platformOrigin);
                return;
            }
            int style = BuildingStyleCatalog.Applies(cell) ? b.Style : -1;
            if (b.Type == CellType.School && b.ParentBuildingId.IsValid)
                BuildingMeshFactory.BuildSchoolWing(mesh, cell, Vector3.zero, 0, b.Width, b.Depth, full);
            else if (b.Type == CellType.School)
                BuildingMeshFactory.BuildSchoolCampus(mesh, cell, Vector3.zero, 0, b.Width, b.Depth, full);
            else if (BuildingRules.IsMarinePort(b.Model))
                BuildingMeshFactory.BuildMarinePort(mesh, b.Model, Vector3.zero, 0, 4, full);
            else if (BuildingRules.IsFarm(b.Model) || BuildingRules.IsFarmFreightBuilding(b.Model))
                BuildingMeshFactory.BuildFarmBuilding(mesh, b.Model, Vector3.zero, 0, full);
            else if (cell.Facts.IsZoneLot)
                BuildingMeshFactory.BuildZoneLot(mesh, cell, b.Style, Vector3.zero, 4, full);
            else if (full)
                BuildingMeshFactory.Build(mesh, 0, 0, cell, 0, Vector3.zero, zonedStyle: style);
            else
                BuildingMeshFactory.BuildOverview(mesh, cell, 0, Vector3.zero, style);
        }
    }
}
