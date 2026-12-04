# Codex: hoàn thiện V2 Bước 14 (phần còn lại sau PR #199)

## Hiện trạng (Claude rà 04/12)
PR #199 (`v2/p6-step14-cleanup-and-release`, nháp, 6 commit, +637/−892) **đã làm**:
- Menu vào thành phố V2. Menu nhận ra save V1 và cho xóa. Màn khởi động dùng thành phố mẫu V2. Bỏ tài nguyên mẫu V1 và việc tải lại scene.
- Thay golden `UtilityPerfTests` bằng `V2CityBenchmarkTests`: 2.048 `RoadEdge`, 2.048 `BuildingEntity`, 112.640 dân ở tick 64, hash số nguyên FNV-1a `82B15844C28663ED`.
- `link.xml` giữ lại các DTO của save V2. Có script `verify-mobile-package.py`, và đã cập nhật một phần workflow.
- Overlay quản lý, thời tiết, ngân sách vận hành đọc từ V2. Thế giới V2 khởi động trước HUD.

**Chưa làm: phần lớn đợt B, tức xóa code lưới V1.** Hiện vẫn còn:
- **122 file `Simulation/CitySimulation.*`**, cùng `RoadGraph.cs`, `RoadCurveGeometry.cs`, `StreetJunction*.cs`, `CitySimulation.RoadSegments/Avenues/Overpasses/Sidewalks.cs`, `HighwayGeometry.cs`, `ElevatedHighway.cs`, `RailGraph.cs`, `Simulation/CitySave.cs` (V1).
- **60 file `XCityBootstrap*.cs` vẫn dùng `_city`** (V1). Nhiều nhất là: `Preview` 133 chỗ, `XCityBootstrap.cs` 121, `InfoView` 93, `BuildReviewPreview` 47, `RailTransit` 28, `InspectorActions` 25, `Districts` 23, `RoadEdits` 22, `BusTransit` 22, `Statistics` 21, `MetroTransit` 19.
- **Renderer và hệ thống V1 vẫn dùng `CitySimulation`:** `CityChunkRenderer*`, `BuildingChunkRenderer*`, `VehicleSystem*`, `CitizenSystem*`, `CurvedRoadMotion`, `ParkedVehicleRenderer`, `ConstructionSystem`, `CityEmergencySystem`, `HelicopterSystem`, `IndustrialSmokeSystem`, `CityOverlaySystem`, `DistrictOverlayLayer`, `MetroOverlayLayer`, `RailCargoTrucks`, `RailYardForklifts`, `ZoneBuildOverlay`...
- **Code V2 vẫn gọi sang V1** ở các công thức dùng chung: `CitySimulation.HousingCapacity`, `ZoneCost`, `EffectiveTaxRate`, `DefaultTaxRate`, `MaxTaxRate`, `TaxIncentivePoints`, `RecyclingFeePer…`, `DivideAges`, `PowerUpkeep`, `Missing*Penalty`, `IsMarinePort`, `IsZoneLot`, `SchoolWing`, `RailCarSpacing`, `IsFarmFreightBuilding`; dùng `CityCell` (4 chỗ); `WorldTerrain.Use/Start`. Ngoài ra còn dùng `GameClock`, `UtilityCatalog`, `ServiceCatalog`, `BuildingCatalog`, `BudgetReport`; nhóm này **được giữ lại**.
- **Một số mesh factory nằm trong "ranh giới bảo toàn"** nhưng vẫn gọi `CitySimulation`: `BuildingMeshFactory.cs`, `.ZoneLots`, `.IndustrialLots`, `.Farms`, `RailStockMeshes`, `IntermodalContainerMesh`.

**Kết luận:** không thể xóa thẳng tay. Phải **cắt dần các chỗ phụ thuộc**, rồi mới xóa. Phần còn lại chia làm 6 PR.

---

## Quy tắc chung
- Mỗi PR mở từ `v2/gridless` mới nhất và gộp vào `v2/gridless`. **Không mở PR vào `main`.**
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
  Chạy cả hai chế độ (thường và `CapturePreview`), cộng với `python3 .github/scripts/verify-unity-meta.py`. CI xanh trên **x64 lẫn ARM64**.
- **Không đổi kết quả V2:**
  - thành phố mẫu giữ **30.812 dân, 4.732.004 tiền**;
  - benchmark giữ hash `82B15844C28663ED`;
  - nếu buộc phải đổi, ghi lý do trong PR.
- Mỗi file xóa thì xóa luôn `.meta`. Bỏ dòng `Compile Include` của file đó trong cả hai csproj (test và CompileCheck).
- **Trước khi xóa file nào**, `grep` toàn bộ `Assets/`, `Tests/` và `.github/` để chắc không còn ai dùng. Ghi lệnh grep đã chạy vào PR.
- Không dùng LINQ trong `Assets/Scripts/`. Không cấp phát bộ nhớ trong mỗi khung hình. Chữ giao diện tiếng Việt, đặt trong `UiText.cs`.
- Không sửa nội dung các file trong ranh giới bảo toàn (shader, hình dạng do mesh factory dựng). **Được phép** thay kiểu tham số của hàm (ví dụ `CityCell` → struct V2) để cắt phụ thuộc, miễn hình dựng ra **giống hệt**. Chứng minh bằng ảnh trước và sau.

---

## 14.1: Hoàn tất PR #199 hiện tại
- Chờ CI đang chạy (build Android và Xcode, capture). Sửa nếu đỏ.
- Đổi tên PR thành "Bước 14.1 · Tích hợp V2 vào menu, benchmark, link.xml" và gỡ trạng thái nháp.
- **Không** đánh dấu Bước 14 hoàn thành trong `docs/v2-gridless-plan.md`. Chỉ thêm các mục con 14.1–14.6 vào kế hoạch.

## 14.2: Tách công thức dùng chung ra khỏi `CitySimulation`
- Tạo các lớp tĩnh trung lập trong `Assets/Scripts/Simulation/Rules/`, ví dụ `EconomyRules`, `HousingRules`, `TaxRules`, `PopulationRules`, `ZoneRules`, `TransportRules`.
- Chuyển sang đó các hằng số và hàm mà V2 đang gọi (danh sách ở phần Hiện trạng).
- **Giữ nguyên giá trị và công thức.** Tạm thời `CitySimulation` gọi lại các lớp mới này để V1 vẫn chạy.
- Thay `CityCell` trong code V2 bằng struct V2 hoặc bằng tham số rõ ràng.
- Thay `WorldTerrain.Use/Start` trong V2 bằng `ContinuousHeightmap` hoặc adapter của `MapGenerator`.
- **Tiêu chí:** `git grep -n "CitySimulation\.\|CityCell\b\|WorldTerrain\." -- Assets/Scripts/Simulation/V2 Assets/Scripts/V2` trả về **0 dòng**. Hash benchmark và số liệu thành phố mẫu không đổi.

## 14.3: Cắt `CitySimulation` khỏi mesh factory và hệ thống dùng chung
- Với `BuildingMeshFactory*`, `RailStockMeshes`, `IntermodalContainerMesh`: thay tham số V1 (`CityCell`, `CitySimulation.*`) bằng dữ liệu cần thiết, ví dụ một struct `BuildingVisual` chứa Type, Model, Level, Style, Density, Width, Depth, Height, LotTurns, các cờ.
- `BuildingRendererV2` truyền `BuildingVisual` dựng từ `BuildingEntity`.
- **Ảnh trước và sau** cho thành phố mẫu V2 và ít nhất 6 loại công trình (nhà 1×1, lô 4×4, nhà máy, trường, nông trại, ga hàng). Hình phải giống hệt.

## 14.4: Bỏ `_city` (V1) khỏi bootstrap
- Đi lần lượt 60 file `XCityBootstrap*.cs`. Mỗi chỗ dùng `_city` chọn một trong ba hướng:
  1. **chuyển sang `_worldV2`**, nếu V2 đã có chức năng tương ứng;
  2. **xóa**, nếu đó là đường chạy chỉ có ở V1: preview lưới, công cụ ô, sửa đường theo ô...;
  3. **ẩn công cụ và ghi vào danh sách "V2 chưa hỗ trợ"**, nếu V2 chưa có. **Không lặng lẽ bỏ tính năng.**
- **Thứ tự gợi ý** (file nhiều chỗ dùng nhất trước, tách 2–3 PR nhỏ): `Preview` → `XCityBootstrap.cs` → `InfoView` → `BuildReviewPreview` → nhóm giao thông (`RailTransit`, `BusTransit`, `MetroTransit`, `RoadEdits`) → `InspectorActions`, `Districts`, `Statistics` → các file còn lại.
- Đến cuối bước này, xóa field `_city` và kiểu V1 khỏi bootstrap. `git grep -n "\b_city\b" -- 'Assets/Scripts/XCityBootstrap*.cs'` phải trả về **0 dòng**.
- **Mô tả PR:**
  - bảng "công cụ / bảng → V2 / xóa / chưa hỗ trợ";
  - ảnh từng bảng chính: thông tin công trình, ngân sách, thống kê, tuyến xe;
  - **Anh NiK duyệt danh sách "chưa hỗ trợ" trước khi gộp.**

## 14.5: Xóa renderer, hệ thống và mô phỏng V1
Chỉ làm sau 14.4.
- **Xóa renderer và hệ thống V1** không còn ai dùng: `CityChunkRenderer*`, `BuildingChunkRenderer*`, `VehicleSystem*`, `CitizenSystem*`, `CurvedRoadMotion`, `ParkedVehicleRenderer`, `ZoneBuildOverlay`, `CityOverlaySystem`/`DistrictOverlayLayer`/`MetroOverlayLayer` (nếu V2 đã có bản thay thế), `RailCargoTrucks`, `RailYardForklifts`, `ConstructionSystem`/`CityEmergencySystem`/`HelicopterSystem`/`IndustrialSmokeSystem`.
  - Với 4 hệ thống cuối, giữ lại **phần hiển thị dùng chung** nếu V2 đang dùng: chuyển sang dùng dữ liệu V2, không xóa hiệu ứng.
- **Xóa mô phỏng V1:** `Simulation/CitySimulation*.cs`, `RoadGraph.cs`, `RoadCurveGeometry.cs`, `StreetJunction*.cs`, `HighwayGeometry.cs`, `ElevatedHighway.cs`, `RailGraph.cs` (nếu V2 có `RailNetworkV2` thay thế), `CitySimulation.ManualPlacement.cs`...
- **`Simulation/CitySave.cs` (V1):** chỉ giữ phần **nhận diện save V1** để menu báo và cho xóa. Có thể thu gọn thành một hàm đọc header. Xóa phần đọc và ghi thành phố V1.
- **Test:**
  - xóa test V1, kèm bảng đối chiếu V1 → V2 trong PR;
  - giữ `UnityJsonSaveTests` (sửa cho V2), test nhận diện save V1, `V2CityBenchmarkTests`;
  - file mẫu V1 trong `Tests/` chỉ giữ nếu cần để test nhận diện save V1.
- **Tiêu chí:**
  - `git grep -n "class CitySimulation\b\|\bCityCell\b\|\bRoadGraph\b" -- Assets Tests` không còn kết quả, trừ fixture nhận diện V1 nếu có;
  - kích thước APK và IPA **nhỏ hơn** trước, ghi số vào PR.

## 14.6: Nghiệm thu phát hành
- Mọi workflow xanh:
  - `simulation-tests.yml` (x64 và ARM64);
  - `unity-runtime-build.yml`;
  - các workflow evidence: free-street, terrain, road-ribbon, build-card-art;
  - **`demo-release.yml`**: build Android `arm64-v8a` có `apksigner`, build iOS `arm64` với `CFBundleIdentifier = com.nikstudiovn.xcity` và `CADisableMinimumFrameDurationOnPhone`, cùng đường dự phòng Codemagic.
- Bản phát hành không chứa `XCityOpeningFrames.zip` hay code `CapturePreviewShots` (kiểm bằng `verify-mobile-package.py`).
- Đánh dấu Bước 14 hoàn thành trong `docs/v2-gridless-plan.md`.
- **Báo Anh NiK cài thử trên máy thật** (iPhone 11 và Android tầm trung) để đo FPS và GC. **Chưa** mở PR `v2/gridless` → `main` cho đến khi Anh NiK đồng ý.

---

## Mỗi PR cần ghi trong mô tả
1. Việc đã làm, và các lệnh grep chứng minh tiêu chí.
2. Danh sách file đã xóa hoặc đổi, số dòng.
3. Kết quả test, CompileCheck (2 chế độ), CI x64 và ARM64.
4. Thành phố mẫu (dân, tiền) và hash benchmark.
5. Ảnh trước và sau nếu đụng phần hiển thị.
6. **Những gì chưa kiểm tra.**
