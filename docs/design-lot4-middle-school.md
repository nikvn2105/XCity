# Lô 4 — Thiết kế đề xuất: Trường THCS và quyết định Trường Liên cấp (chờ Lead duyệt trước khi code)

- **Trạng thái:** Đề xuất sau rà soát toàn bộ diff tài liệu. Chờ Lead ký Q1–Q6 trước khi code.
- **Mốc mã nguồn kiểm chứng:** `main` cục bộ `e8196dbce5a8bf70339bac3435ee135359f21247`, tiếp nối `agenthub/task_469_f89f4b` tại `0f944ddf601edf37293d14479aaedce1ab8fe378`. Lead gộp nhánh tài liệu sau lô 3 và đối chiếu lại đầu nhánh tích hợp trước khi cấp ID.
- **Lộ trình tham chiếu:** Mục 2 · Lô 4 & Lô 5A (`XCity — Lộ trình công trình và kiểm thử Unity qua GitHub`), tuân thủ `ponytail` mức **Full**.

## Bằng chứng bàn giao cho Critic và Lead

Các phát hiện hiện trạng dưới đây được đối chiếu với mã ở `e8196dbce5a8bf70339bac3435ee135359f21247`. Các số liệu THCS và Liên cấp là kết quả áp công thức hiện hành cho thông số đề xuất. Gộp tài liệu sau lô 3, rồi đối chiếu lại các điểm neo mã và ID trên nhánh tích hợp trước khi triển khai.

Worktree bàn giao dùng nhánh `agenthub/task_cad_41e54a`. Reflog ghi fast-forward từ base `e8196dbc` tới `0f944ddf601edf37293d14479aaedce1ab8fe378` của nhánh nguồn `agenthub/task_469_f89f4b`. Toàn bộ diff với base chỉ thêm `docs/design-lot4-middle-school.md`.

| Mục Critic cần xác minh | Trích đoạn để đọc khi diff bị cắt | Điểm neo |
| --- | --- | --- |
| Sức chứa, dự báo và phân bổ thực | `PublicSeats = 720` ở hàng 6. Sau 0/1/2 cánh, hai mẫu A có 480/640/800 và 900/1.200/1.500 chỗ, còn `HighSchool` có 720/960/1.200. Thẻ đọc chỗ thân. Inspector hiển thị tải độ phủ trên trần hiệu dụng. Dự báo đặt trường đếm chênh lệch cư dân trong các hộ được phủ và ứng viên bắt đầu ở 0 cánh. Phân bổ thực gán từng người 12–17 tuổi theo mạng đường, bán kính và ghế còn trống của cơ sở hoạt động. | §2.3, `SchoolCatalog.cs`, `ScalarFieldsV2.cs`, `CitizenAssignmentsV2.cs`, `ResidentStatisticsV2.cs` |
| ID và luồng đặt tay | Hai ID A dự kiến 99/100 nếu đầu nhánh tích hợp vẫn có ID lớn nhất là 98. Chỉ cấp cho mẫu đã duyệt, nối cuối enum và khóa số sau phát hành. Preview/commit cùng dùng quote đang chặn số lớn hơn 98. Thành phố mẫu và atlas quét enum. | §1.3, §2.2–2.3, `BuildingEntity.cs`, `XCityPreviewCityV2.cs`, `XCityBootstrap.BuildCardArtPreview.cs` |
| Điều kiện Liên cấp | L0 chờ phân bổ ba bậc, quota và trần dùng chung, UI ba bậc và test phân bổ/save-load. L1 cần Lead ký riêng rủi ro trên save, nhãn tạm 12–17 tuổi, khóa ID/đăng ký đầy đủ và kiểm thông số một bậc. Trần đề xuất theo 0/1/2 cánh là 1.800/2.250/2.700. | §3.2, `ServiceCoverageV2.Capacity`, `CitizenAssignmentsV2.RefreshSites` |
| Cổng, mesh và apron | Ngưỡng ở `(0, +D/2)`, trụ lùi 0,6 m, lối chính rộng 6 m. Apron thân THCS rộng 2,8 m nối đến `Access.RoadPoint`. Renderer hiện chọn apron theo ba ID cũ và cánh dùng cùng ID với thân. Kiểm riêng cánh T/P, xoay hai bên đường và preview/commit. | §2.4, `CampusCatalog.GatePoint`, `BuildingMeshFactory.Schools.cs`, `BuildingRendererV2.cs` |
| Hình học lưu cho 5A | Dùng kích thước và tiếp cận của entity đã lưu để dựng cổng/apron. Giữ hình học cánh đã xây. Neo ô trống theo mép lô lưu và kích thước cánh tương thích. Nếu chỉ đổi cánh, kích thước thân trùng nhau nên cần dấu hiệu nhận diện khác hoặc giữ kích thước ô. Kiểm cả save v0 và v1. | §4–5, `CitySnapshotV2.cs`, `BuildingManagerV2.MigrateBuildingScale`, `CampusCatalog.TryLayout` |
| Quyết định chờ Lead | Q1 số mẫu, Q2 Liên cấp, Q3 menu, Q4 cánh/bán kính, Q5 phạm vi sửa apron và bảo trì Inspector, Q6 chỗ và nhóm tuổi. Khuyến nghị A, L0, UI-1, công thức cánh hiện hành, sửa đồng bộ theo Q5 và giữ nhóm 12–17. | §8 |

---

## 1. Kiểm kê hiện trạng từ mã nguồn

### 1.1. Các tệp lõi đã đọc và kiểm chứng
- Catalog & luật: `Assets/Scripts/Simulation/Rules/SchoolCatalog.cs`, `BuildingModel.cs`, `BuildingCatalog.cs`, `BuildingRules.cs`, `CampusCatalog.cs`, `ServiceCatalog.cs`, `UtilityCatalog.cs`, `HousingRules.cs`, `CitizenAssignmentRulesV2.cs`.
- Mô phỏng & Save: `Assets/Scripts/Simulation/V2/BuildingEntity.cs`, `ScalarFieldsV2.cs` (`ServiceCoverageV2`, `ScalarFieldsV2`), `CitizenAssignmentsV2.cs`, `ResidentRegistryV2.cs`, `ResidentStatisticsV2.cs`, `CityEconomyV2.cs`, `CitySnapshotV2.cs`, `PollutionSeparationRules.cs`, `XCityPreviewCityV2.cs`.
- Hiển thị, UI & Placement/Preview: `Assets/Scripts/BuildingMeshFactory.Schools.cs`, `Assets/Scripts/V2/BuildingRendererV2.cs`, `Assets/Scripts/Simulation/UiText.cs`, `UiText.Residents.cs`, `Assets/Scripts/XCityBootstrap.BuildBar.cs`, `BuildCardArtwork.cs`, `BuildCardArtPreview.cs`, `Campuses.cs`, `InfoView.cs`, `Gridless.cs`, `Residents.cs`.
- Kiểm thử hiện có: `Tests/XCity.Simulation.Tests/SchoolTiersOverhaulTests.cs`, `CitizenAssignmentsTests.cs`, `V2CampusTests.cs`, `V2ServiceBalanceTests.cs`, `V2BuildingPlacementTests.cs`, `Assets/Tests/EditMode/BuildingAccessEditModeTests.cs`.

### 1.2. Bảng kiểm kê đầy đủ 12 ID trường hiện có (số liệu kiểm lại trực tiếp từ mã)

Quy ước chung trong mã: `ZoneUnit = 4 m`, `BuildingCatalog.Footprint` = `(Width/4, Depth/4)`, cổng mặt tiền ở **Giữa** (`CampusGate.Middle`, `ParkingSpots = 0`, không có gara xe dịch vụ, `RoofUpgrade = CampusRoof.None`), có đúng **2 ô mở rộng `SchoolWing`** ở hai bên trái/phải (`T` và `P`, đều `OwnFrontage = true`, đặt sát mép trước `z = (Depth - WingDepth)/2`).

| Enum ID (`BuildingModel`) | Tier / Rank | Footprint (m) / ô 4 m | Diện tích (m²) | Cao (m) | Chỗ cơ sở | Đất/chỗ (m²) | Giá / Bảo trì | Mở khóa (dân) | Bán kính (m) | Thưởng đất (m / +điểm) & Hạnh phúc | Việc / Điện (kW) / Nước (m³/h) | Ô `SchoolWing` T & P (m) | Tăng mỗi cánh (+chỗ / m² cánh / giá / bảo trì) | Tổng tối đa 2 cánh (chỗ / m² / m² mỗi chỗ) |
| --- | --- | --- | ---: | ---: | ---: | ---: | --- | ---: | ---: | --- | --- | --- | --- | --- |
| `Preschool` (4) | T0 / R1 | 32×24 (8×6) | 768 | 7 | 120 | 6.40 | 350 / 4 | 200 | 1,000 | 33.0 / +0 · +0 | 14 / 35 / 6 | 12×12 (144 m²) | +40 (3.60 m²/c) · 160 / 1 | 200 / 1,056 / 5.28 |
| `UrbanPreschool` (89) | T0 / R2 | 44×32 (11×8) | 1,408 | 8 | 240 | 5.87 | 800 / 10 | 200 | 1,150 | 39.6 / +5 · +0 | 28 / 70 / 12 | 12×12 (144 m²) | +80 (1.80 m²/c) · 320 / 2 | 400 / 1,696 / 4.24 |
| `ModernPreschool` (90) | T0 / R3 | 56×40 (14×10) | 2,240 | 9 | 380 | 5.89 | 1,550 / 20 | 200 | 1,300 | 46.2 / +10 · +4 | 44 / 111 / 19 | 12×12 (144 m²) | +126 (1.14 m²/c) · 480 / 4 | 632 / 2,528 / 4.00 |
| `PrimarySchool` (5) | T1 / R1 | 48×36 (12×9) | 1,728 | 9 | 360 | 4.80 | 700 / 12 | 200 | 1,100 | 55.0 / +0 · +0 | 28 / 35 / 6 | 16×16 (256 m²) | +120 (2.13 m²/c) · 320 / 4 | 600 / 2,240 / 3.73 |
| `UrbanPrimarySchool` (91) | T1 / R2 | 64×48 (16×12) | 3,072 | 11 | 680 | 4.52 | 1,600 / 26 | 200 | 1,265 | 66.0 / +5 · +0 | 53 / 66 / 11 | 16×16 (256 m²) | +226 (1.13 m²/c) · 640 / 7 | 1,132 / 3,584 / 3.17 |
| `ModernPrimarySchool` (92) | T1 / R3 | 80×56 (20×14) | 4,480 | 12 | 1,100 | 4.07 | 3,100 / 48 | 200 | 1,430 | 77.0 / +10 · +4 | 86 / 107 / 18 | 16×16 (256 m²) | +366 (**0.70** m²/c) · 960 / 12 | 1,832 / 4,992 / 2.72 |
| `HighSchool` (6) | T2 / R1 | 64×48 (16×12) | 3,072 | 14 | 720 | 4.27 | 1,250 / 24 | 500 | 1,300 | 77.0 / +0 · +0 | 52 / 65 / 12 | 20×20 (400 m²) | +240 (1.67 m²/c) · 550 / 8 | 1,200 / 3,872 / 3.23 |
| `UrbanHighSchool` (93) | T2 / R2 | 88×64 (22×16) | 5,632 | 14 | 1,350 | 4.17 | 2,800 / 52 | 500 | 1,495 | 92.4 / +5 · +0 | 98 / 122 / 23 | 20×20 (400 m²) | +450 (**0.89** m²/c) · 1,100 / 15 | 2,250 / 6,432 / 2.86 |
| `ModernHighSchool` (94) | T2 / R3 | 112×72 (28×18) | 8,064 | 16 | 2,200 | 3.67 | 5,200 / 95 | 500 | 1,690 | 107.8 / +10 · +4 | 159 / 199 / 37 | 20×20 (400 m²) | +733 (**0.55** m²/c) · 1,650 / 24 | 3,666 / 8,864 / 2.42 |
| `University` (7) | T3 / R1 | 88×64 (22×16) | 5,632 | 19 | 1,600 | 3.52 | 2,400 / 52 | 4,000 | 1,600 | 110.0 / +0 · +0 | 120 / 120 / 24 | 24×24 (576 m²) | +480 (1.20 m²/c) · 1,000 / 16 | 2,560 / 6,784 / 2.65 |
| `UrbanUniversity` (95) | T3 / R2 | 120×80 (30×20) | 9,600 | 20 | 3,000 | 3.20 | 5,600 / 115 | 4,000 | 1,840 | 132.0 / +5 · +0 | 225 / 225 / 45 | 24×24 (576 m²) | +900 (**0.64** m²/c) · 2,000 / 30 | 4,800 / 10,752 / 2.24 |
| `ModernUniversity` (96) | T3 / R3 | 152×96 (38×24) | 14,592 | 23 | 4,800 | 3.04 | 10,500 / 210 | 4,000 | 2,080 | 154.0 / +10 · +4 | 360 / 360 / 72 | 24×24 (576 m²) | +1,440 (**0.40** m²/c) · 3,000 / 48 | 7,680 / 15,744 / 2.05 |

*Ghi chú công thức hiện có trong mã:*
- **Sân & cổng hình học (`BuildingMeshFactory.Schools.cs`):** Viền cỏ `±0.49W × ±0.49D`; sân lát `±0.43W × ±0.43D` (gạch đỏ ở R1, `LotPaving` ở R2–R3); lối đi chính rộng `6 m` (`x ∈ [-3, 3]`, `z ∈ [0.09D, 0.50D]`, `SchoolMainPathY = 0.042`); cổng chính tại `z = 0.50D - 0.6 m` với 2 trụ ở `x = ±3.2 m` và biển ngang `7.2 m` ở `y = 2.93 m`. Khối chính phía sau `z = -0.29D` (thường `0.78W × 0.27D`, cao `floors × 3.25 m`. Công thức `floors = tier == 2 ? Clamp(level+1, 2, 3) : level+1` dùng `tier` cho `Rank` và `level` cho chỉ số bậc). Cánh phụ nội khu ở `x = ±0.30W, z = -0.015D` quay mặt vào sân (`SchoolWingFacing`). R1 có cột cờ + sân gạch + nhà xe đạp (từ `level >= 2`); R2 có sân thể thao + nhà đa năng + sảnh trước; R3 thêm đường chạy (ở `level == 2`), cầu nối kính và pin mặt trời.
- **Công thức `SchoolWing` hiện hành (`BuildingRules.cs:76-89`, `CampusCatalog.cs:274-281`):** Rộng cánh `12 + (int)Tier * 4` m, sâu cánh `((int)Tier + 3) * 4` m (chỉ phụ thuộc `Tier`, không phụ thuộc `Rank`), chỗ cánh `Seats / 3` (riêng Đại học `Seats * 3 / 10`), giá `baseCost * Rank`, bảo trì `WingSeats / 30`. Mesh `BuildSchoolWing` luôn dựng `1` tầng (Mầm non) hoặc `2` tầng (các bậc còn lại) và quay mặt vào sân qua `SchoolWingFacing`.
- **Hành vi giáo dục hiện hành:** `EducationTierV2` chỉ có 4 giá trị (`0..3`, `EducationTierCount = 4`), `ResidentAgeGroup` gộp tuổi `12–17` vào 1 nhóm duy nhất (`Age12To17`) ánh xạ vào `EducationTierV2.HighSchool`. Hộ gia đình nâng `EducationLevel` theo 3 nấc `0 → 1 (Preschool|Primary) → 2 (HighSchool) → 3 (University)`.

### 1.3. Các điểm ràng buộc & bất nhất kỹ thuật phát hiện trực tiếp trong mã
1. **`SchoolCatalog.cs:46`** lấy `PublicSeats` theo chỉ số `All[(int)Tier * 3]`. Lô 4 nối hàng mới sau 12 hàng cũ và thêm ánh xạ `TryGet`, giữ `HighSchool` (720 chỗ) ở hàng 6. Bước hành vi phải kiểm mẫu số khi tách bậc.
2. **`BuildingEntity.cs:759`** chặn quote hình học dùng chung khi đặt tay bằng `(uint)model > (uint)BuildingModel.FestivalStage` (giá trị `98`) → mọi ID mới thêm sau `FestivalStage` sẽ bị từ chối đặt tay nếu không đổi điều kiện này sang `Enum.IsDefined(typeof(BuildingModel), model)` (đã dùng ở dòng 268 và 1194).
3. **`XCityPreviewCityV2.cs:92`** yêu cầu **mọi** giá trị trong `Enum.GetValues(typeof(BuildingModel))` đều phải được đặt trong thành phố mẫu (`Require(_placed.Contains(model))`), và `XCityBootstrap.BuildCardArtPreview.cs:56` quét toàn bộ enum để xuất atlas `"model/" + (int)model`.
4. **`SchoolTiersOverhaulTests.cs:25`** kiểm cứng `Assert.Equal(12, SchoolCatalog.All.Length)` → cần cập nhật kỳ vọng độ dài danh mục khi Lô 4 thêm mẫu đã duyệt, trong khi giữ nguyên toàn bộ 12 `[InlineData]` cũ.
5. **Hai sai lệch nhỏ sẵn có giữa Renderer / Inspector / Economy (đề xuất chốt phạm vi ở Q5):**
   - `BuildingRendererV2.cs:474`: nhánh apron lối vào `SchoolMainPathY` rộng `2.8 m` chỉ liệt kê `PrimarySchool | HighSchool | University` (9 mẫu trường còn lại rơi xuống nhánh mặc định `2.2 m`, cao `0.055`).
   - `XCityBootstrap.InfoView.cs:854-856`: khi soi trực tiếp thực thể con `SchoolWing`, Inspector gọi `CampusCatalog.Upkeep(SchoolWing)` trả fallback **`5`**, trong khi `CityEconomyV2.cs:1634` thu đúng `BuildingRules.SchoolWing(b.Model).Upkeep` (`1..48`).
   - *(Ghi chú cho 5A)* `XCityBootstrap.Gridless.cs:641` vẫn còn đường cũ `BuildTool.SchoolExtensionV2` vẽ khung rộng cố định `4 m` (`halfWidth = 2`), trong khi Inspector thực tế dùng `BeginCampusUpgradeV2` (`BuildTool.CampusExtensionV2`) đọc đúng `CampusCatalog.TryLayout`.
6. **Đăng ký mẫu A:** `CampusCatalog` liệt kê từng mẫu, `BuildBar` liệt kê từng thư mục trường. Mỗi ID mới cần các mục này cùng tên/nhãn `UiText`, mesh THCS, vị trí thành phố mẫu và kiểm đường xuất atlas. Kiểm luôn asset thành phố mẫu đang phát hành nếu quy trình yêu cầu cập nhật.

---

## 2. Đề xuất khuôn viên THCS (Lô 4 — áp dụng Ponytail Full)

### 2.1. Vai trò và số lượng mẫu thực sự cần có
- **Khuyến nghị chính (Phương án A — 2 mẫu THCS):** Chỉ thêm **2 khuôn viên THCS** thực sự lấp khoảng trống giữa Tiểu học (`48×36 / 360 chỗ`, `64×48 / 680 chỗ`) và THPT (`64×48 / 720 chỗ`, `88×64 / 1,350 chỗ`):
  1. **`MiddleSchool` — Trường THCS phổ thông (Hạng 1, tuyến phường/xã):** Lô gọn `56×40 m` (chiều sâu `40 m` khớp đúng 1 block 2 dãy nhà ống `20 m + 20 m`), `480 chỗ`, giá `900` nhẹ hơn `HighSchool` (`1,250`), giúp người chơi phủ bậc trung học ở các khu dân cư vừa và nhỏ mà không phải nhét lô `64×48 m`.
  2. **`UrbanMiddleSchool` — Trường THCS đô thị (Hạng 2, tuyến quận / cụm chung cư):** Lô `76×52 m`, `900 chỗ`, phục vụ cụm `VnSocialHousing` / `VnMidriseCondo` / `VnTownhouseRow`, nằm đúng giữa `UrbanPrimarySchool` (`64×48 m · 680 chỗ`) và `UrbanHighSchool` (`88×64 m · 1,350 chỗ`).
- **Vì sao KHÔNG đề xuất `ModernMiddleSchool` (Hạng 3) mặc định trong Lô 4:**
  - Trong đô thị Việt Nam, phân khúc trường hiện đại/quốc tế hiếm khi chỉ làm riêng 4 lớp THCS mà thường đi theo mô hình liên cấp; 2 bậc Phổ thông + Đô thị đã đủ phủ toàn dải mật độ dân cư cho THCS.
  - Tuy vậy, nếu Lead muốn giữ đối xứng 3 hạng giống 4 bậc cũ, **Phương án B** bên dưới đã tính sẵn thông số cho `ModernMiddleSchool` để chốt ngay mà không phải thiết kế lại.

### 2.2. Bảng thông số áp dụng cho khuôn viên THCS (và các phương án tùy chọn)

*Quy tắc cấp ID duy nhất (`BuildingModel`, append-only `max(BuildingModel) + 1` tại thời điểm merge vào `main`):*
- **Một quy tắc duy nhất — không giữ chỗ số trước, không để khoảng trống enum:** Chỉ khai báo thành viên `enum` trong `BuildingModel.cs` cho những mẫu **được Lead duyệt đưa vào code** (không thêm enum giữ chỗ vì `XCityPreviewCityV2` và `BuildCardArtPreview` quét toàn bộ `Enum.GetValues(typeof(BuildingModel))`). Mọi mẫu mới được nối nối tiếp vào cuối `BuildingModel` với giá trị nguyên `max(BuildingModel) + 1` tại commit merge vào `main` (khớp hoàn toàn 99 giá trị hiện hữu `0..98`, không gán số nhảy cóc và không tranh số với các lô ngoài giáo dục nếu merge xen kẽ).
- **Khóa bất biến sau lần phát hành đầu tiên:** Ngay trong PR phát hành từng mẫu, bắt buộc thêm ca kiểm khóa cứng `(int)BuildingModel.<Name>` (theo mẫu `V2TubeHouseTests.cs:54` và `V2UnifiedRailAndPortModulesTests.cs:11`). Sau khi phát hành, số nguyên đó **cố định vĩnh viễn** (không bao giờ đổi số, không chèn vào giữa, không tái dùng).
- **Ánh xạ dùng cho Lô 5A và Save theo từng thứ tự duyệt** *(giả định từ mốc hiện tại `FestivalStage = 98` khi chưa có lô khác chèn vào cuối `BuildingModel`; nếu có lô khác merge trước một đợt sau, đợt sau lấy `max(BuildingModel) + 1` thực tế tại thời điểm merge)*:
  - **Duyệt A ở Lô 4:** `MiddleSchool = 99`, `UrbanMiddleSchool = 100`.
  - **Duyệt A + B cùng đợt Lô 4:** `MiddleSchool = 99`, `UrbanMiddleSchool = 100`, `ModernMiddleSchool = 101`.
  - **Duyệt A ở Lô 4 → kích hoạt Liên cấp sau (không duyệt B):** `MiddleSchool = 99`, `UrbanMiddleSchool = 100`; khi merge Liên cấp, `InterlevelSchool = max(BuildingModel) + 1` (`= 101` nếu chưa có lô khác xen giữa).
  - **Duyệt A ở Lô 4 → kích hoạt Liên cấp → duyệt B sau cùng:** `MiddleSchool = 99`, `UrbanMiddleSchool = 100`, `InterlevelSchool = max_đợt_Liên_cấp + 1` (ví dụ `101`), `ModernMiddleSchool = max_đợt_B + 1` (ví dụ `102`) — **tuyệt đối không đổi số của `InterlevelSchool` đã phát hành**.
  - **Duyệt A + B ở Lô 4 → kích hoạt Liên cấp sau:** `MiddleSchool = 99`, `UrbanMiddleSchool = 100`, `ModernMiddleSchool = 101`, `InterlevelSchool = max_đợt_Liên_cấp + 1` (ví dụ `102`).
  - **Hợp đồng ánh xạ cho 5A & Save:** Tài liệu và danh mục đầu vào **Lô 5A** luôn ánh xạ bằng **tên biểu tượng `BuildingModel.<Name>`** (bất biến với thứ tự duyệt, đọc số nguyên thực tế từ `BuildingModel.cs` sau khi Lô 4 merge). Dữ liệu **Save** (`SavedBuildingEntity.Model`, JSON lưu số nguyên enum) và **Build Card Atlas** (`"model/" + (int)model`) luôn neo theo số nguyên đã khóa vĩnh viễn trong `BuildingModel.cs` từ lần phát hành đầu tiên của mẫu đó.

| Mẫu mới (`BuildingModel` · cấp ID theo `max + 1` ở §2.2) | Trạng thái đề xuất | Vai trò & bậc vận hành ở Lô 4 | Footprint cũ → mới (m / ô 4 m) | Cao (m) | Điểm vào / Cổng & Sân *(chi tiết đồng bộ ở §2.4)* | Ô con `SchoolWing` (T & P, `OwnFrontage = true`) | Chỗ cơ sở (m²/chỗ) | Tăng mỗi cánh (+chỗ / m² cánh / giá / bảo trì) | Tổng 2 cánh (chỗ / m² / m² mỗi chỗ) | Giá / Bảo trì | Bán kính phục vụ | Việc / Điện (kW) / Nước (m³/h) |
| --- | --- | --- | --- | ---: | --- | --- | ---: | --- | --- | --- | --- | --- |
| `MiddleSchool` (`99` ở Lô 4 từ mốc `98`) | **Khuyến nghị (A)** | THCS phường/xã · `Rank 1` · dùng nhóm `HighSchool` | Mới → **56×40** (14×10 · 2,240 m²) | 11 | `CampusGate.Middle` (`x = 0`), lùi lô chuẩn `setback = 1.0 m`, tim trụ cổng `z = +D/2 - 0.6 m`, lối đi chính `6 m` chạm `+D/2`, apron `2.8 m`, 0 chỗ đỗ dịch vụ. Khối chữ U 3 tầng + sân gạch cờ + nhà xe đạp. | T (`-38, +10`) & P (`+38, +10`): **20×20 m** (400 m²) | **480** (4.67) | **+160** (2.50 m²/c) · **550 / 5** | 800 / 3,040 / 3.80 | **900 / 16** | **1,300 m** | 35 / 43 / 8 |
| `UrbanMiddleSchool` (`100` ở Lô 4 từ mốc `98`) | **Khuyến nghị (A)** | THCS quận/đô thị · `Rank 2` (`+5` đất) · dùng nhóm `HighSchool` | Mới → **76×52** (19×13 · 3,952 m²) | 13 | `CampusGate.Middle` (`x = 0`), lùi lô `1.0 m`, tim trụ cổng `z = +D/2 - 0.6 m`, lối đi chính `6 m` chạm `+D/2`, apron `2.8 m`, 0 chỗ đỗ dịch vụ. Khối chữ U 3 tầng + sân thể thao đa năng + nhà đa năng nhỏ + nhà xe đạp. | T (`-48, +16`) & P (`+48, +16`): **20×20 m** (400 m²) | **900** (4.39) | **+300** (1.33 m²/c) · **1,100 / 10** | 1,500 / 4,752 / 3.17 | **2,000 / 35** | **1,495 m** | 65 / 81 / 15 |
| `ModernMiddleSchool` (`max + 1`, = `101` nếu duyệt cùng A ở Lô 4) | *Tùy chọn (B)* | THCS hiện đại · `Rank 3` (`+10` đất, `+4` hạnh phúc) · dùng nhóm `HighSchool` | Mới → **96×64** (24×16 · 6,144 m²) | 15 | `CampusGate.Middle` (`x = 0`), lùi lô `1.0 m`, tim trụ cổng `z = +D/2 - 0.6 m`, lối đi chính `6 m` chạm `+D/2`, apron `2.8 m`. Khối hiện đại 3–4 tầng, mặt kính, sân thể thao + cầu nối kính + mái xanh. | T (`-58, +20`) & P (`+58, +20`): **20×24 m** (480 m²) | **1,600** (3.84) | **+450** (1.07 m²/c) · **1,100 / 15** | 2,500 / 7,104 / 2.84 | **4,150 / 69** | **1,560 m** *(hoặc 1,690 m nếu giữ nguyên Tier)* | 116 / 144 / 27 |
| `InterlevelSchool` (`max + 1` tại đợt kích hoạt theo §3.2) | *Tùy chọn (L0: chưa code ở Lô 4; chỉ bật khi đạt điều kiện §3.2)* | Liên cấp phổ thông (Tiểu học + THCS + THPT) · `Rank 3` (`+10` đất, `+4` hạnh phúc) | Mới → **104×68** (26×17 · 7,072 m²) | 15 | `CampusGate.Middle` (`x = 0`), lùi lô `1.0 m`, tim trụ cổng `z = +D/2 - 0.6 m`, lối đi chính `6 m` chạm `+D/2`, apron `2.8 m`. Tổ hợp 2 khối học liên thông cầu kính, sân thể thao & nhà đa năng dùng chung. | T (`-62, +22`) & P (`+62, +22`): **20×24 m** (480 m²) | **1,800** (3.93) *(trần tổng)* | **+450** (1.07 m²/c) · **1,300 / 15** | **2,700** (trần cứng) / 8,032 / 2.97 | **4,800 / 78** | **1,600 m** | 130 / 163 / 30 |

*Kiểm chứng hình học & kinh tế của bảng trên (đối chiếu trực tiếp theo từng Hạng):*
- **Hình học:** Mọi kích thước thân và cánh đều chia hết cho `4 m` (`ZoneUnit`); tọa độ offset `Side` đảm bảo 2 ô `T`/`P` bám sát cạnh trái/phải (`|Offset.X| - sw/2 == W/2`), thẳng hàng mép trước (`Offset.Z + sd/2 == D/2`) và **không chồng lấn** với thân hoặc nhau khi xoay bất kỳ góc nào.
- **Đất/chỗ cơ sở (m²/chỗ) nằm chặt giữa Tiểu học và THPT ở cả 3 hạng:**
  - Hạng 1: Tiểu học `4.80` → **THCS `4.67`** → THPT `4.27`.
  - Hạng 2: Tiểu học `4.52` → **THCS `4.39`** → THPT `4.17`.
  - Hạng 3 *(tùy chọn B)*: Tiểu học `4.07` → **THCS `3.84`** → THPT `3.67`.
  - Cánh `SchoolWing` của THCS giữ `2.50`, `1.33` và `1.07 m²/chỗ`, chủ động thoáng hơn tình trạng cánh quá chật (`0.55–0.89 m²/chỗ`) của THPT đô thị/hiện đại; vì vậy tổng mật độ khi gắn đủ 2 cánh ở Hạng 2 (`3.17 m²/chỗ`) ngang Tiểu học đô thị (`3.17`) và thoáng hơn THPT đô thị (`2.86`).
- **Giá xây thân/chỗ nằm giữa Tiểu học và THPT. Cánh A giữ giá theo hạng của nhóm `HighSchool` với giá trên mỗi chỗ cánh cao hơn:**
  - Hạng 1: Tiểu học `1.94` → **THCS `1.88`** → THPT `1.74` (cánh: **`3.44`** so với `2.67` Tiểu học và `2.29` THPT).
  - Hạng 2: Tiểu học `2.35` → **THCS `2.22`** → THPT `2.07` (cánh: **`3.67`** so với `2.83` Tiểu học và `2.44` THPT).
  - Hạng 3 *(tùy chọn B)*: Tiểu học `2.82` → **THCS `2.59`** → THPT `2.36` (cánh: `2.62` → **`2.44`** → `2.25`).
- **Bảo trì/chỗ bám sát mặt bằng theo Hạng của danh mục hiện hành:**
  - Hạng 1: Tiểu học `12/360 = 0.0333`, **THCS `16/480 = 0.0333`**, THPT `24/720 = 0.0333` (cùng bằng chính xác `1/30`).
  - Hạng 2: Tiểu học `26/680 = 0.0382`, THPT `52/1,350 = 0.0385`. Với `900 chỗ`, dải `[0.0382, 0.0385]` tương ứng `[34.42, 34.67]` không có số nguyên nên làm tròn thành **`35`** (`0.0389/chỗ`, chênh `< 0.5` đơn vị bảo trì; nếu Lead muốn không vượt THPT có thể chọn `34` = `0.0378/chỗ`).
  - Hạng 3: Tiểu học `48/1,100 = 0.0436`, THPT `95/2,200 = 0.0432`; **THCS hiện đại `69/1,600 = 0.0431`** và **Liên cấp `78/1,800 = 0.0433`** bám sát cùng mặt bằng Hạng 3.
- **Việc làm / điện / nước:** Các giá trị trong bảng dùng `SchoolSpec.ScaleBySeats` theo mốc `HighSchool` (`720 chỗ → 52 việc, 65 kW, 12 m³/h`), kể cả Liên cấp ở chế độ tạm L1. Bước hành vi phải chốt lại mẫu số và thông số Liên cấp khi triển khai đa bậc.
- **Nếu duyệt B:** Chốt riêng cánh `20×24 m`, `+450` chỗ, giá `1,100` và bán kính `1,560` hay `1,690 m` trước khi code. Công thức Rank 3 hiện tại với thân `1,600` chỗ cho cánh `20×20 m`, `+533` chỗ, giá `1,650`, bảo trì `17` và bán kính `1,690 m`.

### 2.3. Phân loại / định danh tối thiểu & cơ chế tái sử dụng nhóm `HighSchool` hiện hành
1. **Định danh tối thiểu (`BuildingModel`):** Chỉ nối thêm các ID được duyệt ở cuối enum theo quy tắc duy nhất `max(BuildingModel) + 1` tại §2.2 (không thêm enum giữ chỗ; không đổi tên, thứ tự hay giá trị nguyên của 99 ID hiện hữu; khóa bất biến mọi ID mới bằng test hồi quy ngay từ lần phát hành đầu tiên).
2. **Tái sử dụng hoàn toàn nhóm `EducationTierV2.HighSchool` trong Lô 4:**
   - **Không** thêm giá trị mới vào `EducationTierV2`, `EducationCredentialV2` hay `ResidentAgeGroup` trong Lô 4 (`EducationTierCount` giữ nguyên `4`).
   - **Bắt buộc ở Lô 4 — đặt tay và preview:** Sửa chặn `model > FestivalStage` trong `TryQuoteSiteGeometry` (`BuildingEntity.cs:759`) sang `Enum.IsDefined(typeof(BuildingModel), model)` theo §1.3. Preview ghost và commit qua `BuildTool.School` đi qua `TryQuoteManualPlacement` tới hàm này, nên điều kiện hiện tại từ chối cả hai ID dự kiến 99/100. Sau khi sửa và đăng ký layout, kiểm preview/commit của từng mẫu, slot mờ `T`/`P` (`DrawCampusSlotsV2`) và dự báo (`ServiceCoverageV2.ForecastAdditionalResidents`).
   - Sau khi đăng ký đầy đủ, các dòng THCS có `Tier = EducationTierV2.HighSchool` dùng chung các luồng sau:
     - Phục vụ vùng phủ `CoverageV2.Education` và gán học sinh tuổi `12–17` (`CitizenAssignmentsV2`), thống kê ghế học trên tab Cư dân (`ResidentStatisticsV2`), nguồn bảo vệ khỏi ô nhiễm (`PollutionSeparationRules.IsProtectedSensitive`), ngưỡng mở khóa `500` dân (`UnlockPopulation`).
     - Gắn cánh `SchoolWing` qua Inspector (`AddCampusUpgradeRowsV2` → `TryAttachExtension`), trừ ngân sách 1 lần, giữ nguyên khi bị chặn, hỗ trợ Undo/Redo và lưu/nạp.
   - **Quy tắc cho A:** Tái dùng `BuildingRules.SchoolWing` và `CampusCatalog.School`: cánh 20×20 m, `Seats / 3`, giá `550 × Rank`, bảo trì `WingSeats / 30` (chia nguyên). Bán kính giữ `1300 × RadiusScale`. Dùng `Model` để chọn hình ảnh riêng khi cần. Hoãn `BaseRadiusOverride`, `WingWidth`, `WingDepth`, `WingSeats`, `WingCost` đến khi B, Liên cấp hoặc 5A có thông số được duyệt đòi hỏi sai khác.
   - **Menu Xây dựng (`XCityBootstrap.BuildBar.cs`):**
     - **Phương án UI-1 (Khuyến nghị):** Thêm thư mục con **"THCS"** nằm giữa **"Tiểu học"** và **"THPT"** (đổi nhãn thư mục `HighSchoolLevel` hiện tại từ `"Trung học"` thành `"THPT"` để không nhập nhằng); trên thẻ THCS ghi chú ngắn *"Nhóm trung học (12–17 tuổi)"* cho tới khi hoàn thành bước hành vi giáo dục.
     - **Phương án UI-2 (Tối giản hơn):** Đặt 2 mẫu THCS chung trong thư mục **"Trung học"** hiện có cùng 3 mẫu THPT.

#### Sức chứa thiết kế, độ phủ và phân bổ

Với `HighSchool`, `SchoolCatalog.All[(int)Tier * 3]` lấy hàng 6 là trường `HighSchool` gốc có 720 chỗ thiết kế. Giữ `PublicSeats = 720` làm mẫu số của `(amount * Seats + 360) / 720` (chia nguyên), với việc/điện/nước gốc `52/65/12`. Hai mẫu A dùng số chỗ **thân** để tính việc/điện/nước. Gắn cánh tăng chỗ và bảo trì. Ba giá trị `SchoolSpec` của thân giữ nguyên. Tổng chỗ nhóm trung học cộng sức chứa của các cơ sở đủ điều kiện.

| Mẫu | 0 cánh | Sau cánh T hoặc P | Sau cả T và P | Việc / kW / m³/h của thân |
| --- | ---: | ---: | ---: | --- |
| `MiddleSchool` (đề xuất A) | 480 | 640 | 800 | 35 / 43 / 8 |
| `UrbanMiddleSchool` (đề xuất A) | 900 | 1,200 | 1,500 | 65 / 81 / 15 |
| `HighSchool` (mã hiện hành) | 720 | 960 | 1,200 | 52 / 65 / 12 |

Bảng ghi chỗ thiết kế và cũng là trần hiệu dụng ở hiệu suất giáo dục 100%. Với `E = ServiceEfficiencyPercent(BudgetService.Education)`, `ServiceCoverageV2.Capacity` tính `(chỗ thiết kế × E + 50) / 100` sau khi cộng cánh. Ví dụ với `E = 80`, trần theo 0/1/2 cánh lần lượt là `384/512/640`, `720/960/1.200` và `576/768/960`. `EffectiveRadius` cũng nhân bán kính trường với `E / 100`; ở mức này ba mẫu lần lượt còn `1.040 / 1.196 / 1.040 m` ở cả ba trạng thái cánh. Chỗ đã dùng và số cư dân phủ thêm phụ thuộc thành phố.

| Đường đọc trong mã hiện tại | Trước và sau khi gắn cánh | Phần cần làm |
| --- | --- | --- |
| Thẻ xây (`BuildBar`, `BuildCardArtwork`) và hàng nâng cấp (`UiText`, `Campuses`) | Thẻ luôn đọc `school.Seats` (480/900/720). Từng hàng cánh trống hiện +160/+300/+240 chỗ thiết kế. | Lô 4 thêm thẻ, chú thích nhóm 12–17 và kiểm từng ô T/P. |
| Inspector thân (`InfoView`) | `ServedBy / Capacity` là tải độ phủ đã dùng trên trần hiệu dụng. Mẫu số ở 100% đi theo từng cột bảng. Cánh tăng chỗ cho thân và có bảo trì riêng. | Lô 4 kiểm mẫu số sau mỗi cánh và sửa bảo trì Inspector cánh theo Q5. |
| Dự báo đặt trường (`Gridless` → `ForecastAdditionalResidents`) | Ứng viên đặt mới dùng cột 0 cánh. Trường đã có dùng trần hiệu dụng gồm cánh đã xây. Dự báo đo chênh lệch cư dân tại các hộ được phủ, theo điện, mạng đường, bán kính và tải hộ. Với trung học, `ServiceLoad` lấy ít nhất 1 từ `children` và xét `EducationLevel`; `CitizenAssignmentsV2` mới xét tuổi từng người. Hàng gắn cánh hiện báo mức tăng chỗ thiết kế. | Lô 4 tái dùng dự báo đặt mới. Bước hành vi cập nhật dự báo theo tuổi tách và quota Liên cấp. |
| Phân bổ thực (`CitizenAssignmentsV2.RefreshSites`, `RetainSchool`, `FindSeat`; `ResidentStatisticsV2`) | Mỗi trường gốc hoạt động có một `Site`, một tier và cùng trần hiệu dụng. `RefreshSites` loại cánh, công trình chưa hoạt động, không có đường hợp lệ/mạng kết nối, thiếu điện, bỏ hoang hoặc đổ nát. Việc giữ hoặc gán chỗ xét từng người 12–17 tuổi theo bậc, đường tới trường, bán kính và chỗ còn lại. Tab Cư dân tổng hợp `Enrollment / SchoolSeats` theo bậc. Danh sách cư dân của từng trường dùng `Enrollment(building)` và số chỗ từ `TryGetCapacity` (`XCityBootstrap.Residents.cs:255–260`). Trường mất điều kiện hoạt động có thể vắng khỏi thống kê phân bổ dù Inspector còn tính được trần. | Lô 4 kiểm trần và số đã gán riêng với tải độ phủ, giữ nhóm chung. Bước hành vi tách THCS/THPT, đổi phân bổ, thống kê, cảnh báo, dự báo và migration dữ liệu học. |

### 2.4. Quy tắc đồng bộ điểm tiếp cận, cổng, mesh, apron, preview và placement
Để cổng hiển thị luôn khớp chính xác với lối vào mô phỏng trên mọi góc xoay và cả hai bên đường, toàn bộ trường học (cũ và THCS mới) dùng **một quy ước hình học duy nhất**:
1. **Hệ tọa độ cục bộ & điểm tiếp cận (`BuildingEntity.cs:803-816, 908-912`):**
   - `YawRadians = Atan2(-OutwardNormal.X, -OutwardNormal.Z)`; trục ngang `across = (cos(yaw), -sin(yaw))` (`+X` cục bộ), trục mặt tiền `forward = (sin(yaw), cos(yaw)) = -OutwardNormal` (`+Z` cục bộ, hướng từ tâm lô **ra mặt đường**).
   - Mọi trường học dùng `CampusGate.Middle` (`x_local = 0`, `ParkingSpots = 0`). Điểm ngưỡng cổng trên mép lô là **`G_local = (0, +Depth / 2)`** (tọa độ thế giới `G_world = CampusCatalog.GatePoint(b.Footprint, CampusGate.Middle)`).
   - Tách rõ **hai khoảng lùi khác nhau**:
     - **Khoảng lùi lô so với mép đường (`setback`):** Mặc định đặt tay là **`1.0 m`** (`PreviewBuildingV2` & `TryPlaceManual` cùng gọi `TryQuoteManualPlacement(..., setback: 1)`), có thể tự tăng `+1..+3 m` trên đường cong nếu mép lô chạm lề (`BuildingEntity.cs:781-789`). Do đó `Access.RoadPoint` chiếu vào hệ cục bộ nằm tại **`(x = 0, z = +Depth / 2 + setback)`** trên đường thẳng.
     - **Khoảng lùi trụ cổng vào trong lô (trong mesh):** Thống nhất dùng đúng hình học trường hiện hành (`BuildingMeshFactory.Schools.cs:40, 44, 130-145`) cho mọi trường, kể cả `MiddleSchool`: tim 2 trụ cổng (`x = ±3.2 m`, sâu `0.8 m`) và biển ngang (`7.2 m`, cao `2.93 m`) đặt tại **`z_gate = +Depth / 2 - 0.6 m`** (mép ngoài trụ ở `+Depth/2 - 0.2 m`, nằm gọn trong bounds `±Depth/2`), trong khi lối đi chính `SchoolMainPath` rộng `6 m` (`x ∈ [-3, +3]`, cao độ `BaseHeight + SchoolMainPathY`) chạy ra chạm đúng mép lô **`z = +Depth / 2`**.
2. **Đồng bộ Apron (`BuildingRendererV2.cs:420-549`):**
   - Nhánh apron **thân trường** áp dụng cho `CellType.School`, `!b.ParentBuildingId.IsValid` và `SchoolCatalog.TryGet(b.Model, out _)` (chốt phạm vi áp dụng chung 12 ID ở Q5, bắt buộc áp dụng cho toàn bộ THCS mới ở Lô 4): xuất phát tại **`x = 0, z = +b.Depth / 2`**, bề rộng **`2.8 m`**, cao độ ngưỡng `BaseHeight + SchoolMainPathY * CatalogHeightScale(b.Model, b.Type)`, nối tới **`b.Access.RoadPoint`** đã chiếu qua `(across, forward)` theo `b.YawRadians`. Cánh dùng chung `Model` của cha. Ô T/P có `OwnFrontage` trong layout, còn `ExtensionAt` hiện sao chép `Access` của cha vào quote cánh. Giữ mặt cánh quay vào sân theo `SchoolWingFacing` và giữ nhánh apron hiện hành cho cánh cũ, kể cả cánh của ba ID đang nhận apron 2,8 m. Ca EditMode kiểm cánh riêng.
   - Dùng chung phần dựng dải apron của renderer. Phép chiếu lấy đúng X/Z của `RoadPoint` và cộng `0.015 m` ở đầu giáp đường. Khi khoảng hở theo trục mặt tiền nhỏ hơn `0.04 m`, dải hiện hành lấn vào ngưỡng để kín khe. Nếu điểm tiếp cận nằm sâu hơn mép lô quá `0.15 m`, renderer bỏ dải apron. Kiểm nhánh sát mép khi 5A nạp lô cũ.
3. **Đồng bộ Preview và Placement (`XCityBootstrap.Gridless.cs:1100-1141`):**
   - Cả `PreviewBuildingV2` và `TryPlaceManual` đều lấy `Position`, `YawRadians`, `Footprint`, `Access` từ cùng một hàm `TryQuoteManualPlacement`. Mesh ghost (`_buildingGhostV2`) xoay theo `Quaternion.Euler(0, building.YawRadians * Rad2Deg, 0)`, còn slot `T`/`P` (`DrawCampusSlotsV2`) tính từ `slot.Footprint(CampusCatalog.Yard(building))`.
   - *Lưu ý triển khai preview:* `_buildingGhostMeshV2` hiện chỉ dựng lại khi đổi `Model`/`Style` (`Gridless.cs:1126`), nên ghost của cùng một mẫu luôn giữ đúng mặt cổng ở `+Z` cục bộ và xoay khớp `YawRadians` với đường (không phụ thuộc cache apron tĩnh từ vị trí drag đầu tiên — khi dựng ghost trường chỉ cần đảm bảo mặt cổng `+Z` sạch và hướng thẳng về `RoadPoint`, còn sau commit `BuildingRendererV2` dựng apron chính xác tới `Access.RoadPoint` thực tế).

---

## 3. Quyết định về Trường Liên cấp (Interlevel School)

### 3.1. Có cần làm Trường Liên cấp ngay trong Lô 4 không?
- **Khuyến nghị Ponytail Full — Phương án L0 (Hoãn triển khai code Liên cấp sang bước hành vi giáo dục; chỉ chốt trước bảng thông số chuẩn ở đây):**
  - **Lý do kỹ thuật trực tiếp từ mã:** Hiện tại cả `ServiceCoverageV2` (`ScalarFieldsV2.cs:434-514`) lẫn `CitizenAssignmentsV2` (`CitizenAssignmentsV2.cs:66, 252, 286, 357`) đều giả định **1 công trình trường = 1 `EducationTierV2` duy nhất**.
  - Nếu đưa `InterlevelSchool` vào Lô 4 khi chưa có phân bổ chỗ đa bậc, trò chơi buộc phải tính toàn bộ `1,800 chỗ` vào 1 bậc duy nhất (ví dụ `HighSchool`), khiến HUD/Inspector/Thống kê ghế học hiển thị sai bản chất "liên cấp" và tạo ra thay đổi hành vi đột ngột với save của người chơi khi bước hành vi giáo dục tách chỗ ra sau này.
  - Vì vậy, triển khai **2 mẫu THCS** trong Lô 4 và kích hoạt **1 mẫu Liên cấp** ngay cùng bước hành vi đa bậc là phương án ít nợ kỹ thuật và nhất quán nhất cho người chơi.

### 3.2. Thiết kế chuẩn cho 1 mẫu Liên cấp, điều kiện đưa vào mã và phần bàn giao ngay cho Lô 5A
- **Tách bạch quyết định duyệt thiết kế vs đưa vào code Lô 4:**
  - **Duyệt bảng thông số Liên cấp bên dưới KHÔNG đồng thời cho phép đưa `InterlevelSchool` vào Lô 4.**
  - **Phương án L0 (Khuyến nghị — mặc định):** Lead duyệt bảng thông số chuẩn bên dưới để khóa trần công suất và làm mốc tham chiếu cho Lô 5A và bước Hành vi giáo dục; **chưa** thêm `InterlevelSchool` vào `BuildingModel`, `SchoolCatalog`, menu xây (`BuildBar`) hay thành phố mẫu (`XCityPreviewCityV2`) ở Lô 4.
  - **Phương án L1 (Ngoại lệ chạy tạm ở Lô 4):** Chỉ cho phép đưa `InterlevelSchool` vào catalog, menu xây và thành phố mẫu ngay trong Lô 4 khi Lead **phê duyệt riêng ngoại lệ L1** và đáp ứng đủ toàn bộ điều kiện chế độ tạm bên dưới.
- **Thông số chuẩn (chỉ 1 mẫu duy nhất ở hạng Hiện đại / Khu đô thị lớn — Tiểu học + THCS + THPT, không nhân thành 3 hạng):**
  - **Kích thước & tiện ích:** `104×68 m` (`7,072 m²`), cao `15 m`, giá `4,800`, bảo trì `78` (`0.0433/chỗ`, khớp mặt bằng Hạng 3), bán kính `1,600 m`, `Rank 3` (`+10` giá đất, `+4` hạnh phúc), 2 ô cánh `T`/`P` `20×24 m` (`+450 chỗ/cánh`, giá `1,300`, bảo trì `15`).
  - **Phân chỗ theo bậc & trần tài sản dùng chung (Shared-facility cap):**
    - Do sân thể thao, nhà đa năng, thư viện, căng-tin và cổng ra vào là tài sản dùng chung, tổng chỗ **bị khóa trần cứng** thay vì cộng dồn tuyến tính như 3 trường tách rời:
      - **Cơ sở (0 cánh):** Trần tổng **`1,800 chỗ`** (`3.93 m²/chỗ`) = **Tiểu học `720` (40%)** + **THCS `540` (30%)** + **THPT `540` (30%)**.
      - **Mỗi cánh `SchoolWing` (+450 chỗ, tối đa 2 cánh):** Cộng theo đúng tỷ lệ **+180 Tiểu học / +135 THCS / +135 THPT**.
      - **Tối đa (2 cánh):** Trần tổng cứng **`2,700 chỗ`** (`2.97 m²/chỗ`) = **Tiểu học `1,080`** + **THCS `810`** + **THPT `810`**.
    - **Bất biến bắt buộc khi cài đặt ở bước hành vi:**
      - `Enrolled(Primary) ≤ EffectiveCap(Primary)`, `Enrolled(Middle) ≤ EffectiveCap(Middle)`, `Enrolled(High) ≤ EffectiveCap(High)`.
      - `Enrolled(Primary) + Enrolled(Middle) + Enrolled(High) ≤ EffectiveTotalCap` (đã nhân `ServiceEfficiencyPercent(BudgetService.Education)`).
      - Không cho mượn chỗ vượt trần bậc quá `+0%` ở phiên bản đầu (Ponytail: quota cố định theo bậc, không thêm cơ chế tái phân bổ động phức tạp khi chưa có nhu cầu thực).
- **Điều kiện tiên quyết trước khi đưa `InterlevelSchool` vào `SchoolCatalog`, menu xây (`BuildBar`) và thành phố mẫu (`XCityPreviewCityV2`):**
  1. **Đường chuẩn (theo L0 — khuyến nghị):** Chỉ được thêm `BuildingModel.InterlevelSchool` và đưa vào `SchoolCatalog`, `BuildBar`, `XCityPreviewCityV2` sau khi bước Hành vi giáo dục hoàn tất đủ 4 điều kiện:
     - (a) `EducationTierV2` và `CitizenAssignmentsV2` hỗ trợ 1 công trình trường cấp chỗ cho đồng thời 3 bậc (Tiểu học + THCS + THPT) thay vì 1 bậc duy nhất;
     - (b) `ServiceCoverageV2` và `CitizenAssignmentsV2` thực thi quota theo bậc và trần dùng chung `1,800 → 2,250 → 2,700` theo 0/1/2 cánh, có hiệu suất ngân sách. Sau 1 cánh, quota danh nghĩa là `900/675/675`. Chốt cách làm tròn quota và trần tổng để không phát sinh ghế ngoài trần;
     - (c) Thẻ xây dựng, Inspector và tab Cư dân (`ResidentStatisticsV2`) hiển thị tách rõ chỗ theo 3 bậc cùng trần tổng dùng chung (không cộng dồn 1,800 chỗ vào riêng `HighSchool`);
     - (d) Có đủ ca kiểm .NET cho phân bổ đa bậc, hết chỗ từng bậc, chạm trần dùng chung và save/load.
  2. **Đường ngoại lệ (chỉ áp dụng nếu Lead ký phê duyệt riêng Phương án L1 cho Lô 4):** Trước khi merge `InterlevelSchool` vào `SchoolCatalog`, `BuildBar` và `XCityPreviewCityV2` ở Lô 4, bắt buộc thỏa đồng thời 4 điều kiện:
     - (a) Lead ghi chấp thuận tường minh rủi ro chạy tạm 1 bậc (toàn bộ `1,800 / 2,250 / 2,700` chỗ thiết kế theo 0/1/2 cánh tính tạm vào `EducationTierV2.HighSchool`, và chấp nhận thay đổi phân bổ chỗ học trên save đã đặt `InterlevelSchool` khi bước hành vi tách bậc về sau);
     - (b) Thẻ xây dựng (`BuildBar` / `BuildCardArtwork`) và Inspector ghi rõ trạng thái tạm (*"Liên cấp — tạm tính toàn bộ chỗ vào nhóm Trung học 12–17 tuổi"*);
     - (c) Cấp ID đúng quy tắc duy nhất `max(BuildingModel) + 1` tại §2.2 kèm test khóa cứng `(int)BuildingModel.InterlevelSchool`, đồng bộ đủ `SchoolCatalog`, `BuildingCatalog`, `CampusCatalog`, `XCityPreviewCityV2` và `BuildCardArtPreview`;
     - (d) Giữ đúng một tier trong `ServiceCoverageV2` và `CitizenAssignmentsV2`. Nếu ký L1, cả layout, quote, mô phỏng và UI phải dùng bộ thông số đã duyệt: cánh `20×24 m`, `+450` chỗ/cánh, giá `1,300`, bảo trì `15` và bán kính thân `1,600 m`. Công thức nhóm ở Rank 3 với thân `1,800` chỗ cho cánh `20×20 m`, `+600` chỗ, giá `1,650`, bảo trì `20` và bán kính thân `1,690 m`. Kiểm trần `1,800 → 2,250 → 2,700` cùng nhãn tạm trước khi phát hành. L0 giữ các giá trị này ở mức đề xuất.
- **Phần thông số Liên cấp bàn giao ngay cho Lô 5A (áp dụng ngay cả khi chọn L0 chưa code Liên cấp):**
  - **Bàn giao ngay cho 5A (mốc đối chiếu hình học & cân bằng, không phụ thuộc enum `InterlevelSchool`):**
    1. Mốc diện tích/mật độ Hạng 3 (`104×68 m = 7,072 m²`, cao `15 m`, `1,800 chỗ → 3.93 m²/chỗ`; tổng 2 cánh `8,032 m² / 2,700 chỗ → 2.97 m²/chỗ`) để 5A đối chiếu khi chỉnh mật độ `ModernPrimarySchool`, `ModernHighSchool` và nhóm `University`.
    2. Chuẩn ô cánh `SchoolWing` Hạng 3 (`20×24 m = 480 m²`, `+450 chỗ → 1.07 m²/chỗ`, `OwnFrontage = true`, thẳng mép trước) để thống nhất mô-đun và sàn mật độ cánh ở 5A.
    3. Mặt bằng chi phí/bảo trì Hạng 3 (`4,800 / 78` = `2.67` giá/chỗ, `0.0433` bảo trì/chỗ; cánh `1,300 / 15`) và bán kính `1,600 m` để 5A cân chỉnh kinh tế đồng bộ với mẫu Liên cấp về sau.
    4. Quy ước cổng/apron dùng chung (§2.4) và trần công suất tổng dùng chung (`1,800 / 2,250 / 2,700`, tỷ lệ `40% / 30% / 30%`) ở mức bảng đối chiếu tổng công suất cụm trường.
  - **Không bàn giao vào phạm vi code Lô 5A (trừ khi L1 đã được bật ở Lô 4):** khai báo `BuildingModel.InterlevelSchool`, đăng ký `SchoolCatalog`/`BuildBar`/`XCityPreviewCityV2` và logic phân bổ chỗ đa bậc (thuộc bước Hành vi giáo dục).

---

## 4. Quy tắc tương thích 12 ID cũ và dữ liệu save

1. **Không đổi schema save:** Giữ nguyên `CitySnapshotV2.CurrentFormat` và `BuildingScaleVersion = 1`. Không thêm trường mới vào `SavedBuildingEntity` hay `SavedResidentAssignmentV2`.
2. **Bảo toàn 100% ánh xạ 12 ID cũ:**
   - 12 giá trị enum (`4, 5, 6, 7, 89..96`) và 12 hàng đầu `SchoolCatalog.All[0..11]` giữ nguyên thông số (kích thước, sức chứa, giá, bảo trì, bán kính, mở khóa, cánh `SchoolWing`).
   - Với save đã theo kích thước mét (`BuildingScaleVersion = 1`), công trình cũ giữ nguyên `Id`, `Model`, `Position`, `YawRadians`, `Width`, `Depth`, `Height`, `Footprint`, `OwnerParcel`, `Access`, `ParentBuildingId`, `ExtensionKind`, `SlotName`, `EducationLevel`, cùng liên kết cha/con với các cánh `SchoolWing` đã xây. Khi kiểm vòng lưu/nạp, so với giá trị đã ghi ở độ chính xác của `SavedBuildingEntity` và các kiểu hình học lưu kèm (ví dụ `YawRadians` được lượng tử hóa đến 4 chữ số thập phân). Save phiên bản kích thước 0 tiếp tục đi qua migration hiện hành ở Lô 4. Khi 5A đổi kích thước catalog, kiểm cả hai phiên bản.
3. **Phân định rõ nguồn dữ liệu hình học và kinh tế khi tải save (áp dụng cho Lô 4 và khóa hợp đồng tương thích cho Lô 5A):**

| Nhóm dữ liệu | Nguồn đọc khi tải save | Quy tắc bảo toàn trên lô cũ |
| --- | --- | --- |
| **Thân trường cũ** (`Id`, `Model`, `Position`, `YawRadians`, `Width`, `Depth`, `Height`, `Footprint`, `OwnerParcel`, tiền mặt, `EducationLevel`, `SavedResidentAssignmentV2`) | **Đọc nguyên trạng từ save** | Không tự phình hoặc co lô (5A thêm bảo vệ thân trường vào `MigrateBuildingScale` khi đổi kích thước. Hiện nhánh này chỉ chạy với `BuildingScaleVersion == 0` và đã có ngoại lệ park/cultural venue). `BuildingRendererV2` đã truyền `b.Width × b.Depth` vào mesh thân và cánh. 5A giữ nguồn này nếu thay mesh, đồng thời kiểm xử lý `Height` trước nhánh thoát của migration. |
| **Cổng & Apron tiếp cận** (`Access`, `GatePoint`, lưới cổng & lối đi chính) | **Tính từ hình học thực tế của entity đã lưu** (`b.Width`, `b.Depth`, `b.YawRadians`, `b.Footprint`, `b.Access`) | Lối đi chính chạm `+b.Depth/2`, tim trụ cổng ở `+b.Depth/2 - 0.6 m`, apron nối từ `(0, +b.Depth/2)` tới `b.Access.RoadPoint` đã lưu. **Tuyệt đối không** lấy `Width`/`Depth` mới của catalog để tính cổng cho lô cũ. |
| **Cánh `SchoolWing` đã xây** (`ParentBuildingId.IsValid`: `Position`, `YawRadians`, `Width`, `Depth`, `Height`, `Footprint`, `SlotName`, `ExtensionKind`, `Access`) | **Đọc nguyên trạng từ save** | Giữ nguyên 100% vị trí, kích thước, liên kết cha/con và hướng quay vào sân theo entity cánh đã lưu; không dịch chuyển hay đổi kích thước cánh cũ. Ô có `SlotName` đã chiếm (`IsSlotOccupied`) không còn hiện slot trống. |
| **Vị trí & kích thước ô cánh `T`/`P` còn trống** (chưa xây trên trường cũ) | **Neo theo `(b.Width, b.Depth, b.Footprint)` đã lưu** + kích thước cánh tương thích từ `CampusCatalog.TryLayout(in BuildingEntity)` | Trong Lô 4, 12 ID cũ giữ nguyên kích thước nên khớp catalog 100%. Khi 5A đổi kích thước thân, `TryLayout(in BuildingEntity)` phải phát hiện `b.Width != layout.WidthM \|\| b.Depth != layout.DepthM` theo cả hai chiều thay đổi và trả layout tương thích neo sát mép lô đã lưu (`Offset.X = ±(b.Width + sw_compat)/2`, `Offset.Z = +(b.Depth - sd_compat)/2`, với `(sw_compat, sd_compat)` giữ theo định nghĩa tương thích của lô cũ). Nếu chỉ đổi kích thước cánh, phép so kích thước thân không nhận diện được đời lô. 5A phải chốt cách nhận diện layout cũ đáng tin cậy trước khi đổi cánh của ID đã phát hành, hoặc giữ kích thước ô cho ID đó. `Fits()` vẫn kiểm va chạm theo hình học thực. |
| **Thông số kinh tế & mô phỏng** (`Seats` gốc + cánh, `ServiceUpkeep`, `SchoolWing.Upkeep`, `Radius`, `Jobs`, `PowerKw`, `WaterM3h`, `LandValueBonus`, `HappinessBonus`) | **Tính lại từ catalog theo phiên bản** | Với 12 ID cũ, mọi giá trị tính lại trong Lô 4 **bằng y hệt** mốc `e8196dbc`. |

4. **Bố trí dày / ô mở rộng bị chặn:**
   - Mọi ô `T`/`P` còn trống trên cả trường mới lẫn trường tải từ save cũ đều phải qua `TryQuoteExtension` / `Fits()`: nếu bị đường, công trình hàng xóm, dốc hoặc nước chặn sẽ bị từ chối sạch (`CampusIssue.Blocked` / `Road` / `Slope` / `Water`), giữ nguyên ngân sách, sức chứa và không làm hỏng tải save; ô phía đối diện vẫn gắn được độc lập nếu còn đất trống.
   - Quy trình kiểm thử bắt buộc khi code: tải bản sao save cũ (có trường cũ + cánh đã xây và lô nằm sát đường/công trình hàng xóm) → thử gắn cánh ở phía bị chặn và phía trống → lưu lại → tải lần hai, đối chiếu tọa độ cổng, vị trí cánh đã xây, số ghế, ngân sách và liên kết cha/con khớp trước/sau.

---

## 5. Bảng đầu vào bàn giao cho Lô 5A (chỉnh 12 trường hiện có)

Lô 4 **không** sửa thông số của 12 ID cũ; bảng dưới đây tổng hợp dữ liệu đo từ mã để làm đầu vào trực tiếp cho **Lô 5A** *(mọi tham chiếu mẫu mới sang 5A đều dùng **tên biểu tượng `BuildingModel.<Name>`** theo §2.2 và nhận ngay 4 mốc đối chiếu hình học/kinh tế của Liên cấp tại §3.2 kể cả khi chọn L0)*:

| Nhóm ưu tiên ở 5A | Mẫu hiện có | Thông số hiện tại (thân / cánh) | Vấn đề đo được từ mã | Hướng xử lý đề xuất cho 5A |
| --- | --- | --- | --- | --- |
| **Ưu tiên 1 — Cánh `SchoolWing` quá chật** | `ModernHighSchool`, `UrbanHighSchool`, `ModernPrimarySchool`, `UrbanPrimarySchool` | Cánh `20×20` (+733/+450 chỗ → **0.55 / 0.89 m²/c**); cánh `16×16` (+366/+226 chỗ → **0.70 / 1.13 m²/c**), trong khi mesh chỉ dựng 2 tầng | Công thức `CampusCatalog.School` khóa kích thước cánh theo `Tier`, còn chỗ cánh tăng theo `Seats/3` của từng `Rank` | Chốt thông số cánh cần đổi ở 5A; tăng kích thước cánh hoặc hạ trần chỗ cánh để giữ `≥ 1.2–1.5 m²/chỗ` và khớp số tầng mesh |
| **Ưu tiên 2 — Đại học (vai trò khối giảng đường vs khuôn viên)** | `University`, `UrbanUniversity`, `ModernUniversity` | Thân `3.52 / 3.20 / 3.04 m²/c`; cánh `24×24` (+480/+900/+1,440 → **1.20 / 0.64 / 0.40 m²/c**) | `ModernUniversity` 152×96 m + 2 cánh đạt 7,680 chỗ (2.05 m²/c), cánh 2 tầng chứa 1,440 chỗ phi thực tế | Chốt rõ vai trò: giữ footprint lớn là **khuôn viên** (nâng tầng cánh giảng đường / giảm chỗ cánh) hay thu gọn thành **khối giảng đường cao tầng** (5–7 tầng) |
| **Ưu tiên 3 — Thân Tiểu học/THPT mật độ cao** | `ModernHighSchool` (`3.67 m²/c`), `ModernPrimarySchool` (`4.07 m²/c`) | Rộng × sâu lớn (`112×72`, `80×56`), tổng sau 2 cánh giảm còn `2.42` và `2.72 m²/c` | Tách rõ phần diện tích khối cơ sở, sân thể thao/đường chạy, cổng và phần tăng cánh | Dùng bảng mốc THCS Lô 4 (`4.39–4.67 m²/c` gốc, `3.17–3.80 m²/c` có 2 cánh) làm chuẩn đối chiếu |
| **Ưu tiên 4 — Thống nhất mô-đun & tương thích hình học lô cũ** | Toàn bộ 12 ID + mẫu Lô 4 | `BuildingRendererV2.cs:474` chỉ xử lý apron 3/12 ID; `BuildTool.SchoolExtensionV2` lệch kích thước; `CampusCatalog.TryLayout(in BuildingEntity)` hiện chỉ kiểm `Width >= layout.WidthM && Depth >= layout.DepthM` và dùng offset tĩnh từ catalog mới | Nếu 5A đổi kích thước thân hoặc cánh của ID cũ (phóng to hoặc thu gọn), save cũ sẽ lệch ô cánh trống khỏi mép lô đã lưu hoặc lấn sang đường/nhà hàng xóm nếu không tách nguồn hình học lô cũ | Khóa hợp đồng nguồn hình học ở Mục 4 trước khi sửa catalog: (1) `MigrateBuildingScale` giữ nguyên kích thước lô trường cũ; (2) cổng, apron và mesh render theo `b.Width × b.Depth` + `b.Access` từ save (giữ đầu vào kích thước thực khi đổi mesh); (3) cánh `SchoolWing` đã xây giữ nguyên entity từ save; (4) `CampusCatalog.TryLayout(in BuildingEntity)` kiểm `b.Width != layout.WidthM \|\| b.Depth != layout.DepthM` để neo ô trống `T`/`P` sát mép `(b.Width, b.Depth)` đã lưu với kích thước cánh tương thích, xử lý riêng trường hợp chỉ đổi cánh theo Mục 4 và chặn `Road`/`Blocked` qua `Fits()`; (5) thống nhất apron và `SchoolWingFacing` cho toàn bộ `SchoolCatalog`. |

---

## 6. Ranh giới với bước Hành vi giáo dục (tách khỏi Lô 4)

| Hạng mục | Thuộc Lô 4 (Code sau khi duyệt thiết kế này) | Thuộc Bước Hành vi giáo dục (để sau) |
| --- | --- | --- |
| Danh mục, footprint, cổng, sân, `SchoolWing`, giá, bảo trì, mesh, build card, inspector, preview/commit, undo/redo, save/load | **Có** (cho các mẫu THCS được duyệt) | Không đổi hình học/catalog nền |
| `EducationTierV2` (4 → 5 bậc), `EducationCredentialV2`, `EducationTierMask` (4 → 5 bit), `BuildingEntity.EducationLevel` | **Không chạm** (tái dùng `EducationTierV2.HighSchool`) | **Có** — chốt ánh xạ giá trị đã lưu của `SavedResidentAssignmentV2.StudyTier` (mã tier + 1), credential và `BuildingEntity.EducationLevel` trước khi thêm bậc mới |
| Phân luồng tuổi `12–17` → THCS (`12–14`) & THPT (`15–17`), `ResidentAgeGroup` | **Không chạm** | **Có** — cập nhật `ResidentRegistryV2`, `CitizenAssignmentRulesV2.SchoolTier`, UI tháp tuổi `XCityBootstrap.Residents.cs` |
| Phân bổ chỗ đa bậc & trần dùng chung cho Liên cấp (`ServiceCoverageV2` + `CitizenAssignmentsV2`) | **Không chạm** (chỉ chốt bảng thông số trần) | **Có** — tách `Site` hỗ trợ quota theo bậc + trần tổng |
| Ngưỡng mở khóa riêng THCS (ví dụ 350 vs 500), cảnh báo thiếu THCS riêng, tích hợp nhu cầu/hài lòng/văn phòng | **Không chạm** (giữ ngưỡng `500` của `HighSchool`) | **Có** — cập nhật `CityEconomyV2.IsEducationMissing`, `CanAdvanceEducation`, `V2ServiceBalanceTests` |

---

## 7. Ma trận ca kiểm tra bắt buộc khi triển khai Lô 4

### 7.1. Ca .NET Simulation (`Tests/XCity.Simulation.Tests`)
1. **Catalog & bất biến 12 ID cũ (`SchoolTiersOverhaulTests`):**
   - Toàn bộ 12 `[InlineData]` cũ giữ nguyên 100% kích thước, chỗ, giá, bảo trì, mở khóa, bán kính, cánh `SchoolWing`.
   - Khóa hàng 6 ở `HighSchool` với 720 chỗ và kiểm các giá trị việc/điện/nước của ba mẫu ở §2.3 sau khi nối thêm hàng catalog.
   - Kiểm tra từng mẫu THCS mới: khóa cứng giá trị nguyên `(int)BuildingModel.<Name>` theo quy tắc §2.2, `Width`, `Depth`, `Footprint` (`W/4 × D/4`), `Height`, `Seats`, `Cost`, `Upkeep`, `Radius`, `Jobs`, `PowerKw`, `WaterM3h`, `EducationTierOf == HighSchool`, `SchoolWing` (`Width`, `Depth`, `Seats`, `Cost`, `Upkeep`).
2. **Đặt tay, xoay, 2 bên đường, đồng bộ cổng–điểm tiếp cận, preview → commit & hủy:**
   - Mỗi ID THCS được duyệt vượt qua `TryQuoteManualPlacement` trên lô hợp lệ và đặt thành công qua `TryPlaceManual`. Giá trị enum chưa khai báo vẫn bị từ chối.
   - Preview hợp lệ / hủy giữ nguyên `Money` và trạng thái `BuildingManagerV2`.
   - Commit hợp lệ trừ tiền đúng 1 lần; commit bị chặn (đường, công trình kề, dốc, nước, ô nhiễm `PollutionSeparationRules`, thiếu tiền) trả thất bại và giữ nguyên ngân sách, parcel, ô gắn.
   - Thử trên đường thẳng hướng Đông-Tây, Bắc-Nam, đường chéo `45°`, đường cong và hai bên đường (`side = ±1`): khẳng định `Dot(forward, -OutwardNormal) > 0.999`, khoảng cách từ `GatePoint(Footprint, CampusGate.Middle)` tới `Access.RoadPoint` khớp `setback` (`1.0 m` trên đường thẳng, `1..4 m` khi tự lùi trên đường cong), và độ lệch ngang `|Dot(RoadPoint - GatePoint, across)| < 0.05 m`.
3. **`SchoolWing` (ô `T` và `P`) & Undo/Redo:**
   - Đo sau 0, 1 (thử T và P riêng) và 2 cánh theo §2.3 tại 100% và ít nhất một mức ngân sách khác 100% cho `ServiceCoverageV2.Capacity`, `CitizenAssignmentsV2.SchoolSeats(HighSchool)` và `Enrollment` với dân 12–17 đủ để chạm trần. Tách ca dự báo đặt mới (chênh lệch cư dân được phủ) khỏi ca phân bổ thực. Đối chiếu giá/bảo trì với `CityEconomyV2.Budget.Education`.
   - Ô `T` hoặc `P` bị nhà/đường bên cạnh chặn: `TryQuoteExtension` trả `Blocked`/`Road`, sức chứa và ngân sách không đổi; ô còn lại vẫn gắn được độc lập.
   - Undo/Redo đặt trường, gắn cánh và phá hủy trường (kèm xóa cánh con) hoàn lại đúng tiền, địa hình, sức chứa và danh sách thực thể.
4. **Save/Load, tương thích save cũ & gắn cánh sát đường/công trình:**
   - Lưu/nạp (qua `UnityJsonSaveTests.LikeJsonUtility`) thành phố có THCS + `SchoolWing` (tải → lưu → tải) giữ nguyên `Model`, `Width`, `Depth`, `Access`, `ParentBuildingId`, `SlotName`, `Money`, chỗ học.
   - Tải snapshot cũ chỉ có 12 ID gốc trong khu xây dày (gồm trường đã có 1 cánh `T` và lô sát đường/công trình hàng xóm ở phía `P`, cùng một trường khác còn trống 1 phía): giữ nguyên 100% vị trí thân, cổng/tiếp cận, cánh `T` đã xây, chỗ học và ngân sách; thử gắn cánh vào phía bị đường/hàng xóm chặn trả `Road`/`Blocked` và giữ nguyên ngân sách/sức chứa, còn phía trống gắn được sát mép lô mà không hở khe hay chồng lấn.
   - *(Hợp đồng chuyển tiếp cho 5A)* Kiểm save v0 và v1 với thân catalog lớn hơn hoặc nhỏ hơn kích thước đã lưu. Nếu 5A đổi riêng cánh, kiểm cả trường hợp kích thước thân trùng catalog. Dùng lô sát đường và công trình hàng xóm để xác nhận cổng/apron giữ theo mép cũ, cánh đã xây giữ hình học đã lưu, ô trống bám sát mép lô và bị từ chối nếu vướng đường/nhà kề.
5. **Thành phố mẫu (`XCityPreviewCityV2`):** Đảm bảo mọi ID mới đều vượt qua `BuildDemoCity` (`Enum.GetValues(typeof(BuildingModel))`) mà không phá ngưỡng dân số/tiện ích/tài chính.

### 7.2. Ca EditMode Unity (`Assets/Tests/EditMode/BuildingAccessEditModeTests.cs`)
- Kiểm tra mesh của mỗi mẫu THCS ở cả 2 mức chi tiết (`detailed = false / true`) và ở nhiều hướng xoay lô (`YawRadians ∈ {0, π/2, π, 3π/2, π/4}`): toàn bộ vertex hữu hạn và nằm trong bounds `±Width/2 × ±Depth/2` (trước khi nối apron), lối đi chính `SchoolMainPath` chạm mép `+Depth/2` ở `x ∈ [-3, +3]`, tim trụ cổng ở `z = +Depth/2 - 0.6 m` (mép ngoài trụ không vượt `+Depth/2`), và apron nối liên tục từ `(x = 0, z = +Depth/2)` tới đúng `Access.RoadPoint` sau biến đổi nghịch đảo theo `YawRadians` (khớp giữa cổng hiển thị và lối vào thực tế khi xoay lô).
- Kiểm tra `SchoolWing` của THCS theo 4 hướng xoay (`facing = 0..3`, `slot = T / P`): mặt tiền cánh quay vào sân qua `SchoolWingFacing`, không vượt bounds ô cánh.

### 7.3. Ca Player (F4 theo lộ trình mục 4 — chạy sau khi hợp nhất lên GitHub)
- Mở thẻ xây THCS, kiểm giá/chỗ thân/kích thước. So mức tăng từng ô và mẫu số Inspector ở 0/1/2 cánh với §2.3, đồng thời kiểm chi phí bảo trì của thân và cánh qua Inspector.
- Đặt, xoay, gắn `SchoolWing` hợp lệ và bị chặn, đặt cạnh trường Tiểu học/THPT hiện có, xem cận và tổng quan (độ cao, sân, nhà xe đạp, cổng, apron), lưu/nạp bản có trường cũ + THCS mới.
- *(Ca phân luồng tuổi ranh giới 11→12 / 14→15 / 17→18, hết chỗ theo bậc, phân chỗ liên cấp và hồi quy save cũ chỉ ký ở bước Hành vi giáo dục.)*

---

## 8. Các quyết định cần Lead duyệt trước khi code Lô 4

| Mã | Quyết định cần chốt | Phương án khuyến nghị | Phương án thay thế | Ảnh hưởng nếu đổi sau |
| --- | --- | --- | --- | --- |
| **Q1** | Số khuôn viên THCS làm ở Lô 4 | **Phương án A (2 mẫu):** `MiddleSchool` (`56×40`, 480 chỗ) + `UrbanMiddleSchool` (`76×52`, 900 chỗ) | **Phương án B (3 mẫu):** thêm `ModernMiddleSchool` (`96×64`, 1,600 chỗ) để đối xứng 3 hạng | Thấp (nếu làm B sau chỉ nối `max(BuildingModel) + 1` theo quy tắc duy nhất §2.2, không đổi ID đã phát hành) |
| **Q2** | Duyệt thông số Liên cấp & có đưa `InterlevelSchool` vào Lô 4 không? | **Phương án L0 (Khuyến nghị):** duyệt bảng thông số chuẩn §3.2 để bàn giao mốc đối chiếu cho 5A và bước hành vi, nhưng **chưa** đưa vào `BuildingModel`/`SchoolCatalog`/`BuildBar`/`XCityPreviewCityV2` ở Lô 4 cho tới khi bước hành vi thỏa đủ 4 điều kiện §3.2 | **Phương án L1 (Ngoại lệ ký riêng):** đưa 1 mẫu `InterlevelSchool` (`104×68`, 1,800 chỗ) vào Lô 4 ở chế độ tạm 1 bậc `HighSchool` khi thỏa đủ 4 điều kiện ngoại lệ tại §3.2 | Trung bình (nếu bật ngoại lệ L1 sớm ở Lô 4 rồi tách 3 bậc sau sẽ làm đổi phân bổ chỗ trên save đã đặt L1) |
| **Q3** | Cách trình bày trong menu Giáo dục | **UI-1:** Thêm thư mục con **"THCS"** giữa Tiểu học và THPT (đổi nhãn `"Trung học"` → `"THPT"`), kèm phụ chú nhóm 12–17 tuổi | **UI-2:** Đặt 2 mẫu THCS chung vào thư mục **"Trung học"** hiện có | Thấp (chỉ đổi cấu trúc BuildBar + chuỗi `UiText`) |
| **Q4** | Chốt cánh và bán kính hai mẫu A | **Dùng công thức `HighSchool`:** cánh 20×20 m, +160/+300 chỗ, giá 550/1,100, bảo trì 5/10, bán kính 1,300/1,495 m | Chốt thông số cụ thể trước khi thêm override nếu Lead yêu cầu cánh nhỏ hơn hoặc thu bán kính | Cao với save nếu đổi kích thước sau phát hành |
| **Q5** | Phạm vi sửa apron thân và bảo trì Inspector cánh | **Lô 4 cho toàn bộ trường:** Inspector đọc `BuildingRules.SchoolWing(parent.Model).Upkeep` (số chỗ cánh chia nguyên cho 30) và renderer chuẩn hóa apron thân theo §2.4. Giữ lựa chọn apron hiện hành cho cánh cũ. | Lô 4 xử lý cả hai điểm cho mẫu THCS mới. Lô 5A xử lý 12 mẫu cũ. | Thấp, cần kiểm riêng thân và cánh vì dùng chung `Model`. |
| **Q6** | Chốt mốc chỗ và hành vi trung học tạm thời | **480/900 chỗ thân**, giữ mẫu số 720 và chung nhóm 12–17 theo §2.3 | Nếu cần phục vụ THCS riêng từ đầu, thực hiện bước Hành vi giáo dục trước khi đổi phân bổ | Tách bậc sẽ đổi phân bổ và cần kế hoạch migration |

## 9. Kiểm chứng nhánh tài liệu

Lượt kiểm mã chạy trong `agenthub/task_cad_41e54a` với HEAD `6f32589eb8447590e64f29b1fb0bda8c485e7e09`. Mã nguồn, ca kiểm thử và cấu hình ở SHA này trùng mốc `e8196dbce5a8bf70339bac3435ee135359f21247`. Kết quả đo khả năng biên dịch và hồi quy của mã hiện hành. Ma trận ở §7 vẫn dành cho PR triển khai sau khi Lead duyệt.

| Lệnh | Mã thoát | Kết quả thực tế |
| --- | ---: | --- |
| `python .github/scripts/verify-unity-meta.py` | 0 | 504 GUID tài sản và thư mục Unity hợp lệ. |
| `python .github/scripts/verify-instanced-material.py` | 0 | Material vertex color vượt kiểm GPU instancing. |
| `python .github/scripts/test-demo-version.py` | 0 | 4 test đạt khi có Git Bash trong `PATH` của phiên chạy. |
| `dotnet test Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj --nologo --logger "trx;LogFileName=simulation.trx"` | 0 | 1.760 đạt, 0 lỗi, 1 bỏ qua trên tổng số 1.761 ca. Thời lượng 21 phút 23 giây. Ca `AuditSevenDaysWithRoadRailWaterAndPedestrianAgents` chỉ chạy khi bật `XCITY_SAMPLE_CITY_AUDIT=1`. |
| `dotnet build Tests/XCity.CompileCheck/XCity.CompileCheck.csproj --nologo --no-incremental` | 0 | 0 cảnh báo, 0 lỗi. Thời lượng 7,80 giây. |
| `dotnet build Tests/XCity.CompileCheck/XCity.CompileCheck.csproj --nologo --no-incremental -p:CapturePreview=true` | 0 | 0 cảnh báo, 0 lỗi. Thời lượng 9,44 giây. |
| `python -` với các phép kiểm đọc mã và bản tài liệu đang sửa | 0 | Hai lượt kiểm số liệu đối chiếu 12 ID, hình học, chi phí và sức chứa, rồi tính lại hai mẫu A, mẫu số 720, mức hiệu dụng 80% và quota Liên cấp. Các bản đầu của phép kiểm ID giả định enum khai báo số tường minh và gặp lỗi mã hóa ký tự nhân qua PowerShell. Đã sửa phép đọc thứ tự enum và chuẩn hóa ký tự trong phép kiểm. |
| `python -` kiểm cấu trúc Markdown | 0 | Tài liệu đọc được bằng UTF-8 và các bảng có số cột nhất quán. |

Các lỗi môi trường ở lượt đầu:

- `python .github/scripts/test-demo-version.py` trả mã 1 với 5 lỗi `WinError 2` vì tiến trình thiếu Git Bash trong `PATH`. Lượt có Git Bash chạy đủ 4 test, mã 0.
- `dotnet test Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj --nologo --logger "trx;LogFileName=simulation.trx"` và hai lệnh `dotnet build Tests/XCity.CompileCheck/XCity.CompileCheck.csproj --nologo` (mặc định và thêm `-p:CapturePreview=true`) đều trả mã 1 tại NuGet restore, `Value cannot be null (path1)`. Thử `dotnet restore Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj --configfile $lot4Nuget --nologo` với cấu hình NuGet có sẵn trong hồ sơ người dùng cũng trả mã 1. Các lượt có `--no-incremental` vẫn gặp lỗi khi đường dẫn thư mục hệ thống chưa đầy đủ. Chạy lại với các giá trị Windows cho `ProgramFiles`, `ProgramFiles(x86)`, `ProgramData` và `ALLUSERSPROFILE` trong phạm vi tiến trình đã khôi phục bước restore.

Unity EditMode và Player F4 chưa chạy. Lượt này dùng .NET SDK 8.0.428 với các assembly tham chiếu. Các ca Unity cho mẫu mới, hình học quay lô và save/load ở §7 cần chạy khi có mã triển khai.
