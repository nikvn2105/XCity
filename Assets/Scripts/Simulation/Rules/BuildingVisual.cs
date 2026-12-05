namespace XCity
{
    internal struct BuildingVisual
    {
        internal const float BaseHeight = 0.1f;
        internal CellType Type;
        internal BuildingModel Model;
        internal int Level;
        internal float Height;
        internal byte Style, LotWidth, LotDepth, LotTurns, PlannedZoneDensity, ZoneConstruction;
        internal RoadConnections RailStationFacing;
        internal byte RailStationLayout;
        internal bool HasUtilityModule, HasFrontage, RoofUpgraded;

        internal bool HasBuildingLot => LotWidth > 1 || LotDepth > 1 || HasFrontage;
        internal bool IsZoneLot => (LotWidth > 1 || LotDepth > 1) && Model == BuildingModel.Default &&
            BuildingRules.IsZoneBuildingType(Type);
        internal Density ZoneDensity => new BuildingFacts
        {
            Type = Type, Level = Level, Height = Height, PlannedZoneDensity = PlannedZoneDensity
        }.ZoneDensity;
    }
}
