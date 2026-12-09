namespace XCity
{
    // Inputs to the utility and population rules, independent of placement and storage.
    internal struct BuildingFacts
    {
        internal CellType Type;
        internal BuildingModel Model;
        internal int Level;
        internal float Height;
        internal byte LotWidth, LotDepth, PlannedZoneDensity, UtilityOutput, UpgradeFlags;
        internal ushort ResidentCountPlusOne, CommercialAreaCells;
        internal byte WorkshopAreaCells;
        internal bool HasUtilityModule, HasFrontage;

        internal bool HasBuildingLot => LotWidth > 1 || LotDepth > 1 || HasFrontage;
        internal bool IsBuildingPart => Type is CellType.BuildingPart or CellType.FarmField;
        internal bool IsZoneLot => (LotWidth > 1 || LotDepth > 1) && Model == BuildingModel.Default &&
            BuildingRules.IsZoneBuildingType(Type);

        internal Density ZoneDensity => PlannedZoneDensity != 0 ? (Density)(PlannedZoneDensity - 1) : Type switch
        {
            CellType.Industrial => Height >= 3.27f ? Density.High : Height >= 2.73f ? Density.Medium : Density.Low,
            CellType.Residential => (Density)System.Math.Clamp(Level - 1, 0, 2),
            CellType.Commercial => Height >= 6.35f ? Density.High : Height >= 5.15f ? Density.Medium : Density.Low,
            _ => Density.Low
        };

        internal int OccupiedResidents => Type != CellType.Residential ? 0 :
            ResidentCountPlusOne == 0 ? BuildingCatalog.Residents(this) : ResidentCountPlusOne - 1;
    }
}
