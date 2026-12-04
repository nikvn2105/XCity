# Codex: V2 Bước 14: gỡ code lưới V1, chuẩn hóa test và CI, nghiệm thu APK/IPA

- **Nhánh:** `v2/p6-step14-cleanup-and-release`, mở từ `v2/gridless` mới nhất (đã có Bước 13 #197 và bản sửa rà soát #198).
- **PR gộp vào:** `v2/gridless`.
- **Danh sách gốc:** mục "Bước 14" trong `docs/v2-gridless-plan.md`. Prompt này bổ sung quyết định và các lưu ý an toàn.

## Quyết định của Anh NiK
- **Bỏ save V1.** Không viết bộ chuyển đổi V1 sang V2. Sau bước này:
  - menu nhận ra save V1 (header không có `FormatVersion = 2`, hoặc file `slot-N.json` kiểu cũ) và hiện **"Bản lưu cũ (V1) không còn dùng được. Xóa để tạo thành phố mới?"**, chữ đặt trong `UiText.cs`;
  - nút **Xóa** dọn cả `.json`, `.bak` và `.tmp` của save V1;
  - **không được văng lỗi, không treo** khi gặp save V1, kể cả file hỏng;
  - bỏ hộp thoại "Mở bằng chế độ V1?" và `LoadLegacyCity`;
  - bỏ `XCityDemoCityLegacy.json` nếu không còn test nào dùng.
- **Thành phố mẫu** chỉ còn bản V2 (`XCityDemoCityV2.json`).

## Việc làm
Theo thứ tự. **Mỗi đợt là một commit riêng**, chạy test sau mỗi commit.

### Đợt A: chuyển mọi đường chạy của game sang V2 (chưa xóa gì)
1. Rà `XCityBootstrap*.cs`: mọi chỗ còn rẽ nhánh `_worldV2 != null` / `_city` (V1) thì giữ nhánh V2 và đánh dấu nhánh V1 để xóa.
2. Mọi công cụ trên thanh xây dựng phải chạy bằng V2: đường, cao tốc, nút giao, phân khu, công trình, quận, địa hình, tuyến buýt, metro, ray, tàu, cảng, nông trại, công viên tự vẽ. **Công cụ nào V2 chưa hỗ trợ thì liệt kê trong mô tả PR**, ẩn khỏi thanh và báo Anh NiK. **Không lặng lẽ xóa tính năng.**
3. Hướng dẫn chơi (tutorial), thông tin công trình, ngân sách, thống kê, lớp phủ: đổi nguồn dữ liệu sang V2.

### Đợt B: xóa code lưới V1
Danh sách ở mục Bước 14 trong kế hoạch: `_cells`/`CellIndex`, `RoadGraph.cs`, `CitySimulation.RoadSegments.cs`, `RoadCurveGeometry.cs`, `StreetJunction*`, `CurvedRoadMotion.cs`, `CitySimulation.Avenues.cs`, `CitySimulation.Overpasses.cs`, `CitySimulation.Sidewalks.cs`, `FitRoadFacing`/`StretchHorizontal`... Ngoài ra:
- **Mỗi file `.cs` xóa thì xóa luôn `.meta`.** Chạy `python3 .github/scripts/verify-unity-meta.py` sau khi xóa.
- Bỏ các dòng `Compile Include` của file đã xóa trong `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj` và trong csproj của `Tests/XCity.CompileCheck`.
- **Không xóa** các file nằm trong "Ranh giới bảo toàn 100%" của kế hoạch: shader, các `*MeshFactory`, `DayNightSystem`, `WeatherSystem`, âm thanh, `GameClock`, `UiTheme`, `UiKit`, `CameraTouch`...
- Phần nào V1 và V2 cùng dùng (ví dụ `BuildingCatalog`, `UtilityCatalog`, `RoadCatalog` nếu V2 dùng giá) thì **giữ lại**, và chuyển sang chỗ trung lập nếu cần.
- **Trước khi xóa** một file, `grep` toàn bộ `Assets/`, `Tests/` và `.github/` để chắc không còn chỗ nào dùng.

### Đợt C: test
- Xóa test V1 đã lỗi thời. **Hành vi nào V1 có test mà V2 cũng có thì phải có test V2 tương ứng.** Lập bảng đối chiếu trong mô tả PR: test V1 → test V2 thay thế, hoặc "bỏ vì tính năng V1".
- **Thay `UtilityPerfTests` (golden V1)** bằng benchmark V2:
  - thành phố ≥ 50.000 dân, hàng nghìn `RoadEdge` và `BuildingEntity`;
  - đo thời gian `Tick()`, A\* trên `LaneGraph`, `RefreshPower()`, truy vấn `SpatialHash2D`;
  - kiểm GC: 0 byte sau khi khởi động xong ở các đường chạy nóng;
  - khóa **golden hash FNV-1a V2** của trạng thái sau N tick.
- **Lưu ý tính tất định:** hash không được phụ thuộc chữ số cuối của `float`. Đây là bài học từ #198. Hash trên **giá trị đã làm tròn**, hoặc trên số nguyên (dân, tiền, số công trình). CI phải **xanh trên cả x64 lẫn ARM64**.
- **Test save:**
  - V2 lưu rồi tải lại, đi qua `UnityJsonSaveTests.LikeJsonUtility`;
  - gặp save V1 thì trả về `Incompatible`, không ném lỗi;
  - file hỏng thì trả về `Invalid` và dùng `.bak`.

### Đợt D: CI, build và nghiệm thu
- Kiểm tra `Assets/link.xml`: **IL2CPP không được strip** các kiểu V2 dùng với `JsonUtility` (`CitySnapshotV2` và các struct `Saved*`). Mã chuyển mảng rỗng về null dùng reflection, nên các field này phải giữ nguyên.
- Cập nhật các workflow `simulation-tests.yml`, `unity-runtime-build.yml`, `free-street-evidence.yml`, `terrain-evidence.yml`, `build-card-art.yml`, và **`demo-release.yml`** (đường xuất APK/IPA khi tạo tag `vX.Y.Zdemo`, kèm đường dự phòng Codemagic qua `codemagic.yaml`).
- Mọi job phải **xanh 100%**, gồm cả Build Android (`arm64-v8a`, `apksigner`) và Build iOS (`arm64`, `CFBundleIdentifier = com.nikstudiovn.xcity`, `CADisableMinimumFrameDurationOnPhone`). Bản phát hành không được chứa `XCityOpeningFrames.zip` hay code `CapturePreviewShots`.
- **Kích thước APK/IPA:** ghi số trước và sau vào PR. Xóa V1 thì phải nhỏ đi hoặc bằng.

## Ràng buộc
- **Không đổi luật kinh tế V2.** Thành phố mẫu V2 sau khi dọn phải còn **30.812 dân và 4.732.004 tiền**. Nếu đổi thì ghi lý do.
- **Không đổi định dạng save V2** (`FormatVersion = 2`). Save V2 tạo từ bản trước Bước 14 phải tải được.
- Không cấp phát bộ nhớ trong mỗi khung hình. Không dùng LINQ trong `Assets/Scripts/`, trừ file preview bọc `#if XCITY_CAPTURE_PREVIEW`.
- Chữ giao diện tiếng Việt, đặt trong `UiText.cs`.
- Nhánh rất lớn: **tách PR theo đợt A–D** nếu diff vượt khoảng 3.000 dòng, để dễ review.

## Mô tả PR cần có
1. Danh sách file đã xóa, và tổng số dòng xóa.
2. Bảng đối chiếu test V1 → V2.
3. Danh sách công cụ V2 chưa hỗ trợ (nếu có).
4. Kết quả benchmark V2 và hash golden mới.
5. Kích thước APK/IPA trước và sau.
6. Ảnh: menu gặp save V1, thành phố mẫu V2, một thành phố mới đã có đường và nhà.
7. **Những gì chưa kiểm tra**, nhất là FPS và GC trên iPhone 11 và Android tầm trung.

## Sau khi gộp vào `v2/gridless`
Anh NiK cài thử trên máy thật. Khi đã ổn thì mới mở PR `v2/gridless` → `main` và tạo tag `v2.0.0demo`. **Không** tự mở PR vào `main` trong bước này.
