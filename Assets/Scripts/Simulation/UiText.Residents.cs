using XCity.V2;

namespace XCity
{
    public static partial class UiText
    {
        internal const string ResidentProfiles = "Hồ sơ cư dân";
        internal const string ResidentBuildingProfiles = "Cư dân, học sinh và nhân viên";
        internal const string ResidentAllDistricts = "Toàn thành phố";
        internal const string ResidentAge = "Tuổi";
        internal const string ResidentNonBinary = "Phi nhị nguyên";
        internal const string ResidentEducation = "Học vấn đã hoàn thành";
        internal const string ResidentIndustries = "Ngành của cư dân đang làm việc";
        internal const string ResidentLocalJobs = "Việc làm tại khu vực";
        internal const string ResidentEmptyJobs = "Việc còn trống";
        internal const string ResidentLocalSeats = "Ghế học tại khu vực";
        internal const string ResidentEmptySeats = "Ghế học còn trống";
        internal const string ResidentFlow = "Biến động dân số";
        internal const string ResidentHousehold = "Hộ gia đình";
        internal const string ResidentMissingHome = "Chưa có nhà";
        internal const string ResidentDisplaced = "Cư dân chưa có nhà";
        internal const string ResidentNoProfiles = "Chưa có hồ sơ tại tòa nhà này.";
        internal const string ResidentUnknown = "Chưa có dữ liệu";
        internal const string ResidentSchool = "Trường";
        internal const string ResidentWorkplace = "Nơi làm việc";
        internal const string ResidentHome = "Nhà";
        internal const string ResidentDestination = "Đích chuyến đi";
        internal const string ResidentReturnHome = "Về nhà";
        internal const string ResidentJob = "Nghề";
        internal const string ResidentDailyIncome = "Thu nhập mỗi ngày";
        internal const string ResidentPreviousPage = "Trang trước";
        internal const string ResidentNextPage = "Trang sau";
        internal const string ResidentYesterday = "Hôm qua";
        internal const string ResidentToday = "Hôm nay";

        internal static readonly ResidentAgeGroup[] ResidentAgeOrder =
        {
            ResidentAgeGroup.Age0To2, ResidentAgeGroup.Age3To5, ResidentAgeGroup.Age6To11,
            ResidentAgeGroup.Age12To14, ResidentAgeGroup.Age15To17, ResidentAgeGroup.Age18To24,
            ResidentAgeGroup.Age25To44, ResidentAgeGroup.Age45To64, ResidentAgeGroup.Age65Plus
        };
        internal static readonly EducationTierV2[] SchoolOrder =
        {
            EducationTierV2.Preschool, EducationTierV2.Primary, EducationTierV2.MiddleSchool,
            EducationTierV2.HighSchool, EducationTierV2.University
        };
        internal static string SchoolLevelName(EducationTierV2 tier) =>
            ResidentCredentialNames[CitizenAssignmentRulesV2.Grade(CitizenAssignmentRulesV2.Credential(tier))];

        internal static string MissingSchoolNames(int mask)
        {
            if (mask == 0) return HudEducationWarning;
            var names = new System.Collections.Generic.List<string>();
            foreach (var tier in SchoolOrder)
                if ((mask & (1 << (int)tier)) != 0) names.Add(SchoolLevelName(tier));
            return "Thiếu trường " + string.Join(", ", names);
        }

        internal static readonly string[] ResidentAgeRanges =
            { "0–2", "3–5", "6–11", "12–14", "15–17", "18–24", "25–44", "45–64", "65+" };
        internal static readonly string[] ResidentGenderNames = { "Nữ", "Nam", ResidentNonBinary };
        internal static readonly string[] ResidentCredentialNames =
            { "Chưa hoàn thành cấp học", "Mầm non", "Tiểu học", MiddleSchoolLevel, HighSchoolLevel, "Đại học" };
        internal static readonly string[] ResidentIndustryNames =
            { "Chưa phân ngành", "Thương mại", "Sản xuất", "Vận tải", "Văn phòng", "Giáo dục", "Y tế", "Hạ tầng công cộng" };
        internal static readonly string[] ResidentHealthNames = { "Khỏe mạnh", "Bệnh nhẹ", "Bệnh nặng" };
        internal static readonly string[] ResidentWorkStatus =
            { "Chưa đến tuổi lao động", "Đang đi học", "Đang tìm việc", "Có việc làm", "Đã nghỉ hưu" };
        internal static readonly string[] ResidentOccupationNames =
        {
            "", "Phụ bán hàng", "Chuyên viên bán hàng", "Quản lý cửa hàng", "Công nhân sản xuất", "Kỹ thuật viên sản xuất",
            "Kỹ sư công nghiệp", "Nhân viên logistics", "Tài xế", "Điều phối viên logistics", "Nhân viên văn phòng",
            "Kỹ thuật viên CNTT", "Lập trình viên", "Nhân viên trường học", "Trợ giảng", "Giáo viên",
            "Nhân viên chăm sóc", "Kỹ thuật viên y tế", "Nhân viên lâm sàng", "Nhân viên công trình công cộng",
            "Kỹ thuật viên tiện ích", "Kỹ sư xây dựng dân dụng", "Công nhân xây dựng", "Kỹ thuật viên xây dựng",
            "Kỹ sư công trình", "Nhân viên nhà tang lễ", "Điều phối viên tang lễ", "Quản lý dịch vụ mai táng"
        };
        internal static readonly string[] ResidentTripPurposes = { "Đi học", "Đi làm", "Mua sắm", "Khám bệnh", "Giải trí" };

        internal static string ResidentFlowCounts(in ResidentTrendSampleV2 day) =>
            $"Sinh {day.Births:N0} · Tử {day.Deaths:N0} · Đến {day.Arrivals:N0} · Rời {day.Departures:N0}";
    }
}
