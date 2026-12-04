namespace XCity
{
    // Every player-facing string lives here, so an English table can be added later (roadmap phase 8).
    public static class UiText
    {

        public const string BuildingStyleAuto = "Tự động";
        public const string ZoneNeedsRoad = "Chỉ xây được cạnh đường";
        public const string BuildingStylePicker = "Mô hình";
        internal const string GrowableZone = "Khu tự phát triển";
        internal const string DeepZoning = "Tô khu theo chiều sâu";
        internal const string DeepZoneHint = "Kéo chọn vùng cạnh đường";
        internal const string DeepZoneNoFrontage = "Chọn đất trống liền mặt đường";
        internal const string ResidentialBrush = "Tô khu nhà ở";
        internal const string ResidentialBrushDensity = "Mật độ";
        internal const string ZoneBrushDepth = "Độ sâu";
        internal const string PlannedZoneNeedsWater = "Thiếu nước để xây";
        internal const string PlannedZoneBuilding = "Đang xây dựng";
        internal static string ZoneBrushDepthOption(int depth) => FormatMapDistance(depth);
        internal static readonly string[] ZoneLotDensities = { "Thấp", "Trung bình", "Cao" };
        internal static string ZoneLotSize(int size) => MapDimensions(size, size);
        internal static string ZoneLotTitle(CityCell cell)
        {
            if (cell.Type == CellType.Residential && cell.LotWidth == 1 && cell.LotDepth == 2)
                return $"Nhà {MapDimensions(1, 2)}";
            string kind = cell.Type switch
            {
                CellType.Residential when CitySimulation.ZoneLotDensity(cell) == XCity.Density.Low => "Khu nhà ở",
                CellType.Residential => "Chung cư",
                CellType.Commercial => "Trung tâm thương mại",
                _ => "Khu nhà máy"
            };
            if (BuildingStyleCatalog.IndustrialLotModelIndex(cell, cell.Style) >= 0)
                kind = ZoneLotStyle(cell.Type, CitySimulation.ZoneLotDensity(cell), cell.LotWidth,
                    BuildingStyleCatalog.ZoneLotChoice(cell.Type, cell.LotWidth, cell.Style) - 1);
            return $"{kind} {MapDimensions(cell.LotWidth, cell.LotDepth)}";
        }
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
        internal static readonly string[] VillaModels = { "Mái đầu hồi", "Mái thái", "Mái bằng" };
        internal static readonly string[] ApartmentModels = { "Tháp giữa", "Ban công so le", "Ban công rộng" };
        internal static readonly string[] MarketModels = { "Mái đầu hồi", "Mái thái", "Hai gian mái" };
        internal static readonly string[] HighStreetModels = { "Hai tầng liền dãy", "Dãy mái dốc", "Tầng trên lùi" };
        internal static readonly string[] MallModels = { "Mặt kính", "Khối cánh bên", "Khối tầng mái" };
        internal static readonly string[] OfficeModels = { "Khối vuông", "Tháp giật cấp", "Mái thu nhỏ" };
        internal static readonly string[] WorkshopModels = { "Mái đầu hồi", "Cửa trời", "Xưởng cao" };
        internal static readonly string[] WarehouseModels = { "Kho bến hàng", "Kho mái vòm", "Kho có cửa trời" };
        internal static readonly string[] FactoryModels = { "Xưởng lắp ráp", "Xưởng mái dốc", "Nhà máy tháp cao" };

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
        internal static string CameraSensitivityValue(string caption, int value) => $"{caption} · {value}%";
        internal static string FollowViewStatus(string vehicle, bool roadVehicle) => roadVehicle
            ? $"Theo dõi {vehicle} · Bấm mắt để vào cabin"
            : $"Theo dõi {vehicle} · Kéo để thoát";
        internal static string DriverViewStatus(string vehicle) => $"Góc nhìn tài xế · {vehicle} · Bấm × để thoát";
        public const string AudioSettings = "Âm lượng";
        public const string AudioMaster = "Tổng";
        public const string AudioEffects = "Hiệu ứng";
        public const string AudioAmbience = "Môi trường";
        public const string AudioMusic = "Nhạc";
        internal const string SchoolWingButton = "Mở rộng trường";
        internal const string SchoolWingCancel = "Hủy";
        internal const string SchoolWingConfirm = "Xây dãy lớp";
        internal const string SchoolWingPick = "Chạm ô bên hông hoặc phía sau trường";
        internal const string SchoolWingBuilt = "Đã có dãy lớp mở rộng";
        internal static string SchoolAttendance(int students, int seats) => $"Học sinh {students:N0}/{seats:N0} chỗ";
        internal static string SchoolSeatsAvailable(int seats) => $"Còn {seats:N0} chỗ";
        internal const string SchoolSeatsNoPower = "Trường thiếu điện, chưa nhận học sinh";
        internal static string SchoolUnplaced(int students) => $"Chưa phân chỗ cho {students:N0} học sinh trong vùng phục vụ";
        internal static string SchoolDimensions(BuildingFootprint size) => $"Lô {MapDimensions(size.Width, size.Depth)}";
        internal const string FreightToMarket = "Chở hàng tới chợ";
        internal const string FreightToShop = "Chở hàng tới cửa hàng";
        internal const string FreightToPort = "Chở container về cảng";
        internal const string FreightFromPort = "Giao container từ cảng";
        internal const string FreightUnloading = "Đang giao nhận hàng";
        internal const string FreightReturning = "Đang quay về điểm xuất phát";
        internal const string FreightWaiting = "Đang chờ đường thông";
        internal const string FreightComplete = "Đã hoàn thành chuyến giao hàng";
        internal const string NeighborhoodPolicePost = "Chốt công an khu phố";
        internal const string DistrictPoliceStation = "Đồn công an quận";
        internal const string ProvincialPolice = "Trụ sở công an tỉnh";
        internal const string NeighborhoodClinic = "Phòng khám khu phố";
        internal const string DistrictHospital = "Bệnh viện đa khoa quận";
        internal const string ProvincialHospital = "Bệnh viện đa khoa tỉnh";
        internal const string NeighborhoodFireStation = "Trạm cứu hỏa khu phố";
        internal const string DistrictFireStation = "Trạm cứu hỏa quận";
        internal const string ProvincialFireStation = "Trụ sở cảnh sát PCCC tỉnh";
        internal const string FireDispatching = "🔥 Có đám cháy · Đang điều lực lượng cứu hỏa";
        internal const string FireNeedsStation = "🔥 Có đám cháy · Hãy xây thêm Trạm cứu hỏa";
        internal const string EmergencyStopped = "Đã dừng trên đường";
        internal const string EmergencyAtBase = "Đã về đơn vị";
        internal const string EmergencyAtScene = "Đã tới hiện trường";
        internal const string EmergencyResponding = "Đang tới hiện trường";
        internal const string EmergencyReturning = "Đang về đơn vị";
        internal const string EmergencyPatrol = "Đang tuần tra";
        internal const string EmergencyWaiting = "Đang chờ thông đường";
        internal const string EmergencyTransportPatient = "Đang chở bệnh nhân";
        internal const string FireRespondersOnScene = "🔥 Đang dập lửa · Lực lượng cứu hỏa đã tiếp cận";
        internal const string HeliFireRescue = "Trực thăng cứu hỏa";
        internal static string SchoolUpkeep(int upkeep) => $"Phí duy trì ${upkeep:N0}";
        internal static string SchoolWingQuote(SchoolWingSpec spec, int total) =>
            $"Dãy lớp +{spec.Seats:N0} chỗ, tổng {total:N0} · ${spec.Cost:N0} · Phí cơ bản +${spec.Upkeep:N0}/lượt";

        internal const string ContainerShip = "Tàu container";
        internal const string SuperContainerShip = "Tàu siêu container";
        internal const string FerryVessel = "Phà chở khách";
        internal const string HarborTug = "Tàu kéo cảng";
        internal const string CoastGuardVessel = "Tàu tuần duyên";
        internal const string MarinaYacht = "Du thuyền";
        internal const string MarineTransport = "Đường thủy";
        internal const string FerrySecondTerminal = "Chạm bến phà thứ hai";
        internal const string FerryFares = "Vé phà";
        internal const string FerryOperations = "Vận hành phà";
        internal static string FerryLength(int length) => $"Luồng tuyến dài {FormatMapDistance(length)}";
        internal static string FerryLine(int number, FerryRoute route) => route.Path == null
            ? $"Tuyến {number} · {FerryUnavailable}" : $"Tuyến {number} · {FerryPassengers(route.Riders)}";
        internal static string FerryTerminalReport(int routes, int riders) => $"{routes} tuyến · {riders} khách/lượt";
        internal const string CargoPort = "Cảng hàng hóa";
        internal const string FerryNeedsWaterConnection = "Cần luồng nước thông suốt giữa các bến phà.";
        internal const string FerryTerminal = "Bến phà";
        internal const string Marina = "Bến du thuyền";
        internal const string FerryRoute = "Tuyến phà";
        internal const string FerryHint = "Chạm hai bến phà khác nhau để tạo tuyến";
        internal const string FerryUnavailable = "Cần hai bến phà có đường nối và luồng nước thông";
        internal const string FerryNone = "Chưa có tuyến phà";
        internal const string SuperBerth = "Đón tàu siêu container";
        internal const string StandardBerth = "Bến container thường";
        internal static string PortWaiting(int units) => $"Hàng chờ {units}";
        internal static string PortCargo(HarborTrade trade) =>
            $"Nhập {trade.Imported} · Xuất {trade.Exported} · {trade.Imported + trade.Exported}/{CitySimulation.CargoPortRate} đơn vị/lượt";
        internal static string FerryPassengers(int riders) => $"{riders}/{CitySimulation.FerryCapacity} khách/lượt";
        internal static string BuildingLotIssue(LotIssue issue) => issue switch
        {
            LotIssue.OutsideMap => "Ngoài bản đồ",
            LotIssue.Water => "Cần đất khô",
            LotIssue.Slope => "Cần đất bằng",
            LotIssue.Occupied => "Có ô đã được sử dụng",
            LotIssue.Road => "Cần đường",
            LotIssue.Funds => "Thiếu ngân sách",
            LotIssue.Unavailable => "Chưa thể xây công trình",
            LotIssue.Adjacent => "Chọn ô trống sát một cạnh của trường",
            LotIssue.Disconnected => "Ruộng phải liền cạnh với trại hoặc ruộng hiện có",
            LotIssue.FarmLimit => $"Mỗi trại quản lý tối đa {MapArea(CitySimulation.MaxFarmFields)} ruộng",
            LotIssue.NoFarmFields => "Chọn thêm ô đất trống",
            LotIssue.HarborBerth => "Cần vùng nước đủ rộng và sâu để cập bến",
            LotIssue.HarborChannel => "Luồng tàu bị chặn hoặc quá nông",
            LotIssue.UtilityIntake => "Cần nguồn nước sát mặt sau của máy bơm",
            LotIssue.Frontage => "Chừa lối vào ở mặt tiền của trường",
            _ => ""
        };

        internal static string ResidentialPlacementIssue(ResidentialBrushIssue issue) => issue.Reason switch
        {
            LotIssue.Water => "Ô nằm dưới nước",
            LotIssue.Slope => "Địa hình quá dốc",
            LotIssue.Road => "Thiếu mặt đường để vào lô",
            LotIssue.Leftover => "Ô dư, không đủ diện tích cho một lô nhà",
            LotIssue.Locked => $"Chưa mở khóa nhà {MapDimensions(issue.Width, issue.Depth)}",
            LotIssue.Density => $"Mật độ đã chọn không có nhà {MapDimensions(issue.Width, issue.Depth)}",
            _ => BuildingLotIssue(issue.Reason)
        };

        internal static string ResidentialPlacementCount(int count, ResidentialBrushIssue issue) =>
            $"{MapArea(count)} — {ResidentialPlacementIssue(issue)}";

        internal const string WeatherAutomatic = "Thời tiết: Tự động";
        internal const string WeatherAlwaysSunny = "Thời tiết: Luôn nắng";
        internal static string WeatherName(WeatherKind kind) => kind switch
        {
            WeatherKind.Cloudy => "Nhiều mây",
            WeatherKind.Rain => "Mưa",
            WeatherKind.MorningMist => "Sương sớm",
            _ => "Nắng"
        };

        public const string NightParkingOn = "Xe đỗ ban đêm: Bật";
        public const string NightParkingOff = "Xe đỗ ban đêm: Tắt";
        public const string NightParkingLow = "Xe đỗ ban đêm: Tắt ở đồ họa Thấp";

        public const string Statistics = "Thống kê";
        public const string StatsMissing = "—";
        internal const string StatsHousing = "Dân cư theo quận";
        internal const string StatsHousingBack = "Về thống kê";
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
            $"Thiếu đường: {m.road:N0} · Điện: {m.power:N0} · Nước sạch: {m.water:N0} · Thoát nước: {m.sewage:N0} · Hài lòng thấp: {m.happiness:N0}";
        internal static string HousingDisplaced(int count) => $"{count:N0} người mất chỗ ở do phá dỡ";

        internal static string HousingReason(HousingIssue issue) => issue switch
        {
            HousingIssue.Road => "Thiếu đường tiếp cận",
            HousingIssue.Power => "Thiếu điện",
            HousingIssue.Water => "Thiếu nước sạch",
            HousingIssue.Sewage => "Thiếu thoát nước",
            HousingIssue.Jobs => "Thiếu việc làm trên mạng đường",
            HousingIssue.Happiness => "Mức hài lòng thấp",
            _ => ""
        };

        internal static string HousingReasonCounts(HousingIssue issue, int blocked, int departed) =>
            $"{HousingReason(issue)}   ·   {blocked:N0} chỗ khó lấp    /    {departed:N0} người đã đi";
        public const string StatsNoDistricts = "Chưa có quận";
        public const string StatsNoHistory = "Mẫu đầu tiên xuất hiện khi hết ngày game";
        internal static readonly string[] StatsCards = { "Dân số", "Tiền", "Ròng mỗi lượt", "Hài lòng" };
        internal static readonly string[] StatsMetrics = { "Dân số", "Tiền", "Hài lòng", "Kẹt xe", "Thu gom rác", "Khách công cộng",
            "% Trẻ em", "% Người già", "% Đại học" };
        internal static readonly string[] StatsColumns = { "Quận", "Dân số", "Hài lòng", "Ròng", "Đường kẹt" };
        internal static string StatsTrend(int direction) => direction > 0 ? "↑" : direction < 0 ? "↓" : "→";
        internal static string StatsDay(long day) => $"Ngày {day:N0}";
        internal static string StatsPercent(float value) => $"{value:0.#}%";
        internal static string StatsCardValue(int amount, int card) => card switch
        { 1 or 2 => $"${amount:N0}", 3 => StatsPercent(amount), _ => amount.ToString("N0") };
        internal static string StatsAxisValue(float value, int metric) => metric switch
        { 1 => $"${value:N0}", 2 or 3 or 4 or 6 or 7 or 8 => StatsPercent(value), _ => value.ToString("N0") };
        internal static string StatsPoint(CityDaySample sample, int metric)
        {
            if (metric >= 6 && !sample.demographicsRecorded)
                return $"{StatsDay(sample.day)} · {StatsMetrics[metric]} · {StatsMissing}";
            string value = metric switch
            {
                0 => sample.population.ToString("N0"), 1 => StatsCardValue(sample.money, 1),
                2 => StatsPercent(sample.happiness), 3 => StatsPercent(sample.JamRate),
                4 => $"{sample.garbageCollected:N0}/{sample.garbageProduced:N0}",
                5 => $"Xe buýt {sample.busRiders:N0} · Metro {sample.metroRiders:N0}",
                6 => StatsPercent(sample.childrenPercent),
                7 => StatsPercent(sample.seniorsPercent),
                _ => StatsPercent(sample.universityPercent)
            };
            return $"{StatsDay(sample.day)} · {StatsMetrics[metric]} · {value}";
        }

        internal static readonly string[] HomeEducationLevels = { "Chưa qua trường", "Phổ thông", "Đại học" };
        internal static string HomeEducationFact(int level) => $"Học vấn: {HomeEducationLevels[level]}";
        internal static string HomeAgesFact(AgeGroups age) =>
            $"Trẻ em {age.Children:N0} / Đi làm {age.Workers:N0} / Người già {age.Seniors:N0}";
        internal const string OfficeNeedsGraduates = "Thiếu lao động có bằng đại học";
        internal const string ResidentialGrowthMap = "Tiến độ xây nhà";
        internal static string ResidentialGrowthLabel(ResidentialGrowthStatus status) => status switch
        {
            ResidentialGrowthStatus.NeedsRoad => InspectionMissingRoad,
            ResidentialGrowthStatus.NoPowerSource => "Đường chưa nối tới nguồn điện",
            ResidentialGrowthStatus.PowerCapacity => "Mạng điện hết công suất",
            ResidentialGrowthStatus.NeedsWater => InspectionMissingWater,
            ResidentialGrowthStatus.WaitingForDemand => "Đang chờ nhu cầu nhà ở",
            ResidentialGrowthStatus.NeedsLandValue => "Giá đất còn thấp",
            ResidentialGrowthStatus.Ready => InspectionWaitingForBuilding,
            ResidentialGrowthStatus.Building => PlannedZoneBuilding,
            _ => ""
        };
        internal const string InspectionAwaitingDevelopment = "Đang chờ phát triển";
        internal const string InspectionWaitingForBuilding = "Đủ điều kiện, đang chờ khởi công";
        internal const string InspectionMissingRoad = "Cần lối ra đường";
        internal const string InspectionMissingPower = "Cần cấp điện";
        internal const string InspectionMissingWater = "Cần cấp nước";
        internal const string InspectionMissingSewage = "Cần hệ thống thoát nước";
        internal const string InspectionMissingGarbage = "Cần thu gom rác";
        internal const string InspectionMissingDemand = "Chưa đủ nhu cầu phát triển";
        internal const string InspectionStaffPending = "Số liệu tuyển dụng sẽ cập nhật ở lượt mô phỏng tiếp theo";
        internal static string InspectionUpgrade(int level, bool ready) => ready
            ? $"Đủ điều kiện nâng lên cấp {level}" : $"Nâng cấp tiếp theo lên cấp {level}";
        internal static string InspectionConstruction(int step, int total, bool paused) => paused
            ? $"Tạm dừng xây dựng ({step}/{total})" : $"Đang xây dựng ({step}/{total})";
        internal static string InspectionServices(int have, int need) => $"Cần {need} loại dịch vụ trong vùng phủ (hiện có {have})";
        internal static string InspectionLandValue(int have, int need) => $"{NeedsLandValue(need)} (hiện tại {have})";
        internal static string InspectionStaff(int filled, int capacity) => $"Đã tuyển khoảng {filled:N0}/{capacity:N0} lao động";
        internal static string InspectionUnmatchedJobs(int count) => $"Chưa ghép được chuyến đi làm cho {count:N0} vị trí";
        internal static string InspectionQualificationShortage(int count, InspectionEducation education)
        {
            string qualification = education switch
            {
                InspectionEducation.Secondary => " tốt nghiệp trung học",
                InspectionEducation.University => " tốt nghiệp đại học",
                _ => ""
            };
            return $"Thiếu khoảng {count:N0} lao động{qualification} theo ước tính của thành phố";
        }

        internal static string InspectionTransitService(NearbyTransit mode, bool active, bool reportJobs, bool directToJobs)
        {
            string name = mode switch
            {
                NearbyTransit.Bus => "Xe buýt",
                NearbyTransit.Metro => "Metro",
                _ => "Tàu khách"
            };
            string lower = name.ToLowerInvariant();
            if (!active) return $"Chưa có tuyến {lower} hoạt động tại trạm gần đây";
            if (!reportJobs) return $"{name} có tuyến hoạt động trong tầm đi bộ";
            return directToJobs ? $"{name} có tuyến thẳng tới trạm gần nơi làm việc" :
                $"Chưa có tuyến {lower} đi thẳng từ trạm gần nhà tới khu có việc làm";
        }

        public const string District = "Quận";
        public const string DistrictNew = "Quận mới";
        public const string DistrictSaveName = "Lưu tên";
        public static string DistrictColorIndex(int index) => $"Màu {index}";
        public const string DistrictRename = "Đổi tên";
        public const string DistrictChangeColor = "Đổi màu";
        public const string DistrictDelete = "Xóa quận";
        public const string DistrictEraser = "Tẩy";
        public const string DistrictPaint = "Tô";
        public const string DistrictHint = "Chọn một quận, rồi kéo để tô hoặc tẩy";
        public const string DistrictNameInvalid = "Nhập tên quận hợp lệ";
        public const string DistrictBrush = "Cỡ cọ";
        public const string DistrictUnassigned = "Không thuộc quận nào";
        public const string DistrictWater = "Ô nước";
        public static string DistrictFact(string name) => $"Quận: {name}";
        public static string DistrictLandCells(int count) => MapArea(count);
        public static string DistrictDeleteConfirm(string name) => $"Xóa {name} và bỏ quận khỏi tất cả các ô?";
        public static string DistrictBrushSize(int size) => FormatMapDistance(size);
        internal static readonly string[] DistrictNames =
        {
            "Quận Bình Hòa", "Quận Tân Lương", "Quận Vĩnh Sơn", "Quận Minh Phát",
            "Quận Thanh Phong", "Quận Trường An", "Quận Nam Hải", "Quận Tây Bích",
            "Quận Đông Phú", "Quận Hòa Trung", "Quận Xuân Lộc", "Quận Phú Vinh",
            "Phường An Phú", "Phường Tân Định", "Phường Bình An", "Phường Phú Thuận",
            "Phường Long Bình", "Phường Hiệp Bình", "Phường Bình Trưng", "Phường Thảo Điền",
            "Phường Linh Đông", "Phường Hòa Thạnh", "Phường Kim Long", "Phường Tân Phong"
        };

        public const string Terraform = "Địa hình";
        public const string RaiseTerrain = "Nâng";
        public const string LowerTerrain = "Hạ";
        public const string LevelTerrain = "San phẳng";
        public const string SlopeTerrain = "Tạo dốc";
        public const string SoftenTerrain = "Làm mượt";
        internal const string TerrainBrushCircle = "Cọ tròn";
        internal const string TerrainBrushRect = "Khung vuông";
        internal const string TerrainSizeSmall = "Nhỏ";
        internal const string TerrainSizeMedium = "Vừa";
        internal const string TerrainSizeLarge = "Lớn";
        internal const string SlopeTerrainHint = "Chạm điểm đầu rồi chạm điểm cuối để tạo dốc đều";
        internal const string SoftenTerrainHint = "Kéo cọ qua vách dốc để làm mượt sườn đồi";
        public const string TerraformHint = "Kéo chọn vùng, chỉnh ▲▼ rồi bấm Áp dụng";
        public const string TerrainApply = "Áp dụng";
        internal static string TerrainTierLabel(int tier) => $"Cao độ {FormatDistance(tier * WorldTerrain.TerraceStep)}";
        internal static string TerrainHeightChange(float lower, float upper)
        {
            const string format = "+0;-0;0";
            return lower == upper ? $"Cao độ {lower.ToString(format)} m" :
                $"Cao độ {lower.ToString(format)} / {upper.ToString(format)} m";
        }

        internal static string TerraformIssue(TerrainIssue issue, bool hasChanges)
        {
            string message = issue switch
            {
                TerrainIssue.Unchanged => "Địa hình đã ở cao độ này",
                TerrainIssue.Transport => "Vướng đường, ray hoặc bến",
                TerrainIssue.Building => "Vướng công trình",
                TerrainIssue.Water => "Vướng nước hoặc bờ",
                TerrainIssue.Funds => "Thiếu ngân sách",
                TerrainIssue.Unavailable => "Không thể chỉnh địa hình ở đây",
                _ => null
            };
            return hasChanges && message != null ? $"{message} · Chỉ áp dụng phần đất hợp lệ" : message;
        }

        public const string LevelTerrainHint = "Kéo chọn vùng, chỉnh ▲▼ rồi bấm Áp dụng";
        public static string TerraformPrice(int price) => $"Chi phí: ${price:N0}/{MapArea(1)} mỗi {FormatDistance(WorldTerrain.TerraceStep)} cao độ";

        public const string SlopeRoadOnly = "Đất dốc gắt chỉ đặt được đường";
        public const string StrokeCost = "Chi phí: $";
        public const string StrokeOverBudget = "Thiếu ngân sách · Chi phí: $";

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
        public static string LandValueFact(int value) => $"Giá đất {value}";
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
        public const string NightMarket = "Chợ đêm";
        public const string LandmarkBuilt = "Đã xây";
        public const string NightMarketTax = "Thuế thương mại +20%";
        public const string CleanPower = "Không ô nhiễm";
        public const string RecyclingPollution = "½ ô nhiễm lò đốt";
        public const string MissingCargo = "Thiếu hàng hóa";
        public const string CannotShipCargo = "Không xuất được hàng";
        public const string CargoExportIncome = "Xuất khẩu hàng hóa";
        public const string MissingGarbage = "Thiếu thu gom rác";
        public static string GarbageCapacity(int capacity) => $"Công suất {capacity:N0}/lượt";
        public static string GarbageCollection(int used, int capacity) => $"Thu gom {used:N0}/{capacity:N0}";

        // Budget panel.
        public const string Budget = "Ngân sách";
        internal const string LogisticsTab = "Logistics";
        internal const string LogisticsPin = "Ghim mốc so sánh";
        internal const string LogisticsWaiting = "Cho game chạy để ghi số liệu logistics.";
        internal const string LogisticsCurrent = "TB mỗi lượt";
        internal const string LogisticsChange = "So với mốc";
        internal const string LogisticsMetricsNote =
            "Lô phân bổ là kết quả điều phối. Lô chờ và đang chạy là số lô còn trong hệ thống tàu hàng tại cuối lượt. " +
            "Nông sản tính theo đơn vị. Chuyến xe và lượt qua ô đường lấy từ điều phối giao thông.";
        internal static string LogisticsTime(int ticks, int baselineTicks) => baselineTicks > 0
            ? $"Trung bình {ticks:N0} lượt gần nhất · Mốc ghim {baselineTicks:N0} lượt"
            : $"Trung bình {ticks:N0} lượt gần nhất";
        internal static readonly string[] LogisticsMetrics =
        {
            "Lô phân bổ đi đường bộ",
            "Lô phân bổ đi tàu trực tiếp",
            "Lô tàu hàng đang chờ",
            "Lô tàu hàng đang vận chuyển",
            "Lô từ ga đã tới cửa hàng",
            "Lô chuyển từ bãi cảng lên xe",
            "Đơn vị nông sản giao tới chợ",
            "Trong đó gạo qua xưởng xay",
            "Chuyến xe tải theo điều phối",
            "Lượt xe tải qua các ô đường",
            "Lô tính thu xuất khẩu",
            "Doanh thu xuất khẩu",
            "Chi vận hành tàu hàng",
            "Chi duy trì cảng hàng hóa"
        };
        internal const string GrowthDemandTitle = "Nhu cầu phát triển";
        internal const string GrowthNoFactors = "Nhu cầu đang cân bằng";
        internal static string GrowthSectorName(GrowthSector sector) => sector switch
        {
            GrowthSector.Housing => "Nhà ở",
            GrowthSector.Retail => "Thương mại",
            GrowthSector.Industry => "Công nghiệp",
            _ => "Văn phòng"
        };
        internal static string GrowthFactorText(GrowthFactor factor) => factor.Reason switch
        {
            GrowthReason.JobsAvailable => "Còn việc làm cho dân chuyển đến",
            GrowthReason.JobsScarce => "Thiếu việc làm cho cư dân",
            GrowthReason.ReadyHomes => "Còn nhà trống đủ hạ tầng",
            GrowthReason.Tax => factor.Points > 0 ? "Thuế thấp hỗ trợ phát triển" : "Thuế cao làm giảm nhu cầu",
            GrowthReason.RetailGap => factor.Points > 0 ? "Còn dư địa cho cửa hàng" : "Đã có nhiều cửa hàng",
            GrowthReason.Customers => factor.Points > 0 ? "Dân cư tạo thêm sức mua" : "Sức mua dân cư còn thấp",
            GrowthReason.GoodsShortage => "Nhiều cửa hàng thiếu hàng giao",
            GrowthReason.IndustryGap => factor.Points > 0 ? "Còn dư địa cho công nghiệp" : "Khu sản xuất đã nhiều so với lực lượng lao động",
            GrowthReason.FreightBlocked => "Cơ sở sản xuất khó giao hàng",
            GrowthReason.IndustrialStaff => "Nhà máy còn vị trí chưa lấp",
            GrowthReason.LocalSuppliers => "Cửa hàng cần thêm nguồn cung nội vùng",
            GrowthReason.Graduates => factor.Points > 0 ? "Có lao động đại học cho văn phòng mới" : "Thiếu lao động đại học còn rảnh",
            GrowthReason.OfficeStaff => "Văn phòng hiện tại còn thiếu nhân sự phù hợp",
            _ => ""
        };
        public const string TakeLoan = "Vay vốn";
        public const string LoanHeader = "Khoản vay";
        public const string LoanLimitReached = "Đã đạt hạn mức vay";
        public static string LoanTerms(int amount, int repaid, int perTick) => $"Nhận ${amount:N0}, trả ${repaid:N0} (${perTick:N0}/lượt)";
        public const string LoanTaken = "Đã nhận khoản vay";
        public static string LoanBalance(int balance) => $"Dư nợ: ${balance:N0}";
        public const string ServiceFundingHeader = "Kinh phí dịch vụ";
        public static readonly string[] FundedServices = { "Giáo dục", "Y tế", "Công an", "Cứu hỏa" };
        public const string LogisticsReportHeader = "Báo cáo vận tải hàng hóa";
        public static readonly string[] LogisticsReportLines =
            { "Xe nông sản đang chạy", "Chuyến nông sản đã giao", "Nông sản đã giao", "Chuyến hàng xuất khẩu", "Hàng đã xuất", "Xe cứu hộ đang chạy" };
        public const string RegionalMapTitle = "Bản đồ vùng";
        public const string Policies = "Chính sách";
        public const string CityWidePolicies = "Toàn thành phố";
        public const string NoPolicyDistricts = "Chưa có quận";
        public const string PolicyInherited = "Đã bật toàn thành phố";
        public const string PolicyOn = "Đang bật";
        public const string PolicyOff = "Đang tắt";
        public const string TaxIncentive = "Ưu đãi thuế";
        public const string RecyclingPolicy = "Phân loại rác";
        public const string TaxIncentiveDescription =
            "Giảm 3 điểm thuế thương mại và công nghiệp. Khu được áp dụng phát triển nhanh hơn nhưng thu ít thuế hơn.";
        public const string RecyclingPolicyDescription = "Giảm 20% rác. Tốn 25 cho mỗi 100 đơn vị rác mỗi lượt.";
        public const string TaxIncentiveFee = "$0/lượt";
        public const string RecyclingPolicyFee = "$25/100 đơn vị rác/lượt";

        internal static string TilePolicies(CityPolicy policies) => policies switch
        {
            CityPolicy.TaxIncentive => Policies + ": " + TaxIncentive,
            CityPolicy.Recycling => Policies + ": " + RecyclingPolicy,
            CitySimulation.AllPolicies => Policies + ": " + TaxIncentive + ", " + RecyclingPolicy,
            _ => ""
        };
        public const string Income = "Thu";
        public const string Spending = "Chi";
        internal const string BudgetWaitingForTicks = "Chờ mô phỏng để tính dòng tiền";
        internal const string BudgetSandbox = "Chế độ tự do dùng ngân quỹ không giới hạn";
        internal const string BudgetCashAndDebtHeader = "NGÂN QUỸ";
        internal static string TotalConstructionSpending(long amount) => $"Tổng chi xây dựng ${amount:N0}";
        internal static string BudgetBalance(int cash, int debt) => $"Số dư ${cash:N0}  ·  Dư nợ ${debt:N0}";
        internal static string BudgetOperatingAverage(decimal net, int ticks) =>
            $"Vận hành {net:+#,##0.0;-#,##0.0;0.0}{PerTick}  ·  TB {ticks:N0} lượt";
        internal static string BudgetCapitalAndBorrowing(long capital, long borrowed) =>
            $"Xây dựng ròng ${capital:N0}  ·  Vay hôm nay ${borrowed:N0}";
        internal static string BudgetRunway(long ticks) => $"Dự kiến âm quỹ sau {ticks:N0} lượt theo mức thu chi trung bình";
        internal static string BudgetDebtCountdown(int ticks) =>
            $"Âm ngân quỹ · Còn {System.Math.Max(0, ticks):N0} lượt nếu chưa bù đủ";
        internal const string BudgetLargestCosts = "Các khoản chi lớn nhất";
        internal static string BudgetLargestCost(string name, int amount) => $"{name} ${amount:N0}{PerTick}";
        internal static string UtilityOperatingCost(int output, int upkeep, int delta) =>
            $"{UtilityOutput} {output}% · ${upkeep:N0}{PerTick}" +
            (delta == 0 ? "" : $" ({delta:+#,##0;-#,##0;0} so với 100%)");
        public static readonly string[] TaxZones = { "Thuế nhà ở", "Thuế thương mại", "Thuế công nghiệp" };
        public static readonly string[] SpendingLines =
            { "Đường", "Điện", "Giáo dục", "Y tế", "Công an", "Cứu hỏa", Garbage, "Tiện ích khác", "Hành chính", "Trả nợ", BusOperations, MetroOperations, RailOperations, FerryOperations, Policies, "Nước và thoát nước" };

        public static string PowerSupply(int kw) => $"Cấp điện: {FormatPower(kw)}";

        // Map picker (new city).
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
        internal static string MapPreviewStats(int landPct, int flatPct, bool hasFresh) =>
            $"Đất {landPct}% · Phẳng {flatPct}% · {(hasFresh ? "Có sông/hồ" : "Ven biển")}";
        public static string MapSeed(int seed) => $"Mã bản đồ {seed}";

        // Tutorial quest card.
        public static string QuestStep(int step, int total) => $"NHIỆM VỤ {step}/{total}";
        public static string QuestDone(string title) => $"Hoàn thành: {title}";
        public const string TutorialDone = "Xong hướng dẫn cơ bản! Chúc bạn xây thành phố vui vẻ.";
        public const string FirstRoadHint = "Trong Giao thông → Đường bộ, chọn Thẳng/Cong. Vẽ cong bằng ba chạm.";
        public static string FirstTerrainHint => TerraformPrice(CitySimulation.TerraformCostPerLevel) +
            "\nKhông chỉnh đất dưới công trình hoặc sát nước.";
        public const string FirstTrafficHint = "Kẹt xe? Chạm cảnh báo Kẹt xe hoặc chọn Lớp phủ → Giao thông trên thanh trên cùng.\nNâng cấp lên Đại lộ hoặc làm đường song song.";
        public const string FirstDirtyPumpHint = "Nước bẩn. Hãy đặt trạm bơm ở thượng nguồn.";
        public static readonly string[] QuestTitles =
        {
            "Vẽ con đường đầu tiên",
            "Đặt nhà máy điện",
            "Quy hoạch khu dân cư",
            "Thêm thương mại hoặc công nghiệp",
            "Đặt trạm bơm nước"
        };
        public static readonly string[] QuestBodies =
        {
            "Mở Giao thông → Đường bộ, chọn đường rồi chạm hai điểm hoặc kéo để vẽ.",
            "Mở Tiện ích → Điện, chọn nhà máy và đặt sát đường.",
            "Mở Khu xây dựng → Nhà ở, chọn công cụ rồi tô dọc hai bên đường.",
            "Mở Khu xây dựng → Thương mại hoặc Công nghiệp để tạo việc làm.",
            "Mở Tiện ích → Nước sạch, chọn trạm bơm và đặt sát bờ nước."
        };

        public static string RoadKind(V2.RoadKind value) => value switch
        {
            V2.RoadKind.Street => "Đường 2 làn",
            V2.RoadKind.OneWay => "Đường 1 chiều",
            V2.RoadKind.Boulevard => "Đường hàng cây",
            V2.RoadKind.Avenue => "Đại lộ 4 làn",
            V2.RoadKind.Pedestrian => "Phố đi bộ",
            V2.RoadKind.Highway => "Cao tốc",
            V2.RoadKind.HighwayRamp => "Nhánh cao tốc",
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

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
            _ => throw new System.ArgumentOutOfRangeException(nameof(value))
        };

        public static string RoadFailure(V2.RoadBuildFailure value) => value switch
        {
            V2.RoadBuildFailure.None => "Có thể xây",
            V2.RoadBuildFailure.OutOfBounds => "Ngoài ranh giới bản đồ",
            V2.RoadBuildFailure.TooShort => "Đoạn đường quá ngắn",
            V2.RoadBuildFailure.TurnTooSharp => "Khúc cua quá gắt",
            V2.RoadBuildFailure.SlopeTooSteep => "Quá dốc",
            V2.RoadBuildFailure.AngleTooSharp => "Góc giao quá nhọn",
            V2.RoadBuildFailure.InsufficientClearance => "Không đủ khoảng thông xe",
            V2.RoadBuildFailure.ObstacleBlocked => "Vướng công trình",
            V2.RoadBuildFailure.InsufficientFunds => "Thiếu tiền",
            V2.RoadBuildFailure.InvalidUpgrade => "Không thể nâng cấp đoạn đường này",
            V2.RoadBuildFailure.InvalidTarget => "Điểm nối không hợp lệ",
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
        internal const string RoadSnapOn = "Hút điểm bật";
        internal const string RoadSnapOff = "Hút điểm tắt";
        internal const string CurveButton = "Cong";
        internal const string DragRoadLength = "Kéo để chọn chiều dài.";
        internal const string HighwayUnderpass = "Cao tốc trên cao · Đường chui gầm";
        internal const string HighwayFlyover = "Cao tốc mặt đất · Cầu vượt";
        internal const string SaveV2Suffix = " · V2";
        internal const string SaveV1Suffix = " · V1";
        internal const string IncompatibleV2Save = "Phiên bản lưu này không tương thích với V2.";
        internal const string ObsoleteSave = "Bản lưu cũ (V1) không còn dùng được. Xóa để tạo thành phố mới?";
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
            _ => "Đường 2 làn"
        };
        public static string RoadCapacity(int capacity) => $"Sức chứa: {capacity:N0} xe/{FormatMapDistance(1)}";
        public static string ElevatedHighwayName(byte level) => $"Cao tốc trên cao · Mức {level}";

        internal static string ElevatedHighwayError(HighwayDeckQuote quote) => quote switch
        {
            HighwayDeckQuote.Banks => "Hai đầu dốc cần nằm trên dải đất phẳng.",
            HighwayDeckQuote.Ramp => "Kéo dài đoạn để dốc lên và xuống đủ thoải.",
            HighwayDeckQuote.Clearance => "Mặt cầu không đủ khoảng hở hoặc đang vướng công trình.",
            HighwayDeckQuote.Supports => "Không đủ chỗ đặt trụ an toàn trong giới hạn chiều dài nhịp.",
            HighwayDeckQuote.Funds => "Chưa đủ ngân sách hoặc cao tốc chưa mở khóa.",
            _ => HighwayCurveBlocked
        };

        public const string OutsideMovingVan = "Xe chuyển nhà";
        public const string OutsideImportTruck = "Xe giao hàng từ ngoài bản đồ";
        public const string OutsideExportTruck = "Xe chở hàng ra ngoài bản đồ";

        internal const string RoadTransport = "Đường bộ";
        internal const string UnifiedRamp = "Lối ra/vào cao tốc";
        internal const string UnifiedRampStart = "Chạm cao tốc trước để tạo lối ra, chạm đường địa phương trước để tạo lối vào";
        internal const string UnifiedRampPickHighway = "Chạm làn cao tốc để nối lối vào";
        internal const string UnifiedRampCurve = "Độ cong";
        internal const string UnifiedRampAuto = "Tự động";
        internal const string UnifiedRampChangeStart = "Đổi điểm đầu";
        internal const string UnifiedRampBuild = "Xây";
        internal static string UnifiedRampPrice(bool entrance, int cost) => entrance ?
            $"Lối vào cao tốc · ${cost:N0}" : $"Lối ra cao tốc · ${cost:N0}";

        public const string FreeExitRamp = "Vẽ nhánh ra";
        public const string FreeEntranceRamp = "Vẽ nhánh vào";
        internal const string FreeRampPickStart = "Chạm phía làn muốn nối trên cao tốc";
        internal const string FreeRampPickEnd = "Chạm đường đích để game tự vẽ nhánh";
        internal const string FreeRampReview = "Kiểm tra độ dốc hoặc chạm ô đường khác";
        internal const string FreeRampGrades = "Độ dốc theo chiều xe ";
        internal static string FreeRampError(RampQuote quote) => quote switch
        {
            RampQuote.Road => "Chọn đoạn đường thẳng hoặc đầu đường cụt",
            RampQuote.Direction => "Làn đường đích đi ngược hướng. Chọn điểm khác",
            RampQuote.Guide or RampQuote.Side => "Chọn đường ở phía ngoài làn cao tốc và xuôi theo hướng nhánh",
            RampQuote.TooFar => "Điểm nối ngoài tầm của nhánh. Chọn ô đường gần hơn",
            RampQuote.TargetHeight => "Đường đích cao hơn điểm nối trên cao tốc",
            RampQuote.RoadBlocked => "Nhánh vướng đường bộ hoặc đường ray. Chọn điểm nối khác",
            RampQuote.BuildingBlocked => "Nhánh vướng công trình. Chọn điểm nối khác",
            RampQuote.TerrainBlocked => "Địa hình hoặc mặt nước cản nhánh. Chọn điểm nối khác",
            RampQuote.RampBlocked => "Nhánh vướng nút giao hoặc một nhánh đã có",
            RampQuote.Length => "Cần kéo dài nhánh để nối đủ hai đầu",
            RampQuote.Curvature => "Đoạn đỏ cua quá gắt. Chọn điểm nối xa hơn",
            RampQuote.Grade => "Đoạn đỏ quá dốc. Kéo dài nhánh để xuống đủ cao độ",
            _ => RampError(quote)
        };

        public const string ExitRampName = "Nhánh ra cao tốc";
        public const string EntranceRampName = "Nhánh vào cao tốc";
        public const string RampHint = "Chạm phía làn muốn nối với đường gom song song";
        internal static string RampPrice(int cost) => $"Thả tay để đặt nhánh · ${cost:N0}";
        internal static string RampError(RampQuote quote) => quote switch
        {
            RampQuote.Ready => "Thả tay để đặt nhánh cao tốc",
            RampQuote.Highway => "Chọn một bên cao tốc",
            RampQuote.Level => "Cần đoạn cao tốc đủ dài và nằm ngang tại điểm nối",
            RampQuote.Road => "Không tìm thấy đường gom song song phù hợp",
            RampQuote.Direction => "Đường gom một chiều đang đi ngược hướng",
            RampQuote.Length => "Thiếu chiều dài để bo cong hoặc chuyển cao độ",
            RampQuote.Obstructed => "Vướng đường, nhánh khác, công trình hoặc địa hình",
            RampQuote.Supports => "Thiếu chỗ đặt trụ cho nhánh trên cao",
            _ => "Thiếu ngân sách để đặt nhánh cao tốc"
        };

        public const string DiamondName = "Nút giao hình thoi";
        public const string DiamondHint = "Chạm gần cao tốc mặt đất hoặc trên cao để xem và đặt nút giao hình thoi";
        internal static string DiamondError(DiamondQuote quote) => quote switch
        {
            DiamondQuote.Ready => $"Đặt nút giao hình thoi · ${CitySimulation.DiamondCost:N0}",
            DiamondQuote.Highway => "Chọn gần cao tốc mặt đất hoặc trên cao",
            DiamondQuote.Alignment => "Cần đoạn cao tốc đủ dài, gần thẳng và còn trống hai bên",
            DiamondQuote.Water => "Phạm vi nút giao chạm mặt nước",
            DiamondQuote.Slope => "Phạm vi nút giao cần mặt đất bằng",
            DiamondQuote.Obstructed => "Có công trình hoặc đường vướng trong phạm vi nút giao",
            DiamondQuote.Nearby => "Quá gần một nút giao hình thoi khác",
            _ => "Thiếu ngân sách để đặt nút giao"
        };

        public const string PlanningStarterHighway = "Đang tạo tuyến cao tốc và hai cổng ngoài bản đồ…";
        public const string StarterHighwayFailed = "Chưa tạo được tuyến cao tốc cho bản đồ này.";
        public const string MapGateProtected = "Đoạn cổng ngoài bản đồ được bảo vệ.";
        public const string ConfirmStarterHighwayDemolition = "Phá đoạn này sẽ ngắt tuyến qua bản đồ. Chạm lại cùng đoạn để xác nhận.";
        public const string StarterBulldozeTap = "Chạm từng đoạn cao tốc khởi đầu để xem cảnh báo trước khi phá.";

        public static string HighwayCurveBlocked => $"Đường cong cần dải rộng {FormatMapDistance(3)} và bán kính ít nhất {FormatMapDistance(HighwayGeometry.MinimumRadius)}.";
        internal static string FormatDistance(float meters)
        {
            double rounded = System.Math.Round(meters, 1, System.MidpointRounding.AwayFromZero);
            return rounded >= 1000d ? $"{rounded / 1000d:0.###} km" : $"{rounded:0.#} m";
        }

        internal static string FormatMapDistance(float cells) => FormatDistance(cells * CitySimulation.MetersPerCell);
        private static string MapDimensions(int width, int depth) => $"{FormatMapDistance(width)} × {FormatMapDistance(depth)}";
        private static long AreaSquareMeters(int cells) => (long)cells * CitySimulation.MetersPerCell * CitySimulation.MetersPerCell;
        private static string MapArea(int cells) => $"{AreaSquareMeters(cells):N0} m²";
        internal static string RoadMeasurements(float length, float heading, float grade) =>
            $"{FormatDistance(System.MathF.Round(length * CitySimulation.MetersPerCell, System.MidpointRounding.AwayFromZero))} · {heading:0}° · Dốc {grade:0.0}%";
        internal static string LinearPrice(int amount) => $"Chi phí: ${amount:N0}/{FormatMapDistance(1)}";
        internal static string BridgeMaximumSpan(int waterCells) => $"Nhịp qua nước tối đa {FormatMapDistance(waterCells)}";

        public static string RoadJoinAngle(int degrees) => $"{degrees}°";

        public const string RoadTapStart = "Chạm điểm đầu rồi điểm cuối, hoặc kéo để vẽ đường";
        public const string SampleCity = "Thành phố mẫu";
        public const string SandboxOff = "Thử nghiệm: Tắt";
        public const string SandboxOn = "Thử nghiệm: Bật";
        public const string RoadTapEnd = "Vuốt hoặc chạm điểm cuối · Chạm lại điểm đầu để dừng";
        public const string CurveTapStart = "Đường cong: chạm điểm đầu";
        public const string CurveTapBend = "Chạm điểm uốn · Chạm lại điểm đầu để dừng";
        public const string CurveTapEnd = "Chạm điểm cuối để xem trước đường cong";
        internal const string CurveTooSharp = "Cua quá gắt. Giảm độ cong hoặc đặt hai đầu xa hơn";
        internal static string CurveRoadIssue(LotIssue issue) => issue switch
        {
            LotIssue.Slope => "Đoạn đỏ có dốc không phù hợp",
            LotIssue.Water => "Đoạn đỏ nằm dưới nước",
            LotIssue.Occupied => "Đoạn đỏ vướng công trình hoặc đường hiện có",
            LotIssue.Unavailable => "Không có ô đường mới để xây hoặc nâng cấp",
            LotIssue.Locked => "Cao tốc chưa mở khóa",
            _ => BuildingLotIssue(issue)
        };
        public const string CurveFailed = "Không xây được đoạn đường: vướng ô cấm, quá dài hoặc thiếu tiền";
        public static string WideAvenueBlocked => $"Đại lộ cần dải đất bằng rộng {FormatMapDistance(2)}, không vướng công trình hoặc mép bản đồ.";
        public const string RailCurveOn = "Vẽ ray cong";
        public const string RailCurveOff = "Vẽ ray thẳng";

        // Top bar.
        public const string PerTick = "/lượt";
        public const string Debt = "Nợ ";
        public const string Population = "Dân ";
        public const string HappinessLabel = "Hài lòng ";
        public const string Day = "Ngày ";
        public const string Pause = "II";
        public const string Speed1 = "1×";
        public const string Speed3 = "3×";

        // Toasts.
        public const string FireStarted = "Có đám cháy! Chạm để xem";
        public const string DebtWarning = "Ngân sách âm: hãy vay tiền hoặc giảm chi trước khi phá sản";
        public const string DroppedOnLoad = "Đã gỡ {0} công trình không còn hợp lệ trên bản đồ";

        // Main menu and saves.
        public const string GameTitle = "XCity";
        public const string Wordmark = "CITY";
        internal const string MenuContinue = "TIẾP TỤC";
        internal const string MenuNewCity = "THÀNH PHỐ MỚI";
        internal const string MenuLoadCity = "TẢI THÀNH PHỐ";
        internal const string MenuSampleCity = "THÀNH PHỐ MẪU";
        internal const string MenuSettings = "CÀI ĐẶT";
        internal const string MenuRecentCity = "THÀNH PHỐ GẦN NHẤT";
        internal const string MenuNotifications = "THÔNG BÁO";
        internal const string MenuNoNotifications = "Không có thông báo mới.";
        internal const string MenuNoRecentCity = "Tạo thành phố đầu tiên.";
        internal const string MenuEnterCity = "Vào thành phố";
        internal const string MenuDevelopmentBuild = "dev";
        internal static string MenuVersion(string build) => $"XCity  ·  {build}";
        internal static string MenuCityFacts(int population, int money, int day) =>
            $"Dân số {population:N0}   ·   Ngân quỹ ${money:N0}\nNgày {day:N0}";
        public const string ContinueCity = "Tiếp tục";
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
        internal const string SettingsFpsHint = "Tốc độ khung hình (FPS) · cao hơn thì mượt hơn nhưng nóng máy và tốn pin hơn";
        internal const string SettingsFpsOn = "Hiện FPS: Bật";
        internal const string SettingsFpsOff = "Hiện FPS: Tắt";
        internal static string SettingsFps(int fps) => $"{fps} FPS";
        internal static string FpsReadout(float fps, float averageMs, float worstMs) =>
            $"FPS {fps:0} · {averageMs:0.0} ms · chậm nhất {worstMs:0} ms";
        public const string ReturnToMenu = "Về menu chính";
        public const string Back = "Quay lại";
        public const string Cancel = "Hủy";
        internal const string UiKitTitle = "Thẻ công trình";
        internal const string UiKitRotate = "Xoay";
        internal const string UiKitApply = "Áp dụng";
        internal const string BuildTurn = "Xoay 90°";
        internal const string BuildFront = "Đổi mặt tiền";
        internal const string BuildSnapFront = "Xoay mặt";
        internal const string ReviewBridgeStart = "Kéo từ bờ này sang bờ kia để xem trước cầu";
        internal const string ReviewBridgeReady = "Kiểm tra nhịp cầu rồi bấm Xây";
        internal const string BuildZoneLegend = "Lô sáng sẽ được phân khu khi xác nhận";
        internal const string BuildQuoteChanged = "Bản xem trước đã đổi. Kiểm tra lại rồi xác nhận.";
        internal const string ReviewBuildHint = "Kiểm tra phương án rồi bấm Xây hoặc Áp dụng";
        internal const string ReviewTerrainHint = "Kiểm tra rồi bấm Áp dụng";
        internal const string UiKitConfirmTitle = "Xác nhận áp dụng";
        internal const string UiKitConfirmMessage = "Áp dụng các thay đổi đang xem trước?";
        internal static string BuildingCardSize(int width, int depth) => $"Kích thước: {MapDimensions(width, depth)}";
        internal const string BuildCardShore = "Cần vị trí ven bờ";
        internal const string BuildCardVariableSize = "Kích thước theo vùng tô";
        public const string DeleteCity = "Xóa";
        public const string CreateCity = "Tạo thành phố";
        public const string OverwriteCity = "Ghi đè";
        public const string CityName = "Tên thành phố";
        public const string RenameCity = "Đổi tên";
        public const string SaveCityName = "Lưu tên";
        public const string RenameCityFailed = "Không thể đổi tên bản lưu.";
        internal const string RoutePrevious = "‹";
        internal const string RouteNext = "›";
        internal const string BankruptcyTitle = "Thành phố đã phá sản";
        internal static string BankruptcySummary(int turns, int population) =>
            $"Ngân sách âm suốt {turns} lượt liên tiếp.\nDân số cuối cùng: {population:N0}";
        public const string EmptySlot = "Ô lưu trống";
        public const string SummaryUnavailable = "Chưa đọc được thông tin bản lưu";
        public const string SaveFailed = "Lưu thất bại. Thành phố vẫn đang mở.";
        public const string CreateFailed = "Không thể tạo bản lưu.";
        public const string LoadFailed = "Không thể tải bản lưu hoặc bản dự phòng.";
        public const string DeleteFailed = "Không thể xóa hết dữ liệu ô lưu.";
        public const string MigrationFailed = "Không thể nâng cấp bản lưu cũ.";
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
        public const string Services = "Dịch vụ";
        public const string Parks = "Công viên";
        public const string SmallPark = "Công viên nhỏ";
        public const string Plaza = "Quảng trường";
        public const string LargePark = "Công viên lớn";
        public const string LandValue = "Giá đất";
        public const string Utilities = "Tiện ích";
        internal const string DieselPlant = "Nhà máy điện diesel";
        internal const string CoalPlant = "Nhà máy điện than";
        internal const string FusionPlant = "Nhà máy điện nhiệt hạch";
        internal const string SmallWaterPump = "Máy bơm nước nhỏ";
        internal const string LargeWaterPump = "Máy bơm nước lớn";
        internal const string WastewaterWorks = "Nhà máy xử lý nước thải";
        internal const string WindCapacityNote = "Công suất thực tế tăng theo độ cao địa hình";
        internal const string UtilityOutput = "Công suất";
        internal const string GarbageBulkOutput = "Rác toàn TP";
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

        internal static string UtilityHourLoadBadge(int hour)
        {
            int h = ((hour % 24) + 24) % 24;
            if (h >= 17 && h < 22) return $"Khung giờ {h:00}:00 · Cao điểm tối";
            if (h < 5) return $"Khung giờ {h:00}:00 · Thấp điểm đêm";
            if (h >= 5 && h < 8) return $"Khung giờ {h:00}:00 · Cao điểm sáng";
            return $"Khung giờ {h:00}:00 · Phụ tải bình thường";
        }

        internal static string BuildingUtilityDemand(int powerKw, int waterM3h, int sewageM3h) =>
            $"Nhu cầu điện {FormatPower(powerKw)} · Nước sạch {FormatWater(waterM3h)} · Nước thải {FormatWater(sewageM3h)}";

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
        internal static string UtilityReserve(UtilityKind kind, int capacity, int used) =>
            $"Công suất còn dư {FormatUtilityAmount(kind, System.Math.Max(0, capacity - used))}";

        internal static string UtilityNetworkShortage(UtilityKind kind, bool hasSupplier)
        {
            string resource = kind == UtilityKind.Power ? "điện" : kind == UtilityKind.Water ? "nước" : "xử lý nước thải";
            return hasSupplier ? $"Mạng tại đây không đủ công suất {resource}" :
                $"Mạng tại đây chưa nối với nguồn {resource} đang hoạt động";
        }

        internal const string UtilityLocalNetwork = "Mạng tiện ích tại ô đã chọn";
        internal const string UtilityLocalDisconnected = "Ô này chưa nối mạng tiện ích";
        internal const string UtilityWholeCity = "Tổng công suất toàn thành phố";

        internal static string UtilityNetworkSummary(long powerUsed, long powerCapacity, long cleanUsed, long cleanCapacity,
            long sewageUsed, long sewageCapacity) =>
            Line("Điện", UtilityKind.Power, powerUsed, powerCapacity) + "\n" +
            Line("Nước sạch", UtilityKind.Water, cleanUsed, cleanCapacity) + "\n" +
            Line("Xử lý nước thải", UtilityKind.Sewage, sewageUsed, sewageCapacity);

        private static string Line(string name, UtilityKind kind, long used, long capacity) =>
            $"{name} {FormatUtilityPair(kind, used, capacity)} · Dư {FormatUtilityAmount(kind, System.Math.Max(0, capacity - used))}";

        internal static string GarbageTruckCount(int active, int fleet) => $"Xe thu gom đang chạy {active}/{fleet}";
        internal static string GarbagePendingAmount(int amount) => $"Rác chưa được phục vụ trong vùng {amount:N0} đơn vị/lượt";
        internal const string GarbageRouteBlocked = "Xe thu gom chưa có tuyến khứ hồi đến một số điểm";
        internal const string UtilityModuleInstalled = "Đã lắp mô-đun mở rộng";
        internal static string UtilityModuleBenefit(int capacity, int upkeep) =>
            $"Mô-đun ở mức 100% tăng {FormatWater(capacity)} công suất và thêm {Upkeep(upkeep).ToLowerInvariant()}";
        internal static string UtilityModulePurchase(BuildingModel model, int cost) =>
            (model == BuildingModel.LargeWaterPump ? "Thêm cụm bơm" : "Thêm bể lắng") + $" · {cost:N0} ₫";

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
        public const string WaterSupply = "Nước";
        public const string Happiness = "Hài lòng";
        public const string Traffic = "Giao thông";
        internal const string Overpass = "Cầu vượt";
        internal const string AvenueOverpass = "Cầu vượt đại lộ";
        internal static string AvenueOverpassHint => $"Kéo {FormatMapDistance(CitySimulation.OverpassLength)} dọc đại lộ 4 làn, đặt ngã tư ở giữa";
        internal const string OverpassDeck = "Cầu vượt · Tầng trên";
        internal const string OverpassLower = "Đường phố · Tầng dưới";
        internal const string OverpassSelectUpper = "Chọn tầng trên";
        internal const string OverpassSelectLower = "Chọn tầng dưới";
        internal static string OverpassHint => $"Kéo thẳng {FormatMapDistance(CitySimulation.OverpassLength)} qua một đường vuông góc ở giữa";
        internal const string OverpassTopEditing = "Mặt cầu tại ô giao dùng vạch mặc định. Chỉnh đường dưới từ phần đường nhìn thấy.";
        internal static string OverpassStatus(OverpassQuote quote) => quote switch
        {
            OverpassQuote.Ready => "Thả để xây dốc lên, mặt cầu và dốc xuống",
            OverpassQuote.Ground => "Cầu vượt cần đất bằng, cùng cao độ",
            OverpassQuote.Obstructed => "Có công trình hoặc nhánh đường chắn dốc",
            OverpassQuote.Crossing => "Ô giữa cần một đường phố cắt vuông góc",
            OverpassQuote.Funds => "Thiếu ngân sách",
            OverpassQuote.Avenue => "Cần đại lộ 4 làn thẳng, trống mặt cầu",
            _ => OverpassHint
        };

        internal const string Sidewalk = "Vỉa hè";
        internal const string SidewalkWiden = "Mở rộng vỉa hè";
        internal const string SidewalkDrawHint = "Chạm hoặc kéo để xây vỉa hè";
        internal const string SidewalkWidenSingle = "Chọn một ô để mở công cụ mở rộng vỉa hè theo đoạn.";
        internal const string SidewalkWidenHint = "Chọn bên đường hoặc kéo dài đoạn cần mở rộng";
        internal const string SidewalkRoad = "Chọn một đoạn đường ô tô thẳng và liền nhau";
        internal const string SidewalkLeft = "Bên trái";
        internal const string SidewalkRight = "Bên phải";
        internal const string SidewalkBoth = "Cả hai";
        internal const string SidewalkConfirm = "Xây vỉa hè";
        internal static string SidewalkPlacement(SidewalkIssue issue, bool widening, int tiles, int cost) => issue switch
        {
            SidewalkIssue.None => $"{Sidewalk} · {FormatMapDistance(tiles)} · ${cost:N0}",
            SidewalkIssue.Empty => widening ? SidewalkWidenHint : SidewalkDrawHint,
            SidewalkIssue.Occupied => "Vướng công trình. Chọn dải ô khác.",
            SidewalkIssue.Ground => "Vỉa hè cần đất khô và đủ bằng phẳng.",
            SidewalkIssue.Outside => "Có ô nằm ngoài bản đồ.",
            SidewalkIssue.Funds => "Thiếu ngân sách.",
            SidewalkIssue.Road => SidewalkRoad,
            SidewalkIssue.AlreadyBuilt => "Dải này đã có vỉa hè.",
            _ => $"Mỗi lần xây tối đa {FormatMapDistance(CitySimulation.MaxSidewalkStroke)}."
        };

        public const string RoadEdit = "Chỉnh đường";
        internal const string RoadEditHintV2 = "Chạm một đoạn đường để đổi loại, vạch liền, cấm rẽ trái, vịnh xe buýt hoặc đèn";
        public const string RoadEditHint = "Chạm một ô hoặc kéo dọc đường để chọn nhiều ô";
        public const string RoadEditUnsupported = "Ô này không hỗ trợ sửa đường";
        internal const string RoadEditClear = "Bỏ chọn";
        internal const string RoadEditMarking = "Vạch kẻ";
        internal const string RoadEditSelectionChanged = "Đường đã thay đổi. Hãy quét chọn lại.";
        internal static string RoadEditCount(int count) => $"Vùng chọn {MapArea(count)}";
        internal static string RoadEditReason(RoadEditStatus status, bool marking = false) => status switch
        {
            RoadEditStatus.Mixed => marking ? "Các ô đang dùng vạch khác nhau" : "Các ô đang dùng thiết lập khác nhau",
            RoadEditStatus.Unsupported => "Có ô không hỗ trợ mục này",
            RoadEditStatus.DifferentSignals => "Các ô thuộc nhiều cụm đèn",
            _ => ""
        };
        public const string RoadEditAuto = "Vạch mặc định";
        public const string RoadEditSolid = "Vạch liền";
        public const string RoadEditDashed = "Vạch đứt";
        internal const string RoadEditBusBay = "Vịnh dừng xe buýt";
        public const string RoadEditBusBayOn = "Vịnh dừng xe buýt: Bật";
        public const string RoadEditBusBayOff = "Vịnh dừng xe buýt: Tắt";
        public const string RoadEditCrosswalk = "Vạch qua đường";
        public const string RoadEditLeft = "Cấm rẽ trái";
        internal const string RoadEditKindButton = "Loại đường";
        internal const string CreateRoute = "Tạo tuyến";
        internal const string YardFull = "Công trình này đã có đủ 4 bãi";
        internal const string RailYardTapV2 = "Chạm vào ga tàu để thêm bãi xếp dỡ hàng (tối đa 4)";
        internal const string PortYardTapV2 = "Chạm vào cảng hàng để thêm bãi container (tối đa 4)";
        internal static string YardAdded(int count) => $"Đã thêm bãi · hiện có {count} bãi";
        internal static string RouteNeedsStop(V2.TransitModeV2 mode) => mode switch
        {
            V2.TransitModeV2.Bus => "Chạm dọc đường phố để đặt ít nhất 2 trạm buýt",
            V2.TransitModeV2.Metro => "Chạm ít nhất 2 ga metro",
            V2.TransitModeV2.Ferry => "Chạm ít nhất 2 bến phà hoặc bến cảng",
            V2.TransitModeV2.RailFreight => "Chạm ít nhất 2 ga tàu hoặc cảng hàng",
            _ => "Chạm ít nhất 2 ga tàu"
        };
        internal static string RouteName(V2.TransitModeV2 mode, int number) => mode switch
        {
            V2.TransitModeV2.Bus => $"Tuyến buýt {number}",
            V2.TransitModeV2.Metro => $"Tuyến metro {number}",
            V2.TransitModeV2.Ferry => $"Tuyến phà {number}",
            V2.TransitModeV2.RailFreight => $"Tàu hàng {number}",
            _ => $"Tàu khách {number}"
        };
        internal static string RoadReviewV2(int cost, float length, float elevation, V2.RoadSnapKind snap) =>
            $"${cost:N0} · Dài {length:0} m · Cao độ {elevation:+0;-0;0} m · {Snap(snap)}";

        internal static string RouteQuote(int stops, int cost, int monthly) => $"{stops} điểm dừng · ${cost:N0} · vận hành ${monthly:N0}/tháng";
        internal static string RouteCreated(string name) => $"Đã mở {name}";
        internal const string RampNeedsHighway = "Lối ra/vào phải bắt đầu hoặc kết thúc trên cao tốc";
        internal const string DiamondNeedsHighway = "Chạm vào một đoạn cao tốc để đặt nút giao hình thoi";
        internal const string DiamondBuilt = "Đã xây nút giao hình thoi";
        internal static string RoadEditSummaryV2(string kind, bool solid, bool noLeft, bool busBay, bool light, int price) =>
            $"{kind} · {(solid ? RoadEditSolid : RoadEditDashed)}{(noLeft ? " · " + RoadEditLeft : "")}" +
            $"{(busBay ? " · " + RoadEditBusBay : "")}{(light ? " · " + TrafficLight : "")} · ${price:N0}";
        public const string RoadEditUTurn = "Cấm quay đầu";
        public const string RoadEditSignalSplit = "Pha Bắc–Nam / Đông–Tây";
        public static readonly string[] RoadEditApproaches = { "Từ phía đông", "Từ phía tây", "Từ phía bắc", "Từ phía nam" };
        public static readonly string[] RoadEditSplits = { "50/50", "65/35", "35/65" };
        public const string TrafficLight = "Đèn giao thông";
        public const string TrafficLightHint = "Chạm ngã tư hoặc ngã ba để lắp hay tháo đèn";
        public const string TrafficLightNeedsJunction = "Cần ô giao lộ có ít nhất 3 nhánh";
        public const string TrafficLightNeedsMoney = "Không đủ tiền lắp đèn giao thông";
        public const string TrafficLightInstalled = "Đã lắp đèn giao thông";
        public const string TrafficLightRemoved = "Đã tháo đèn giao thông";
        public const string BusStop = "Trạm xe buýt";
        public const string BusDepot = "Depot xe buýt";
        public const string ParkingLot = "Bãi đỗ xe";
        public const string BusRouteNeedsDepot = "Chưa có depot";
        public const string BusDepotHint = "Depot cấp xe cho các tuyến có đường nối";
        public const string ParkingLotHint = "Giảm tải xe đến khu thương mại và văn phòng";
        internal static string DepotCapacity(int routes) => $"Tối đa {routes} tuyến";
        public const string MetroStation = "Ga metro";
        public const string RailTrack = "Đường ray";
        public const string DoubleRailTrack = "Đường ray đôi";
        internal const string Agriculture = "Nông nghiệp";
        internal const string FarmSoils = "Đất nông nghiệp";
        internal const string FarmSoilLegend = "Xanh: phù sa · Vàng: đất thịt · Nâu: đất bạc màu";
        internal const string FarmExpand = "Mở rộng ruộng";
        internal const string FarmSelect = "Chạm hoặc kéo để chọn đất liền cạnh với trại hay ruộng";
        internal const string FarmConfirm = "Thêm ruộng";
        internal const string FarmWarehouseFull = "Kho đầy";
        internal const string FarmWarehouseIntakeLimit = "Kho đã đạt giới hạn nhập lượt này";
        internal const string FarmNoMarketRoute = "Chưa có đường tới chợ";
        internal const string FarmMarketsSatisfied = "Chợ trên tuyến đã đủ nhu cầu";
        internal const string ProduceMarketShortage = "Thiếu nông sản";
        internal const string FarmMissingRoad = "Trại thiếu đường cho xe tải";
        internal const string FarmMissingPower = "Trại thiếu điện";
        internal const string FarmNoWarehouse = "Chưa nối đường tới kho nông sản";
        internal const string FarmIncome = "Thu nông sản";
        internal static string FarmArea(int count) => $"Ruộng {AreaSquareMeters(count):N0}/{MapArea(CitySimulation.MaxFarmFields)}";
        internal static string FarmQuote(int count) => $"+{MapArea(count)} · ${count * CitySimulation.FarmFieldCost:N0}";
        internal static string FarmProduction(FarmReport report) =>
            $"Thu hoạch {report.Produced}/{report.Potential} đơn vị/lượt · Kho nhận lượt trước {report.Accepted} · {report.Jobs} việc làm";
        internal static string FarmIntakeStatus(FarmDeliveryIssue issue) => issue switch
        {
            FarmDeliveryIssue.NoRoad => FarmMissingRoad,
            FarmDeliveryIssue.NoPower => FarmMissingPower,
            FarmDeliveryIssue.NoWarehouse => FarmNoWarehouse,
            FarmDeliveryIssue.WarehouseFull => FarmWarehouseFull,
            FarmDeliveryIssue.IntakeLimit => FarmWarehouseIntakeLimit,
            _ => ""
        };
        internal static string FarmWarehouseUsage(FarmWarehouseReport report) =>
            $"Tồn kho {report.Stock}/{CitySimulation.FarmStockCapacity} đơn vị · " +
            $"Nhập lượt trước {report.Received}/{CitySimulation.FarmWarehouseCapacity} · Giao lượt trước {report.Delivered}" +
            (report.Rice > 0 ? $" · Trong kho có {report.Rice:N0} đơn vị lúa" : "") +
            (report.SentToMill > 0 ? $" · Giao xưởng xay {report.SentToMill:N0} đơn vị lúa" : "") +
            (report.Stock == CitySimulation.FarmStockCapacity ? " · " + FarmWarehouseFull : "") +
            (report.HasMarketRoute ? report.MarketDemandMet ? " · " + FarmMarketsSatisfied : "" :
                report.HasMillRoute ? " · Có tuyến qua xưởng xay" : " · " + FarmNoMarketRoute);
        internal static string RiceTruckReserved(int units) => $"Đã giữ {units:N0} đơn vị cho xe đang giao";
        internal static string RiceTruckStatus(RiceTruckTrip trip)
        {
            if (trip == null) return "Xe tải rảnh tại xưởng";
            var state = trip.State;
            return trip.Waiting ? trip.GoingToMarket ? "Đang chờ đường đi" : "Đang chờ đường về" : state.phase switch
            {
                RiceTruckPhase.Loading => $"Đang bốc {state.units} đơn vị gạo",
                RiceTruckPhase.Docking or RiceTruckPhase.Unloading => $"Đang dỡ {state.units} đơn vị gạo",
                RiceTruckPhase.Parking => "Đang vào bãi xưởng",
                RiceTruckPhase.LeavingMarket or RiceTruckPhase.Returning => state.returningCargo
                    ? $"Đang chở {state.units} đơn vị gạo về xưởng" : "Xe rỗng đang về xưởng",
                _ => $"Đang giao {state.units} đơn vị gạo"
            };
        }
        internal static string RiceMillUsage(FarmWarehouseReport report, bool powered) =>
            $"Tồn gạo {report.Stock}/{CitySimulation.RiceMillCapacity} đơn vị · " +
            $"Xay lượt trước {report.Received}/{CitySimulation.RiceMillRate} · Giao chợ lượt trước {report.Delivered}" +
            (!powered ? " · Thiếu điện, dừng xay" : "") + (!report.HasMarketRoute ? " · " + FarmNoMarketRoute : "");
        internal static string ProduceMarketUsage(int received, int milled = 0) =>
            $"Nông sản nhận lượt trước {received}/{CitySimulation.FarmMarketDemand} đơn vị" +
            (milled > 0 ? $" · Gồm {milled:N0} đơn vị gạo" : "") +
            (received < CitySimulation.FarmMarketDemand ? " · " + ProduceMarketShortage : "");
        internal const string ViewFarmDelivery = "Xem tuyến giao hàng";
        internal const string FarmDeliveryTitle = "Tuyến giao nông sản";
        internal static string FarmDeliveryDirection(string origin, string destination) => $"{origin} → {destination}";
        internal const string FarmDeliveryBack = "Về bảng công trình";
        internal const string FarmDeliveryUpdating = "Đang cập nhật tuyến";
        internal const string FarmDeliveryNoResult = "Chưa có kết quả giao hàng";
        internal const string FarmDeliveryNoDeliveries = "Chưa có nông sản giao trong lượt";
        internal const string FarmDeliveryWarehouseEmpty = "Kho hết hàng";
        internal const string FarmDeliveryMarketFull = "Chợ đã đủ hàng";
        internal const string FarmDeliverySameRoad = "Hai điểm giao chung ô đường mặt tiền";
        internal static string FarmDeliveryStop(BuildingModel model, int x, int z) =>
            $"{(model == BuildingModel.FarmWarehouse ? FarmWarehouse : model == BuildingModel.RiceMill ? RiceMill : model == BuildingModel.NightMarket ? NightMarket : "Chợ khu phố")} ({x}, {z})";
        internal static string FarmDeliveryRow(string name, int units, bool inTransit = false) =>
            inTransit ? $"{name}\nĐã giữ {units} đơn vị" : $"{name}\nĐã giao {units} đơn vị";
        internal static string FarmDeliveryDemand => $"Nhu cầu {CitySimulation.FarmMarketDemand} đơn vị mỗi lượt";
        internal static string FarmDeliveryTotal(bool warehouse, int units) => warehouse
            ? $"Đã giao lượt gần nhất {units} đơn vị"
            : $"Đã nhận lượt gần nhất {units}/{CitySimulation.FarmMarketDemand} đơn vị";
        internal static string FarmDeliveryState(FarmDeliveryStatus status, bool warehouse) => status switch
        {
            FarmDeliveryStatus.NoResult => FarmDeliveryNoResult,
            FarmDeliveryStatus.Updating => FarmDeliveryUpdating,
            FarmDeliveryStatus.WarehouseEmpty => FarmDeliveryWarehouseEmpty,
            FarmDeliveryStatus.MarketFull => warehouse ? FarmMarketsSatisfied : FarmDeliveryMarketFull,
            FarmDeliveryStatus.NoRoute => FarmNoMarketRoute,
            FarmDeliveryStatus.InTransit => "Có chuyến xe đang giao",
            FarmDeliveryStatus.NoDeliveries => FarmDeliveryNoDeliveries,
            _ => ""
        };
        internal static string FarmSoilName(FarmSoil soil) => soil switch
        {
            FarmSoil.Alluvial => "Đất phù sa",
            FarmSoil.Loam => "Đất thịt",
            FarmSoil.Poor => "Đất bạc màu",
            _ => ""
        };
        public const string RiceFarm = "Trang trại lúa";
        public const string VegetableFarm = "Trang trại rau";
        public const string FarmWarehouse = "Kho nông sản";
        public const string RiceMill = "Xưởng xay lúa";
        public const string RailStation = "Ga tàu khách";
        internal const string FreightRailStation = "Ga tàu hàng";
        internal const string NeedConnectedPassengerStations = "Chọn ga khác có ray nối tới ga đi, đủ chiều dài và đủ ngân sách.";
        internal static string EntityActionHint(bool train, bool field) => train ?
            "Chọn ga đích có ray nối tới ga này." :
            field ? "Kéo vẽ ranh ruộng rồi bấm Áp dụng" : "Chạm cạnh trường để đặt dãy lớp rồi bấm Áp dụng";
        internal const string RailChooseDestination = "Chọn lại ga đích";
        internal static string PassengerWagons(int wagons, int limit) => $"{wagons}/{limit} toa";
        internal static string PassengerQuote(RailTrainQuote quote) =>
            quote.Issue == RailPurchaseIssue.Route ? NeedConnectedPassengerStations :
            quote.Issue == RailPurchaseIssue.Platform ? "Đường ray ngắn hơn chiều dài đoàn tàu." :
            quote.Price == 0 ? RailBuyStatus(quote.Issue) :
            $"{Price(quote.Price, false)} · {quote.Capacity} chỗ · {quote.Length:0} m\nVận hành ${quote.OperatingCost:N0}/lượt · {RailBuyStatus(quote.Issue)}";
        internal const string RailBuy = "Mua tàu";
        internal const string RailBuyPassenger = "Tàu khách";
        internal const string RailBuyFreight = "Tàu hàng";
        internal const string RailBuyNeedsRoute = "Tạo tuyến qua ga này trước khi mua tàu.";
        internal const string RailWaitingForTrain = "Chưa mua tàu. Chọn một ga trên tuyến để mua.";
        internal static string RailEngineName(RailEngine engine) => engine switch
        {
            RailEngine.Light => "Đầu máy Nhẹ",
            RailEngine.Standard => "Đầu máy Tiêu chuẩn",
            RailEngine.Heavy => "Đầu máy Hạng nặng",
            _ => "Đầu máy cũ"
        };
        internal static string RailConsistLabel(bool second, RailEngine engine) =>
            $"Đoàn {(second ? 2 : 1)} · {(engine == RailEngine.None ? "Chưa mua" : RailEngineName(engine))}";
        internal static string RailBuyAction(bool second, RailEngine engine) =>
            engine != RailEngine.None ? "Thay đoàn" : second ? "Mua thêm đoàn" : RailBuy;
        internal static string RailSecondConsist(RailEngine engine, int wagons, bool active) =>
            $"Đoàn 2 · {RailEngineName(engine)} · {wagons} toa" +
            (active ? "" : " · Chờ nối lại ray riêng");
        internal static string RailBuyStatus(RailPurchaseIssue issue) => issue switch
        {
            RailPurchaseIssue.Platform => "Đoàn tàu dài hơn sân ga ngắn nhất.",
            RailPurchaseIssue.CargoOnTrain => "Chờ tàu dỡ hết hàng trước khi thay đoàn.",
            RailPurchaseIssue.Funds => "Thiếu ngân sách.",
            RailPurchaseIssue.SecondTrack => "Đoàn 2 cần một đường ray riêng nối qua tất cả các ga của tuyến.",
            RailPurchaseIssue.FirstTrain => "Mua đoàn 1 trước khi thêm đoàn 2.",
            RailPurchaseIssue.Wagons => "Số toa vượt giới hạn đầu máy.",
            _ => ""
        };
        internal const string RailYard = "Bãi container";
        internal static string RailYardHint => $"Bãi {MapDimensions(2, 2)} cần chung cạnh với ga hàng hoặc bãi đã nối với ga.";
        internal const string PortYard = "Bãi container cảng";
        internal static string PortYardHint => $"Bãi {MapDimensions(3, 3)} chứa 32 container. Đặt chung cạnh với cảng hàng hoặc bãi đã nối cảng.";
        internal const string ChangeYardOwner = "Đổi nơi quản lý";
        internal static string ContainerYardOwner(bool port, int x, int z, int selected, int count) =>
            $"{(port ? "Cảng" : "Ga")} quản lý: ({x}, {z}) · {selected}/{count}";
        internal static string PortStock((int Imports, int Exports, int Capacity) stock) =>
            $"Kho {stock.Imports + stock.Exports}/{stock.Capacity} · Chờ giao {stock.Imports} · Chờ xuất {stock.Exports}";
        internal const string RailCurveFailed = "Cua ray quá gắt hoặc bị chắn. Kéo dài đoạn cong để đổi hướng.";
        public const string PassengerTrain = "Tuyến tàu khách";
        public const string FreightTrain = "Tuyến tàu hàng";
        public const string RailTransit = "Tàu hỏa";
        public const string RailFares = "Tiền vé tàu hỏa";
        public const string RailOperations = "Vận hành tàu hỏa";
        public const string RailTrackHint = "Kéo để đặt ray trên đất trống, kể cả ở dốc";
        public const string DoubleRailHint = "Kéo để đặt hai ray song song · đảo chiều kéo để đổi bên";
        public const string RailTrackBlocked = "Kiểm tra đất trống, góc cua và ngân quỹ";
        public static string RailStationHint => $"Chọn giữa hàng trong của lô {MapDimensions(3, 2)}. Đường bộ ở cạnh dài, kéo ray vào hai đầu ngắn.";
        public const string RailRouteHint = "Chạm lần lượt ít nhất hai ga tàu hỏa";
        public const string RailInvalidRoute = "Kiểm tra ray nối liền, độ dài tuyến và phần ray đã có tàu";
        public const string RailInvalidStation = "Chọn ga khác có đường bộ và ray liền kề";
        public const string RailNoRoutes = "Chưa có tuyến tàu hỏa";
        public const string RailInterrupted = "Gián đoạn · kiểm tra ga và đường ray";
        public static string RailLength(int tiles) => $"Dài {FormatMapDistance(tiles)}";
        public static string RailCargoCount(int trips, int capacity) => $"Đã giao {trips:N0}/{capacity:N0} lô hàng mỗi lượt";
        public const string MetroRoutes = "Tuyến metro";
        public const string MetroBuildMenu = "Tàu điện ngầm";
        public const string PublicTransit = "Giao thông công cộng";
        public const string MetroStationHint = "Ga cần ô đất trống cạnh đường";
        public const string MetroRouteHint = "Chạm lần lượt ít nhất hai ga";
        public const string MetroInvalidStation = "Chọn ga khác có đường liền kề";
        public const string MetroInvalidPath = "Tuyến quá dài hoặc có ga mất lối vào";
        public const string MetroCannotAfford = "Ngân quỹ không đủ";
        public const string MetroRouteUnavailable = "Hiện không thể mở thêm tuyến";
        public const string MetroNoRoutes = "Chưa có tuyến metro";
        public const string MetroNoBoardings = "Chưa có lượt lên xuống";
        public const string MetroFares = "Tiền vé metro";
        public const string MetroOperations = "Vận hành metro";
        public static string MetroStationCount(int count) => $"{count} ga";
        public static string MetroTunnelQuote(int length, int cost) => $"Hầm {FormatMapDistance(length)} · ${cost:N0}";
        public static string MetroStationUsage(int riders) => $"Lên/xuống {riders:N0} khách/lượt";
        public static string MetroBusiest(int x, int z, int riders) => $"Ga đông nhất ({x}, {z}) · {riders:N0} lượt lên xuống";
        public const string BusTransit = "Xe buýt";
        public const string BusRoutes = "Tuyến xe buýt";
        public const string BusStopHint = "Đặt trạm trên ô trống cạnh đường";
        public const string BusStopNeedsRoad = "Trạm cần ô đất trống cạnh đường";
        public const string BusRouteHint = "Chạm lần lượt các trạm để tạo tuyến";
        public const string BusInvalidStop = "Chọn một trạm khác có đường nối";
        public static string BusInterruptedLeg(int leg, int count) =>
            $"Gián đoạn từ trạm {leg + 1} đến trạm {(leg + 1) % count + 1}";
        public const string BusNoRoutes = "Chưa có tuyến xe buýt";
        public const string BusRouteActive = "Đang chạy";
        public const string BusRouteInterrupted = "Gián đoạn";
        public const string BusConfirmRoute = "Tạo tuyến";
        public const string BusClearDraft = "Hủy tuyến đang vẽ";
        public const string BusDeleteRoute = "Xóa tuyến";
        public const string BusFares = "Tiền vé xe buýt";
        public const string BusOperations = "Vận hành xe buýt";
        public const string BusConfirmDelete = "Chạm lại để xóa";
        public static string BusRouteName(int id) => $"Tuyến {id}";
        public static string BusStopCount(int count) => $"{count} trạm";
        public static string BusRoutePassengers(int riders, int capacity) => $"Khách {riders}/{capacity} mỗi lượt";
        public static string BusRouteBudget(int fares, int operating) =>
            $"Vé ${fares:N0} · Chi ${operating:N0} · Ròng {(fares - operating):+#,##0;-#,##0;0}";
        public const string TrafficJam = "Kẹt xe";
        public const string CustomNeighborhoodPark = "Công viên khu phố";
        public const string CustomPlaza = "Quảng trường tự vẽ";
        internal const string CustomPlazaHintV2 = "Kéo để vẽ viền quảng trường, thả tay để xây. Quảng trường không được đè lên đường.";
        public static string CustomParkHint => $"Kéo tô vùng liền nhau từ {MapArea(1)} đến {MapArea(CitySimulation.MaxCustomParkArea)}, có mép giáp đường.";
        public const string CustomParkClear = "Xóa vùng tô";
        public const string CustomParkConfirm = "Xác nhận xây";
        internal static string CustomParkName(BuildingModel model) =>
            model == BuildingModel.Plaza ? CustomPlaza : CustomNeighborhoodPark;
        internal static string CustomParkArea(int area) => $"Diện tích {MapArea(area)}";
        internal static string CustomParkUnitStats(int cost, int upkeep) => $"Mỗi {MapArea(1)} · Giá ${cost:N0} · Duy trì ${upkeep:N0}";
        internal static string CustomParkPlacement(CustomParkQuote quote)
        {
            if (quote.Issue == CustomParkIssue.Empty) return CustomParkHint;
            if (quote.Issue == CustomParkIssue.Size) return $"Tối đa {MapArea(CitySimulation.MaxCustomParkArea)}. Xóa vùng tô để chọn lại.";
            string issue = quote.Issue switch
            {
                CustomParkIssue.Water => "Chỉ đặt trên đất liền.",
                CustomParkIssue.Slope => "Các ô phải phẳng và cùng cao độ.",
                CustomParkIssue.Occupied => "Có ô đã bị chiếm.",
                CustomParkIssue.Disconnected => "Các ô phải liền nhau theo cạnh.",
                CustomParkIssue.Road => "Cần ít nhất một mép giáp đường để đặt cổng.",
                CustomParkIssue.Funds => "Không đủ ngân sách.",
                CustomParkIssue.Unavailable => "Chưa thể xây công trình này.",
                _ => "Mũi tên chỉ vị trí cổng."
            };
            return $"{CustomParkArea(quote.Area)} · Giá ${quote.Cost:N0} · {Upkeep(quote.Upkeep)}\n{issue}";
        }

        public const string TrafficTapRoad = "Chạm ô đường để xem luồng giao thông.";
        public const string TrafficUpdating = "Đang cập nhật";
        public const string TrafficNoTrips = "Chưa có chuyến qua đoạn này";
        public const string TrafficUnavailable = "Chưa có dữ liệu";
        public const string TrafficDirectionUnavailable = "Chưa có chiều lưu thông";
        public const string TrafficFilterTrucks = "Xe tải  ↔  Đổi bộ lọc";
        public const string TrafficFilterCommuters = "Xe đi làm  ↔  Đổi bộ lọc";
        public const string TrafficRouteMostUsed = "Tuyến thường dùng nhất · đoạn đi bằng đường bộ";

        private static readonly string[] TrafficHeadings = { "← Tây", "→ Đông", "↓ Nam", "↑ Bắc" };
        internal static string TrafficDirection(int heading, bool canSwitch) =>
            canSwitch ? $"{TrafficHeadings[heading]}  ·  Đổi chiều" : TrafficHeadings[heading];
        internal static string TrafficSelectedRoad(int x, int z) => $"Ô đường ({x}, {z})";
        internal static string TrafficEndpoint(string district, int x, int z) =>
            string.IsNullOrEmpty(district) ? $"Khu ({x}, {z})" : $"{district} ({x}, {z})";
        internal static string TrafficPair(string from, string to, int trips) =>
            $"{from} → {to}\n{trips:N0} chuyến";
        internal static string SignalApproachCosts(int average, int split)
        {
            int preference = TrafficLightRules.SignalPreference(split);
            string northSouth = FormatMapDistance(TrafficLightRules.WaitForApproach(average, preference, 2) / 10f);
            string eastWest = FormatMapDistance(TrafficLightRules.WaitForApproach(average, preference, 0) / 10f);
            return $"Chi phí chờ quy đổi · Bắc–Nam: {northSouth} · Đông–Tây: {eastWest}";
        }

        internal const string RoadUpgradeTitle = "Đổi loại đường tại chỗ";
        internal static string RoadUpgradeSummary(RoadType type, int count) =>
            $"{RoadName(type)} · Vùng chọn {MapArea(count)} · Không cần thêm đất";

        internal static string RoadUpgradeMessage(RoadUpgradeIssue issue) => issue switch
        {
            RoadUpgradeIssue.Changed => RoadEditSelectionChanged,
            RoadUpgradeIssue.Unsupported => "Chỉ đổi giữa đường 2 làn và đường hàng cây trên mặt đất, ngoài cầu và đoạn cong",
            RoadUpgradeIssue.Unchanged => "Các ô đã dùng loại đường này",
            RoadUpgradeIssue.Funds => "Thiếu ngân sách để đổi loại đường",
            _ => ""
        };

        internal static string LogisticsFarmSupply(int raw, int milled, int received, int demand, bool hasResult) =>
            $"Tồn nông sản {raw:N0} trong kho · Tồn gạo {milled:N0} tại xưởng" +
            (hasResult ? $"\nChợ nhận {received:N0}/{demand:N0} đơn vị lượt gần nhất" : "\nNhu cầu chợ " + demand.ToString("N0") + " đơn vị/lượt");

        internal const string LogisticsNoIssue = "Chưa thấy điểm nghẽn trong số liệu hiện có";
        internal static string LogisticsFocusIssue(LogisticsIssue issue, int x, int z) => issue switch
        {
            LogisticsIssue.Full => $"Xem kho hoặc bãi đầy ({x}, {z})",
            LogisticsIssue.NoMarketRoute => $"Xem điểm chưa có đường tới chợ ({x}, {z})",
            LogisticsIssue.MillNoPower => $"Xem xưởng xay thiếu điện ({x}, {z})",
            LogisticsIssue.MarketShortage => $"Xem chợ thiếu nông sản ({x}, {z})",
            _ => LogisticsNoIssue
        };

        internal static string RailDispatchLine(RailDispatchReport report) =>
            $"Hàng qua ga · Đề xuất: {report.Offered:N0} · Chờ trên chuỗi: {report.Waiting:N0} · Đang đi: {report.Moving:N0} · Đã giao lượt trước: {report.Delivered:N0}";

        internal const string TransitModeBus = "Buýt";
        internal const string TransitModeMetro = "Metro";
        internal const string TransitModeRail = "Tàu";
        internal const string TransitModeFerry = "Phà";
        internal static string TransitTransferRiders(int count) => $"Khách chuyển tuyến: {count:N0}";

        internal const string TrafficPin = "Ghim số hiện tại";
        internal const string TrafficUnpin = "Bỏ ghim";
        internal static string TrafficSampleTick(long tick) => $"Lượt tính {tick:N0}";
        internal static string TrafficComparison(long tick, double before, double now, double truckBefore, double truckNow) =>
            $"So với lượt {tick:N0} · Tải quy đổi {before:0.##} → {now:0.##} xe con · Xe tải {truckBefore:0.#}% → {truckNow:0.#}% tải";

        internal static string TrafficDirectionLoad(TrafficDirectionFlow flow, int units, bool truck)
        {
            int trips = truck ? flow.TruckTrips : flow.CarTrips;
            string summary = $"Tải quy đổi (xe con tương đương/lượt tính)\n" +
                $"Tổng {flow.TotalLoad / (double)units:0.##} · Xe đi làm {flow.CarLoad / (double)units:0.##}\n" +
                $"Xe tải {flow.TruckLoad / (double)units:0.##} · Xe buýt {flow.BusLoad / (double)units:0.##}\n" +
                $"Xe tải chiếm {flow.TruckLoadShare:0.#}% tải quy đổi";
            if (trips == 0) return summary + (truck ? "\nChưa có chuyến xe tải theo chiều này" :
                "\nChưa có chuyến xe đi làm theo chiều này");
            if (truck) return summary + $"\n{trips:N0} chuyến xe tải";
            summary += $"\n{trips:N0} chuyến xe đi làm · Cặp theo khu đại diện";
            if (flow.UnpairedCarTrips != 0)
                summary += $"\n{flow.UnpairedCarTrips:N0} chuyến đường nhánh chưa có cặp đi–đến";
            return summary;
        }

        public static readonly string TrafficLegend =
            $"Xanh: dưới {CitySimulation.BusyRoadLoad}%\nVàng: {CitySimulation.BusyRoadLoad}–{CitySimulation.JammedRoadLoad}%\nĐỏ: trên {CitySimulation.JammedRoadLoad}%";
        public static string TrafficLoad(int percent) => $"Tải đường {percent}%";
        public const string WorldMap = "Toàn bản đồ";
        public const string Close = "Đóng";
        public const string Locked = "Khóa";
        public const string InfoTitle = "Thông tin ô";
        public const string FocusInspectedCell = "Xem gần";
        internal const string RemoveExtensionFirst = "Hãy phá phần mở rộng trước khi phá công trình chính.";
        internal static string UtilityOutputChange(int output, bool increase) =>
            $"{UtilityOutput} {output}% · {(increase ? "+" : "−")}{UtilityCatalog.OutputStep}%";
        internal const string InspectorMainIssue = "Vấn đề cần chú ý";
        internal const string InspectorMore = "Thêm thao tác";
        internal const string InspectorPin = "Ghim";
        internal const string InspectorUnpin = "Bỏ ghim";
        internal const string InspectorBack = "Quay lại";
        internal const string InspectorPinRemoved = "Đối tượng đang xem đã bị xóa";
        internal const string InspectorViewPower = "Xem mạng điện";
        internal const string InspectorViewWater = "Xem mạng nước";
        internal const string InspectorViewTraffic = "Xem luồng giao thông";
        internal const string InspectorViewGarbage = "Xem mạng thu gom rác";
        internal const string InspectorBuildRoad = "Xây đường";
        internal const string InspectorAdjustOutput = "Chỉnh công suất";
        internal const string InspectorCargoShortage = "Cửa hàng thiếu hàng nhập";
        internal const string InspectorCargoBlocked = "Cơ sở đang gặp trở ngại khi chuyển hàng";
        internal const string InspectorMarketNoRoute = "Chưa có tuyến giao hàng từ kho tới chợ này";
        internal static string InspectorMarketShortage(int units) =>
            $"Chợ thiếu nông sản · đã nhận {units}/{CitySimulation.FarmMarketDemand} đơn vị";
        internal static string InspectorRoadJam(int load) => $"Đoạn đường ùn tắc · tải {load}%";
        internal static string InspectorNearbyJam(int load) => $"Đường sát công trình ùn tắc · tải {load}%";
        internal const string InspectorInfrastructure = "Hạ tầng và nhu cầu sử dụng";
        internal static string InspectorDemand(string utility, string amount) => $"Nhu cầu {utility.ToLowerInvariant()} · {amount}";
        internal const string InspectorServices = "Dịch vụ trong vùng phủ";
        internal const string InspectorUpgrades = "Nâng cấp & Vận hành";
        internal const string InspectorBlockers = "Điểm nghẽn & Phát triển";
        internal const string InspectorDemographics = "Dân cư, học vấn & công cộng";
        internal const string InspectorDetails = "Chi tiết bổ sung";
        internal const string InspectorQuickOverlays = "Chuyển nhanh lớp phủ";
        internal const string InspectorLegend = "Chú thích màu bản đồ";
        internal const string InspectorNetworkOverview = "Tổng quan toàn thành phố";
        internal const string InspectorChipPower = "Điện";
        internal const string InspectorChipWater = "Nước";
        internal const string InspectorChipSewage = "Thoát nước";
        internal const string InspectorChipGarbage = "Rác";
        internal const string InspectorChipEducation = "Giáo dục";
        internal const string InspectorChipHealth = "Y tế";
        internal const string InspectorChipPolice = "An ninh";
        internal const string InspectorChipFire = "Cứu hỏa";
        internal const string InspectorResidents = "Cư dân";
        internal const string InspectorWorkforce = "Lao động";
        internal const string InspectorStudents = "Học sinh";
        internal const string InspectorLandValue = "Giá đất";
        internal const string InspectorCapacity = "Công suất sử dụng";
        internal const string InspectorFleet = "Xe đang chạy";
        internal const string InspectorStorage = "Tồn kho / Bãi chứa";
        internal const string InspectorCargoOk = "Hàng hóa ổn định · Xem Logistics";
        internal const string InspectorCargoIssue = "Cần kiểm tra Logistics";
        internal const string InspectorDistrictTap = "Quận · Chạm mở chính sách";
        internal const string InspectorAges = "Cơ cấu độ tuổi (Trẻ / LĐ / Cao tuổi)";
        internal const string InspectorTrafficTrips = "Luồng đi và đến";
        internal const string InspectorTrafficComparison = "So sánh lưu lượng";
        internal const string InspectorTrafficMix = "Tỷ trọng lưu lượng (Xe con / Tải / Buýt)";
        internal const string InspectorSignalInstall = "Lắp đèn giao thông";
        internal const string InspectorSignalRemove = "Tháo đèn giao thông";
        internal const string InspectorLevelPrefix = "Cấp";
        internal const string InspectorOverlayPower = "Điện";
        internal const string InspectorOverlayWater = "Nước";
        internal const string InspectorOverlayTraffic = "Giao thông";
        internal const string InspectorOverlayGarbage = "Rác";
        internal const string InspectorOverlayEducation = "Giáo dục";
        internal const string InspectorOverlayGrowth = "Nhà ở";
        internal const string InspectorOverlaySoil = "Đất NN";
        internal const string InspectorOverlayHappiness = "Hạnh phúc";
        internal const string AgeOverlay = "Độ tuổi";
        internal static string ExportByPort(int units) => $"Xuất khẩu qua Cảng: {units:N0}";
        internal static string ExportByGate(int units) => $"Xuất khẩu qua Cổng rìa map: {units:N0}";
        internal const string IndustrialGateExportActive = "Đang xuất khẩu dư qua Cổng rìa map";
        internal const string StatsAgeTitle = "Cơ cấu độ tuổi";
        internal const string StatsAgeOverlay = "Bản đồ tuổi";
        internal const string AgeLegendChildren = "Nhiều trẻ em (nhà liền kề, biệt thự)";
        internal const string AgeLegendWorkers = "Chủ yếu lao động (chung cư)";
        internal const string AgeLegendSeniors = "Tỷ lệ cao tuổi cao (có phủ Y tế)";
        internal static string AgeCityBreakdown(int children, int workers, int seniors)
        {
            int total = children + workers + seniors;
            if (total <= 0) return "Chưa có cư dân";
            int cPct = children * 100 / total;
            int sPct = seniors * 100 / total;
            int wPct = 100 - cPct - sPct;
            return $"Trẻ {children:N0} ({cPct}%) · LĐ {workers:N0} ({wPct}%) · Cao tuổi {seniors:N0} ({sPct}%)";
        }
        internal const string InspectorStatusSurplus = "Dư";
        internal const string InspectorStatusBalanced = "Ổn định";
        internal const string InspectorStatusDeficit = "Quá tải";
        public static string ConfirmInspectedDemolition(int cost) => $"Chạm lần nữa để phá · ${cost:N0}";
        public const string OverlayLegend =
            Happiness + "\nĐỏ (10) · Vàng (55) · Xanh (100)\n\nPhủ dịch vụ\nLam: Giáo dục\nNgọc: Y tế\nChàm: Công an\nCam: Cứu hỏa\nXám: Khác";

        public static string WorldMapTitle(int size) => $"Thế giới {MapDimensions(size, size)} · Chạm để đến";
        public static string UnlockAt(int population) => $"Mở ở {population.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN"))} dân";
        public static string Unlocked(string names) => $"Đã mở khóa: {names}";
        public static string Price(int amount, bool perCell) => perCell ? $"Chi phí: ${amount:N0}/{MapArea(1)}" : $"Chi phí: ${amount:N0}";
        public static string BridgePrice(int water, int bank) => $"Chi phí qua nước: ${water:N0}/{FormatMapDistance(1)}\nĐầu cầu mới: ${bank:N0}/{FormatMapDistance(1)}";
        public static string Upkeep(int amount) => $"Duy trì: ${amount:N0}/lượt";
        public static string ParkHappiness(int points) => $"{Happiness}: +{points}";
        public static string Radius(int cells) => $"Bán kính: {FormatMapDistance(cells)}";
        public static string Seats(int seats) => $"Học sinh: {seats:N0} chỗ";

        public static string ShortModel(BuildingModel model, string name) => model switch
        {
            BuildingModel.OfficeTower => "Tháp VP",
            BuildingModel.ShoppingMall => "Trung tâm TM",
            BuildingModel.HighStreet => "Phố cửa hàng",
            BuildingModel.PolicePost => "Chốt công an",
            BuildingModel.PoliceStation => "Công an quận",
            BuildingModel.ProvincialPolice => "Công an tỉnh",
            BuildingModel.Clinic => "Phòng khám",
            BuildingModel.Hospital => "BV quận",
            BuildingModel.ProvincialHospital => "BV tỉnh",
            BuildingModel.FireStationSmall => "Cứu hỏa phố",
            BuildingModel.FireStation => "Cứu hỏa quận",
            BuildingModel.ProvincialFireStation => "PCCC tỉnh",
            BuildingModel.Harbor => "Cảng",
            BuildingModel.WaterPump => "Bơm nhỏ",
            BuildingModel.LargeWaterPump => "Bơm lớn",
            BuildingModel.SewagePlant or BuildingModel.WastewaterWorks => "Nước thải",
            BuildingModel.DieselPlant => "Điện diesel",
            BuildingModel.CoalPlant => "Điện than",
            BuildingModel.FusionPlant => "Nhiệt hạch",
            BuildingModel.Workshop => "Xưởng",
            BuildingModel.BotanicalGarden => "Vườn cảnh",
            BuildingModel.ClockTower => "Tháp đồng hồ",
            BuildingModel.CityTheatre => "Nhà hát",
            BuildingModel.HistoryMuseum => "Bảo tàng",
            BuildingModel.WindPlant => "Điện gió",
            BuildingModel.RecyclingCentre => "Tái chế",
            _ => name
        };
    }
}
