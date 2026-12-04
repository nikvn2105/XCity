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
        internal bool HasUtilityModule, HasFrontage;

        internal bool HasBuildingLot => LotWidth > 1 || LotDepth > 1 || HasFrontage;
        internal bool IsZoneLot => (LotWidth > 1 || LotDepth > 1) && Model == BuildingModel.Default &&
            BuildingRules.IsZoneBuildingType(Type);
        internal Density ZoneDensity => new BuildingFacts
        {
            Type = Type, Level = Level, Height = Height, PlannedZoneDensity = PlannedZoneDensity
        }.ZoneDensity;

        public static implicit operator BuildingVisual(CityCell cell) => new BuildingVisual
        {
            Type = cell.Type, Model = cell.Model, Level = cell.Level, Height = cell.Height, Style = cell.Style,
            LotWidth = cell.LotWidth, LotDepth = cell.LotDepth, LotTurns = cell.LotTurns,
            PlannedZoneDensity = cell.PlannedZoneDensity, ZoneConstruction = cell.ZoneConstruction,
            RailStationFacing = cell.RailStationFacing, RailStationLayout = cell.RailStationLayout,
            HasUtilityModule = cell.HasUtilityModule, HasFrontage = cell.Roadside.HasFrontage
        };
    }
}
