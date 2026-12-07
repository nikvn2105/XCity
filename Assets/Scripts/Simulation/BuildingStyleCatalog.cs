namespace XCity
{
    internal static class BuildingStyleCatalog
    {
        internal static bool Applies(BuildingVisual cell) => cell.Level > 0 && cell.Model == BuildingModel.Default &&
            cell.Type is CellType.Residential or CellType.Commercial or CellType.Industrial;

        internal static Density DensityFor(BuildingVisual cell) => cell.Type switch
        {
            CellType.Residential => (Density)System.Math.Clamp(cell.Level - 1, 0, 2),
            // Default commercial buildings have one simulation level and heights from 4 to 7.5.
            CellType.Commercial when cell.Height >= 6.35f => Density.High,
            CellType.Commercial when cell.Height >= 5.15f => Density.Medium,
            _ => Density.Low
        };

        internal static Density ChoiceDensity(BuildingVisual cell) => cell.Model == BuildingModel.Default
            ? DensityFor(cell) : BuildingCatalog.DensityOf(cell.Model);

        internal static byte NormalizeStyle(BuildingVisual cell, byte style) =>
            style == 0 || IndustrialLotModelIndex(cell, style) >= 0 ||
            style <= Count(cell.Type, cell.Model, ChoiceDensity(cell)) ? style : (byte)0;

        internal const int LegacyZoneLotStyleCount = 3;

        // 1–10 already occur in saves, including lots merged from styled 1×1 factories.
        private const int FirstIndustrialLotStyle = 11;

        private static int IndustrialLotStyleOffset(int size) => size switch
        {
            2 => 0,
            3 => 5,
            4 => 10,
            _ => -1
        };

        internal static int ZoneLotStyleCount(CellType type, int size) => LegacyZoneLotStyleCount +
            (type == CellType.Industrial ? UiText.IndustrialLotNames(size).Length : 0);

        // Picker choice 0 is automatic, followed by the legacy choices and the new models.
        internal static byte ZoneLotStyleId(CellType type, int size, int choice) =>
            type == CellType.Industrial && choice > LegacyZoneLotStyleCount
                ? (byte)(FirstIndustrialLotStyle + IndustrialLotStyleOffset(size) + choice - LegacyZoneLotStyleCount - 1)
                : (byte)choice;

        internal static int IndustrialLotModelIndex(BuildingVisual cell, byte style)
        {
            if (style < FirstIndustrialLotStyle || cell.Type != CellType.Industrial ||
                cell.Model != BuildingModel.Default || cell.LotWidth != cell.LotDepth) return -1;
            int offset = IndustrialLotStyleOffset(cell.LotWidth);
            int index = style - FirstIndustrialLotStyle;
            return offset >= 0 && index >= offset && index < offset + UiText.IndustrialLotNames(cell.LotWidth).Length
                ? index : -1;
        }

        internal static int ZoneLotChoice(CellType type, int size, byte style) =>
            type == CellType.Industrial && style >= FirstIndustrialLotStyle
                ? style - ZoneLotStyleId(type, size, LegacyZoneLotStyleCount + 1) + LegacyZoneLotStyleCount + 1
                : style;

        internal static int ResidentialCount(BuildingModel model) =>
            Count(CellType.Residential, model, BuildingCatalog.DensityOf(model));

        internal static bool TryGetResidentialStyle(BuildingModel model, byte choice, out byte style)
        {
            style = 0;
            if (choice == 0 || choice > ResidentialCount(model)) return false;
            style = (byte)(choice - 1);
            return true;
        }

        internal static int Count(CellType type, BuildingModel model, Density density) => Names(type, model, density).Length;

        internal static string Name(CellType type, BuildingModel model, Density density, int index) =>
            Names(type, model, density)[index];

        private static string[] Names(CellType type, BuildingModel model, Density density)
        {
            if (model != BuildingModel.Default)
                return (type, model) switch
                {
                    (CellType.Residential, BuildingModel.RowHouse) => UiText.RowHouseModels,
                    (CellType.Residential, BuildingModel.TubeHouse) => UiText.TubeHouseModels,
                    (CellType.Residential, BuildingModel.Villa) => UiText.VillaModels,
                    (CellType.Residential, BuildingModel.Apartment) => UiText.ApartmentModels,
                    (CellType.Residential, BuildingModel.VnRuralHome) => UiText.VnRuralHomeModels,
                    (CellType.Residential, BuildingModel.VnTownhouseRow) => UiText.VnTownhouseRowModels,
                    (CellType.Residential, BuildingModel.VnMiniApartment) => UiText.VnMiniApartmentModels,
                    (CellType.Residential, BuildingModel.VnSocialHousing) => UiText.VnSocialHousingModels,
                    (CellType.Residential, BuildingModel.VnVillaCompound) => UiText.VnVillaCompoundModels,
                    (CellType.Residential, BuildingModel.VnMidriseCondo) => UiText.VnMidriseCondoModels,
                    (CellType.Residential, BuildingModel.VnLuxuryCondo) => UiText.VnLuxuryCondoModels,
                    (CellType.Residential, BuildingModel.VnMegaUrban) => UiText.VnMegaUrbanModels,
                    (CellType.Commercial, BuildingModel.Market or BuildingModel.NightMarket) => UiText.MarketModels,
                    (CellType.Commercial, BuildingModel.HighStreet) => UiText.HighStreetModels,
                    (CellType.Commercial, BuildingModel.ShoppingMall) => UiText.MallModels,
                    (CellType.Commercial, BuildingModel.Office or BuildingModel.OfficeTower) => UiText.OfficeModels,
                    (CellType.Industrial, BuildingModel.Workshop) => UiText.WorkshopModels,
                    (CellType.Industrial, BuildingModel.Warehouse) => UiText.WarehouseModels,
                    (CellType.Industrial, BuildingModel.Factory) => UiText.FactoryModels,
                    _ => System.Array.Empty<string>()
                };
            return (type, density) switch
            {
                (CellType.Residential, Density.Low) => UiText.LowResidentialStyles,
                (CellType.Residential, Density.Medium) => UiText.MediumResidentialStyles,
                (CellType.Residential, Density.High) => UiText.HighResidentialStyles,
                (CellType.Commercial, Density.Low) => UiText.LowCommercialStyles,
                (CellType.Commercial, Density.Medium) => UiText.MediumCommercialStyles,
                (CellType.Commercial, Density.High) => UiText.HighCommercialStyles,
                (CellType.Industrial, _) => UiText.IndustrialStyles,
                _ => System.Array.Empty<string>()
            };
        }

        internal static int Pick(int x, int z, BuildingVisual cell, BuildingVisual west, BuildingVisual east, BuildingVisual south, BuildingVisual north)
        {
            if (!Applies(cell)) return -1;
            int count = Count(cell.Type, cell.Model, DensityFor(cell));
            byte chosen = NormalizeStyle(cell, cell.Style);
            if (chosen != 0) return chosen - 1;
            int style = Raw(x, z, cell, count);
            // A cardinal grid is bipartite. Even cells keep their hash. Odd cells can
            // rotate past at most four forbidden styles, without a traversal or cache.
            if (((x ^ z) & 1) == 0) return style;
            int blocked = Neighbor(west, x - 1, z) | Neighbor(east, x + 1, z) |
                Neighbor(south, x, z - 1) | Neighbor(north, x, z + 1);
            while ((blocked & (1 << style)) != 0) style = (style + 1) % count;
            return style;

            int Neighbor(BuildingVisual other, int nx, int nz) =>
                Applies(other) && other.Type == cell.Type && other.Level == cell.Level
                    ? 1 << (NormalizeStyle(other, other.Style) == 0 ? Raw(nx, nz, other, count) : other.Style - 1) : 0;
        }

        private static int Raw(int x, int z, BuildingVisual cell, int count)
        {
            unchecked
            {
                uint hash = (uint)x * 0x9e3779b9u ^ (uint)z * 0x85ebca6bu ^
                    ((uint)cell.Type * 71u + (uint)cell.Level) * 0xc2b2ae35u;
                hash = (hash ^ (hash >> 16)) * 0x7feb352du;
                hash = (hash ^ (hash >> 15)) * 0x846ca68bu;
                return (int)((hash ^ (hash >> 16)) % (uint)count);
            }
        }
    }
}
