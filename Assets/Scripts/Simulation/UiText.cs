namespace XCity
{
    // Every player-facing string lives here, so an English table can be added later (roadmap phase 8).
    public static partial class UiText
    {
        internal const string VehicleMotorcycle = "Xe máy";
        internal const string VehicleFireEngine = "Xe cứu hỏa";
        internal const string VehiclePolice = "Xe cảnh sát";
        internal const string VehicleHearse = "Xe tang";
        internal const string VehicleAmbulance = "Xe cấp cứu";
        internal const string VehicleContainerTruck = "Xe đầu kéo Container";
        internal const string VehicleTanker = "Xe bồn nhiên liệu";
        internal const string VehicleSchoolBus = "Xe buýt trường học";
        internal const string VehicleCityBus = "Xe buýt nội đô";
        internal const string VehicleRefuseTruck = "Xe chở rác";
        internal const string VehicleDumpTruck = "Xe tải ben";
        internal const string VehicleBoxTruck = "Xe tải thùng";
        internal const string VehicleDeliveryVan = "Xe Van giao hàng";
        internal const string VehiclePickup = "Xe bán tải";
        internal const string VehicleSuv = "Xe SUV";
        internal const string VehicleTaxi = "Taxi";
        internal const string VehiclePassengerCar = "Xe con";
        internal const string VehicleBicycle = "Xe đạp";
        internal const string VehicleIntercityCoach = "Xe khách liên tỉnh";
        internal const string VehicleConcreteMixer = "Xe trộn bê tông";
        internal const string VehicleMaintenanceTruck = "Xe bảo trì đường";
        internal const string VehicleElectricBus = "Xe buýt điện";


        internal const string CampusFunds = "Không đủ tiền";
        internal const string CampusSlots = "Khối mở rộng";
        internal static string CampusIssue(V2.CampusIssue issue) => issue switch
        {
            V2.CampusIssue.Water => "Ô nằm dưới nước", V2.CampusIssue.Slope => "Địa hình quá dốc",
            V2.CampusIssue.Road => "Ô vướng đường", V2.CampusIssue.Blocked => "Ô vướng công trình",
            V2.CampusIssue.OutsideMap => "Ô nằm ngoài bản đồ", V2.CampusIssue.Funds => CampusFunds,
            V2.CampusIssue.Rail => "Ô lấn khoảng chạy tàu",
            V2.CampusIssue.Pollution => "Khu vực ô nhiễm nặng",
            _ => "Ô không phù hợp"
        };
        internal static string CivicUpgradeName(BuildingModel model) => $"Nâng cấp thành {BuildingCatalog.Get(model).Name}";
        internal static string CivicUpgradeUnlock(int people) => $"Mở khóa ở {people:N0} dân";
        internal const string CivicUpgradeEffect = "Tăng bán kính, công suất phục vụ và đội xe";
        internal const string CivicUpgradeDone = "Đã nâng cấp công trình dịch vụ";
        internal static string InspectorServiceUsage(V2.CoverageV2 kind, int served, int capacity)
        {
            string label = kind switch
            {
                V2.CoverageV2.Education => "Học sinh",
                V2.CoverageV2.Garbage => "Rác",
                _ => "Phục vụ"
            };
            return $"{label}: {served:N0} / {capacity:N0}";
        }
        internal const string CampusPick = "Chạm vào ô mở rộng";
        internal static string CampusRemove(string name, int children) => $"{name} · Xóa kèm {children} khối mở rộng";
        internal static string CampusSummary(int count, int slots, int vehicles) =>
            $"Khối mở rộng: {count} / {slots} · Đội xe tối đa: {vehicles}";
        internal static string CampusStorage(int units) => $"Sức chứa kho: {units} đơn vị";
        internal static string CampusContainers(int built, int limit) => $"Container: {built} / {limit}";
        internal static string CampusKind(V2.BuildingExtensionKind kind) => kind switch
        {
            V2.BuildingExtensionKind.Garage => "Gara", V2.BuildingExtensionKind.BusShed => "Nhà để xe buýt",
            V2.BuildingExtensionKind.ContainerYard => "Bãi container", V2.BuildingExtensionKind.TractorGarage => "Gara đầu kéo",
            V2.BuildingExtensionKind.Silo => "Silo", V2.BuildingExtensionKind.GarbageGarage => "Gara xe rác",
            V2.BuildingExtensionKind.ProcessingHall => "Xưởng xử lý", V2.BuildingExtensionKind.PumpModule => "Mô-đun bơm",
            V2.BuildingExtensionKind.SchoolWing => SchoolWingButton, V2.BuildingExtensionKind.FarmField => FarmField,
            V2.BuildingExtensionKind.FactoryAnnex => "Xưởng sản xuất phụ",
            V2.BuildingExtensionKind.LogisticsYard => "Bãi container & kho vận phụ",
            V2.BuildingExtensionKind.EcoTreatmentWing => "Khu xử lý môi trường & pin mặt trời",
            V2.BuildingExtensionKind.ParkingTowerAnnex => "Nhà xe nổi nhiều tầng",
            V2.BuildingExtensionKind.RetailAnnex => "Khối thương mại mở rộng",
            V2.BuildingExtensionKind.ResidentialTowerAnnex => "Tháp căn hộ mở rộng",
            V2.BuildingExtensionKind.CommunityAmenityWing => "Mầm non & Phòng khám nội khu",
            V2.BuildingExtensionKind.FerryStagingLot => "Bãi chờ xe lên phà",
            V2.BuildingExtensionKind.MarinaPierWing => "Nhánh cầu phao du thuyền",
            V2.BuildingExtensionKind.PassengerPlatformWing => "Sân ga chở khách",
            V2.BuildingExtensionKind.FreightPlatformWing => "Kho ga chở hàng",
            _ => CampusSlots
        };
        internal static string CampusPlacementHint(string price, int slots) =>
            $"{price} · Chừa {slots} ô trống xung quanh để mở rộng";
        internal static string ServicePlacementForecast(string quote, int residents) =>
            $"{quote}\nDân dự kiến được phủ thêm: {residents:+#,0;-#,0;0}";
        internal static string CampusExtensionProgress(int count, int slots) =>
            $"{CampusSlots}: {count} / {slots}";
        internal const string InPlaceUpgradeTitle = "Nâng cấp tại chỗ";
        internal static string InPlaceUpgradeName(V2.BuildingUpgradeFlags flag) => flag switch
        {
            V2.BuildingUpgradeFlags.SolarRoof => "Điện mặt trời áp mái",
            V2.BuildingUpgradeFlags.ParkingOrDockBoost => "Mở rộng bãi xe / bến hàng",
            V2.BuildingUpgradeFlags.EfficiencyOrGlow => "Hiệu suất & Đèn LED đêm",
            _ => InPlaceUpgradeTitle
        };
        internal static string InPlaceUpgradeEffect(V2.BuildingUpgradeFlags flag) => flag switch
        {
            V2.BuildingUpgradeFlags.SolarRoof => "-35% điện tiêu thụ",
            V2.BuildingUpgradeFlags.ParkingOrDockBoost => "+50% chỗ đỗ xe",
            V2.BuildingUpgradeFlags.EfficiencyOrGlow => "+20% thuế và tăng hài lòng",
            _ => ""
        };
        internal const string InspectorUpgradeAdd = "+ Thêm";
        internal const string InspectorUpgradeInstalled = "Đã có";
        internal const string InspectorCampusNoSlot = "Không còn ô phù hợp";
        internal const string InspectorHelipadUpgrade = "Bãi đáp trực thăng";
        internal const string InspectorHelipadUpgradeEffect = "+1 trực thăng cứu hộ";
        internal const string InspectorRoofVehicleUpgrade = "Mở rộng chỗ đỗ xe";
        internal const string InspectorRoofVehicleUpgradeEffect = "+1 xe phục vụ";
        internal const string InspectorRoofServiceCapacityEffect = "+1 xe phục vụ · +50% công suất phục vụ";
        internal const string InspectorRailUpgrade = "Ga lớn";
        internal const string InspectorRailUpgradeEffect = "Ke ga 260 m · Không cần mua đủ ô";
        internal const string InspectorHomeUpgrade = "Nâng cấp nhà";
        internal static string InspectorHomeUpgradeEffect(byte level, int residents) =>
            level > 0 ? $"Cấp {level} · +{residents:N0} chỗ ở" : "Đã đạt cấp tối đa";
        internal static string InspectorCampusInstalledCount(string effect, int count) =>
            string.IsNullOrEmpty(effect) ? $"Đã có {count}" : $"{effect} · Đã có {count}";
        internal static string InspectorUpgradeDetail(string effect, int cost, string note)
        {
            string summary = cost <= 0 ? effect : string.IsNullOrEmpty(effect) ? $"${cost:N0}" : $"{effect} · ${cost:N0}";
            return string.IsNullOrEmpty(note) ? summary : string.IsNullOrEmpty(summary) ? note : $"{summary} · {note}";
        }
        internal static string InPlaceUpgradeSummary(V2.BuildingUpgradeFlags flags)
        {
            if (flags == V2.BuildingUpgradeFlags.None) return "";
            string text = "Nâng cấp: ";
            bool first = true;
            if ((flags & V2.BuildingUpgradeFlags.SolarRoof) != 0)
            {
                text += "Pin mặt trời";
                first = false;
            }
            if ((flags & V2.BuildingUpgradeFlags.ParkingOrDockBoost) != 0)
            {
                text += (first ? "" : " · ") + "Mái che bãi xe";
                first = false;
            }
            if ((flags & V2.BuildingUpgradeFlags.EfficiencyOrGlow) != 0)
                text += (first ? "" : " · ") + "LED & Mái xanh";
            return text;
        }
        internal static string CampusUpgradeEffect(V2.BuildingExtensionKind kind, BuildingModel parent, int vehicles)
        {
            string effect = vehicles > 0 ? $" · +{vehicles} xe" : "";
            int bonus = V2.CampusCatalog.CapacityBonusPercent(kind);
            if (kind is V2.BuildingExtensionKind.FactoryAnnex or V2.BuildingExtensionKind.LogisticsYard)
                effect += $" · +{bonus}% việc làm & thuế";
            else if (kind == V2.BuildingExtensionKind.EcoTreatmentWing)
                effect += $" · -{bonus}% ô nhiễm";
            else if (kind == V2.BuildingExtensionKind.ParkingTowerAnnex)
                effect += $" · +{bonus}% thuế & +8 chỗ đỗ xe";
            else if (kind == V2.BuildingExtensionKind.RetailAnnex)
                effect += $" · +{bonus}% thuế & +giá đất";
            else if (kind == V2.BuildingExtensionKind.ResidentialTowerAnnex)
                effect += $" · +{bonus}% cư dân";
            else if (kind == V2.BuildingExtensionKind.CommunityAmenityWing)
                effect += " · +Giáo dục & Y tế nội khu";
            else if (kind is V2.BuildingExtensionKind.FerryStagingLot or V2.BuildingExtensionKind.MarinaPierWing)
                effect += " · +Giá đất & hài lòng ven biển";
            else if (kind == V2.BuildingExtensionKind.PassengerPlatformWing)
                effect += $" · +{bonus}% sức chứa khách & tuyến";
            else if (kind == V2.BuildingExtensionKind.FreightPlatformWing)
                effect += $" · +{bonus}% bốc xếp hàng & +{V2.CampusCatalog.ContainersPerYard} container";
            else if (bonus != 0)
                effect += $" · +{bonus}% công suất";
            if (kind == V2.BuildingExtensionKind.ContainerYard) effect += $" · +{V2.CampusCatalog.ContainersPerYard} container";
            if (kind == V2.BuildingExtensionKind.SchoolWing) effect += $" · +{BuildingRules.SchoolWing(parent).Seats} chỗ học";
            if (kind == V2.BuildingExtensionKind.PumpModule) effect += $" · +{UtilityCatalog.ModuleBonus(parent)} m³/h";
            return effect.Length == 0 ? effect : effect.Substring(3);
        }


        internal static string OverviewUtilityImport(string totals, string amount, bool sewage) =>
            sewage ? $"{totals} · Xử lý bên ngoài: {amount}" : $"{totals} · Nhập khẩu: {amount}";

        public const string BuildingStyleAuto = "Tự động";
        public const string BuildingStylePicker = "Mô hình";
        internal const string GrowableZone = "Khu tự phát triển";
        internal const string DeepZoning = "Tô khu theo chiều sâu";
        internal const string DeepZoneHint = "Kéo chọn vùng cạnh đường";
        internal const string ResidentialBrush = "Tô khu nhà ở";
        internal const string ResidentialBrushDensity = "Mật độ";
        internal const string ZoneBrushDepth = "Độ sâu";
        internal static string ZoneBrushDepthOption(int depth) => $"{depth} hàng";
        internal const string ZoneFillSide = "Cả đoạn";
        internal const string ZoneBrushControls = "Tô phân khu";
        internal const string ZoneInteriorRow = "Lô phía trong thuộc dải xây dựng. Nhà mới bắt đầu từ hàng giáp đường.";
        internal const string FarmField = "Thửa ruộng";
        internal static string DemolitionTarget(string label, V2.EntityId id) => $"{label} · #{id}";
        internal const string DemolitionChooseTarget = "Chọn đối tượng phá bỏ";
        internal static string DistrictArea(float area) => $"Quận · {area:N0} m²";
        internal const string TransitRoutesAtStop = "Tuyến qua điểm dừng";
        internal static string TransitRouteRemovalInfo(int count) =>
            $"{count:N0} điểm dừng. Khi xóa tuyến, phương tiện sẽ rời tuyến và điểm dừng được giữ lại.";
        internal const string InvalidDemolition = "Chưa thể phá đối tượng này. Kiểm tra phần mở rộng hoặc những đối tượng đang phụ thuộc.";
        internal static string DemolitionReview(string name, int refund) => refund > 0
            ? $"Vùng thao tác · {name} · Hoàn ${refund:N0}" : $"Vùng thao tác · {name}";
        internal const string InspectorDemolish = "Phá bỏ…";
        internal static string InspectorDemolitionConfirmation(string name, int refund, int children)
        {
            string action = children == 0 ? $"Phá bỏ {name}?" : $"Phá bỏ {name} và {children:N0} khối mở rộng?";
            return refund > 0 ? $"{action}\nHoàn lại 50% giá xây dựng (+${refund:N0})." : action;
        }
        internal const string BulldozeHintV2 = "Chạm để phá bỏ, hoặc kéo dọc đường để bôi chọn đoạn xóa";
        internal static string DemolitionRoadSegmentReview(string roadKind, float lengthMeters) =>
            $"{roadKind} · {FormatDistance(lengthMeters)}";
        internal const string ZoneConfirm = "Xác nhận";
        internal const string ZoneAddMore = "Tô thêm";
        internal const string ZoneSelectionChanged = "Vùng tô đã thay đổi. Kiểm tra lại trước khi xác nhận.";
        internal const string ZoneFirstUtilities = "Hãy xây nhà máy điện, trạm bơm nước sạch và trạm xử lý nước thải. Nối cả ba vào mạng đường của khu.";
        internal const string HudSewageWarning = "Thiếu thoát nước";
        internal const string SewageOverlay = "Thoát nước thải";
        internal static string ZoneReview(int count) => $"Vùng thao tác · {count:N0} lô · Miễn phí";
        internal const string PollutionNearHomes = "Quá gần khu dân cư hoặc trường học/bệnh viện";
        internal const string PollutionNearWater = "Quá gần trạm bơm nước sạch";
        internal const string PollutionSensitiveSite = "Khu vực đang bị ô nhiễm nặng, không thể đặt công trình nhạy cảm";
        internal const string PollutionResidentialZone = "Khu vực ô nhiễm nặng — không thể quy hoạch nhà ở";
        internal const string PollutionHousingUpgrade = "Không thể nâng cấp nhà ở do ô nhiễm không khí";
        internal static string PollutionClearance(string warning, string building, float meters) =>
            $"{warning} · {building} · Cách ly tối thiểu {System.Math.Ceiling(meters):0} m";
        internal static string PollutionNearestSource(string building, float meters) =>
            $"Ô nhiễm gần nhất: {building} (cách {meters:0} m)";

        internal static string ZoneGrowth(V2.ZoneGrowthReason reason, V2.ZoneCategory category) => reason switch
        {
            V2.ZoneGrowthReason.NoPower => "Cần điện",
            V2.ZoneGrowthReason.NoWater => "Cần nước sạch",
            V2.ZoneGrowthReason.NoSewage => "Cần thoát nước thải",
            V2.ZoneGrowthReason.NoDemand when category == V2.ZoneCategory.Residential => "Chưa có nhu cầu nhà ở",
            V2.ZoneGrowthReason.NoDemand when category == V2.ZoneCategory.Commercial => "Chưa có nhu cầu thương mại",
            V2.ZoneGrowthReason.NoDemand => "Chưa có nhu cầu công nghiệp",
            V2.ZoneGrowthReason.Pollution => PollutionResidentialZone,
            V2.ZoneGrowthReason.NoMoney => "Không đủ tiền",
            _ => "Chờ phát triển · xét mỗi khoảng 1 phút ở tốc độ 1×"
        };
        internal static readonly string[] ZoneLotDensities = { "Thấp", "Trung bình", "Cao" };
        internal static string ZoneLotSize(int size) => MapDimensions(size, size);
        private static readonly string[] VillageLotStyles = { "Biệt thự có hồ", "Dãy nhà sân chung", "Nhà vườn mái bằng" };
        private static readonly string[] ApartmentLotStyles = { "Cụm hai tháp", "Chung cư sân trong", "Chung cư sân mái" };
        private static readonly string[] CommercialLotStyles = { "Khối có bãi xe mái", "Trung tâm quảng trường", "Cụm tháp thương mại" };
        private static readonly string[] IndustrialLotStyles = { "Kho và sân xe tải", "Xưởng dãy mái dốc", "Nhà máy khu bồn chứa" };
        private static readonly string[] SmallIndustrialLotStyles =
            { "Xưởng cơ khí", "Xưởng mộc", "Xưởng in", "Xưởng sửa máy", "Xưởng đóng gói" };
        private static readonly string[] MediumIndustrialLotStyles =
            { "Kho lạnh", "Kho phân phối", "Nhà máy lắp ráp", "Nhà máy thực phẩm", "Xưởng vật liệu" };
        private static readonly string[] LargeIndustrialLotStyles =
            { "Trung tâm logistics", "Tổ hợp luyện kim", "Nhà máy bồn chứa" };
        internal static string[] IndustrialLotNames(int size) => size switch
        {
            2 => SmallIndustrialLotStyles,
            3 => MediumIndustrialLotStyles,
            4 => LargeIndustrialLotStyles,
            _ => System.Array.Empty<string>()
        };

        internal static string ZoneLotStyle(CellType type, Density density, int size, int index) =>
            type == CellType.Industrial && index >= IndustrialLotStyles.Length
                ? IndustrialLotNames(size)[index - IndustrialLotStyles.Length]
                : (type switch
        {
            CellType.Residential when density == XCity.Density.Low => VillageLotStyles,
            CellType.Residential => ApartmentLotStyles,
            CellType.Commercial => CommercialLotStyles,
            _ => IndustrialLotStyles
        })[index];

        internal static readonly string[] RowHouseModels = { "Mái đầu hồi", "Mái thái", "Sân thượng giật cấp" };
        internal static readonly string[] TubeHouseModels = { "Nhà hiên mái ngói · Gabled porch", "Mái hông ban công so le · Hip roof", "Mái bằng lam đứng · Flat roof", "Nhà có cửa hàng tầng trệt · Ground-floor shop" };
        internal const string TubeHouse = "Nhà ống";
        internal const string ZoneAutomaticResidential = "Nhà ở tự động · Auto housing";
        internal const string ZoneAutomaticResidentialHint =
            "Chọn nhà theo lô và nhu cầu. Dùng tô cả bên đường cho lô sâu · Selects homes by lot and demand. Paint the entire road side for deep lots.";
        internal const string VnMechanicalPlant = "Nhà máy Cơ khí & Thép nhẹ";
        internal const string VnGarmentFactory = "Nhà máy May mặc & Dệt";
        internal const string VnLogisticsCenter = "Trung tâm Kho vận Logistics";
        internal const string VnFoodFactory = "Nhà máy Thực phẩm & Đồ uống";
        internal const string VnElectronicsPlant = "Nhà máy Điện tử Công nghệ cao";
        internal const string VnIndustrialComplex = "Tổ hợp Đại nhà máy KCN";
        internal static string IndustrialJobs(int jobs) => $"{jobs:N0} việc làm";
        internal const string VnWholesaleMarket = "Chợ trung tâm / Chợ đầu mối";
        internal const string VnSupermarket = "Siêu thị & Điện máy";
        internal const string VnShophouseRow = "Khu Shophouse thương mại";
        internal const string VnShoppingPlaza = "Trung tâm Thương mại (Vincom/Lotte)";
        internal const string VnMegaMall = "Đại siêu thị (Aeon Mall / GO!)";
        internal const string VnGradeATower = "Tháp Văn phòng hạng A / Tổ hợp KS";
        internal static string CommercialJobs(int jobs) => $"{jobs:N0} việc làm";
        internal const string ZoneTubeHouse = "Nhà ống / Nhà phố";
        internal const string ZoneRuralHome = "Nhà nông thôn / Nhà vườn";
        internal const string ZoneTubeHouseHint = "Mặt tiền 4m × sâu 16–20m, cao 3–5 tầng lệch tầng.";
        internal const string ZoneRuralHomeHint = "Nhà vườn nông thôn 16–24m × 16–20m, 4 kiểu mái Việt.";
        internal const string ZoneUrbanApartment = "Chung cư / Đô thị";
        internal const string ZoneUrbanApartmentHint = "Tô khu đô thị mật độ cao, tự động mọc chung cư & tháp nhà ở.";
        internal const string ZoneCommercialStreet = "Chợ & Phố cửa hàng";
        internal const string ZoneCommercialStreetHint = "Tô khu thương mại thấp tầng, tự động mọc chợ & phố cửa hàng.";
        internal const string ZoneCommercialPlaza = "Siêu thị & TTTM";
        internal const string ZoneCommercialPlazaHint = "Tô khu thương mại tầm trung, tự động mọc siêu thị & trung tâm mua sắm.";
        internal const string ZoneCommercialTower = "Văn phòng & Cao ốc";
        internal const string ZoneCommercialTowerHint = "Tô khu thương mại mật độ cao, tự động mọc cao ốc & văn phòng.";
        internal const string ZoneIndustrialLight = "Xưởng nhỏ đầu game";
        internal const string ZoneIndustrialMedium = "Công nghiệp vừa";
        internal const string ZoneIndustrialMediumHint = "Tô dải đất sâu ven đường cho nhà máy cơ khí, may mặc và trung tâm kho vận.";
        internal const string ZoneIndustrialLightHint = "Tô đất ven đường để phát triển xưởng cơ khí, thực phẩm và dệt may trên lô rộng 8–16 m.";
        internal const string ZoneIndustrialHeavy = "Nhà máy & KCN";
        internal const string ZoneIndustrialHeavyHint = "Tô khu công nghiệp quy mô lớn, tự động mọc nhà máy & tổ hợp KCN.";
        public const string AutoZoneMode = "Tự động";
        public const string ManualPlopMode = "Thủ công";
        public const string PickerBack = "Quay lại";
        internal static string PickerBreadcrumb(string parent, string child) => $"{parent} › {child}";
        internal static string ManualGroupCount(int count) => $"{count} mẫu · Chạm để mở";
        internal static string ManualSubgroupCount(int count) => $"{count} nhóm · Chạm để mở";
        internal const string ManualResidentialHint = "Chọn loại nhà ở để đặt thủ công từng công trình cụ thể.";
        internal const string ManualCommercialHint = "Chọn loại thương mại để đặt thủ công từng công trình cụ thể.";
        internal const string ManualIndustrialHint = "Chọn loại công nghiệp & nông nghiệp để đặt thủ công từng công trình.";
        internal const string ManualResTownhouse = "Nhà ống & Nhà phố";
        internal const string ManualResVilla = "Nhà vườn & Biệt thự";
        internal const string ManualResApartment = "Chung cư & Đại đô thị";
        internal const string ManualComMarket = "Chợ & Cửa hàng";
        internal const string ManualComMall = "Siêu thị & TTTM";
        internal const string ManualComOffice = "Văn phòng & Cao ốc";
        internal const string ManualIndWorkshop = "Xưởng & Kho nhỏ";
        internal const string ManualIndFactory = "Nhà máy sản xuất";
        internal const string ManualIndComplex = "Tổ hợp KCN lớn";
        internal const string ManualIndAgri = "Nông nghiệp";
        internal const string VnRuralHome = "Nhà vườn nông thôn";
        internal const string VnTownhouseRow = "Dãy Nhà phố liền kề";
        internal const string VnMiniApartment = "Chung cư mini / Nhà trọ KCN";
        internal const string VnSocialHousing = "Khu Nhà ở xã hội";
        internal const string VnVillaCompound = "Khu Biệt thự sân vườn";
        internal const string VnMidriseCondo = "Chung cư thương mại";
        internal const string VnLuxuryCondo = "Tổ hợp Chung cư cao cấp";
        internal const string VnMegaUrban = "Khu đô thị quy hoạch";
        internal const string VnMegaUrbanEnglish = "Planned Urban Area";
        internal static readonly string[] VnRuralHomeModels = { "3 gian mái ngói đỏ", "Mái ngói thoải 1 tầng", "Mái Thái 2 tầng", "Nhà vườn Nam Bộ" };
        internal static readonly string[] VnTownhouseRowModels = { "Dãy mái ngói lệch nhịp · Gabled row", "Dãy mái hông · Hipped row", "Dãy ban công âm · Recessed row" };
        internal static readonly string[] VnMiniApartmentModels = { "Hành lang mở · Open gallery", "Ban công so le · Alternating balconies", "Lam đứng sân thượng · Screened terrace" };
        internal static readonly string[] VnSocialHousingModels = { "NOXH khối chữ U", "NOXH 3 khối song song", "NOXH sân thể thao trung tâm" };
        internal static readonly string[] VnVillaCompoundModels = { "Biệt thự mái Nhật", "Biệt thự tân cổ điển", "Biệt thự vườn nhiệt đới" };
        internal static readonly string[] VnMidriseCondoModels = { "Tháp đôi kem - kính xanh", "Tháp đôi xám ghi hiện đại", "Tháp đôi cát ấm lam nắng" };
        internal static readonly string[] VnLuxuryCondoModels = { "Chữ U hồ bơi trung tâm", "Chữ L vườn treo xanh", "Tháp kính champagne cao cấp" };
        internal static readonly string[] VnMegaUrbanModels = { "Công viên hồ trung tâm", "Đại đô thị ven hồ xanh", "Quần thể tháp ánh kim" };
        internal static string BuildingMetreDimensions(int widthM, int depthM) => $"{widthM}m × {depthM}m";
        internal static string ResidentialCapacity(int residents) => $"{residents:N0} cư dân";
        internal const string VnMegaUrbanParkBonus = "Công viên & hồ điều hòa nội khu (+hạnh phúc, +giá đất)";
        internal static readonly string[] VillaModels = { "Mái đầu hồi", "Mái thái", "Mái bằng" };
        internal static readonly string[] ApartmentModels = { "Tháp giữa", "Ban công so le", "Ban công rộng" };
        internal static readonly string[] MarketModels = { "Mái đầu hồi", "Mái thái", "Hai gian mái" };
        internal static readonly string[] HighStreetModels = { "Hai tầng liền dãy", "Dãy mái dốc", "Tầng trên lùi" };
        internal static readonly string[] MallModels = { "Mặt kính", "Khối cánh bên", "Khối tầng mái" };
        internal static readonly string[] OfficeModels = { "Khối vuông", "Tháp giật cấp", "Mái thu nhỏ" };
        internal static readonly string[] WorkshopModels = { "Mái đầu hồi", "Cửa trời", "Xưởng cao" };
        internal static readonly string[] WarehouseModels = { "Kho bến hàng", "Kho mái vòm", "Kho có cửa trời" };
        internal static readonly string[] FactoryModels = { "Xưởng lắp ráp", "Xưởng mái dốc", "Nhà máy tháp cao" };

        private static readonly string[] MechanicalWorkshops = { "Xưởng cơ khí", "Gara sửa chữa xe", "Xưởng mộc & vật liệu" };
        private static readonly string[] FoodWorkshops = { "Cơ sở xay xát", "Xưởng nước đá & đóng gói", "Cơ sở rang xay cà phê" };
        private static readonly string[] LightWorkshops = { "Xưởng may gia công", "Xưởng bao bì & in ấn", "Kho trung chuyển" };

        internal static string SmallIndustrialWorkshopName(BuildingModel model, byte style) => model switch
        {
            BuildingModel.Workshop => MechanicalWorkshops[style % 3],
            BuildingModel.Factory => FoodWorkshops[style % 3],
            _ => LightWorkshops[style % 3]
        };

        internal static readonly string[] LowResidentialStyles =
            { "Nhà mái thái", "Nhà sân thượng", "Nhà ống ba tầng", "Biệt thự có gara", "Nhà ban công góc", "Nhà có hiên" };
        internal static readonly string[] MediumResidentialStyles =
            { "Dãy nhà liền kề", "Chung cư có thang ngoài", "Chung cư sân trong", "Chung cư ban công bên", "Chung cư khối đế" };
        internal static readonly string[] HighResidentialStyles =
            { "Tháp vuông", "Tháp chữ L", "Tháp bậc thang", "Tháp đôi", "Tháp mái chóp" };
        internal static readonly string[] LowCommercialStyles =
            { "Cửa hàng mái hiên", "Cà phê sân ngoài", "Cửa hàng tiện lợi", "Nhà phố biển lớn", "Dãy cửa hàng mái chung" };
        internal static readonly string[] MediumCommercialStyles =
            { "Văn phòng kính", "Khối đế thương mại", "Khách sạn hai cánh", "Văn phòng cầu nối", "Văn phòng bậc thang" };
        internal static readonly string[] HighCommercialStyles =
            { "Tháp văn phòng kính", "Tháp trên khối đế", "Tháp khách sạn", "Tháp có cầu nối", "Tháp thương mại bậc thang" };
        internal static readonly string[] IndustrialStyles =
        {
            "Trung tâm logistics", "Nhà máy mái dốc", "Xưởng bồn hóa chất", "Xưởng silo",
            "Xưởng đúc", "Xưởng công nghệ sạch", "Xưởng gỗ", "Kho lạnh", "Bãi container", "Nhà máy in"
        };
        internal const string CameraSlowMotion = "SloMo";
        internal const string CameraSlowMotionOn = "SloMo · Bật";
        internal const string CameraLookSensitivity = "Xoay camera";
        internal const string CameraPanSensitivity = "Kéo bản đồ";
        internal const string CameraHeightSensitivity = "Độ cao camera";
        public const string AudioMaster = "Tổng";
        public const string AudioTraffic = "Giao thông";
        public const string AudioWorks = "Công trình";
        public const string AudioAlerts = "Cảnh báo";
        public const string AudioInterface = "Giao diện";
        public const string AudioAmbience = "Môi trường";
        public const string AudioMusic = "Nhạc";
        public const string AudioNextTrack = "Đổi nhạc";
        public const string AudioNextTrackEn = "Next Track";
        public const string AudioNextStation = "Đổi kênh";
        public const string AudioMoodMorning = "Sáng";
        public const string AudioMoodMorningEn = "Morning";
        public const string AudioMoodDay = "Ban ngày";
        public const string AudioMoodDayEn = "Day";
        public const string AudioMoodNight = "Ban đêm";
        public const string AudioMoodNightEn = "Night";
        public const string AudioMoodRain = "Trời mưa";
        public const string AudioMoodRainEn = "Rain";
        public const string AudioMoodEvening = "Chiều tối";
        public const string AudioMoodEveningEn = "Evening";
        public const string AudioMoodMenu = "Menu chính";
        public const string AudioMoodMenuEn = "Main Menu";
        public const string AudioMoodStinger = "Nhạc mốc";
        public const string AudioMoodStingerEn = "Stinger";
        public static string AudioMusicMood(MusicMood mood) => mood switch
        {
            MusicMood.Morning => AudioMoodMorning,
            MusicMood.Night => AudioMoodNight,
            MusicMood.Rain => AudioMoodRain,
            MusicMood.Evening => AudioMoodEvening,
            MusicMood.Menu => AudioMoodMenu,
            MusicMood.Stinger => AudioMoodStinger,
            _ => AudioMoodDay
        };
        public static string AudioNowPlaying(MusicMood mood, int trackIndex, int poolCount) =>
            poolCount > 0 && trackIndex > 0
                ? $"{AudioMusic} · {AudioMusicMood(mood)} ({System.Math.Min(trackIndex, poolCount)}/{poolCount})"
                : $"{AudioMusic} · {AudioMusicMood(mood)}";
        internal const string SchoolWingButton = "Mở rộng trường";
        internal static string SchoolDimensions(BuildingFootprint size) => $"Lô {MapDimensions(size.Width, size.Depth)}";
        internal const string NeighborhoodPolicePost = "Chốt công an khu phố";
        internal const string DistrictPoliceStation = "Đồn công an quận";
        internal const string ProvincialPolice = "Trụ sở công an tỉnh";
        internal const string NeighborhoodClinic = "Phòng khám khu phố";
        internal const string DistrictHospital = "Bệnh viện đa khoa quận";
        internal const string ProvincialHospital = "Bệnh viện đa khoa tỉnh";
        internal const string NeighborhoodFireStation = "Trạm cứu hỏa khu phố";
        internal const string DistrictFireStation = "Trạm cứu hỏa quận";
        internal const string ProvincialFireStation = "Trụ sở cảnh sát PCCC tỉnh";
        internal const string HeliMedical = "Trực thăng cấp cứu";
        internal const string HeliPolice = "Trực thăng cảnh sát";
        internal const string HeliFireRescue = "Trực thăng cứu hỏa";

        internal const string ContainerShip = "Tàu container";
        internal const string SuperContainerShip = "Tàu siêu container";
        internal const string FerryVessel = "Phà chở khách";
        internal const string HarborTug = "Tàu kéo cảng";
        internal const string CoastGuardVessel = "Tàu tuần duyên";
        internal const string MarinaYacht = "Du thuyền";
        internal const string MarineTransport = "Đường thủy";
        internal const string FerryFares = "Vé phà";
        internal const string FerryOperations = "Vận hành phà";
        internal const string CargoPort = "Cảng hàng hóa";
        internal const string FerryNeedsWaterConnection = "Cần luồng nước thông suốt giữa các bến phà.";
        internal const string FerryTerminal = "Bến phà";
        internal const string Marina = "Bến du thuyền";
        internal const string FerryRoute = "Tuyến phà";
        internal const string FerryHint = "Chạm hai bến phà khác nhau để tạo tuyến";

        internal static string WeatherName(WeatherKind kind) => kind switch
        {
            WeatherKind.Cloudy => "Nhiều mây",
            WeatherKind.Rain => "Mưa",
            WeatherKind.MorningMist => "Sương sớm",
            _ => "Nắng"
        };


        public const string Statistics = "Thống kê";
        public const string StatsMissing = "—";
        internal const string StatsHousing = "Nhà ở";
        internal const string StatsHousingBack = "← Dân cư";
        internal const string HousingYesterday = "Ngày trước";
        internal const string HousingToday = "Hôm nay";
        internal const string HousingNoHistory = "Chưa có dữ liệu chuyển cư của ngày trước";
        internal const string HousingFocusHint = "Chạm vào lý do để xem lô nhà trên bản đồ";

        internal static string HousingOccupancy(int residents, int capacity) =>
            $"{residents:N0}/{capacity:N0} người · {capacity - residents:N0} chỗ trống";

        internal static string HousingReady(int ready) => $"{ready:N0} chỗ có thể ở ngay";

        internal static string HousingMigrationLine(string period, MigrationCounts counts) =>
            $"{period}    Đến {counts.arrived:N0}    Đi {counts.Departed:N0}    Tăng ròng {counts.arrived - counts.Departed - counts.displaced:+#,0;-#,0;0}";

        internal static string HousingDepartureBreakdown(MigrationCounts m) =>
            $"Thiếu đường: {m.road:N0} · Điện: {m.power:N0} · Nước sạch: {m.water:N0} · Thoát nước: {m.sewage:N0} · Hài lòng thấp: {m.happiness:N0} · Nhu cầu thấp: {m.lowDemand:N0}";

        internal const string ResidentialUpgradeAction = "Nâng cấp nhà · Upgrade home";

        internal static string ResidentialUpgradeQuote(byte level, int cost, int residents, V2.ResidentialUpgradeIssue issue)
        {
            string blocked = ResidentialUpgradeReason(issue);
            if (level == 0) return blocked;
            string quote = $"Cấp / Level {level} · {Price(cost, false)} · +{residents} chỗ ở / places";
            return blocked.Length == 0 ? quote : quote + "\n" + blocked;
        }

        internal static string ResidentialUpgradeReason(V2.ResidentialUpgradeIssue issue) => issue switch
        {
            V2.ResidentialUpgradeIssue.None => "",
            V2.ResidentialUpgradeIssue.Road => "Thiếu kết nối đường",
            V2.ResidentialUpgradeIssue.Utilities => "Thiếu công suất điện, nước sạch hoặc thoát nước",
            V2.ResidentialUpgradeIssue.District => "Quận giới hạn chiều cao",
            V2.ResidentialUpgradeIssue.Occupancy => "Tỷ lệ lấp đầy chưa đủ",
            V2.ResidentialUpgradeIssue.Pollution => PollutionHousingUpgrade,
            V2.ResidentialUpgradeIssue.Happiness => "Mức hài lòng chưa đủ",
            V2.ResidentialUpgradeIssue.Demand => "Nhu cầu chưa đủ",
            V2.ResidentialUpgradeIssue.Funds => CampusFunds,
            V2.ResidentialUpgradeIssue.MaxLevel => "Đã đạt cấp tối đa",
            _ => "Nhà chưa đủ điều kiện"
        };

        internal static string HousingReason(HousingIssue issue) => issue switch
        {
            HousingIssue.Road => "Thiếu đường tiếp cận",
            HousingIssue.Power => "Thiếu điện",
            HousingIssue.Water => "Thiếu nước sạch",
            HousingIssue.Sewage => "Thiếu thoát nước",
            HousingIssue.Jobs => "Thiếu việc làm trên mạng đường",
            HousingIssue.Happiness => "Mức hài lòng thấp",
            HousingIssue.Demand => "Nhu cầu nhà ở thấp",
            _ => ""
        };

        internal static string HousingReasonCounts(HousingIssue issue, int blocked, int departed) =>
            $"{HousingReason(issue)}   ·   {blocked:N0} chỗ khó lấp    /    {departed:N0} người đã đi";
        internal const string StatsOverview = "Tổng quan";
        internal const string StatsWeekTrend = "So với 7 ngày trước";
        internal const string StatsBack = "Về Tổng quan";
        internal const string StatsOpenBudget = "Mở Ngân sách";
        internal const string StatsHappinessMap = "Bản đồ hài lòng";
        internal const string StatsTrafficMap = "Bản đồ giao thông";
        internal const string StatsServiceMap = "Xem dịch vụ yếu nhất";
        internal const string StatsMilestoneRoadmap = "Xem lộ trình cấp đô thị";
        internal const string StatsEducationTitle = "Học vấn";
        internal const string StatsCash = "Tiền mặt";
        internal const string StatsTrafficFlow = "Độ thông thoáng";
        internal const string StatsIncomePerTick = "Thu mỗi lượt";
        internal const string StatsSpendingPerTick = "Chi mỗi lượt";
        internal const string StatsNetPerTick = "Ròng mỗi lượt";
        internal const string StatsHappinessCause = "Yếu tố ảnh hưởng nhiều cư dân nhất";
        internal const string StatsAffectedResidents = "Số cư dân chịu ảnh hưởng";
        internal const string StatsJammedRoads = "Đường kẹt";
        internal const string StatsTransitYesterday = "Lượt khách công cộng hôm qua";
        internal const string StatsNoResidents = "Chưa có cư dân";
        internal static readonly string[] StatsViewTitles =
        {
            StatsOverview, "Dân cư", "Tài chính", Happiness, Traffic, "Dịch vụ", MilestoneTitle, District
        };
        internal static readonly string[] StatsServiceNames = { "Rác", Power, WaterSupply, "Y tế" };
        internal static readonly string[] StatsServiceCoverageNames =
        {
            "Rác được thu gom", "Nhu cầu điện được đáp ứng", "Nhu cầu nước được đáp ứng", "Cư dân được phủ y tế"
        };
        internal static readonly string[] StatsHappinessPenalties =
        {
            "Thiếu trường học", "Thiếu y tế", "Thuế nhà ở cao", "Thiếu điện, nước hoặc thoát nước",
            "Giá trị đất thấp", "Ô nhiễm", "Chậm chăm sóc tử vong", "Thất nghiệp", "Kẹt xe",
            "Thiếu kinh phí dịch vụ", "Thiên tai", "Bệnh tật", "Tội phạm"
        };

        internal static string StatsHappinessReason(int penalty, int population) =>
            population <= 0 ? StatsNoResidents :
            penalty < 0 ? "Không có yếu tố làm giảm điểm" : StatsHappinessPenalties[penalty];

        internal static string StatsRoadsJammed(int jammed, int roads) => $"{jammed:N0} / {roads:N0}";
        internal static string StatsServicePercent(int percent) => percent < 0 ? StatsMissing : StatsPercent(percent);

        internal static string StatsTileTooltip(string reason, StatisticsStatus status, bool hasTrend, StatisticsView view)
        {
            string state = status switch
            {
                StatisticsStatus.Good => "Ổn",
                StatisticsStatus.Warning => "Cần chú ý",
                StatisticsStatus.Danger => "Cần xử lý",
                _ => "Chưa đánh giá"
            };
            string trend = hasTrend ? view == StatisticsView.Milestone ? "Tiến độ lên cấp so với 7 ngày trước" : StatsWeekTrend :
                "Chưa đủ dữ liệu để so sánh 7 ngày";
            return $"{reason} · {state} · {trend}";
        }

        internal static string StatsSignedMoney(int net) => $"{(net < 0 ? "-" : net > 0 ? "+" : "")}${System.Math.Abs((long)net):N0}";
        internal static string StatsHistoryTitle(string metric) => $"{metric} theo ngày";
        internal static string StatsHistoryRange(long first, long last, int min, int max, int metric) =>
            first == last ? $"{StatsDay(first)} · {TrendMetricValue(min, metric)}" :
            $"{StatsDay(first)}–{last:N0} · Thấp nhất {TrendMetricValue(min, metric)} · Cao nhất {TrendMetricValue(max, metric)}";
        public const string StatsNoDistricts = "Chưa có quận";
        public const string StatsNoHistory = "Có dữ liệu sau khi kết thúc ngày đầu tiên";
        internal static readonly string[] StatsMetrics = { "Dân số", "Tiền", "Hài lòng", "Kẹt xe", "Thu gom rác", "Khách công cộng",
            "% Trẻ em", "% Người già", "% Đại học" };
        internal static readonly string[] StatsColumns = { "Quận", "Dân số", "Hài lòng", "Ròng", "Đường kẹt" };
        internal static string StatsTrend(int direction) => direction > 0 ? "↑" : direction < 0 ? "↓" : "→";
        internal static string StatsDay(long day) => $"Ngày {day:N0}";
        internal static string StatsPercent(float value) => $"{value:0.#}%";
        internal static string StatsAxisValue(float value, int metric) => metric switch
        { 1 => $"${value:N0}", 2 or 3 or 4 or 6 or 7 or 8 => StatsPercent(value), _ => value.ToString("N0") };
        internal static string StatsPoint(CityDaySample sample, int metric)
        {
            if (!sample.HasMetric(metric))
                return $"{StatsDay(sample.day)} · {StatsMetrics[metric]} · {StatsMissing}";
            string value = metric switch
            {
                0 => sample.population.ToString("N0"), 1 => $"${sample.money:N0}",
                2 => StatsPercent(sample.happiness), 3 => $"{StatsPercent(sample.averageCongestion)} tắc trung bình · {sample.roadTrips:N0} chuyến ước tính",
                4 => $"{sample.garbageCollected:N0}/{sample.garbageProduced:N0}",
                5 => $"Xe buýt {sample.busRiders:N0} · Metro {sample.metroRiders:N0} · Tàu {sample.railRiders:N0} · Phà {sample.ferryRiders:N0}",
                6 => StatsPercent(sample.childrenPercent),
                7 => StatsPercent(sample.seniorsPercent),
                _ => StatsPercent(sample.universityPercent)
            };
            return $"{StatsDay(sample.day)} · {StatsMetrics[metric]} · {value}";
        }

        internal const string ResidentialGrowthMap = "Tiến độ xây nhà";
        internal const string InspectionMissingRoad = "Cần lối ra đường";
        internal const string InspectionMissingPower = "Cần cấp điện";
        internal const string InspectionMissingWater = "Cần cấp nước";
        internal const string InspectionMissingSewage = "Cần hệ thống thoát nước";

        public const string District = "Quận";
        public const string DistrictHint = "Chọn một quận, rồi kéo để tô hoặc tẩy";
        public const string DistrictUnassigned = "Không thuộc quận nào";

        public const string Terraform = "Địa hình";
        public const string RaiseTerrain = "Nâng";
        public const string LowerTerrain = "Hạ";
        public const string LevelTerrain = "San phẳng";
        public const string SlopeTerrain = "Tạo dốc";
        public const string SoftenTerrain = "Làm mượt";
        internal const string SlopeTerrainHint = "Kéo từ điểm đầu đến điểm cuối, thả tay rồi bấm Áp dụng";
        internal const string SoftenTerrainHint = "Kéo cọ qua vùng cần làm mượt rồi bấm Áp dụng";
        internal const string WaterSource = "Nguồn nước";
        internal const string WaterSourceHint = "Chạm địa hình để đặt hồ nước đa cao độ (tự điền lòng chảo)";
        internal const string WaterSourceRemove = "Xóa nguồn";
        internal static string WaterSourceRadius(float radius) => $"R {radius:0} m";
        internal static string WaterSourceReview(float elevation, float radius) =>
            $"Nguồn nước · Mực +{elevation:0.0} m · Bán kính {radius:0} m";
        public const string TerraformHint = "Chạm hoặc kéo cọ, thả tay rồi bấm Áp dụng";

        public const string LevelTerrainHint = "Chạm giữ để lấy mức đích. Kéo cọ, chỉnh ▲▼ rồi bấm Áp dụng";
        internal static string TerrainBrushSize(float meters) => $"Cọ {meters:0} m";
        internal static string TerrainStrength(float scale) => $"Lực {scale:0.##}×";
        internal const string TerrainSampleTarget = "Giữ để lấy mức đích";
        internal static string TerrainLevelTarget(float meters) => $"Đích {meters:0.00} m";
        internal const string TerrainLevelUp = "▲";
        internal const string TerrainLevelDown = "▼";
        internal static string TerrainLevelStep(float step) => $"{step:+0.0;-0.0} m";
        internal const string TerrainNoChanges = "Địa hình không đổi";
        internal static string TerrainReviewPrice(int price, bool affordable) =>
            affordable ? $"Chi phí: ${price:N0}" : $"Chi phí: ${price:N0} · Thiếu tiền";
        internal static string TerrainLiveHeight(int height, int delta) =>
            $"{height * .1f:0.0} m · Δ {delta * .1f:+0.0;-0.0;0.0} m";
        internal static string TerrainLiveSlope(int percent, int delta) =>
            $"Dốc {percent * .1f:+0.0;-0.0;0.0}% · Δ hai điểm {delta * .1f:+0.0;-0.0;0.0} m";
        public static string TerraformPrice(int price) => $"Chi phí: ${price:N0}/m³ đất đắp và đào";

        public const string CrashLogTitle = "Nhật ký lỗi";
        public const string CrashLogPreviousSession = "Lần trước có lỗi · xem trong Cài đặt";
        public const string CrashLogCopy = "Sao chép";
        public const string CrashLogEmpty = "Chưa có lỗi nào.";
        public const string CrashLogRecent = "50 dòng cuối";
        public const string CrashLogReadFailed = "Không thể đọc nhật ký lỗi.";
        public const string CrashLogCopyFailed = "Không thể sao chép nhật ký lỗi.";
        public const string CrashLogCopied = "Đã sao chép nhật ký lỗi.";
        public const string CrashLogClearFailed = "Không thể xóa nhật ký lỗi.";
        public static string CrashLogCount(int count) => $"{CrashLogTitle} · {count:N0} lỗi";

        // Density and land value.
        public static readonly string[] DensityNames = { "Mật độ thấp", "Mật độ vừa", "Mật độ cao" };
        public static string DensityLine(int density, int minLandValue) =>
            minLandValue > 0 ? $"{DensityNames[density]} · cần giá đất ≥ {minLandValue}" : DensityNames[density];
        public static string NeedsLandValue(int value) => $"Cần giá đất ≥ {value}";

        public const string Garbage = "Rác thải";
        public const string Landfill = "Bãi rác";
        public const string Incinerator = "Lò đốt rác";
        public const string BotanicalGarden = "Vườn cây cảnh";
        public const string ClockTower = "Tháp đồng hồ";
        public const string CityTheatre = "Nhà hát thành phố";
        public const string HistoryMuseum = "Bảo tàng lịch sử";
        public const string WindPlant = "Tuabin gió";
        public const string RecyclingCentre = "Trạm tái chế";
        public const string Market = "Chợ dân sinh";
        public const string NightMarket = "Chợ đêm";
        public const string NightMarketTax = "Thuế thương mại +20%";
        public const string CleanPower = "Không ô nhiễm";
        public const string RecyclingPollution = "½ ô nhiễm lò đốt";
        public const string CargoExportIncome = "Xuất khẩu hàng hóa";
        public const string TradeImportCost = "Nhập khẩu hàng hóa";
        public static string GarbageCapacity(int capacity) => $"Công suất {capacity:N0}/lượt";

        // Budget panel.
        public const string Budget = "Ngân sách";
        internal const string GrowthDemandTitle = "Nhu cầu phát triển";
        internal static string GrowthSectorName(GrowthSector sector) => sector switch
        {
            GrowthSector.Housing => "Nhà ở",
            GrowthSector.Retail => "Thương mại",
            GrowthSector.Industry => "Công nghiệp",
            _ => "Văn phòng"
        };
        internal static readonly string[] GrowthSectorTabs = { "Nhà ở", "Thương mại", "Công nghiệp", "Văn phòng" };
        internal const string GrowthFactorsTitle = "Yếu tố ảnh hưởng";
        internal const string GrowthJumpTaxes = "Thuế";
        internal const string GrowthJumpHousing = "Chẩn đoán Nhà ở";
        internal const string DemandFactorBalanced = "Nhu cầu đang ổn định";
        internal static string DemandFactorTaxLow(int rate) => $"Thuế thấp ({rate}%)";
        internal static string DemandFactorTaxHigh(int rate) => $"Thuế cao ({rate}%)";
        internal static string DemandFactorOpenJobs(int jobs) => $"Nhiều việc làm trống (+{jobs:N0})";
        internal const string DemandFactorJobShortage = "Thiếu việc làm cho lao động";
        internal const string DemandFactorLowVacancy = "Nhà trống ít, cần thêm chỗ ở";
        internal static string DemandFactorHighVacancy(int vacant) => $"Nhiều nhà trống ({vacant:N0})";
        internal static string DemandFactorHighHappiness(int h) => $"Hài lòng cao ({h}%)";
        internal static string DemandFactorLowHappiness(int h) => $"Hài lòng thấp ({h}%)";
        internal const string DemandFactorNoPower = "Thiếu điện ở khu xây dựng";
        internal const string DemandFactorNoWater = "Thiếu nước sạch";
        internal const string DemandFactorNoSewage = "Thiếu thoát nước";
        internal static string DemandFactorHearseWait(int count) => $"Chờ xe tang ({count:N0})";
        internal const string DemandFactorAirPollution = "Ô nhiễm không khí khu ở";
        internal const string DemandFactorHighLandValue = "Giá trị đất cao";
        internal const string DemandFactorShopperDemand = "Sức mua dân cư cao";
        internal const string DemandFactorRetailOversupply = "Thương mại đang dư cung";
        internal const string DemandFactorWorkforceReady = "Nguồn lao động dồi dào";
        internal const string DemandFactorWorkerShortage = "Thiếu nhân lực";
        internal const string DemandFactorTrafficJam = "Kẹt xe cản trở giao thông";
        internal const string DemandFactorUncollectedWaste = "Rác thải chưa thu gom hết";
        internal const string DemandFactorIndustryNeeded = "Cần thêm việc làm sản xuất";
        internal const string DemandFactorIndustrySaturated = "Công nghiệp đang dư công suất";
        internal const string DemandFactorNeedEducated = "Cần cư dân học vấn cao / đại học";
        internal static string DemandFactorEducatedWorkforce(int educated) => $"Nhân lực có học vấn ({educated:N0})";
        internal static string DemandFactorUniversityWorkforce(int uni) => $"Cư dân đại học ({uni:N0})";
        internal const string DemandFactorOfficeSaturated = "Việc làm văn phòng đã đủ";
        internal const string DemandFactorAttractiveCity = "Môi trường đô thị hấp dẫn";
        public const string TakeLoan = "Vay vốn";
        public const string LoanHeader = "Khoản vay";
        public const string LoanLimitReached = "Đã đạt hạn mức vay";
        public static string LoanTerms(int amount, int repaid, int perTick) => $"Nhận ${amount:N0}, trả ${repaid:N0} (${perTick:N0}/lượt)";
        public const string LoanTaken = "Đã nhận khoản vay";
        public static string LoanBalance(int balance) => $"Dư nợ: ${balance:N0}";
        public const string BankLoansHeader = "Vay vốn ngân hàng · Bank Loans";
        public const string BankLoanBorrow = "Vay · Borrow";
        public const string BankLoanTaken = "Đã giải ngân khoản vay · Loan funded";
        public const string BankLoanPaidOff = "Đã tất toán khoản vay · Loan paid off";
        public const string BankLoanUnavailable = "Gói vay đang hoạt động hoặc không khả dụng · Loan unavailable";
        public const string BankLoanNoFunds = "Chưa đủ tiền để tất toán sớm · Insufficient funds for early payoff";
        public static string BankLoanTierName(V2.LoanTierV2 tier) => tier switch
        {
            V2.LoanTierV2.Small => "Gói Vay Nhỏ · Small Loan",
            V2.LoanTierV2.Development => "Gói Vay Phát Triển · Development Loan",
            _ => "Gói Vay Hạ Tầng · Infrastructure Bond"
        };
        public static string BankLoanOfferTerms(V2.LoanOfferV2 offer) =>
            $"${offer.Principal:N0} · {offer.InterestPercent}% · {offer.TermDays} ngày (days) · ${offer.DailyPayment:N0}/ngày";
        public static string BankLoanActiveStatus(V2.CityLoanV2 loan) =>
            $"Dư nợ · Bal: ${loan.RemainingBalance:N0} · ${loan.DailyPayment:N0}/ngày · Còn {loan.DaysRemaining} ngày";
        public static string BankLoanRepayEarly(int principal) => $"Tất toán · Repay (${principal:N0})";
        public static string BankLoanSummary(int totalDebt, int dailyPayment) =>
            dailyPayment > 0
                ? $"Tổng dư nợ · Total Debt: ${totalDebt:N0} · Trả ${dailyPayment:N0}/ngày"
                : $"Tổng dư nợ · Total Debt: ${totalDebt:N0}";
        public const string ServiceFundingHeader = "Kinh phí dịch vụ";
        public static readonly string[] FundedServices = { "Giáo dục", "Y tế", "Công an", "Cứu hỏa" };
        public const string LogisticsReportHeader = "Báo cáo vận tải hàng hóa";
        public static readonly string[] LogisticsReportLines =
            { "Xe nông sản đang chạy", "Chuyến nông sản đã giao", "Nông sản đã giao", "Chuyến hàng xuất khẩu", "Hàng đã xuất", "Xe cứu hộ đang chạy" };
        public const string SupplyChainHeader = "Chuỗi cung ứng & Thương mại · Supply Chain & Trade";
        public static readonly string[] SupplyChainLines =
        {
            "Nông sản sản xuất · Raw Output",
            "Hàng hóa chế biến · Goods Produced",
            "Nhu cầu thương mại · Retail Demand",
            "Xuất khẩu · Exports",
            "Nhập khẩu · Imports",
            "Cán cân thương mại · Trade Balance",
            "Tỷ lệ tự chủ · Self-Sufficiency"
        };
        public const string SupplyChainHubActive = "Đầu mối Cảng/Ga hàng hóa đang hoạt động · Port/Rail Trade Hub Active";
        public const string SupplyChainHubHighway = "Giao thương qua cửa ngõ cao tốc · Highway Trade Only";
        public static string SupplyChainExport(int revenue) => revenue > 0 ? $"+${revenue:N0}" : "$0";
        public static string SupplyChainImport(int cost) => cost > 0 ? $"-${cost:N0}" : "$0";
        public static string SupplyChainBalance(int net) => net > 0 ? $"+${net:N0}" : net < 0 ? $"-${-net:N0}" : "$0";
        public const string RegionalMapTitle = "Bản đồ vùng";
        public const string Policies = "Chính sách";
        public const string NoPolicyDistricts = "Chưa có quận";
        public const string TaxIncentive = "Ưu đãi thuế";
        public const string RecyclingPolicy = "Phân loại rác";
        public const string TaxIncentiveDescription =
            "Giảm 3 điểm thuế thương mại và công nghiệp. Khu được áp dụng phát triển nhanh hơn nhưng thu ít thuế hơn.";
        public const string RecyclingPolicyDescription = "Giảm 20% rác. Tốn 25 cho mỗi 100 đơn vị rác mỗi lượt.";
        public const string TaxIncentiveFee = "$0/lượt";
        public const string RecyclingPolicyFee = "$25/100 đơn vị rác/lượt";
        public const string NoHeavyTrafficPolicy = "Cấm xe tải nặng";
        public const string NoHeavyTrafficDescription =
            "Cấm xe tải nặng đi xuyên qua quận, giảm tiếng ồn và ô nhiễm không khí cho khu dân cư.";
        public const string NoHeavyTrafficFee = "$0/lượt";
        public const string FreePublicTransitPolicy = "Miễn phí xe công cộng";
        public const string FreePublicTransitDescription =
            "Miễn vé trên tuyến đang hoạt động. Nhà trong vùng phục vụ của trạm nhận +5 hài lòng.";
        public const string FreePublicTransitFee = "Trợ giá theo tiền vé của khách đến trạm";
        public const string HighTechFocusPolicy = "Ưu tiên công nghệ cao";
        public const string HighTechFocusDescription =
            "Tăng +10 giá đất và tăng 15% thuế văn phòng, công nghiệp sạch trong quận.";
        public const string HighTechFocusFee = "$4 × cấp nhà/lượt";
        public const string GreenConservationPolicy = "Quận Xanh tiết kiệm";
        public const string GreenConservationDescription =
            "Giảm 15% nhu cầu điện và nước, tăng +5 giá đất và +5 hài lòng cho các công trình trong quận.";
        public const string GreenConservationFee = "$2/nhà/lượt";
        public const string HighRiseBanPolicy = "Hạn chế cao tầng";
        public const string HighRiseBanDescription =
            "Giới hạn nhà ở và thương mại tối đa cấp 2, tăng +5 hài lòng và +5 giá đất khu dân cư.";
        public const string HighRiseBanFee = "$0/lượt";
        public const string SmallBusinessBoostPolicy = "Hỗ trợ kinh doanh";
        public const string SmallBusinessBoostDescription =
            "Tăng +15% doanh thu thuế thương mại trong quận với khoản trợ giá nhỏ mỗi lượt.";
        public const string SmallBusinessBoostFee = "$3/nhà TM/lượt";
        public const string DistrictPoliciesHeader = "Chính sách quận · District Policies";
        public const string DistrictPolicyBanHeavyTrucksChip = "Cấm xe tải nặng · Heavy Traffic Ban (-ồn/bụi, -8% CN)";
        public const string DistrictPolicyFreeTransitChip = "Miễn vé công cộng · Free Transit (+5 gần trạm có tuyến)";
        public const string DistrictPolicyGreenChip = "Quận Xanh · Green Conservation (-15% điện/nước, +5)";
        public const string DistrictPolicyHighRiseBanChip = "Hạn chế cao tầng · High-Rise Ban (tối đa cấp 2, +5)";
        public const string DistrictPolicySmallBizChip = "Hỗ trợ kinh doanh · Small Business (+15% thuế TM)";

        public const string Income = "Thu";
        public const string UtilityFees = "Mức phí tiện ích";
        public const string BudgetPowerRate = "Điện";
        public const string BudgetWaterRate = "Nước";
        public const string PowerFeeIncome = "Phí điện";
        public const string WaterFeeIncome = "Phí nước và thoát nước";
        public const string UtilityExportIncome = "Xuất điện, nước";
        public const string GovernmentSubsidy = "Trợ cấp đầu kỳ";
        public const string ParkingIncome = "Phí đỗ xe";
        public const string Spending = "Chi";
        internal const string BudgetWaitingForTicks = "Chờ mô phỏng để tính dòng tiền";
        internal const string BudgetCashAndDebtHeader = "NGÂN QUỸ";
        internal static string TotalConstructionSpending(long amount) => $"Tổng chi xây dựng ${amount:N0}";
        internal static string BudgetDebtCountdown(int ticks) => $"Cảnh báo phá sản · Còn {ticks:N0} lượt để vay hoặc cắt chi phí";
        internal const string BankruptcyTitle = "Thành phố phá sản";
        internal static string BankruptcySummary(int ticks) => $"Ngân quỹ đã âm trong {ticks:N0} lượt liên tiếp.";
        internal static string BudgetBalance(int cash, int debt) => $"Số dư ${cash:N0}  ·  Dư nợ ${debt:N0}";
        internal static string BudgetOperatingAverage(decimal net, int ticks) =>
            $"Vận hành {net:+#,##0.0;-#,##0.0;0.0}{PerTick}  ·  TB {ticks:N0} lượt";
        internal const string BudgetLargestCosts = "Các khoản chi lớn nhất";
        internal static string BudgetLargestCost(string name, int amount) => $"{name} ${amount:N0}{PerTick}";
        public const string TaxRangeHint = "Thuế tách riêng R/C/I (5%–20%) · Split R/C/I Tax";
        public static readonly string[] TaxZones = { "Thuế nhà ở · Residential", "Thuế thương mại · Commercial", "Thuế công nghiệp · Industrial" };
        public static readonly string[] SpendingLines =
            { "Đường", "Điện", "Giáo dục", "Y tế", "Công an", "Cứu hỏa", Garbage, "Tiện ích khác", "Hành chính", "Trả nợ", BusOperations, MetroOperations, RailOperations, FerryOperations, Policies, "Nước và thoát nước", TradeImportCost };

        public static string PowerSupply(int kw) => $"Cấp điện: {FormatPower(kw)}";

        // Map picker (new city).
        public const string MapTerrainCredits = "Copernicus DEM\nESA WorldCover";
        public const string MapTerrainCreditsTitle = "Nguồn dữ liệu địa hình";
        public const string MapTerrainCreditsBody =
            "XCity đã xử lý lại dữ liệu độ cao và lớp phủ để dựng bản đồ. Lớp phủ ESA WorldCover dùng giấy phép CC BY 4.0.\n\n" +
            "produced using Copernicus WorldDEM-30 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.\n\n" +
            "The organisations in charge of the Copernicus programme by law or by delegation do not incur any liability for any use of the Copernicus WorldDEM-30.\n\n" +
            "© ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data (2021) processed by ESA WorldCover consortium";

        public const string MapLabel = "Bản đồ";
        public const string RandomMap = "Ngẫu nhiên";
        public const string ClassicMapNote = "Bản đồ gốc, cố định";
        public static string MapStyleName(int style) => style switch
        {
            1 => "Lục địa",
            2 => "Nhiều đảo",
            3 => "Châu thổ sông",
            4 => "Vịnh cảng",
            5 => "Thung lũng núi",
            _ => "Quần đảo"
        };
        internal static string MapPreviewStats(int buildable, int farmland, int windyLand, bool river, bool sea) =>
            $"Đất xây {buildable}% · Nông nghiệp {farmland}%\n" +
            $"Gió {(windyLand >= 20 ? "mạnh" : windyLand >= 6 ? "vừa" : "nhẹ")} · Cảng {(river ? sea ? "sông và biển" : "sông" : sea ? "biển" : "–")}";
        public static string MapSeed(int seed) => $"Mã bản đồ {seed}";

        // Tutorial quest card.
        public static string QuestStep(int step, int total) => $"NHIỆM VỤ {step}/{total}";
        public static string QuestDone(string title) => $"Hoàn thành: {title}";
        public const string TutorialDone = "Xong hướng dẫn cơ bản! Chúc bạn xây thành phố vui vẻ.";
        public const string FirstRoadHint = "Chọn đường, chạm hai điểm rồi kéo thanh Độ cong.";
        public static string FirstTerrainHint => TerraformPrice(CityBuildRules.TerraformCostPerCubicMeter) +
            "\nXem chi phí trước khi bấm Áp dụng.";
        public const string FirstTrafficHint = "Kẹt xe? Chạm cảnh báo Kẹt xe hoặc chọn Lớp phủ → Giao thông trên thanh trên cùng.\nNâng cấp lên Đại lộ hoặc làm đường song song.";
        public const string FirstDirtyPumpHint = "Nước bẩn. Hãy đặt trạm bơm ở thượng nguồn.";
        public const string SettingsTutorial = "Hướng dẫn tân thủ";
        public const string SettingsReplayTutorial = "Xem lại Hướng dẫn";
        public const string TutorialReopened = "Đã bật lại Hướng dẫn tân thủ.";
        public const string MenuScenarios = "Thử thách";
        public const string ScenarioStart = "Bắt đầu";
        public const string ScenarioHudWon = "THỬ THÁCH · CHIẾN THẮNG";
        public const string ScenarioHudLost = "THỬ THÁCH · THẤT BẠI";
        public static string ScenarioHudActive(int remainingDays) => $"THỬ THÁCH · Còn {remainingDays:N0} ngày";
        public static string ScenarioTimeLimit(int days) => $"Giới hạn {days:N0} ngày";
        public static string ScenarioTitle(V2.ScenarioKindV2 kind) => kind switch
        {
            V2.ScenarioKindV2.TrafficRescue => "Cứu kẹt xe",
            V2.ScenarioKindV2.IslandMetropolis => "Đô thị Quần đảo",
            V2.ScenarioKindV2.DebtRecovery => "Thoát khủng hoảng nợ",
            _ => MenuScenarios
        };
        public static string ScenarioDescription(V2.ScenarioKindV2 kind) => kind switch
        {
            V2.ScenarioKindV2.TrafficRescue => "Giải tỏa mật độ giao thông đạt lưu thông >= 75% và giữ dân số ổn định trong 30 ngày.",
            V2.ScenarioKindV2.IslandMetropolis => "Khởi đầu trên Quần đảo: đạt 5.000 dân, có nối kết Phà hoặc Cầu và ngân sách dương trong 60 ngày.",
            V2.ScenarioKindV2.DebtRecovery => "Thoát gánh nợ lớn: trả sạch toàn bộ nợ và đạt ngân quỹ >= $30.000 trong 45 ngày.",
            _ => ""
        };
        public static string ScenarioWonToast(V2.ScenarioKindV2 kind) => $"Chiến thắng thử thách: {ScenarioTitle(kind)}!";
        public static string ScenarioLostToast(V2.ScenarioKindV2 kind) => $"Thất bại thử thách: {ScenarioTitle(kind)}.";
        public static string ScenarioProgressTraffic(int flow, int targetFlow, int pop, int minPop) =>
            $"Lưu thông: {flow}% / {targetFlow}%\nDân số ổn định: {pop:N0} / {minPop:N0}";
        public static string ScenarioProgressIsland(int pop, int targetPop, bool waterLink, int net) =>
            $"Dân số: {pop:N0} / {targetPop:N0}\nPhà/Cầu: {(waterLink ? "Đã nối" : "Chưa có")} · Dòng tiền: {(net > 0 ? "+" : "")}${net:N0}";
        public static string ScenarioProgressDebt(int debt, int cash, int targetCash) =>
            $"Dư nợ còn lại: ${debt:N0} (mục tiêu $0)\nNgân quỹ: ${cash:N0} / ${targetCash:N0}";

        public static readonly string[] QuestTitles =
        {
            "Vẽ con đường đầu tiên",
            "Đặt nhà máy điện",
            "Quy hoạch khu dân cư",
            "Thêm thương mại hoặc công nghiệp",
            "Đặt trạm bơm nước",
            "Xây xử lý nước thải",
            "Đặt cơ sở xử lý rác thải",
            "Cân chỉnh Thuế & Ngân sách",
            "Vẽ Quận & bật Chính sách",
            "Mở tuyến Giao thông công cộng"
        };
        public static readonly string[] QuestBodies =
        {
            "Mở Giao thông → Đường bộ, chọn đường rồi chạm hai điểm hoặc kéo để vẽ.",
            "Mở Tiện ích → Điện, chọn nhà máy và đặt sát đường.",
            "Mở Khu xây dựng → Dân cư rồi tô dọc hai bên đường.",
            "Mở Khu xây dựng → Thương mại hoặc Công nghiệp để tạo việc làm.",
            "Mở Tiện ích → Cấp thoát nước, chọn Bơm nước nhỏ và đặt sát bờ nước.",
            "Mở Tiện ích → Cấp thoát nước, chọn Xử lý nước thải và đặt trạm 16 × 12 m ở hạ nguồn.",
            "Mở Tiện ích → Rác thải, đặt Bãi rác hoặc Nhà máy tái chế sát đường.",
            "Chạm vào thanh Tiền ở góc trên trái để mở Ngân sách và điều chỉnh Thuế hoặc kinh phí dịch vụ.",
            "Mở Khu xây dựng → Quận, vẽ một quận mới rồi chạm vào quận để bật chính sách (hoặc bật chính sách thành phố).",
            "Mở Giao thông → Xe buýt (hoặc Metro/Tàu/Phà) để mở tuyến giao thông công cộng đầu tiên."
        };

        public static string RoadKind(V2.RoadKind value) => value switch
        {
            V2.RoadKind.Street => "Đường 2 chiều",
            V2.RoadKind.OneWay => "Đường 1 chiều",
            V2.RoadKind.Boulevard => "Đường hàng cây",
            V2.RoadKind.Avenue => "Đại lộ 4 làn",
            V2.RoadKind.Pedestrian => "Phố đi bộ",
            V2.RoadKind.Highway => "Cao tốc",
            V2.RoadKind.HighwayRamp => "Nhánh cao tốc",
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        internal static string InspectorRoadTitle(in V2.RoadEdge edge)
        {
            int lanes = V2.RoadProfile.LaneCountOf(edge.Kind, edge.LaneFlags);
            return edge.Kind switch
            {
                V2.RoadKind.Street or V2.RoadKind.Boulevard => $"Đường {lanes} làn",
                V2.RoadKind.Avenue => lanes >= 6 ? $"Đại lộ {lanes} làn" : $"Đường {lanes} làn",
                V2.RoadKind.OneWay => $"Đường một chiều · {lanes} làn",
                V2.RoadKind.Highway => "Đường cao tốc",
                _ => RoadKind(edge.Kind)
            };
        }

        internal const string InspectorOverviewTab = "Tổng quan";
        internal const string InspectorInformationTab = "Thông tin";
        internal const string InspectorRoadConfigTab = "Cấu hình";
        internal const string InspectorUpgradesTab = "Nâng cấp";
        internal const string InspectorFleetTab = "Đội xe";
        internal const string InspectorCityTab = "Thành phố";
        internal const string InspectorMoreActions = "Thêm thao tác";
        internal const string InspectorMoveBuilding = "Di chuyển";
        internal const string InspectorDuplicateBuilding = "Sao chép";
        internal const string InspectorTransferUnavailable = "Chỉ áp dụng cho công trình đặt tay.";
        internal const string InspectorTransferRoad = "Đường không thể di chuyển hoặc sao chép.";
        internal const string InspectorTransferChild = "Khối mở rộng đi cùng công trình chính.";
        internal const string InspectorTransferPolygon = "Vùng vẽ tự do không thể di chuyển hoặc sao chép.";
        internal const string InspectorTransferZoned = "Nhà mọc theo phân khu không thể di chuyển hoặc sao chép.";
        internal const string InspectorTransferExit = "Thoát";
        internal const string InspectorTransferChooseSite = "Chạm hoặc kéo để chọn vị trí.";
        internal const string InspectorTransferOtherSide = "Đổi bên đường";
        internal static string InspectorTransferPrice(bool move, int cost) =>
            (move ? InspectorMoveBuilding : InspectorDuplicateBuilding) + " · " + Price(cost, false);
        internal const string InspectorNoUpgrades = "Chưa có nâng cấp cho công trình này.";
        internal const string InspectorRoadParking = "Đỗ xe lề";
        internal const string InspectorRoadBusBay = "Vịnh buýt";
        internal const string InspectorRoadMedian = "Hở dải";
        internal const string InspectorRoadTrees = "Cây xanh";
        internal const string InspectorRoadStreetlights = "Đèn đường";
        internal const string InspectorRoadStreetlightsAuto = "Tự động";
        internal const string InspectorLanes = "Số làn";
        internal const string InspectorTrafficDelay = "Độ trễ ước tính";
        internal static string InspectorTrafficDelayValue(int percent) => $"+{percent}% thời gian";
        internal const string InspectorSpeedLimit = "Tốc độ";
        internal const string InspectorRoadLevel = "Cao độ";
        internal const string InspectorVehicles = "Xe trên đoạn";
        internal const string InspectorJobs = "Việc làm";
        internal static string InspectorSpeedValue(float speed) => $"{speed:0.#} km/h";

        public static string Elevation(V2.RoadElevationMode value) => value switch
        {
            V2.RoadElevationMode.Ground => "Mặt đất",
            V2.RoadElevationMode.Elevated => "Trên cao",
            V2.RoadElevationMode.Bridge => "Cầu",
            V2.RoadElevationMode.Tunnel => "Đường hầm",
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        public static string ZoneCategory(V2.ZoneCategory value) => value switch
        {
            V2.ZoneCategory.None => "Chưa phân khu",
            V2.ZoneCategory.Residential => "Khu dân cư",
            V2.ZoneCategory.Commercial => "Khu thương mại",
            V2.ZoneCategory.Industrial => "Khu công nghiệp",
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        public static string Density(V2.ZoneDensity value) => value switch
        {
            V2.ZoneDensity.Low => "Mật độ thấp",
            V2.ZoneDensity.Medium => "Mật độ vừa",
            V2.ZoneDensity.High => "Mật độ cao",
            V2.ZoneDensity.AutomaticResidential => ZoneAutomaticResidential,
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        internal const string BridgeChangeAction = "Đổi kiểu cầu";
        internal const string BridgeChangePick = "Chọn mẫu cầu mới";
        internal const string BridgeChooseAutomatically = "Tự chọn mẫu cầu";
        internal const string BridgeAlignRoute = "Tự căn chỉnh tuyến";
        internal const string BridgeUndoAlignment = "Bỏ căn chỉnh";
        internal const string BridgeAlignmentPreview = "Đang xem tuyến đã căn theo mẫu";
        internal const string BridgeAlignmentNoRoute = "Chưa tìm được tuyến hợp lệ trong phạm vi căn chỉnh";
        internal const string BridgeAlignmentLengthLock = "Có thể bỏ khóa độ dài để mở rộng phạm vi tìm tuyến.";
        internal static string BridgeAlignmentBend(int oldBend, int newBend) =>
            $"Độ cong {oldBend}% → {newBend}%";
        internal const string BridgeChangePreview = "Xem trước kết cấu mới trên cầu hiện tại";
        internal const string BridgeCurrentStyle = "Đang dùng";
        internal static string BridgePickerHeading(V2.RoadBridgeStyle style, bool expanded) =>
            $"Mẫu cầu · {(style == V2.RoadBridgeStyle.Automatic ? BridgeChooseAutomatically : BridgeStyleName(style))} {(expanded ? "▴" : "▾")}";
        internal static string BridgePickerOption(V2.RoadBridgeStyle style, bool selected, string detail) =>
            $"{(selected ? "✓ " : "")}{(style == V2.RoadBridgeStyle.Automatic ? BridgeChooseAutomatically : BridgeStyleName(style))}{(detail.Length > 0 ? "\n" + detail : "")}";
        internal static string BridgeAlignmentMoves(float start, float end) => start <= .05f && end <= .05f
            ? "Giữ hai điểm đã chọn"
            : $"Dịch đầu {start:0.#} m · Dịch cuối {end:0.#} m";
        internal static string BridgeStyleSpanHint(V2.RoadBridgeStyle style)
        {
            if (!V2.RoadBridgeDesign.IsSelectable(style)) return "";
            var limits = V2.RoadBuilderV2.BridgeStyleLimits(style);
            string span = limits.Min == 0 ? $"Nhịp tối đa {limits.Max} m" : $"Nhịp {limits.Min}–{limits.Max} m";
            if (limits.RadiusFactor == 0) return span;
            return span + $" · Bán kính cong ≥ {limits.RadiusFactor}× nhịp";
        }

        internal static string BridgeFitReason(V2.RoadBridgeStyle style, V2.BridgeStyleFit fit)
        {
            var limits = V2.RoadBuilderV2.BridgeStyleLimits(style);
            return fit switch
            {
                V2.BridgeStyleFit.NoCrossing => "Cần tuyến qua sông và có đủ hai bờ",
                V2.BridgeStyleFit.ShortSpan => $"Nhịp cần ít nhất {limits.Min} m",
                V2.BridgeStyleFit.LongSpan => $"Nhịp tối đa {limits.Max} m",
                V2.BridgeStyleFit.TightCurve => "Nhịp cần thẳng hơn",
                V2.BridgeStyleFit.TowerInChannel => "Chân tháp nằm trong luồng tàu",
                _ => ""
            };
        }
        internal const string BridgeChangeConfirm = "Xác nhận đổi cầu";
        internal static string BridgeChangeCost(int price) => $"Chi phí thay kết cấu ${price:N0}";

        public static string RoadFailure(V2.RoadBuildFailure value) => RoadFailure(value, 0);

        public static string RoadAnchorHeight(float lift, bool followsDeck) => followsDeck
            ? "Chọn điểm cuối · Theo cao độ đầu nối"
            : $"Chọn điểm cuối · Cao độ {lift:+0;-0;0} m";

        internal static string BridgeStyleName(V2.RoadBridgeStyle style) => style switch
        {
            V2.RoadBridgeStyle.ConcreteGirder => "Dầm bê tông / Concrete girder",
            V2.RoadBridgeStyle.SteelArch => "Vòm thép / Steel arch",
            V2.RoadBridgeStyle.SteelTruss => "Giàn thép / Steel truss",
            V2.RoadBridgeStyle.TwinTowerCableStayed => "Dây văng hai tháp / Twin-tower cable-stayed",
            V2.RoadBridgeStyle.Automatic => "Tự động / Auto",
            _ => "Cầu tiêu chuẩn / Standard bridge"
        };

        internal static string RoadBridgeQuote(V2.RoadBridgeStyle style, float length, float clearance)
        {
            string span = $"Cầu / Bridge {length:0.#} m · {BridgeStyleName(style)}";
            return float.IsFinite(clearance) ? $"{span} · Thông thuyền / Clearance {clearance:0.0} m" : span;
        }

        internal static string RoadBridgeGradeQuote(float deckTarget, bool fitted, float startAdjustment, float endAdjustment)
        {
            string text = $"Cao độ mặt cầu cần đạt {System.Math.Ceiling(deckTarget * 10) / 10:0.0} m";
            if (!fitted) return text;
            if (startAdjustment == 0 && endAdjustment == 0) return text + " · Đã cân dốc đường dẫn";
            return text + $" · San đầu {startAdjustment:+0.#;-0.#;0} m, cuối {endAdjustment:+0.#;-0.#;0} m";
        }

        public static string RoadFailure(V2.RoadBuildFailure value, float minimumGradeLength) => value switch
        {
            V2.RoadBuildFailure.None => "Có thể xây",
            V2.RoadBuildFailure.OutOfBounds => "Ngoài ranh giới bản đồ",
            V2.RoadBuildFailure.TooShort => "Đoạn đường quá ngắn",
            V2.RoadBuildFailure.TurnTooSharp => "Khúc cua quá gắt",
            V2.RoadBuildFailure.SlopeTooSteep when minimumGradeLength > 0 =>
                $"Dốc quá đứng — kéo dài thêm, cần ít nhất {System.Math.Ceiling(minimumGradeLength)} m",
            V2.RoadBuildFailure.SlopeTooSteep => "Dốc quá đứng — kéo dài thêm",
            V2.RoadBuildFailure.AngleTooSharp => "Góc giao quá nhọn",
            V2.RoadBuildFailure.InsufficientClearance => "Không đủ khoảng thông xe",
            V2.RoadBuildFailure.RoadFootprintOverlap => "Mặt đường chồng lên nhau. Hãy tăng khoảng cách.",
            V2.RoadBuildFailure.ObstacleBlocked => "Vướng công trình",
            V2.RoadBuildFailure.InsufficientFunds => "Thiếu tiền",
            V2.RoadBuildFailure.InvalidUpgrade => "Không thể nâng cấp đoạn đường này",
            V2.RoadBuildFailure.InvalidTarget => "Điểm nối không hợp lệ",
            V2.RoadBuildFailure.RampWrongDirection => "Nhánh phải theo chiều xe chạy của làn cao tốc ở cùng phía",
            V2.RoadBuildFailure.RampNeedsOneHighway => "Chọn một đầu trên cao tốc và một đầu bên ngoài cao tốc",
            V2.RoadBuildFailure.RoundaboutBusStop => "Nhánh vòng xuyến có trạm xe buýt",
            V2.RoadBuildFailure.RoundaboutMedianOpening => "Nhánh vòng xuyến có lối mở dải phân cách",
            V2.RoadBuildFailure.RoundaboutElevation => "Nhánh vòng xuyến có cầu, hầm hoặc đoạn đổi cao độ",
            V2.RoadBuildFailure.RoundaboutProtectedJunction => "Vướng nút giao hoặc hạ tầng phải giữ lại",
            V2.RoadBuildFailure.RampNeedsHighwayBody => "Chọn thân cao tốc cách đầu đường và các nhánh đã có",
            V2.RoadBuildFailure.BridgeStyleDoesNotFit => "Mẫu cầu không hợp chiều dài nhịp hoặc độ cong.",
            V2.RoadBuildFailure.BridgeNavigationClearance => "Cầu quá thấp cho tàu đi qua. Tăng cao độ hoặc kéo dài đường dẫn / Insufficient boat clearance.",
            V2.RoadBuildFailure.BridgeSpanIncomplete => "Nhịp cầu bị đứt hoặc thiếu đoạn nối. Cần có đủ nhịp giữa hai bờ để đổi kiểu.",
            V2.RoadBuildFailure.BridgeTowerInChannel => "Chân tháp nằm trong luồng tàu. Hãy chọn hướng qua sông khác hoặc dùng mẫu khác.",
            V2.RoadBuildFailure.BridgeNeedsLanding => "Kéo đường tới bờ bên kia để đặt đầu cầu / Extend the road to the opposite bank.",
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        public static string Snap(V2.RoadSnapKind value) => value switch
        {
            V2.RoadSnapKind.None => "Vẽ tự do",
            V2.RoadSnapKind.Node => "Bám nút đường",
            V2.RoadSnapKind.Edge => "Bám thân đường",
            V2.RoadSnapKind.Orthogonal => "Vuông góc",
            V2.RoadSnapKind.Straight => "Thẳng hàng",
            V2.RoadSnapKind.ParallelOffset => "Song song",
            V2.RoadSnapKind.Guideline => "Bám đường dẫn hướng",
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        internal const string DistrictNeedsBoundary = "Cần một ranh giới kín có ít nhất ba điểm.";
        internal const string InvalidBuildingSite = "Vị trí không đủ điều kiện xây dựng.";
        internal const string BuildingNeedsShore = "Cần sát nước";
        internal const string BuildingNeedsRoad = "Cần sát đường đã xây";
        internal const string ElevationStep = "2 m";
        internal const string RoadSnapOn = "Hút điểm bật";
        internal const string RoadSnapOff = "Hút điểm tắt";
        internal const string DragRoadLength = "Kéo để chọn chiều dài.";
        internal const string RoadLockLength = "Khóa chiều dài (m) · Lock length (m)";
        internal const string RoadLengthConflict = "Đoạn này lệch chiều dài đã khóa · Segment differs from locked length";
        internal const string DetachedAccessWaiting = "Chờ nối đường · Awaiting road connection";

        internal static string LiveRoadMeasure(int lengthTenths, int startAngle, int endAngle, int bridgeTenths = 0)
        {
            string result = $"{lengthTenths / 10f:0.#} m";
            if (startAngle >= 0) result += $" · Đầu / Start {startAngle}°";
            if (endAngle >= 0) result += $" · Cuối / End {endAngle}°";
            if (bridgeTenths > 0) result += $" · Cầu / Bridge {bridgeTenths / 10f:0.#} m";
            return result;
        }
        internal const string SaveV4Suffix = " · V4";
        internal const string SaveV5Suffix = " · V5";
        internal const string SaveV3Suffix = " · V3";
        internal const string SaveV2Suffix = " · V2";
        internal const string SaveV1Suffix = " · V1";
        internal const string ObsoleteSave = "Bản lưu này dùng định dạng cũ. Xóa để tạo thành phố mới?";
        internal const string ActiveBuildingFire = "Đang cháy", CollapsedBuilding = "Cháy sập",
            SevereIllnessAlert = "Bệnh nặng chờ cấp cứu", CrimeHotspotAlert = "Điểm nóng tội phạm",
            CleanCollapsedBuilding = "Dọn dẹp ngay", IncidentMedicalDeath = "Có người tử vong vì không được cấp cứu kịp";
        internal static string FireCountdown(float seconds, bool responding, bool protectedUtility)
        {
            if (protectedUtility)
                return responding ? "Đang dập lửa · Công suất giảm một nửa"
                    : $"Đang cháy · Công suất giảm một nửa trong {System.Math.Ceiling(seconds)} giây";
            return responding
                ? $"Đang dập lửa · Đồng hồ sập tạm dừng ở {System.Math.Ceiling(seconds)} giây"
                : $"Đang cháy · Còn {System.Math.Ceiling(seconds)} giây trước khi sập";
        }
        internal static string CollapseCountdown(int days) => $"Cháy sập · Tự dọn sau {days} ngày";
        internal static string IllnessStatus(in V2.BuildingEntity b) =>
            $"Bệnh nhẹ: {b.MildIllnessCount} · Bệnh nặng: {b.SevereIllnessCount}" +
            (b.SevereIllnessCount > 0 ? $" · Cấp cứu còn {System.Math.Ceiling(b.SevereWaitRemaining)} giây" : "");
        internal static string IllnessCause(V2.IllnessKindV2 mask) => "Nguyên nhân:" +
            ((mask & V2.IllnessKindV2.Respiratory) != 0 ? " ô nhiễm không khí / tiếng ồn." : "") +
            ((mask & V2.IllnessKindV2.Infectious) != 0 ? " rác / nước bẩn / nước thải." : "") +
            ((mask & V2.IllnessKindV2.Acute) != 0 ? " chấn thương / đột quỵ." : "");
        internal static string CrimeStatus(in V2.BuildingEntity b) =>
            $"Rủi ro tội phạm: {b.CrimeRisk}%" +
            (b.ActiveCrime ? $" · Vụ án cần xử lý · Còn {System.Math.Ceiling(b.CrimeWaitRemaining)} giây" :
                b.CrimeLossTicks > 0 ? " · Thiệt hại do vụ án" : "");
        internal static string DetentionStatus(int count, int capacity) =>
            $"Tạm giữ: {count} / {capacity}" + (count >= capacity ? " · Đã đầy" : "");

        internal static string EmergencyFleet(int total, int deployed, XCity.V2.EmergencyFleetNotice notice) =>
            $"Xe: {System.Math.Max(0, total - deployed)}/{total} sẵn sàng" + notice switch
            {
                XCity.V2.EmergencyFleetNotice.RouteCut => "\nXe đang chờ: đường tới hiện trường bị cắt",
                XCity.V2.EmergencyFleetNotice.ReturnCut => "\nXe kẹt: đường về trạm bị cắt",
                _ => ""
            };
        internal static string BuildingServices(int residents, bool powered, bool watered) => $"{residents:N0} dân\nĐiện {(powered ? "✓" : "×")}   Nước {(watered ? "✓" : "×")}";
        internal static string NewDistrictName(int number) => $"Quận {number}";

        // Road tool.
        public static string RoadName(RoadType type) => type switch
        {
            RoadType.Avenue => "Đại lộ 4 làn",
            RoadType.OneWay => "Đường 1 chiều",
            RoadType.Boulevard => "Đường hàng cây",
            RoadType.Pedestrian => "Phố đi bộ",
            RoadType.Highway => "Cao tốc",
            _ => "Đường 2 chiều"
        };
        public static string RoadCapacity(int capacity) => $"Sức chứa: {capacity:N0} xe/{FormatMapDistance(1)}";
        public static string ElevatedHighwayName(byte level) => $"Cao tốc trên cao · Mức {level}";

        internal const string RoadTransport = "Đường bộ";
        internal const string RoadCurve = "Độ cong";
        private static readonly string[] RoadCurvePercentCache = BuildRoadCurvePercentCache();

        private static string[] BuildRoadCurvePercentCache()
        {
            var cache = new string[201];
            for (int percent = -100; percent <= 100; percent++)
                cache[percent + 100] = percent > 0 ? $"+{percent}%" : $"{percent}%";
            return cache;
        }

        internal static string RoadCurvePercent(int percent)
        {
            if (percent < -100) percent = -100;
            else if (percent > 100) percent = 100;
            return RoadCurvePercentCache[percent + 100];
        }



        public const string MapGateProtected = "Đoạn cổng ngoài bản đồ được bảo vệ.";

        internal static string FormatDistance(float meters)
        {
            double rounded = System.Math.Round(meters, 1, System.MidpointRounding.AwayFromZero);
            return rounded >= 1000d ? $"{rounded / 1000d:0.###} km" : $"{rounded:0.#} m";
        }

        internal static string FormatMapDistance(float cells) => FormatDistance(cells * CityBuildRules.MetersPerCell);
        private static string MapDimensions(int width, int depth) => $"{FormatMapDistance(width)} × {FormatMapDistance(depth)}";
        private static long AreaSquareMeters(int cells) => (long)cells * CityBuildRules.MetersPerCell * CityBuildRules.MetersPerCell;
        private static string MapArea(int cells) => $"{AreaSquareMeters(cells):N0} m²";
        internal static string LinearPrice(float perMeter) => $"Chi phí: ${perMeter:N0}/m";
        internal static string LinearUpkeep(float perMeter) => $"Duy trì: ${perMeter:0.###}/m/lượt";

        public const string RoadTapStart = "Chạm điểm đầu rồi điểm cuối, hoặc kéo để vẽ đường";
        public const string SampleCity = "Thành phố mẫu";
        internal const string SandboxMoney = "∞";
        internal const string SandboxMode = "Thử nghiệm";
        internal const string DockZones = "Phân khu";
        internal const string DockResume = "Xây tiếp";
        internal const string CameraSlow = "Chậm";
        internal const string LightAuto = "Ánh sáng: Tự động";
        internal const string LightDay = "Ánh sáng: Ngày";
        internal const string LightSunset = "Ánh sáng: Hoàng hôn";
        internal const string LightNight = "Ánh sáng: Đêm";
        internal const string FollowVehicle = "Theo dõi xe";
        internal const string DriverView = "Góc lái xe";
        internal const string FollowFirstPerson = "Góc nhìn thứ nhất";
        internal const string FollowOutsideView = "Góc nhìn ngoài";
        internal const string StopFollowing = "Thoát theo dõi";
        internal const string FollowPedestrian = "Người đi bộ";
        internal static string FollowVehicleLabel(V2.VehicleRole role, byte visualVariant) => role switch
        {
            V2.VehicleRole.Car => VehicleScaleCatalog.IsResidentBicycleVariant(visualVariant) ? VehicleBicycle :
                VehicleScaleCatalog.IsResidentScooterVariant(visualVariant) ? "Xe máy" : "Ô tô",
            V2.VehicleRole.Bus => (visualVariant & 3) switch
            {
                VehicleScaleCatalog.BusVariantElectric => VehicleElectricBus,
                VehicleScaleCatalog.BusVariantSchool => VehicleSchoolBus,
                _ => "Xe buýt"
            },
            V2.VehicleRole.Garbage => "Xe rác",
            V2.VehicleRole.Hearse => VehicleHearse,
            V2.VehicleRole.Freight => VehicleScaleCatalog.ResolveFreightKind(visualVariant) switch
            {
                VehicleModelKind.ContainerSemi => "Xe container",
                VehicleModelKind.DeliveryVan => VehicleDeliveryVan,
                VehicleModelKind.DumpTruck => VehicleDumpTruck,
                VehicleModelKind.ConcreteMixer => VehicleConcreteMixer,
                VehicleModelKind.TankerSemi => VehicleTanker,
                VehicleModelKind.Pickup => VehiclePickup,
                VehicleModelKind.MaintenanceTruck => VehicleMaintenanceTruck,
                _ => "Xe tải"
            },
            V2.VehicleRole.Emergency => (V2.EmergencyServiceV2)visualVariant switch
            {
                V2.EmergencyServiceV2.Fire => "Xe cứu hỏa",
                V2.EmergencyServiceV2.Medical => "Xe cứu thương",
                _ => "Xe cảnh sát"
            },
            V2.VehicleRole.OutsideTraffic => visualVariant == VehicleScaleCatalog.OutsideCoachVariant ? VehicleIntercityCoach : "Ô tô",
            V2.VehicleRole.Tram => VehicleTram,
            _ => "Phương tiện"
        };
        internal const string AudioOn = "Âm thanh: Bật";
        internal const string AudioOff = "Âm thanh: Tắt";
        public const string SandboxOff = "Thử nghiệm: Tắt";
        public const string SandboxOn = "Thử nghiệm: Bật";
        internal const string StartingBudgetEasy = "Dễ";
        internal const string StartingBudgetNormal = "Trung bình";
        internal const string StartingBudgetHard = "Khó";
        internal const string StartingBudgetUnlimited = "Vốn khởi đầu · Không giới hạn";
        internal static string StartingBudgetAmount(int amount) => $"Vốn khởi đầu · ${amount:N0}";
        public const string RoadTapEnd = "Vuốt hoặc chạm điểm cuối · Chạm lại điểm đầu để dừng";
        internal const string RailModeSingle = "Chọn ray đơn";
        internal const string RailModeDouble = "Chọn ray đôi";
        internal const string ParkPlacementHint = "Chạm sát đường để đặt mẫu, hoặc vẽ ranh giới tiếp giáp đường đã xây.";
        internal const string KeepCorner = "Giữ góc nối";
        internal const string Roundabout = "Vòng xoay";
        internal const string FilterAll = "Tất cả";
        internal const string RoundaboutHint = "Chạm vào nút giao từ 3 nhánh để đặt vòng xoay.";
        internal const string RoadZeroElevation = "0 m";
        internal const string RoadEditNoParking = "Cấm đỗ";
        internal const string RoadEditBusLane = "Làn buýt";
        internal const string RoadEditTramTrack = "Ray xe điện";
        internal const string RoadEditPedestrianOverpass = "Cầu vượt bộ hành";
        internal const string RoadEditNoCrosswalk = "Bỏ vạch đi bộ";
        internal const string VehicleTram = "Xe điện mặt đất";
        internal const string RoadEditStopSign = "Biển Stop";
        internal const string PhotoMode = "Chụp ảnh";
        internal const string ExitPhotoMode = "Thoát chụp ảnh";
        internal const string PhotoHideControls = "Ẩn thanh";
        internal const string PhotoShowControls = "Hiện thanh";
        internal const string PhotoSunHour = "Giờ nắng";
        internal const string PhotoWeather = "Thời tiết";
        internal const string PhotoFov = "Góc nhìn FOV";
        internal const string PhotoCloudHeight = "Độ cao mây";
        internal const string PhotoCapture = "Chụp ảnh";
        internal const string PhotoSavedToast = "Đã lưu ảnh: ";
        internal const string PhotoSaveFailed = "Không thể lưu ảnh chụp.";
        internal const string TimelapseTitle = "Tua nhanh Time-lapse";
        internal const string TimelapsePinCamera = "Ghim góc máy";
        internal const string TimelapseRepinCamera = "Ghim lại góc máy";
        internal const string TimelapsePinnedToast = "Đã ghim góc máy Time-lapse.";
        internal const string TimelapseWatch = "Xem tua nhanh";
        internal const string TimelapseClear = "Xóa";
        internal const string TimelapseClearedToast = "Đã xóa các khung hình Time-lapse.";
        internal const string TimelapseNoFrames = "Chưa có khung hình Time-lapse nào. Hãy ghim góc máy và để thành phố chạy vài ngày.";
        internal const string TimelapsePlay = "Phát";
        internal const string TimelapsePause = "Tạm dừng";
        internal const string TimelapseInterval3d = "3 ngày";
        internal const string TimelapseInterval10d = "10 ngày";
        internal static string TimelapseFrameCaption(long day, int pop, int index, int total) =>
            $"Ngày {day} · {pop:N0} dân · Khung {index + 1}/{total}";
        internal const string RoadEditTreesOn = "Cây: Bật";
        internal const string RoadEditTreesOff = "Cây: Tắt";
        internal const string RoadEditGroupConfig = "Cấu hình đường";
        internal const string RoadEditGroupLanes = "Làn & Đỗ xe";
        internal const string RoadEditGroupJunction = "Nút giao";
        internal const string RoadEditMedianClosed = "Dải phân cách";
        internal const string RoadEditMedianOpen = "Quay đầu: Mở";
        internal static string RoadEditKindValue(string kind) => $"Loại: {kind}";
        internal const string RoadEditGroupScope = "Phạm vi";
        internal const string RoadEditScopeEdge = "Đoạn này";
        internal const string RoadEditScopeRoute = "Cả tuyến";
        internal const string RoadEditScopeSpan = "Chọn đoạn";
        internal const string RoadEditGroupTurns = "Làn rẽ & Pha đèn";
        internal const string RoadEditBikeLane = "Làn xe đạp";
        internal const string RoadEditYield = "Nhường đường";
        internal const string RoadEditPairOff = "Tắt";
        internal const string RoadEditEndsBoth = "Hai đầu";
        internal const string RoadEditEndA = "Đầu A";
        internal const string RoadEditEndB = "Đầu B";
        internal const string RoadEditSideBoth = "Hai bên";
        internal const string RoadEditSideRight = "Phải";
        internal const string RoadEditSideLeft = "Trái";
        internal const string RoadEditSpanHint = "Kéo dọc đường đang chọn để đánh dấu đoạn cần chỉnh";
        internal static string RoadEditPairValue(string name, string state) => $"{name}: {state}";
        internal static string RoadEditRouteSummary(int edges, float length) => $"Cả tuyến · {edges} đoạn · {length:0} m";
        internal static string RoadEditSpanSummary(float length) => $"Đoạn chọn · {length:0} m";
        internal static string SignalGreenLabel(string phase, int seconds) => $"Pha {phase}: {seconds}s";
        internal static string SignalPhaseModeLabel(V2.SignalPhaseMode mode) => mode switch
        {
            V2.SignalPhaseMode.SplitLeftTurn => "Đèn: Tách rẽ trái",
            V2.SignalPhaseMode.PriorityMainAxis => "Đèn: Ưu tiên trục chính",
            _ => "Đèn: Tự động"
        };
        internal static string RoadEditApply(int price) => price > 0 ? $"{UiKitApply} · ${price:N0}" : UiKitApply;
        internal static string RoadLanesButton(int lanes) => $"{lanes} làn";
        internal static string RoadPedSizeButton(bool wide) => wide ? "10 m" : "6 m";
        internal static string RoundaboutSizeButton(float radius) => radius <= 15f ? "Nhỏ 14 m" : radius <= 22f ? "Vừa 20 m" : "Lớn 28 m";
        internal const string RoundaboutNoJunctionNearby = "Chạm gần ngã ba hoặc ngã tư đường phố để đặt vòng xoay.";
        internal static string RoundaboutReview(float radius, int price, bool affordable, V2.RoadBuildFailure failure = V2.RoadBuildFailure.None) =>
            failure != V2.RoadBuildFailure.None
                ? $"Vòng xoay {RoundaboutSizeButton(radius)} · {RoadFailure(failure)}"
                : $"Vòng xoay {RoundaboutSizeButton(radius)} · ${price:N0}" + (affordable ? "" : " · Không đủ tiền");
        internal const string TrumpetInterchange = "Nút giao Kèn";
        internal const string CloverleafInterchange = "Nút giao Hoa thị";
        internal const string TrumpetInterchangeHint = "Nút giao chữ T lập thể cho cao tốc. Chạm gần đầu cao tốc để tự khớp hoặc chạm đất trống rồi xoay góc.";
        internal const string CloverleafInterchangeHint = "Nút giao 4 nhánh lập thể cho hai tuyến cao tốc. Chạm gần đầu cao tốc để tự khớp hoặc chạm đất trống rồi xoay góc.";
        internal const string InterchangeRotateLeft = "−15°";
        internal const string InterchangeRotateRight = "+15°";
        internal const string InterchangeRotate90 = "Xoay 90°";
        internal const string InterchangeSnappedHint = "Đã khớp đầu đường";
        internal static string InterchangeReview(string name, int price, float degrees, bool affordable, V2.RoadBuildFailure failure, bool snappedToRoad = false)
        {
            string snapTag = snappedToRoad ? $" · {InterchangeSnappedHint}" : "";
            if (failure != V2.RoadBuildFailure.None)
                return $"{name}{snapTag} · {RoadFailure(failure)}";
            return $"{name}{snapTag} · ${price:N0} · {System.Math.Round(degrees)}°" + (affordable ? "" : " · " + CampusFunds);
        }
        internal const string ReverseLane = "Đảo chiều";
        internal const string ExtendYard = "Mở rộng bãi";
        internal const string PaintZones = "Tô khu";
        internal const string ManualModels = "Đặt mẫu thủ công";
        internal const string WaterAndSewage = "Cấp thoát nước";
        internal const string RemoteConnection = "Đường phố đã dẫn điện và nước. Nối khu xa đường.";
        internal const string WaterPipe = "Ống nước";
        internal const string PowerLine = "Dây điện";
        internal const string UtilityLineTapStart = "Chạm điểm đầu trên đường, công trình tiện ích hoặc đầu tuyến cùng loại";
        internal const string UtilityLineTapEnd = "Chạm hoặc kéo tới điểm cuối";
        internal const string UtilityLineNeedsAnchor = "Chọn đường phố, công trình tiện ích hoặc đầu tuyến cùng loại";
        internal const string UtilityLineTooShort = "Hai đầu phải cách nhau ít nhất 2 m";
        internal static string UtilityLineName(V2.UtilityLineKind kind) => kind == V2.UtilityLineKind.WaterPipe ? WaterPipe : PowerLine;
        internal static string UtilityLineUnitPrice(V2.UtilityLineKind kind) => $"Chi phí: ${V2.UtilityLineV2.Price(kind, 1):N0}/m";
        internal static string UtilityLineTarget(V2.UtilityLineV2 line) => $"{UtilityLineName(line.Kind)} · #{line.Id}";
        internal static string UtilityLineReview(float length, int price, string start, string end) =>
            $"Dài {length:0.#} m · ${price:N0}\nĐầu: {start}\nCuối: {end}";
        internal static string UtilityAnchorLabel(V2.UtilityAnchor anchor, string name) => anchor.Kind switch
        {
            V2.UtilityAnchorKind.RoadNode => $"Nút đường #{anchor.Entity}",
            V2.UtilityAnchorKind.RoadEdge or V2.UtilityAnchorKind.Building => $"{name} · #{anchor.Entity}",
            V2.UtilityAnchorKind.LineStart => $"Đầu {name} #{anchor.LineId}",
            V2.UtilityAnchorKind.LineEnd => $"Cuối {name} #{anchor.LineId}",
            _ => "Chưa có điểm nối"
        };

        // Top bar.
        public const string PerTick = "/lượt";
        public const string Population = "Dân ";
        public const string Day = "Ngày ";
        public const string DayPeriodMorningRush = "Cao điểm sáng";
        public const string DayPeriodMorningRushEn = "Morning Rush";
        public const string DayPeriodEveningRush = "Cao điểm chiều";
        public const string DayPeriodEveningRushEn = "Evening Rush";
        public const string DayPeriodQuietNight = "Đêm yên tĩnh";
        public const string DayPeriodQuietNightEn = "Quiet Night";
        public static string DayPeriodIndicator(V2.DayPeriod period) => period switch
        {
            V2.DayPeriod.MorningRush => DayPeriodMorningRush,
            V2.DayPeriod.EveningRush => DayPeriodEveningRush,
            V2.DayPeriod.QuietNight => DayPeriodQuietNight,
            _ => ""
        };
        public static string DayPeriodIndicatorEn(V2.DayPeriod period) => period switch
        {
            V2.DayPeriod.MorningRush => DayPeriodMorningRushEn,
            V2.DayPeriod.EveningRush => DayPeriodEveningRushEn,
            V2.DayPeriod.QuietNight => DayPeriodQuietNightEn,
            _ => ""
        };
        // City milestones (Phase 2A: Vietnamese urban classification).
        public const string MilestoneTitle = "Cấp đô thị";
        private static readonly string[] MilestoneNamesVi =
        {
            "Làng nhỏ",
            "Thị trấn",
            "Thị xã",
            "Thành phố loại III",
            "Thành phố loại II",
            "Thành phố loại I",
            "Đô thị đặc biệt"
        };
        private static readonly string[] MilestoneShortNamesVi =
        {
            "Làng nhỏ",
            "Thị trấn",
            "Thị xã",
            "TP loại III",
            "TP loại II",
            "TP loại I",
            "Đô thị ĐB"
        };
        private static readonly string[] MilestoneNamesEn =
        {
            "Small Village",
            "Township",
            "Urban Town",
            "Class-III City",
            "Class-II City",
            "Class-I City",
            "Special Metropolis"
        };
        private static readonly string[] MilestonePerksVi =
        {
            "Mốc khởi đầu xây dựng đô thị",
            "Mở rộng dịch vụ công cộng & bến xe buýt",
            "Đồng bộ Nghĩa trang, Quận & Giao thông công cộng",
            "Đồng bộ Đài hóa thân, Đường sắt & Cảng lớn",
            "Mốc Metro & Đại học",
            "Mốc Sân bay & Khu công nghệ cao",
            "Danh hiệu đô thị cao nhất"
        };

        public static string CityMilestoneName(int tier) =>
            MilestoneNamesVi[System.Math.Clamp(tier, 0, MilestoneNamesVi.Length - 1)];

        public static string CityMilestoneShortName(int tier) =>
            MilestoneShortNamesVi[System.Math.Clamp(tier, 0, MilestoneShortNamesVi.Length - 1)];

        public static string CityMilestoneNameEn(int tier) =>
            MilestoneNamesEn[System.Math.Clamp(tier, 0, MilestoneNamesEn.Length - 1)];

        public static string CityMilestonePerk(int tier) =>
            MilestonePerksVi[System.Math.Clamp(tier, 0, MilestonePerksVi.Length - 1)];

        public static string CityMilestoneTierLabel(int tier)
        {
            int idx = System.Math.Clamp(tier, 0, MilestoneNamesVi.Length - 1);
            return $"Cấp {idx + 1} · {MilestoneNamesVi[idx]}";
        }

        public static string CityMilestoneTierLabelEn(int tier)
        {
            int idx = System.Math.Clamp(tier, 0, MilestoneNamesEn.Length - 1);
            return $"Tier {idx + 1} · {MilestoneNamesEn[idx]}";
        }

        public static string TopBarPeopleSub(int happiness, int tier) =>
            $"{happiness}% · {CityMilestoneShortName(tier)}";

        public static string MilestoneProgressSummary(int tier, int population)
        {
            string currentName = CityMilestoneName(tier);
            if (V2.CityMilestoneV2.TryGetNextTier(tier, out var next))
                return $"{currentName} · {population:N0} / {next.Population:N0} dân · Thưởng tiếp: ${next.Reward:N0}";
            return $"{currentName} · {population:N0} dân · Danh hiệu cao nhất";
        }

        public static string MilestoneNextPerk(int tier)
        {
            if (V2.CityMilestoneV2.TryGetNextTier(tier, out var next))
                return $"Mốc kế tiếp ({CityMilestoneName(next.Tier)}): {CityMilestonePerk(next.Tier)}";
            return CityMilestonePerk(tier);
        }

        public static string MilestoneReachedToast(int tier, int reward)
        {
            int idx = System.Math.Clamp(tier, 0, MilestoneNamesVi.Length - 1);
            string baseMsg = $"Đạt mốc Cấp {idx + 1}: {MilestoneNamesVi[idx]} ({MilestoneNamesEn[idx]})!";
            return reward > 0 ? $"{baseMsg} +${reward:N0}" : baseMsg;
        }

        public const string Pause = "II";
        public const string Speed1 = "1×";
        public const string Speed3 = "3×";

        // Toasts.

        // Main menu and saves.
        public const string GameTitle = "XCity";
        public const string Wordmark = "CITY";
        internal const string MenuContinue = "Tiếp tục";
        internal const string MenuLoadCity = "Tải thành phố";
        internal const string MenuRecentCity = "Thành phố gần nhất";
        internal const string MenuNotifications = "Thông báo";
        internal const string MenuNoNotifications = "Không có thông báo mới.";
        internal const string MenuNoRecentCity = "Tạo thành phố đầu tiên.";
        internal const string MenuEnterCity = "Vào thành phố";
        internal const string MenuDevelopmentBuild = "dev";
        internal static string MenuVersion(string build) => $"XCity · {build}";
        internal static string MenuCityFacts(int population, int money, int day) =>
            $"Dân số {population:N0} · Ngân quỹ ${money:N0}\nNgày {day:N0}";
        public const string NewCity = "Thành phố mới";
        public const string LoadCity = "Tải";
        public const string Settings = "Cài đặt";
        internal const string SettingsControls = "Điều khiển";
        internal const string SettingsGraphics = "Đồ họa";
        internal const string SettingsAudio = "Âm thanh";
        internal const string SettingsGameplay = "Trò chơi";
        internal const string GraphicsQuality = "Chất lượng đồ họa";
        internal const string GraphicsLow = "Thấp";
        internal const string GraphicsMedium = "Trung bình";
        internal const string GraphicsHigh = "Cao";
        internal const string GraphicsUltra = "Cực cao";
        internal static string SettingsFps(int fps) => $"{fps} FPS";
        public const string ReturnToMenu = "Về menu chính";
        public const string Back = "Quay lại";
        public const string Cancel = "Hủy";
        internal const string UiKitTitle = "Thẻ công trình";
        internal const string UiKitRotate = "Xoay";
        internal const string UiKitApply = "Áp dụng";
        internal const string UiKitConfirmTitle = "Xác nhận áp dụng";
        internal const string UiKitConfirmMessage = "Áp dụng các thay đổi đang xem trước?";
        internal static string BuildingCardSize(float widthM, float depthM, bool stacked = false) =>
            (stacked ? "Kích thước:\n" : "Kích thước: ") + $"{FormatDistance(widthM)} × {FormatDistance(depthM)}";
        internal const string BuildCardShore = "Cần vị trí ven bờ";
        internal const string BuildCardVariableSize = "Kích thước theo vùng tô";
        public const string DeleteCity = "Xóa";
        public const string CreateCity = "Tạo thành phố";
        public const string OverwriteCity = "Ghi đè";
        public const string CityName = "Tên thành phố";
        public const string RenameCity = "Đổi tên";
        public const string SaveCityName = "Lưu tên";
        public const string RenameCityFailed = "Không thể đổi tên bản lưu.";
        public const string EmptySlot = "Ô lưu trống";
        public const string SummaryUnavailable = "Chưa đọc được thông tin bản lưu";
        public const string SaveFailed = "Lưu thất bại. Thành phố vẫn đang mở.";
        public const string CreateFailed = "Không thể tạo bản lưu.";
        public const string UnsupportedLot = "Bản lưu có công trình 4 × 4 m không còn được hỗ trợ. Tệp vẫn được giữ nguyên.";
        public const string LoadFailed = "Không thể tải bản lưu hoặc bản dự phòng.";
        public const string DeleteFailed = "Không thể xóa hết dữ liệu ô lưu.";
        public static string DefaultCityName(int slot) => $"Thành phố {slot}";
        // Suggested names for a new city (fictional; real province names left out).
        private static readonly string[] CityNames =
        {
            "Bình Hòa",
            "Tân Lương",
            "Vĩnh Sơn",
            "Minh Phát",
            "Hùng Lâm",
            "Thanh Phong",
            "Trường An",
            "Phú Vinh",
            "Quang Thắng",
            "Nam Hải",
            "Tây Bích",
            "Đông Phú",
            "Kim Long",
            "Hòa Trung",
            "Xuân Lộc",
            "Bảo Thắng",
            "An Ninh",
            "Lạc Thủy",
            "Tiến Hưng",
            "Ngọc Sơn",
            "Phước Điền",
            "Thế Lợi",
            "Hoàng Long",
            "Cẩm Giang",
            "Hải Yên",
            "Phú Định",
            "Minh Đức",
            "Trung Kiên",
            "Đức Thành",
            "Việt Hưng",
            "Khánh Sơn",
            "Phong Hải",
            "Văn Lâm",
            "Tùng Lâm",
            "Trúc Sơn",
            "Hưng Thịnh",
            "Long Hậu",
            "Gia Kiên",
            "Phú Long",
            "Ngọc Hòa",
            "Thái Sơn",
            "Xuân Thành",
            "Quốc Duy",
            "Hoàng Minh",
            "An Phước",
            "Lâm Giang",
            "Thiên Phú",
            "Trường Khánh",
            "Đức Phong",
            "Vũ Quang",
            "Bạch Lâm",
            "Nguyên An",
            "Phát Lộc",
            "Thành Hưng",
            "Quang Vinh",
            "Hải Đăng",
            "Minh Thành",
            "Tùng Phong",
            "Cao Minh",
            "Gia Hưng",
            "Ngọc Lâm",
            "Thái Hòa",
            "Phúc Long",
            "Xuân Hồng",
            "Hưng Long",
            "Văn Sơn",
            "Bình Phát",
            "Hoàng Dương",
            "Quang Hưng",
            "An Lạc",
            "Long Phát",
            "Thiên Long",
            "Trung Phong"
        };
        public static string RandomCityName() => CityNames[new System.Random().Next(CityNames.Length)];
        public static string SlotLabel(int slot) => $"Ô lưu {slot}";
        public static string ConfirmDeleteCity(string name) => $"Xóa bản lưu và bản dự phòng của {name}?";
        public static string ConfirmOverwriteCity(string name) => $"Ghi đè bản lưu của {name}?";
        public static string CitySummary(int population, int money, int day, System.DateTime lastSaved) =>
            $"Dân số: {population:N0}\nNgân sách: ${money:N0}\nNgày {day}\nLần lưu cuối: {lastSaved:dd/MM/yyyy HH:mm}";

        // Build bar.
        public const string View = "Xem";
        internal const string BuildView = "Xem / Di chuyển";
        internal const string BuildResume = "Quay lại xây";
        internal const string PlaceBuildingHintV2 = "Chạm để đặt công trình";
        internal const string PanHintV2 = "Kéo để di chuyển. Chạm để xem thông tin.";
        internal const string BuildViewHint = "Kéo để di chuyển. Bấm Quay lại xây để tiếp tục.";
        internal const string BuildOverlays = "Lớp phủ";
        internal const string HudPowerWarning = "Thiếu điện";
        internal const string HudWaterWarning = "Thiếu nước";
        internal const string HudTrafficWarning = "Kẹt xe";
        internal const string HudWasteWarning = "Rác thải";
        internal const string HudDeathcareWarning = "Xe tang";
        internal const string HudEducationWarning = "Thiếu Giáo dục";
        internal const string HudHealthcareWarning = "Thiếu Y tế";
        internal const string HudPoliceWarning = "Thiếu Cảnh sát";
        internal const string HudFireWarning = "Thiếu Cứu hỏa";
        internal const string HudResidentialServiceTooltip = "Số nhà có người ở ngoài vùng phủ. Chạm để xem khu vực bị ảnh hưởng.";

        internal static string HomeMissingServices(V2.CoverageV2 missing)
        {
            var services = new System.Collections.Generic.List<string>(4);
            if ((missing & V2.CoverageV2.Health) != 0) services.Add("Y tế");
            if ((missing & V2.CoverageV2.Education) != 0) services.Add("Giáo dục");
            if ((missing & V2.CoverageV2.Police) != 0) services.Add("Cảnh sát");
            if ((missing & V2.CoverageV2.Fire) != 0) services.Add("Cứu hỏa");
            return $"Dịch vụ chưa phủ · {string.Join(", ", services)}";
        }

        internal static string HomeHappinessPenalties(V2.HomeHappinessPenalty penalties)
        {
            var reasons = new System.Collections.Generic.List<string>(11);
            if ((penalties & V2.HomeHappinessPenalty.Education) != 0) reasons.Add(HudEducationWarning);
            if ((penalties & V2.HomeHappinessPenalty.Healthcare) != 0) reasons.Add(HudHealthcareWarning);
            if ((penalties & V2.HomeHappinessPenalty.Taxes) != 0) reasons.Add("Thuế cao");
            if ((penalties & V2.HomeHappinessPenalty.Utilities) != 0) reasons.Add("Tiện ích thiếu hoặc nước bẩn");
            if ((penalties & V2.HomeHappinessPenalty.LandValue) != 0) reasons.Add("Giá trị đất thấp");
            if ((penalties & V2.HomeHappinessPenalty.Pollution) != 0) reasons.Add("Ô nhiễm không khí hoặc tiếng ồn");
            if ((penalties & V2.HomeHappinessPenalty.Deathcare) != 0) reasons.Add("Chờ xe tang");
            if ((penalties & V2.HomeHappinessPenalty.Unemployment) != 0) reasons.Add("Thất nghiệp");
            if ((penalties & V2.HomeHappinessPenalty.Traffic) != 0) reasons.Add(HudTrafficWarning);
            if ((penalties & V2.HomeHappinessPenalty.ServiceFunding) != 0) reasons.Add("Ngân sách dịch vụ thấp");
            if ((penalties & V2.HomeHappinessPenalty.Disaster) != 0) reasons.Add("Ảnh hưởng thiên tai");
            if ((penalties & V2.HomeHappinessPenalty.Illness) != 0) reasons.Add("Bệnh chưa được điều trị kịp");
            if ((penalties & V2.HomeHappinessPenalty.Crime) != 0) reasons.Add("Tội phạm trong khu vực");
            return $"Kéo giảm hài lòng · {string.Join(", ", reasons)}";
        }
        internal const string CityFeedTitle = "Tin tức đô thị";
        internal const string CityFeedEmpty = "Chưa có thông báo mới.";
        internal const string BuildRail = "Đường sắt";
        internal const string BuildMetro = "Metro";
        internal const string BuildingZones = "Khu xây dựng";
        internal const string BuildCleanWater = "Nước sạch";
        internal const string BuildWastewater = "Nước thải";
        internal const string BuildHealth = "Y tế";
        internal const string BuildPolice = "Công an";
        internal const string BuildFire = "Cứu hỏa";
        public const string Road = "Đường";
        public const string Bridge = "Cầu";
        public const string Residential = "Nhà ở";
        public const string Commercial = "Thương mại";
        public const string Industrial = "Công nghiệp";
        public const string Education = "Giáo dục";

        internal static string SchoolAges(V2.EducationTierV2 tier) => tier switch
        {
            V2.EducationTierV2.Preschool => "3–5 tuổi",
            V2.EducationTierV2.Primary => "6–11 tuổi",
            V2.EducationTierV2.MiddleSchool => "12–14 tuổi",
            V2.EducationTierV2.HighSchool => "15–17 tuổi",
            _ => "18–24 tuổi"
        };


        internal static string SchoolDescription(int rank) => rank switch
        {
            1 => "Mái ngói, sân gạch",
            2 => "Khối lớp học và sân thể thao",
            3 => "Mặt kính, mái xanh",
            _ => ""
        };

        internal const string PreschoolLevel = "Mầm non";
        internal const string PrimarySchoolLevel = "Tiểu học";
        internal const string MiddleSchoolLevel = "THCS";
        internal const string HighSchoolLevel = "THPT";
        internal const string UniversityLevel = "Đại học";

        internal static string SchoolName(BuildingModel model) => model switch
        {
            BuildingModel.Preschool => "Trường mầm non phổ thông",
            BuildingModel.UrbanPreschool => "Trường mầm non đô thị",
            BuildingModel.ModernPreschool => "Trường mầm non hiện đại",
            BuildingModel.PrimarySchool => "Trường tiểu học phổ thông",
            BuildingModel.UrbanPrimarySchool => "Trường tiểu học đô thị",
            BuildingModel.ModernPrimarySchool => "Trường tiểu học hiện đại",
            BuildingModel.MiddleSchool => "Trường THCS",
            BuildingModel.UrbanMiddleSchool => "Trường THCS đô thị",
            BuildingModel.HighSchool => "Trường THPT",
            BuildingModel.UrbanHighSchool => "Trường THPT đô thị",
            BuildingModel.ModernHighSchool => "Trường THPT hiện đại",
            BuildingModel.University => "Đại học công lập",
            BuildingModel.UrbanUniversity => "Đại học đô thị",
            BuildingModel.ModernUniversity => "Đại học hiện đại",
            _ => Education
        };

        public const string Services = "Dịch vụ";
        public const string Parks = "Công cộng";
        internal const string CustomPark = "Công viên";
        public const string SmallPark = "Công viên nhỏ";
        public const string Plaza = "Quảng trường";
        public const string LargePark = "Công viên lớn";
        public const string FestivalStage = "Sân khấu lễ hội biển";
        public const string LandValue = "Giá đất";
        public const string Utilities = "Tiện ích";
        internal const string DieselPlant = "Nhà máy điện diesel";
        internal const string CoalPlant = "Nhà máy điện than";
        internal const string FusionPlant = "Nhà máy điện nhiệt hạch";
        internal const string SmallWaterPump = "Máy bơm nước nhỏ";
        internal const string SewageStation = "Trạm xử lý nước thải";
        internal const string StarterSewageSize = "16 × 12 m";
        internal const string StandardSewageSize = "24 × 16 m";
        internal const string SewageSizes = "16×12 / 24×16 m";
        internal const string LargeWaterPump = "Máy bơm nước lớn";
        internal const string WastewaterWorks = "Nhà máy xử lý nước thải";
        internal const string ForestryDepot = "Trạm khai thác gỗ";
        internal const string NeedsRealTerrain = "Dành cho bản đồ địa hình thật";
        internal const string BuildingNeedsForest = "Cần đặt gần rừng đất liền";
        internal const string ForestStockLabel = "Gỗ có thể khai thác";
        internal const string NaturalWindCapacity = "Công suất theo vị trí";
        internal const string FarmSoilQuality = "Độ màu mỡ";
        internal const string OreSurveySite = "Vùng khảo sát quặng";
        internal const string RailOutsideApproach = "Hành lang ray ra ngoài bản đồ";
        internal const string WindCapacityNote = "Công suất thực tế phụ thuộc cao độ và độ thoáng của vị trí";
        internal const string UtilityOutput = "Công suất";
        internal static string FormatPower(long kw) =>
            kw >= 1000 ? $"{kw / 1000m:0.###} MW" : $"{kw:N0} kW";

        internal static string FormatWater(long m3h) => $"{m3h:N0} m³/h";

        internal static string FormatUtilityAmount(UtilityKind kind, long amount) => kind switch
        {
            UtilityKind.Power => FormatPower(amount),
            UtilityKind.Water or UtilityKind.Sewage => FormatWater(amount),
            _ => $"{amount:N0} đơn vị/lượt"
        };

        internal static string FormatUtilityPair(UtilityKind kind, long used, long capacity) => kind switch
        {
            UtilityKind.Power => capacity >= 1000
                ? $"{used / 1000m:0.###}/{capacity / 1000m:0.###} MW"
                : $"{used:N0}/{capacity:N0} kW",
            UtilityKind.Water or UtilityKind.Sewage => $"{used:N0}/{capacity:N0} m³/h",
            _ => $"{used:N0}/{capacity:N0} đơn vị/lượt"
        };

        internal static string UtilityUsage(UtilityKind kind, int capacity, int? used = null)
        {
            string name = kind switch
            {
                UtilityKind.Power => "Cấp điện",
                UtilityKind.Water => "Cấp nước",
                UtilityKind.Sewage => "Xử lý nước thải",
                _ => "Thu gom rác"
            };
            return used.HasValue
                ? $"{name} {FormatUtilityPair(kind, used.Value, capacity)}"
                : $"{name} {FormatUtilityAmount(kind, capacity)}";
        }

        private static string Line(string name, UtilityKind kind, long used, long capacity) =>
            $"{name} {FormatUtilityPair(kind, used, capacity)} · Dư {FormatUtilityAmount(kind, System.Math.Max(0, capacity - used))}";

        internal const string UtilityModuleInstalled = "Đã lắp mô-đun mở rộng";
        internal static string UtilityModulePurchase(BuildingModel model, int cost) =>
            (model == BuildingModel.LargeWaterPump ? "Thêm cụm bơm" : "Thêm bể lắng") + $" · ${cost:N0}";

        internal static string UtilityDiagnosis(UtilityIssue issue) => issue switch
        {
            UtilityIssue.Road => "Chưa nối với đường",
            UtilityIssue.Power => "Công trình mất điện",
            UtilityIssue.Intake => "Thiếu nguồn nước tại cửa hút",
            UtilityIssue.PollutedWater => "Nguồn nước bị ô nhiễm",
            UtilityIssue.Capacity => "Đã dùng hết công suất",
            _ => ""
        };
        public const string OverlayOff = "Tắt lớp phủ";
        public const string Map = "Bản đồ";
        public const string Bulldoze = "Phá bỏ";
        public const string PowerPlant = "Nhà máy điện";
        public const string Power = "Điện";
        public const string Environment = "Môi trường";
        internal const string PollutedWaterOverlay = "Nước ô nhiễm";
        public const string WaterSupply = "Nước";
        public const string Happiness = "Hài lòng";
        public const string Traffic = "Giao thông";
        internal const string Overpass = "Cầu vượt";
        internal const string AvenueOverpass = "Cầu vượt đại lộ";
        internal static string AvenueOverpassHint => $"Kéo {FormatMapDistance(CityBuildRules.OverpassLength)} dọc đại lộ 4 làn, đặt ngã tư ở giữa";
        internal static string OverpassHint => $"Kéo thẳng {FormatMapDistance(CityBuildRules.OverpassLength)} qua một đường vuông góc ở giữa";

        internal const string Sidewalk = "Vỉa hè";

        public const string RoadEditSolid = "Vạch liền";
        public const string RoadEditDashed = "Vạch đứt";
        internal const string RoadEditBusBay = "Vịnh dừng xe buýt";
        public const string RoadEditLeft = "Cấm rẽ trái";
        internal const string RoadEditKindButton = "Loại đường";
        internal const string CreateRoute = "Tạo tuyến";
        internal const string YardFull = "Công trình này đã có đủ 4 bãi";
        internal const string RailYardTapV2 = "Chạm vào ga tàu để thêm bãi xếp dỡ hàng (tối đa 4)";
        internal const string PortYardTapV2 = "Chạm vào cảng hàng để thêm bãi container (tối đa 4)";
        internal static string YardAdded(int count) => $"Đã thêm bãi · hiện có {count} bãi";
        internal const string UndoLastStop = "Hoàn tác ga vừa chọn";
        internal const string RailNeedsConnection = "Các ga chưa được nối thông trên mạng đường sắt.";
        internal const string RailTooManyStops = "Tuyến đường sắt vượt quá tối đa 12 ga dừng.";

        internal static string RailRouteIssue(V2.RailRoutePlanIssue issue) => issue switch
        {
            V2.RailRoutePlanIssue.NoRailConnection => RailNeedsConnection,
            V2.RailRoutePlanIssue.TooManyStops => RailTooManyStops,
            _ => RouteNeedsStop(V2.TransitModeV2.RailPassenger)
        };

        internal static string RailRouteIssueEnglish(V2.RailRoutePlanIssue issue) => issue switch
        {
            V2.RailRoutePlanIssue.NoRailConnection => "Stations are not connected by rail track.",
            V2.RailRoutePlanIssue.TooManyStops => "Rail route exceeds the 12-station limit.",
            _ => "Tap at least 2 rail stations"
        };

        internal static string RouteNeedsStop(V2.TransitModeV2 mode) => mode switch
        {
            V2.TransitModeV2.Bus => "Chạm dọc đường phố để đặt ít nhất 2 trạm buýt",
            V2.TransitModeV2.Tram => "Chạm dọc đại lộ có ray xe điện để đặt ít nhất 2 trạm",
            V2.TransitModeV2.Metro => "Chạm ít nhất 2 ga metro",
            V2.TransitModeV2.Ferry => "Chạm ít nhất 2 bến phà hoặc bến cảng",
            V2.TransitModeV2.RailFreight => "Chạm ít nhất 2 ga tàu hoặc cảng hàng",
            _ => "Chạm ít nhất 2 ga tàu"
        };
        internal static string RouteName(V2.TransitModeV2 mode, int number) => mode switch
        {
            V2.TransitModeV2.Bus => $"Tuyến buýt {number}",
            V2.TransitModeV2.Tram => $"Tuyến xe điện {number}",
            V2.TransitModeV2.Metro => $"Tuyến metro {number}",
            V2.TransitModeV2.Ferry => $"Tuyến phà {number}",
            V2.TransitModeV2.RailFreight => $"Tàu hàng {number}",
            _ => $"Tàu khách {number}"
        };
        internal static string RoadReviewV2(int cost, float length, float elevation, V2.RoadSnapKind snap, bool? highwayExit = null) =>
            (highwayExit == true ? "Lối ra cao tốc · " : highwayExit == false ? "Lối vào cao tốc · " : "") +
            $"${cost:N0} · Dài {length:0} m · Cao độ {elevation:+0;-0;0} m · {Snap(snap)}";

        internal static string RouteQuote(int stops, int cost, int monthly) => $"{stops} điểm dừng · ${cost:N0} · vận hành ${monthly:N0}/tháng";
        internal static string RouteCreated(string name) => $"Đã mở {name}";
        internal static string RouteDepotNotice(V2.BusDepotStatus status) => status switch
        {
            V2.BusDepotStatus.NoDepot => "Tuyến chưa có bến xe. Xe buýt xuất phát và kết thúc ở điểm dừng.",
            V2.BusDepotStatus.Waiting => "Tuyến chờ bến xe. Các bến kết nối với tuyến đang hết chỗ.",
            _ => ""
        };
        internal static string RoadEditSummaryV2(string kind, bool solid, bool noLeft, bool busBay, bool keepCorner, int price, bool oneWay, bool reversed, bool openMedian = false) =>
            $"{kind} · {(solid ? RoadEditSolid : RoadEditDashed)}{(openMedian ? " · " + RoadEditMedianOpen : "")}{(noLeft ? " · " + RoadEditLeft : "")}" +
            $"{(busBay ? " · " + RoadEditBusBay : "")}{(keepCorner ? " · " + KeepCorner : "")} · ${price:N0}" +
            (oneWay ? (reversed ? " ←" : " →") : "");
        public const string TrafficLight = "Đèn giao thông";
        internal const string InvalidTrafficLightJunction = "Cần nút giao có ít nhất ba nhánh đường xe chạy.";
        internal static string TrafficLightReview(bool remove, int price, bool affordable) => remove ? "Tháo đèn giao thông · Miễn phí" :
            affordable ? $"Lắp đèn giao thông · ${price:N0}" : $"Lắp đèn giao thông · Cần ${price:N0}";
        public const string TrafficLightHint = "Chạm ngã tư hoặc ngã ba để lắp hay tháo đèn";
        public const string BusStop = "Trạm xe buýt";
        public const string BusDepot = "Depot xe buýt";
        public const string ParkingLot = "Bãi đỗ xe";
        public const string ParkingGarage = "Nhà để xe nhiều tầng";
        public const string ParkingGarageEnglish = "Multi-Story Parking Garage";
        public const string ParkingGarageDescription = "Bốn tầng đỗ xe và một tầng mái lộ thiên, có cổng vào và cổng ra riêng.";
        public const string ParkingGarageDescriptionEnglish = "Four sheltered parking levels and an open rooftop deck with separate entrance and exit.";
        public static string ParkingGarageSpaces(int capacity) => $"Sức chứa {capacity} phương tiện";
        public const string BuildDeathcare = "Tang lễ";
        public const string BuildDeathcareEnglish = "Deathcare";
        public const string Cemetery = "Công viên nghĩa trang";
        public const string CemeteryEnglish = "Memorial Cemetery";
        public const string CemeteryDescription = "Công viên tưởng niệm yên bình, tiếp nhận an táng và điều phối xe tang trong khu vực.";
        public const string CemeteryDescriptionEnglish = "Peaceful memorial park providing burial plots and dispatching hearses across the district.";
        public const string Crematorium = "Nhà tang lễ & Đài hóa thân";
        public const string CrematoriumEnglish = "Crematorium";
        public const string CrematoriumDescription = "Cơ sở hỏa táng hiện đại xử lý liên tục mỗi ngày, không đầy mộ phần.";
        public const string CrematoriumDescriptionEnglish = "Modern cremation facility with continuous daily processing capacity.";
        public static string CemeteryCapacityStat(int plots) => $"Sức chứa {plots:N0} mộ phần";
        public static string CrematoriumCapacityStat(int daily) => $"Công suất {daily:N0} ca/ngày";
        public const string InspectorCemeteryPlots = "Mộ phần";
        public const string InspectorCrematoriumMetric = "Ca/ngày";
        public static string InspectorCemeteryOccupancy(int buried, int capacity) => $"Đã an táng {buried:N0}/{capacity:N0}";
        public static string InspectorCrematoriumDaily(int processed, int capacity) => $"Hỏa táng hôm nay {processed:N0}/{capacity:N0}";
        public static string InspectorActiveHearses(int active, int max) => $"Xe tang hoạt động {active}/{max}";
        public static string InspectorWaitingForHearse(int count) => $"Chờ xe tang: {count:N0}";
        public static string OverviewDemographics(int births, int deaths, int arrivals) =>
            $"Sinh +{births:N0} · Tử -{deaths:N0} · Nhập cư +{arrivals:N0} / ngày";
        public static string OverviewWaitingForHearse(int count) => $"Chờ xe tang ({count:N0})";
        internal static string DepotCapacity(int routes) => $"Tối đa {routes} tuyến";
        public const string MetroStation = "Ga metro";
        public const string RailTrack = "Đường ray";
        internal const string Agriculture = "Nông nghiệp";
        internal const string FarmSoils = "Đất nông nghiệp";
        internal const string FarmExpand = "Mở rộng ruộng";
        internal const string FarmIncome = "Thu nông sản";
        public const string RiceFarm = "Trang trại lúa";
        public const string VegetableFarm = "Trang trại rau";
        public const string FarmWarehouse = "Kho nông sản";
        public const string RiceMill = "Xưởng xay lúa";
        internal const string RailStationSmallSign = "GA NHỎ";
        internal const string RailStationLargeSign = "GA LỚN";
        internal const string RailStationFreightSign = "GA HÀNG";
        internal const string RailPassengerWingSmallSign = "KE I";
        internal const string RailPassengerWingLargeSign = "KE II";
        public const string RailStation = "Ga nhỏ";
        public const string LargeRailStation = "Ga lớn";
        internal const string FreightRailStation = "Ga tàu hàng";
        internal static string EntityActionHint(bool field) =>
            field ? "Kéo vẽ ranh ruộng rồi bấm Áp dụng" : "Chạm cạnh trường để đặt dãy lớp rồi bấm Áp dụng";
        internal const string RailYard = "Bãi container";
        internal static string RailYardHint => $"Bãi {MapDimensions(2, 2)} cần chung cạnh với ga hàng hoặc bãi đã nối với ga.";
        internal const string PortYard = "Bãi container cảng";
        internal static string PortYardHint => $"Bãi {MapDimensions(3, 3)} chứa 32 container. Đặt chung cạnh với cảng hàng hoặc bãi đã nối cảng.";
        public const string PassengerTrain = "Tuyến tàu khách";
        public const string FreightTrain = "Tuyến tàu hàng";
        public const string RailFares = "Tiền vé tàu hỏa";
        public const string RailOperations = "Vận hành tàu hỏa";
        public const string RailTrackHint = "Kéo để đặt ray trên đất trống, kể cả ở dốc";
        internal const string DoubleRailTrack = "Ray đôi";
        internal const string InvalidRailTrack = "Kiểm tra hai đầu nối, đường bộ và khoảng chạy tàu qua các ô ga.";
        public const string DoubleRailHint = "Kéo để đặt hai ray song song · đảo chiều kéo để đổi bên";
        public static string RailStationHint => $"Ga nhỏ ({MapDimensions(10, 9)}). Đặt sảnh sát vỉa hè, kéo ray dọc sau ga. Chừa mặt đường bên cạnh cho kho và cổng xe hàng.";
        public static string LargeRailStationHint => $"Ga lớn ({MapDimensions(10, 5)}). Phục vụ cả tàu khách và tàu hàng, nhiều ô mở rộng sân ga, kho hàng và bãi container.";
        public const string AirTransport = "Hàng không";
        public const string RegionalAirport = "Sân bay khu vực";
        public const string AirportRevenue = "Doanh thu hàng không";
        public const string AircraftFlight = "Chuyến bay thương mại";
        public static string AirportCapacityStat(int passengers, int cargo) => $"{passengers:N0} khách · {cargo:N0} hàng/chu kỳ";
        public static string RegionalAirportHint => $"Sân bay khu vực ({MapDimensions(36, 18)}). Đón khách du lịch liên vùng, tăng doanh thu thương mại lân cận và xuất khẩu hàng công nghệ cao.";
        public const string RailRouteHint = "Chạm lần lượt ít nhất hai ga tàu hỏa";
        public const string MetroTunnel = "Đường hầm metro";
        public const string MetroTunnelHint = "Kéo để đào đường hầm metro ngầm (-8m) xuyên dưới đường bộ và sông";
        public const string UndergroundView = "Lòng đất";
        public const string MetroRoutes = "Tuyến metro";
        public const string PublicTransit = "Giao thông công cộng";
        public const string MetroRouteHint = "Chạm lần lượt ít nhất hai ga";
        public const string MetroFares = "Tiền vé metro";
        public const string MetroOperations = "Vận hành metro";
        public const string BusTransit = "Xe buýt";
        public const string BusRoutes = "Tuyến xe buýt";
        public const string BusRouteHint = "Chạm lần lượt các trạm để tạo tuyến";
        public const string BusFares = "Tiền vé xe buýt";
        public const string BusOperations = "Vận hành xe buýt";
        public const string BusConfirmDelete = "Chạm lại để xóa";
        public const string CustomNeighborhoodPark = "Công viên khu phố";
        public const string CustomPlaza = "Quảng trường tự vẽ";
        internal const string CustomPlazaHintV2 = "Kéo để vẽ viền quảng trường, thả tay để xây. Quảng trường không được đè lên đường.";
        public static string CustomParkHint => $"Kéo tô vùng liền nhau từ {MapArea(1)} đến {MapArea(CityBuildRules.MaxCustomParkArea)}, có mép giáp đường.";
        internal static string CustomParkUnitStats(int cost, int upkeep) => $"Mỗi {MapArea(1)} · Giá ${cost:N0} · Duy trì ${upkeep:N0}";

        public const string TrafficUnavailable = "Chưa có dữ liệu";

        public static string TrafficLoad(int percent) => $"Tải đường {percent}%";
        public const string WorldMap = "Toàn bản đồ";
        public const string Close = "Đóng";
        public const string Locked = "Khóa";
        internal const string InspectorElectricity = "Có điện";
        internal const string InspectorWater = "Có nước";
        internal const string InspectorRoad = "Nối đường";
        internal const string InspectorResidents = "Dân cư";
        internal static string InspectorCapacity(string metric, int occupied, int capacity) => $"{metric} · {occupied:N0}/{capacity:N0}";
        internal static string InspectorLevel(string kind, int level) => level > 0 ? $"{kind} · Cấp {level}" : kind;
        internal static string InspectorBuildingType(CellType type) => type switch
        {
            CellType.Residential => Residential,
            CellType.Commercial => Commercial,
            CellType.Industrial => Industrial,
            CellType.School => Education,
            CellType.FarmField => FarmField,
            _ => Services
        };
        internal static string InspectorBuildingName(in V2.BuildingEntity building)
        {
            if (building.ExtensionKind != V2.BuildingExtensionKind.None) return CampusKind(building.ExtensionKind);
            if (BuildingCatalog.IsStarterSewage(building.Model, building.Width, building.Depth))
                return SewageStation + " · " + StarterSewageSize;
            if (building.Model == BuildingModel.SewagePlant && building.Width == 24 && building.Depth == 16)
                return SewageStation + " · " + StandardSewageSize;
            if (building.IsSmallIndustrialWorkshop) return SmallIndustrialWorkshopName(building.Model, building.Style);
            var name = BuildingCatalog.Get(building.Model).Name;
            if (!string.IsNullOrEmpty(name)) return name;
            var type = InspectorBuildingType(building.Type);
            return V2.UtilitiesV2.IsZone(building.Type) ? $"{type} · {Density((V2.ZoneDensity)building.Density)}" : type;
        }
        internal static string InspectorFleetCapacity(int capacity) => $"Đội xe tối đa: {capacity:N0}";
        internal static string InspectorWasteFleet(int deployed, int total) => $"Xe rác đang hoạt động: {deployed:N0}/{total:N0}";

        public const string InfoTitle = "Thông tin ô";
        public const string FocusInspectedCell = "Xem gần";
        internal const string RemoveExtensionFirst = "Hãy phá phần mở rộng trước khi phá công trình chính.";
        internal static string UtilityOutputValue(int output) => $"{output}%";
        internal const string InspectorPin = "Ghim";
        internal const string InspectorUnpin = "Bỏ ghim";
        internal const string InspectorBack = "Quay lại";
        internal const string InspectorBuildRoad = "Xây đường";
        internal const string AgeOverlay = "Độ tuổi";
        internal const string StatsAgeTitle = "Cơ cấu độ tuổi";
        internal static string TrendMetricValue(int value, int metric) => metric switch
        {
            V2.DailyHistoryV2.MetricFunds => $"${value:N0}",
            V2.DailyHistoryV2.MetricNetIncome => value >= 0 ? $"+${value:N0}" : $"-${System.Math.Abs((long)value):N0}",
            V2.DailyHistoryV2.MetricTrafficFlow => $"{value:N0}%",
            _ => value.ToString("N0")
        };
        internal static string AgeCityBreakdown(int children, int workers, int seniors)
        {
            int total = children + workers + seniors;
            if (total <= 0) return "Chưa có cư dân";
            int cPct = children * 100 / total;
            int sPct = seniors * 100 / total;
            int wPct = 100 - cPct - sPct;
            return $"Trẻ {children:N0} ({cPct}%) · LĐ {workers:N0} ({wPct}%) · Cao tuổi {seniors:N0} ({sPct}%)";
        }

        public static string UnlockAt(int population) => $"Mở ở {population.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))} dân";
        public static string Unlocked(string names) => $"Đã mở khóa: {names}";
        internal const string PricePrefix = "Chi phí: ";
        public static string Price(int amount, bool perCell) => perCell ? $"Chi phí: ${amount:N0}/{MapArea(1)}" : $"Chi phí: ${amount:N0}";
        public static string BridgePrice(int water, int bank) => $"Chi phí qua nước: ${water:N0}/{FormatMapDistance(1)}\nĐầu cầu mới: ${bank:N0}/{FormatMapDistance(1)}";
        public static string Upkeep(int amount) => $"Duy trì: ${amount:N0}/lượt";
        public static string ParkHappiness(int points) => $"{Happiness}: +{points}";
        public static string Radius(int cells) => RadiusMeters(cells * CityBuildRules.MetersPerCell);
        internal static string RadiusMeters(float meters) => $"Bán kính: {FormatDistance(meters)}";
        public static string Seats(int seats) => $"Học sinh: {seats:N0} chỗ";

        // UI Toolkit PR 5: menus
        internal static string MapDimensions(float metres) => $"{metres / 1000f:0.##} × {metres / 1000f:0.##} km";
        internal const string WorldMapHint = "Chạm vào bản đồ để đến nơi đó";
        // UI Toolkit PR 6: panels
        internal const string SettingsDetailDistance = "Tầm nhìn chi tiết";
        internal const string SettingsDetailDistanceHint = "Tầm nhìn càng xa sẽ tốn thêm RAM và GPU trên thiết bị di động";
        internal static string SettingsMeters(int meters) => $"{meters} m";
        internal const string SettingsFrameRate = "Tốc độ khung hình";
        internal const string SettingsFrameRateHint = "Cao hơn thì mượt hơn nhưng nóng máy và tốn pin hơn";
        internal const string SettingsFpsCounter = "Hiện FPS";
        internal const string SettingsNightParking = "Xe đỗ ban đêm";
        internal const string SettingsNightParkingLow = "Luôn tắt ở đồ họa Thấp";
        internal const string SettingsQuickBuild = "Xây nhanh";
        internal const string SettingsWeather = "Thời tiết";
        internal static readonly string[] OffOn = { "Tắt", "Bật" };
        internal static readonly string[] SettingsWeatherModes = { "Tự động", "Luôn nắng" };
        internal const string TransitTab = "Vận tải";
        internal const string TransitEmpty = "Chưa có tuyến công cộng nào. Hãy tạo tuyến xe buýt, metro, tàu hỏa hoặc phà từ thanh xây dựng.";
        internal const string TransitHeaderRoute = "Tuyến";
        internal const string TransitHeaderVehicles = "Số xe";
        internal const string TransitVehiclesAuto = "Tự động";
        internal static string TransitVehiclesCount(int target) => target <= 0 ? TransitVehiclesAuto : $"{target} xe";
        internal static string TransitModeLabel(V2.TransitModeV2 mode) => mode switch
        {
            V2.TransitModeV2.Bus => "Xe buýt",
            V2.TransitModeV2.Tram => "Xe điện",
            V2.TransitModeV2.Metro => "Metro",
            V2.TransitModeV2.Ferry => "Phà",
            V2.TransitModeV2.RailFreight => "Tàu hàng",
            _ => "Tàu khách"
        };
        internal static string TransitModeLabelEnglish(V2.TransitModeV2 mode) => mode switch
        {
            V2.TransitModeV2.Bus => "Bus",
            V2.TransitModeV2.Tram => "Tram",
            V2.TransitModeV2.Metro => "Metro",
            V2.TransitModeV2.Ferry => "Ferry",
            V2.TransitModeV2.RailFreight => "Freight Rail",
            _ => "Passenger Rail"
        };
        internal static string TransitRouteSummary(V2.TransitModeV2 mode, int stops, int riders, int revenue) =>
            $"{TransitModeLabel(mode)} · {stops:N0} trạm · {riders:N0} khách · ${revenue:N0}";
        internal static string TransitRouteSummary(V2.TransitModeV2 mode, int stops, int riders, int revenue, int waiting, int onboard) =>
            $"{TransitModeLabel(mode)} · {stops:N0} trạm · Chờ {waiting:N0} · Trên xe {onboard:N0} · {riders:N0} khách · ${revenue:N0}";
        internal static string TransitRouteSummaryEnglish(V2.TransitModeV2 mode, int stops, int riders, int revenue, int waiting, int onboard) =>
            $"{TransitModeLabelEnglish(mode)} · {stops:N0} stops · Waiting {waiting:N0} · Onboard {onboard:N0} · {riders:N0} riders · ${revenue:N0}";
        internal static string TransitStopWaiting(int waiting) => $"Đang chờ: {waiting:N0} khách";
        internal static string TransitStopWaitingEnglish(int waiting) => $"Waiting: {waiting:N0} riders";
        internal static string TransitOnboardCount(int onboard) => $"Trên xe: {onboard:N0} khách";
        internal static string TransitOnboardCountEnglish(int onboard) => $"Onboard: {onboard:N0} riders";
        internal static string TransitManagerTotals(int waiting, int onboard) => $"Đang chờ: {waiting:N0} · Trên xe: {onboard:N0}";
        internal static string TransitManagerTotalsEnglish(int waiting, int onboard) => $"Waiting: {waiting:N0} · Onboard: {onboard:N0}";
        internal const string TransitChangeColor = "Đổi màu";
        internal const string TransitFocusRoute = "Xem";
        internal const string TransitDeleteRoute = "Xóa";
        internal static string TransitRouteDeleted(string name) => $"Đã xóa {name}";
        internal static readonly string[] BudgetTabs = { Budget, Policies, Statistics, TransitTab };
        internal static string BudgetTotal(string name, int amount) => $"{name} ${amount:N0}";
        internal static string TaxIncentiveLoss(int amount) => $"{TaxIncentive} −${amount:N0}";
        internal static string StatsSorted(string column, bool descending) => $"{column} {StatsTrend(descending ? -1 : 1)}";
        // Completed upgrades & campus badges

        // Collapsible right info panel & City Overview mode
        internal const string OverviewTitle = "Tổng quan thành phố";
        internal const string OverviewUtilitiesSection = "Tiện ích";
        internal const string OverviewTrafficSection = "Giao thông & Vận tải";
        internal const string OverviewPopulationSection = "Dân cư & Việc làm";
        internal const string OverviewEconomySection = "Kinh tế";
        internal const string OverviewAtmosphereSection = "Thời tiết & Âm nhạc";
        internal const string OverviewPower = "Điện";
        internal const string OverviewWater = "Nước";
        internal const string OverviewSewage = "Thoát nước";
        internal const string OverviewGarbage = "Rác thải";
        internal static string OverviewUtilityRatio(long supply, long demand, string unit) => $"{supply:N0} / {demand:N0}{unit}";
        internal static string OverviewTrafficFlow(int percent) => $"Lưu thông: {percent}%";
        internal static string OverviewActiveVehicles(int total, int cars, int bikes, int freight, int buses) =>
            $"Xe hoạt động: {total:N0} (Ô tô {cars:N0} · Xe máy {bikes:N0} · Hàng {freight:N0} · Buýt {buses:N0})";
        internal static string OverviewCongestedRoads(int count) => $"Đường ùn tắc: {count:N0}";
        internal static string OverviewTransitRidership(int riders) => $"Khách công cộng: {riders:N0}";
        internal static string CarTripsShiftedToBus(int trips) => $"Chuyến ô tô chuyển sang buýt: {trips:N0}";
        internal static string OverviewHousingOccupancy(int pop, int capacity) => $"Nhà ở: {pop:N0} / {capacity:N0}";
        internal static string OverviewJobsRatio(int filled, int available) => $"Việc làm: {filled:N0} / {available:N0}";
        internal static string OverviewHappiness(int percent) => $"Hạnh phúc: {percent}%";
        internal static string OverviewTopNeed(string need) => $"Ưu tiên: {need}";
        internal const string OverviewNeedNone = "Thành phố ổn định";
        internal const string OverviewNeedJobs = "Thiếu việc làm";
        internal const string OverviewNeedHousing = "Thiếu nhà ở";
        internal static string OverviewEconomyLine(int income, int spending, int net) =>
            $"Thu: +${income:N0} · Chi: -${spending:N0}\nRòng: {(net >= 0 ? "+" : "-")}${System.Math.Abs(net):N0}/lượt";
        internal static string OverviewTopExpense(string category, int amount) => $"Chi lớn nhất: {category} (${amount:N0})";
        internal const string OverviewExpenseTransit = "Vận tải công cộng";
        internal const string OverviewExpenseOther = "Khác & Chính sách";
        internal const string OverviewExpenseLoan = "Trả nợ vay";
        internal const string OverviewOpenTooltip = "Mở bảng thông tin";
        internal const string OverviewCloseTooltip = "Thu gọn bảng thông tin";

        // Building Inspector rich stats & coverage
        internal const string InspectorSewage = "Thoát nước";
        internal const string InspectorGarbage = "Thu gom rác";
        internal const string InspectorMissingGarbage = "Thiếu thu rác";
        internal const string InspectorWorkers = "Việc làm";
        internal static string InspectorHappinessValue(int value) => $"Hạnh phúc: {value}%";
        internal static string InspectorStressWarning(int stress) => $"Áp lực nhà ở: {stress}/3";
        internal static string InspectorLandValue(int value) => $"Giá đất: {value:N0}";
        internal static string InspectorUpkeepPerCycle(int amount) => $"Bảo trì: -${amount:N0}/lượt";
        internal static string InspectorTaxPerCycle(int amount) => $"Thuế ước tính: +${amount:N0}/lượt";
        internal const string InspectorCoverageHeader = "Dịch vụ lân cận";
        internal const string CoverageHealth = "Y tế";
        internal const string CoverageEducation = "Giáo dục";
        internal const string CoverageFire = "PCCC";
        internal const string CoveragePolice = "Công an";
        internal const string CoveragePark = "Công viên";

        // Road Inspector rich stats & feature chips
        internal static string RoadSpeedSubtitle(float lengthM, float speedKmh) =>
            $"{FormatDistance(lengthM)} · {System.Math.Round(speedKmh):N0} km/h";
        internal static string RoadTrafficLoad(int percent) => $"Tải giao thông: {percent}%";
        internal static string RoadActiveVehicles(int count) => $"Xe trên đoạn: {count:N0}";
        internal const string RoadChipCurbParking = "Đỗ xe lề";
        internal const string RoadChipBusLane = "Làn buýt";
        internal const string RoadChipBusBay = "Vịnh xe buýt";
        internal const string RoadChipOpenMedian = "Quay đầu 16m";
        internal const string RoadChipNoLeftTurn = "Cấm rẽ trái";
        internal const string RoadChipTrafficLight = "Đèn giao thông";

        // Build Bar card capacity & rich (i) detail sheet
        internal static string BuildCardPowerOutput(int kw) => $"Công suất: {kw:N0} kW";
        internal static string BuildCardWaterOutput(int m3h) => $"Công suất: {m3h:N0} m³/h";
        internal static string BuildCardGarbageOutput(int cap) => $"Xử lý: {cap:N0} rác";
        internal static string BuildCardResidents(int count) => $"Sức chứa: {count:N0} dân";
        internal static string BuildCardJobs(int count) => $"Việc làm: {count:N0}";
        internal static string BuildCardStudents(int seats) => $"Sức chứa: {seats:N0} chỗ";
        internal static string BuildCardDepotRoutes(int routes) => $"Sức chứa: {routes:N0} tuyến";
        internal static string BuildCardServiceRadius(float meters, int vehicles) =>
            vehicles > 0 ? $"Phạm vi: {System.Math.Round(meters):N0} m · {vehicles} xe" : $"Phạm vi: {System.Math.Round(meters):N0} m";
        internal static string BuildCardParkSummary(int bonus, float meters) => $"Hạnh phúc +{bonus} · {System.Math.Round(meters):N0} m";
        internal static string BuildCardParkingRadius(float meters) => $"Phạm vi đỗ: {System.Math.Round(meters):N0} m";
        internal static string BuildDetailRole(string role) => $"Vai trò: {role}";
        internal static string BuildDetailPowerDemand(int kw) => $"Tiêu thụ điện: {kw:N0} kW";
        internal static string BuildDetailWaterDemand(int m3h) => $"Tiêu thụ nước: {m3h:N0} m³/h";
        internal static string BuildDetailPollutionAir(int level) => $"Ô nhiễm không khí: {level}";
        internal static string BuildDetailNoise(int level) => $"Tiếng ồn: {level}";
        internal static string BuildDetailWaterPollution(int level) => $"Ô nhiễm nước: {level}";
        internal const string BuildDetailRequiresRoad = "Yêu cầu: Cần sát đường";
        internal const string BuildDetailRequiresShore = "Yêu cầu: Cần ven sông/biển";
        internal const string FestivalStageSchedule = "Biểu diễn 19:00–02:00, cả ngày trong lễ hội thành phố.";
        internal static string FestivalStageNoise(int meters) => $"Khi biểu diễn, tiếng ồn ảnh hưởng đến nhà ở trong khoảng {meters} m.";

        // Rail stock catalog & station upgrade
        public static string RailStockName(RailStockId id) => id switch
        {
            RailStockId.LocomotiveShunter => "Đầu máy dồn",
            RailStockId.LocomotiveDiesel => "Đầu máy diesel",
            RailStockId.LocomotiveElectric => "Đầu máy điện",
            RailStockId.PassengerHardSeat => "Toa khách Ghế cứng",
            RailStockId.PassengerSoftAc => "Toa khách Ghế mềm điều hòa",
            RailStockId.PassengerSleeper => "Toa khách Giường nằm",
            RailStockId.FreightOpen => "Toa hàng Toa hở",
            RailStockId.FreightTanker => "Toa hàng Toa xi téc",
            RailStockId.FreightContainer => "Toa hàng Toa container",
            _ => "Đầu máy / Toa tàu"
        };

        public static string RailStockNameEnglish(RailStockId id) => id switch
        {
            RailStockId.LocomotiveShunter => "Shunter Locomotive",
            RailStockId.LocomotiveDiesel => "Diesel Locomotive",
            RailStockId.LocomotiveElectric => "Electric Locomotive",
            RailStockId.PassengerHardSeat => "Hard Seat Coach",
            RailStockId.PassengerSoftAc => "Soft AC Coach",
            RailStockId.PassengerSleeper => "Sleeper Coach",
            RailStockId.FreightOpen => "Open Freight Wagon",
            RailStockId.FreightTanker => "Tanker Wagon",
            RailStockId.FreightContainer => "Container Flatcar",
            _ => "Rail Stock"
        };

        internal const string RailStationUpgradeAction = "Nâng cấp lên Ga lớn (260 m)";
        internal const string RailStationUpgradeObstructed = "Không đủ khoảng trống cho ke 260 m tại điểm dừng hiện tại.";
        internal const string RailStationUpgradeRoadBlocked = "Vướng đường bộ khi mở rộng sân ga lên 260 m.";
        internal const string RailStationUpgradeTerrainBlocked = "Địa hình hoặc mặt nước không đủ điều kiện mở rộng lên 260 m.";
        internal const string RailStationUpgradeInsufficientFunds = "Không đủ ngân sách để nâng cấp lên Ga lớn (260 m).";
        internal const string RailStationUpgraded = "Đã nâng cấp lên Ga lớn (260 m)";
        public static string RailStationUpgradeButton(int cost) => $"Nâng cấp ga lớn (260 m) · ${cost:N0}";
        public static string RailStationUpgradeButtonEnglish(int cost) => $"Upgrade to Large Station (260 m) · ${cost:N0}";

        public static string RailStationUpgradeIssueReason(V2.RailStationUpgradeIssue issue) => issue switch
        {
            V2.RailStationUpgradeIssue.InsufficientFunds => RailStationUpgradeInsufficientFunds,
            V2.RailStationUpgradeIssue.ObstructedBothEnds => RailStationUpgradeObstructed,
            V2.RailStationUpgradeIssue.RoadBlocked => RailStationUpgradeRoadBlocked,
            V2.RailStationUpgradeIssue.TerrainBlocked => RailStationUpgradeTerrainBlocked,
            _ => RailStationUpgradeObstructed
        };

        public static string RailStationUpgradeIssueReasonEnglish(V2.RailStationUpgradeIssue issue) => issue switch
        {
            V2.RailStationUpgradeIssue.InsufficientFunds => "Insufficient funds to upgrade to Large Station (260 m).",
            V2.RailStationUpgradeIssue.ObstructedBothEnds => "Both track ends are obstructed; cannot fit a 260 m platform.",
            V2.RailStationUpgradeIssue.RoadBlocked => "Blocked by a road while expanding platform to 260 m.",
            V2.RailStationUpgradeIssue.TerrainBlocked => "Terrain or water blocks expanding platform to 260 m.",
            _ => "Cannot upgrade station here."
        };

        // Rail route train list ("Tàu (n)") & Train Builder ("Ráp tàu")
        public static string RailRouteTrainsHeader(int count) => $"Tàu ({count:N0})";
        public static string RailRouteTrainsHeaderEnglish(int count) => $"Trains ({count:N0})";
        public const string RailAddTrain = "Thêm tàu";
        public const string RailAddTrainEnglish = "Add train";
        public const string RailNoTrainsOnRoute = "Chưa có đoàn tàu nào trên tuyến này.";
        public const string RailNoTrainsOnRouteEnglish = "No trains assigned to this route yet.";
        public static string RailSellTrainButton(int refund) => $"Bán (+${refund:N0})";
        public static string RailSellTrainButtonEnglish(int refund) => $"Sell (+${refund:N0})";
        public static string RailTrainSold(int refund) => $"Đã bán tàu (+${refund:N0})";
        public static string RailTrainSoldEnglish(int refund) => $"Train sold (+${refund:N0})";
        public static string RailTrainBought(int cost) => $"Đã mua và xuất xưởng tàu (-${cost:N0})";
        public static string RailTrainBoughtEnglish(int cost) => $"Train purchased and dispatched (-${cost:N0})";

        public static string RailConsistRowTitle(RailStockId loco, string carBreakdown) =>
            string.IsNullOrEmpty(carBreakdown) ? RailStockName(loco) : $"{RailStockName(loco)} · {carBreakdown}";

        public static string RailConsistCarSegment(int count, RailStockId carId) =>
            $"{count:N0}× {RailStockName(carId)}";

        public static string RailConsistCarSegmentEnglish(int count, RailStockId carId) =>
            $"{count:N0}× {RailStockNameEnglish(carId)}";

        public static string RailConsistStats(float lengthM, int capacity, bool freight, int upkeep)
        {
            string cap = freight ? $"{capacity:N0} hàng" : $"{capacity:N0} khách";
            return $"{System.Math.Round(lengthM):N0} m · {cap} · Bảo trì ${upkeep:N0}/tháng";
        }

        public static string RailConsistStatsEnglish(float lengthM, int capacity, bool freight, int upkeep)
        {
            string cap = freight ? $"{capacity:N0} cargo" : $"{capacity:N0} pax";
            return $"{System.Math.Round(lengthM):N0} m · {cap} · Upkeep ${upkeep:N0}/mo";
        }

        public const string RailTrainBuilderTitle = "Ráp tàu";
        public const string RailTrainBuilderTitleEnglish = "Train Builder";
        public const string RailLocomotiveSection = "Đầu máy";
        public const string RailLocomotiveSectionEnglish = "Locomotive";
        public const string RailCarsSection = "Toa tàu";
        public const string RailCarsSectionEnglish = "Cars";
        public const string RailBackButton = "Quay lại";
        public const string RailBackButtonEnglish = "Back";
        public const string RailStepperMinus = "−";
        public const string RailStepperPlus = "+";
        public static string RailBuyTrainButton(int cost) => $"Mua · ${cost:N0}";
        public static string RailBuyTrainButtonEnglish(int cost) => $"Buy · ${cost:N0}";

        public static string RailLocoCardMeta(int price, float maxSpeedKmh, int maxCars, int upkeep) =>
            $"${price:N0} · {System.Math.Round(maxSpeedKmh):N0} km/h · Tối đa {maxCars:N0} toa · Bảo trì ${upkeep:N0}/tháng";

        public static string RailLocoCardMetaEnglish(int price, float maxSpeedKmh, int maxCars, int upkeep) =>
            $"${price:N0} · {System.Math.Round(maxSpeedKmh):N0} km/h · Max {maxCars:N0} cars · Upkeep ${upkeep:N0}/mo";

        public static string RailPassengerCarMeta(float lengthM, int capacity, float fareMultiplier, int price, int upkeep) =>
            $"{System.Math.Round(lengthM):N0} m · {capacity:N0} khách · Vé ×{fareMultiplier.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} · ${price:N0} · Bảo trì ${upkeep:N0}/tháng";

        public static string RailPassengerCarMetaEnglish(float lengthM, int capacity, float fareMultiplier, int price, int upkeep) =>
            $"{System.Math.Round(lengthM):N0} m · {capacity:N0} pax · Fare ×{fareMultiplier.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} · ${price:N0} · Upkeep ${upkeep:N0}/mo";

        public static string RailFreightCarMeta(float lengthM, int cargoCapacity, int price, int upkeep) =>
            $"{System.Math.Round(lengthM):N0} m · {cargoCapacity:N0} hàng · ${price:N0} · Bảo trì ${upkeep:N0}/tháng";

        public static string RailFreightCarMetaEnglish(float lengthM, int cargoCapacity, int price, int upkeep) =>
            $"{System.Math.Round(lengthM):N0} m · {cargoCapacity:N0} cargo · ${price:N0} · Upkeep ${upkeep:N0}/mo";

        public static string RailSummaryLength(float trainLenM, float shortestPlatformM) =>
            float.IsFinite(shortestPlatformM)
                ? $"Dài: {System.Math.Round(trainLenM):N0} m / {System.Math.Round(shortestPlatformM):N0} m"
                : $"Dài: {System.Math.Round(trainLenM):N0} m";

        public static string RailSummaryLengthEnglish(float trainLenM, float shortestPlatformM) =>
            float.IsFinite(shortestPlatformM)
                ? $"Length: {System.Math.Round(trainLenM):N0} m / {System.Math.Round(shortestPlatformM):N0} m"
                : $"Length: {System.Math.Round(trainLenM):N0} m";

        public static string RailSummaryCost(int cost) => $"Giá mua: ${cost:N0}";
        public static string RailSummaryCostEnglish(int cost) => $"Cost: ${cost:N0}";
        public static string RailSummaryUpkeep(int upkeep) => $"Bảo trì: ${upkeep:N0}/tháng";
        public static string RailSummaryUpkeepEnglish(int upkeep) => $"Upkeep: ${upkeep:N0}/mo";
        public static string RailSummaryCapacity(int capacity, bool freight) =>
            freight ? $"Sức chở: {capacity:N0} hàng" : $"Sức chở: {capacity:N0} khách";
        public static string RailSummaryCapacityEnglish(int capacity, bool freight) =>
            freight ? $"Capacity: {capacity:N0} cargo" : $"Capacity: {capacity:N0} pax";
        public static string RailSummaryCars(int count, int maxCars) => $"Toa: {count:N0}/{maxCars:N0}";
        public static string RailSummaryCarsEnglish(int count, int maxCars) => $"Cars: {count:N0}/{maxCars:N0}";

        public static string RailConsistIssueReason(V2.RailConsistIssue issue, float trainLenM, float shortestPlatformM, int maxCars, int cost) => issue switch
        {
            V2.RailConsistIssue.ExceedsPlatformLength =>
                $"Tàu dài {System.Math.Round(trainLenM):N0} m vượt sân ga ngắn nhất trên tuyến ({System.Math.Round(shortestPlatformM):N0} m).",
            V2.RailConsistIssue.NoCars => "Cần chọn ít nhất 1 toa tàu trước khi mua.",
            V2.RailConsistIssue.TooManyCars => $"Đầu máy đã chọn chỉ kéo tối đa {maxCars:N0} toa.",
            V2.RailConsistIssue.CarModeMismatch => "Không thể ghép lẫn toa khách và toa hàng trên cùng một tuyến.",
            V2.RailConsistIssue.InsufficientFunds => $"Không đủ ngân sách (cần ${cost:N0}).",
            V2.RailConsistIssue.InvalidLocomotive => "Vui lòng chọn đầu máy hợp lệ.",
            _ => "Không thể mua đoàn tàu cho tuyến này."
        };

        public static string RailConsistIssueReasonEnglish(V2.RailConsistIssue issue, float trainLenM, float shortestPlatformM, int maxCars, int cost) => issue switch
        {
            V2.RailConsistIssue.ExceedsPlatformLength =>
                $"Train length ({System.Math.Round(trainLenM):N0} m) exceeds shortest station platform ({System.Math.Round(shortestPlatformM):N0} m).",
            V2.RailConsistIssue.NoCars => "Add at least 1 car before buying.",
            V2.RailConsistIssue.TooManyCars => $"Selected locomotive can tow at most {maxCars:N0} cars.",
            V2.RailConsistIssue.CarModeMismatch => "Cannot mix passenger and freight cars on this route.",
            V2.RailConsistIssue.InsufficientFunds => $"Insufficient funds (requires ${cost:N0}).",
            V2.RailConsistIssue.InvalidLocomotive => "Please select a valid locomotive.",
            _ => "Cannot purchase train for this route."
        };
        // Wave 4D — Unique Landmarks & Tourism Economy
        public const string Landmarks = "Biểu tượng";
        public const string ObservationTower = "Tháp Quan sát";
        public const string CityMuseum = "Bảo tàng Thành phố";
        public const string GrandOperaHouse = "Nhà hát Lớn";
        public const string HeritageSquare = "Quảng trường Di sản";
        public const string LandmarkUniqueTag = "Độc bản (tối đa 1 công trình)";
        public const string LandmarkAlreadyBuilt = "Công trình biểu tượng này đã có trong thành phố (tối đa 1).";
        public const string TourismIncome = "Doanh thu du lịch";
        public const string StatsTourismTitle = "Du lịch";

        public static string LandmarkAttractiveness(int score) => $"Điểm hấp dẫn du lịch: +{score}";
        public static string LandmarkLandValueBoost(int radiusMeters, int boost) => $"Giá trị đất +{boost} (bán kính {radiusMeters} m)";
        public static string OverviewTourismLine(int dailyTourists, int attractiveness, int income) =>
            $"Du lịch: {dailyTourists:N0} khách/ngày · Hấp dẫn {attractiveness:N0} · +${income:N0}";
        public static string StatsTourismSummary(int dailyTourists, int attractiveness) =>
            $"{dailyTourists:N0} khách/ngày · Sức hút {attractiveness:N0}";
        internal static string StatsEducation(int educated, int university, int population) =>
            population == 0 ? StatsMissing :
            $"{StatsPercent(100f * educated / population)} qua đào tạo · {StatsPercent(100f * university / population)} đại học";

        // Wave 5C — Disasters Lite & Emergency Shelter
        public const string EmergencyShelter = "Hầm trú ẩn";
        public const string SettingsDisasters = "Thiên tai";
        public const string DisasterFlashFloodStarted = "Cảnh báo ngập lụt vùng trũng! Mực nước dâng cục bộ, giao thông chậm lại.";
        public const string DisasterWildfireStarted = "Cảnh báo cháy lan công nghiệp! Đang ưu tiên điều phối xe & trực thăng cứu hỏa.";
        public const string DisasterFlashFloodEnded = "Nước lũ đã rút, giao thông và hoạt động đô thị trở lại bình thường.";
        public const string DisasterWildfireEnded = "Đám cháy lớn đã được khống chế hoàn toàn.";
        public static string ShelterCoverageHint(int radiusMeters) => $"Bảo vệ chống thiên tai (bán kính {radiusMeters} m)";
        // Wave 5D — Haptics, Save Export/Import & Vietnamese HUD Polish
        public const string SettingsHaptics = "Phản hồi rung";
        public const string SavePortabilityTitle = "Sao lưu & Di chuyển (JSON)";
        public const string ExportSave = "Xuất bản lưu";
        public const string ImportSave = "Nhập bản lưu";
        public const string ExportSaveShort = "Xuất";
        public const string ImportSaveShort = "Nhập";
        public const string ImportFromClipboard = "Nhập từ bộ nhớ tạm";
        public const string ImportFromLatestFile = "Nhập từ tệp gần nhất";
        public const string ImportSaveNoFile = "Chưa tìm thấy tệp .xcity.json nào trong thư mục Exports.";
        public const string ImportSaveNoActiveCity = "Hãy mở một thành phố để xuất bản lưu.";
        public const string ImportSaveSafeNotice = "Tệp lỗi sẽ bị từ chối tự động, không làm mất bản lưu hiện có.";
        public const string ExportSaveFailed = "Không thể xuất bản lưu thành phố.";

        public static string ImportSaveDialogTitle(int slot) => $"Nhập bản lưu vào Ô {slot}";
        public static string ImportSaveLatestFileLabel(string fileName) => $"Nhập từ tệp: {fileName}";
        public static string ExportSaveSuccess(string fileName) => $"Đã xuất bản lưu ({fileName}) và sao chép JSON vào bộ nhớ tạm.";
        public static string ExportSaveClipboardOnly(string cityName) => $"Đã sao chép JSON bản lưu \"{cityName}\" vào bộ nhớ tạm.";
        public static string ImportSaveSuccess(string cityName) => $"Đã nhập thành công thành phố \"{cityName}\".";

        public static string ImportSaveError(V2.SavePortabilityStatus status) => status switch
        {
            V2.SavePortabilityStatus.EmptyInput => "Bộ nhớ tạm hoặc tệp nhập đang trống.",
            V2.SavePortabilityStatus.InvalidJson => "Dữ liệu không phải định dạng JSON hợp lệ. Bản lưu hiện có vẫn an toàn.",
            V2.SavePortabilityStatus.MissingSummaryOrCity => "Tệp JSON thiếu thông tin thành phố XCity. Bản lưu hiện có vẫn an toàn.",
            V2.SavePortabilityStatus.UnsupportedLot => UnsupportedLot,
            V2.SavePortabilityStatus.UnsupportedVersion => "Phiên bản bản lưu không được hỗ trợ bởi bản game hiện tại.",
            V2.SavePortabilityStatus.CorruptedCityData => "Dữ liệu thành phố bên trong bản lưu bị hỏng. Bản lưu hiện có vẫn an toàn.",
            V2.SavePortabilityStatus.IoError => "Không thể đọc hoặc ghi tệp bản lưu.",
            _ => "Không thể nhập bản lưu."
        };

        // Prop Brush & Waterfront Quay (localized from Wave 2)
        public const string Done = "Xong";
        public const string PropBrushTitle = "Cọ cây & cảnh quan";
        public const string PropBrushHint = "Tô cây xanh, bụi cây và đá cảnh ven sông";
        public const string PropBrushTrees = "Cây xanh";
        public const string PropBrushShrubs = "Bụi cây";
        public const string PropBrushBoulders = "Đá cảnh";
        public const string PropBrushErase = "Tẩy";
        public const string WaterfrontQuayTitle = "Kè bờ sông";
        public const string WaterfrontQuayHint = "Kéo dọc theo bờ để xây kè đá và lối dạo ven sông";
        public const string QuayDragHint = "Kéo dọc bờ sông";
        public const string WaterfrontQuayBuilt = "Đã xây kè bờ sông";

        public static string PropBrushRadius(int meters) => $"Bán kính: {meters} m";
        public static string PropBrushDensity(int index) => index switch
        {
            0 => "Thưa",
            1 => "Vừa",
            _ => "Dày"
        };
        public static string QuayWidth(float meters) => $"Rộng: {meters:0.#} m";

        internal const string OverlayGroupInfrastructure = "Hạ tầng";
        internal const string OverlayGroupTraffic = "Giao thông";
        internal const string OverlayGroupCity = "Đô thị";
        internal const string OverlayGroupRegion = "Bản đồ vùng";
        internal const string BulldozeFilterAll = "Tất cả";
        internal const string BulldozeFilterRoads = "Đường";
        internal const string BulldozeFilterBuildings = "Công trình";
        internal const string BulldozeFilterUtilities = "Tiện ích & ngầm";
        internal const string BulldozeFilterProps = "Cây & trang trí";
        internal const string ExitToolChip = "× Thoát";
        public static string EyedropperPicked(string name) => $"Đã chọn: {name}";
    }
}

