using System;

namespace XCity
{
    [Serializable]
    internal sealed class CitySnapshot
    {
        public int schemaVersion;
        public int money;
        public long tick;
        public long randomState;
        public int lastTaxIncome;
        public int lastNetIncome;
        public int loanBalance;
        public int ticksInDebt;
        public int peakPopulation;
        public int[] taxRates;
        public int[] serviceFunding;
        public SavedUtilityOutput[] utilityOutputs;
        public HousingState[] housing;
        public SavedHousingMigration[] housingMigration;
        public int housingReadyForDemand;
        public byte housingUtilities;
        public int mapStyle;
        public int mapSeed;
        public bool coastalProfiles;
        public bool wideBeaches;
        public CityCell[] cells;
        public int[] cellIndices;
        public SavedBuildingStyle[] buildingStyles;
        public SavedRoadsideStation[] roadsideStations;
        public SavedFarmField[] farmFields;
        public SavedFarmStock[] farmStock;
        public SavedRiceTruck[] riceTrucks;
        public int[] terrainIndices;
        public byte[] terrainTiers;
        public RoadSegment[] roadSegments, highways;
        public SavedElevatedHighway[] elevatedHighways;
        public SavedDiamondInterchange[] diamondInterchanges;
        public int[] pendingMoveIns;
        public SavedHighwayRamp[] highwayRamps;
        public bool sandbox;
        public BusRouteData[] busRoutes;
        public int nextBusRouteId;
        public MetroRouteData[] metroRoutes;
        public int nextMetroRouteId;
        public RailRouteData[] railRoutes;
        public RailShipment[] railShipments;
        public FerryRouteData[] ferryRoutes;
        public SavedHarborManifest[] harborManifests;
        public PortYardStock[] portYardStock;
        public int nextRailRouteId;
        public int[] trafficLights;
        public SavedRoadEdit[] roadEdits, signalSplits;
        public DistrictData[] districts;
        public DistrictTile[] districtTiles;
        public CityDaySample[] cityHistory;
        public HomeEducationData[] homeEducation;
        public DistrictHistoryData[] districtHistory;
        public GrowthPressure[] growthPressure;
        public LogisticsTotals[] logisticsSamples;
        public int logisticsPendingRail;
        public int[] budgetOperatingSamples;
        public long budgetCapitalSpending;
        public long budgetBorrowed;
        public long dayNetSum;
        public int dayNetTicks;
        public byte[] policies;
        public SavedCustomPark[] customParks;
        // JsonUtility may deserialize an omitted array as empty even when the save skips that field.
        private static readonly System.Reflection.FieldInfo[] SparseArrays =
            Array.FindAll(typeof(CitySnapshot).GetFields(), field =>
                field.FieldType.IsArray && field.Name is not (nameof(cells) or nameof(cellIndices)));

        internal void NormalizeOmittedArrays()
        {
            foreach (var field in SparseArrays)
                if (field.GetValue(this) is Array { Length: 0 }) field.SetValue(this, null);
        }
    }
}
