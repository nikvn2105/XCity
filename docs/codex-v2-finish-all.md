# Codex: hoàn tất V2 trong một lượt: mở khóa mọi chức năng, gỡ V1, nghiệm thu bản phát hành

- **Nhánh làm việc:** `v2/p6-step14-finish`, mở từ `v2/gridless` mới nhất (đã có #202, commit `93d77fb`).
- **PR gộp vào:** `v2/gridless`.
- **Yêu cầu của Anh NiK:** hoàn tất toàn bộ Bước 14 trong một lượt, **không còn công cụ nào bị ẩn**.

## Cách làm để không mất việc nếu hết token giữa chừng (BẮT BUỘC)
- Làm **theo đúng thứ tự các phần A → G** dưới đây. **Mỗi phần commit và push ngay** khi test đạt.
- Mở PR **dạng nháp ngay sau commit đầu tiên**. Trong mô tả PR có một **bảng tiến độ A–G**; cập nhật bảng mỗi khi xong một phần.
- **Mỗi commit phải để nhánh ở trạng thái xanh:** hai lệnh dưới đây đạt, CompileCheck cả chế độ thường và `CapturePreview`, và `verify-unity-meta.py` đạt.
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
  **Không commit code đang làm dở mà làm hỏng build.**
- Nếu một chức năng quá lớn, làm phiên bản **tối thiểu nhưng chạy đúng**, ghi phần còn thiếu vào mục "Còn lại" của PR, rồi làm tiếp phần sau. **Không dừng cả lượt vì một mục.**
- Nếu hết token, lượt sau chỉ cần đọc bảng tiến độ và làm tiếp.

## Hiện trạng (Claude đếm lại sau khi gộp #202)
- Bootstrap còn **285 dòng `_city` trong 33 file**:
  - `XCityBootstrap.cs` 130;
  - nhóm giao thông: `RoadEdits` 31, `RailTransit` 29, `BusTransit` 23, `MetroTransit` 20, `RoadTaps` 18, `FreeRamps` 15, `Sidewalks` 11, `Ferries` 10, `MapConnections` 4, `PresetRamps` 3, `Diamonds` 3, `ElevatedHighways` 2;
  - `BuildReview` 17, `Preview` 8, `UX` 7, `FarmDeliveryInspection` 7, `SchoolCampuses` / `Farms` / `ConstructionGhost` mỗi file 5, `WorldMap` / `Terraform` / `BuildBar` / `Intro` / `Audio` mỗi file 3–4, cùng vài file còn 1–2 dòng.
- **Các công cụ đang tạm ẩn (theo #202), phải mở lại hết:**
  - nhánh cao tốc, nút giao kim cương;
  - vỉa hè, sửa đường theo đoạn;
  - tạo tuyến **xe buýt, metro, phà, tàu**;
  - ga hàng, bãi container;
  - quảng trường và công viên tự vẽ;
  - bản đồ vùng;
  - các lớp phủ chuyên biệt;
  - nhu cầu văn phòng;
  - vay vốn, tài trợ dịch vụ, chính sách toàn thành phố;
  - báo cáo logistics chi tiết.
- **Mô phỏng V2 đã có sẵn một phần**, hãy dùng lại thay vì viết mới: `TryPlaceDiamondInterchange`, `TryUpgradeEdge`, `TryPlaceCustomPark`, `TryPlaceManual`, `TryAttachSchoolWing`, `TryAttachFarmField`, `TryBuyPassengerTrain`, `CreateDistrict`, `SavedTransitRoute` / `BusStops`, phần ferry và freight trong `LogisticsAndEmergencyV2`, vỉa hè trong `SidewalkGraph`, cờ chính sách trên đa giác quận.
  - **Chưa thấy trong V2:** bãi container của ga, bản đồ vùng, tuyến metro đầy đủ, vay vốn. Phải viết thêm.

---

## A. Giao thông đường bộ V2
Mở lại: **nhánh cao tốc** (công cụ Lối ra/vào thống nhất với thanh Độ cong), **nút giao kim cương**, **cao tốc trên cao**, **vỉa hè**, **sửa đường theo đoạn** (vạch liền/đứt, cấm rẽ, vịnh xe buýt, đèn, nâng cấp loại đường), **kết nối ngoài map**.
- Mọi thao tác dùng `RoadBuilderV2` và `RoadNetworkV2`, có xem trước, có xác nhận, có hoàn tác.
- **Nhánh cao tốc:** chọn hai điểm trên `RoadEdge`. Nhánh là `RoadProfile.HighwayRamp`, nối vào làn đúng chiều theo `LaneGraph`. Lối ra trên cao phải hạ dần về đúng cao độ trước khi nhập làn.
- Gỡ `_city` khỏi `RoadEdits`, `RoadTaps`, `FreeRamps`, `PresetRamps`, `Diamonds`, `ElevatedHighways`, `Sidewalks`, `MapConnections`.
- **Test:**
  - xe chạy đúng chiều qua nhánh và qua nút kim cương;
  - đổi vạch hoặc cấm rẽ thì `LaneGraph` đổi theo;
  - vỉa hè nối được vào `SidewalkGraph`;
  - lưu và tải lại.

## B. Giao thông công cộng V2
Mở lại việc tạo và sửa tuyến **xe buýt, metro, phà, tàu khách, tàu hàng**, cùng **ga hàng và bãi container của ga**.
- **Xe buýt:** đặt trạm bên lề `RoadEdge` (khoảng cách theo `Distance` và `Side`), tạo tuyến qua các trạm, chạy trên `LaneGraph`. Mua thêm xe theo tuyến.
- **Metro:** ga ngầm và tuyến hầm vẽ như đường (dùng `ElevationMode.Tunnel` nếu phù hợp), tàu chạy trên đồ thị riêng.
- **Phà:** bến bám bờ nước, tuyến đi trên mặt nước (`Navigable`).
- **Tàu khách:** đã có phần mua tàu (#202). Bổ sung **tạo tuyến nhiều ga** nếu V1 từng có.
- **Tàu hàng, ga hàng, bãi container:** dùng lại xe nâng (`ForkliftMeshFactory`) và container (`IntermodalContainerMesh`). Kho hàng ở bãi tăng hoặc giảm theo lượt bốc dỡ thật.
- Gỡ `_city` khỏi `BusTransit`, `MetroTransit`, `RailTransit`, `Ferries`.
- **Test:**
  - mỗi loại tuyến tạo được, chở khách hoặc hàng;
  - phá ga hoặc trạm thì gỡ phương tiện và phí, hoàn tác thì trả lại;
  - lưu và tải lại;
  - save V2 cũ không có tuyến vẫn tải được, với mảng null hoặc rỗng (`LikeJsonUtility`).

## C. Công trình và quy hoạch V2
Mở lại: **quảng trường và công viên tự vẽ**, **nhu cầu văn phòng**, các thao tác còn sót với trường học, nông trại và giao nông sản (`FarmDeliveryInspection`), `ConstructionGhost`, `SchoolCampuses`, `Farms`.
- Gỡ `_city` khỏi các file tương ứng.
- **Test:** đặt quảng trường đa giác; giao nông sản hiện đúng tuyến; ghost xây dựng đúng vị trí và góc xoay.

## D. Quản lý thành phố V2
Mở lại: **vay vốn**, **tài trợ dịch vụ**, **chính sách toàn thành phố**, **báo cáo logistics chi tiết**, **bản đồ vùng**, **các lớp phủ chuyên biệt** (điện, nước, rác, giao thông, công cộng, dịch vụ, giáo dục, hài lòng, giá đất, môi trường, quận).
- **Vay vốn và tài trợ:** dùng lại quy tắc ở `Simulation/Rules` (đã tách ở 14.2). Lưu vào save V2 bằng trường mới. **Mảng hoặc giá trị null phải được coi là "chưa có".**
- **Lớp phủ:** tô theo `BuildingEntity`, `RoadEdge` hoặc đa giác quận, không tô theo ô.
- Gỡ `_city` khỏi `WorldMap`, `UX`, `Intro`, `Audio`, `Terraform`, `BuildBar`, `BuildReview`, `Preview`, `TrafficInspection`, `InfoView` và các file còn 1–2 dòng.

## E. Xóa field `_city` và toàn bộ mã V1 (gộp 14.4c và 14.5)
- `git grep -n "\b_city\b" -- 'Assets/Scripts/XCityBootstrap*.cs'` phải trả về **0 dòng**. Xóa field `_city`.
- Xóa renderer, hệ thống và mô phỏng V1 không còn ai dùng, theo danh sách 14.5 trong `docs/codex-v2-step14-remaining.md`: `CityChunkRenderer*`, `BuildingChunkRenderer*`, `VehicleSystem*`, `CitizenSystem*`, `CurvedRoadMotion`, `ParkedVehicleRenderer`, `ZoneBuildOverlay`, `Simulation/CitySimulation*.cs`, `RoadGraph.cs`, `RoadCurveGeometry.cs`, `StreetJunction*.cs`, `HighwayGeometry.cs`, `ElevatedHighway.cs`, `RailGraph.cs`...
  - Riêng `ConstructionSystem`, `CityEmergencySystem`, `HelicopterSystem`, `IndustrialSmokeSystem`: nếu V2 còn dùng phần hiển thị thì **chuyển sang dữ liệu V2, không xóa hiệu ứng**.
- `Simulation/CitySave.cs` (V1): chỉ giữ phần **nhận diện save V1** để menu báo và cho xóa.
- **Mỗi file xóa thì xóa luôn `.meta`.** Bỏ dòng `Compile Include` của file đó trong **cả hai** csproj. **Grep trước khi xóa**, và ghi lệnh grep vào PR.
- Test V1 lỗi thời: xóa, kèm **bảng đối chiếu V1 → V2** trong PR.
- **Tiêu chí:** `git grep -n "class CitySimulation\b\|\bCityCell\b\|\bRoadGraph\b" -- Assets Tests` không còn kết quả, trừ fixture nhận diện save V1.

## F. Thử toàn bộ chức năng (bắt buộc trước khi báo xong)
- Viết một **test kịch bản V2** chạy thuần C#, không cần Unity:
  - map mới → đường + cao tốc + nhánh + nút kim cương;
  - phân khu R/C/I + văn phòng;
  - điện, nước, rác;
  - trường, bệnh viện, công an, cứu hỏa;
  - xe buýt + metro + phà + tàu khách + tàu hàng có bãi container;
  - quận + chính sách + vay vốn;
  - chạy 200 tick, rồi lưu, tải lại, chạy tiếp 50 tick.
  - Khẳng định: dân > 0, mọi tuyến có lượt chở > 0, không ném lỗi, kết quả sau khi tải lại khớp với chạy liền mạch.
- Bổ sung **cảnh chụp Unity** cho từng công cụ đã mở lại. Ít nhất 1 ảnh mỗi nhóm A–D, ở 2 cỡ màn hình ngang (1280×590, 1120×840).
- **Kiểm tra thanh công cụ:** không còn mục nào bị ẩn hay đánh dấu "chưa hỗ trợ". Đối chiếu với danh sách công cụ V1 trên `main`.

## G. Nghiệm thu phát hành (14.6)
- Mọi workflow xanh:
  - `simulation-tests.yml` (x64 và ARM64);
  - `unity-runtime-build.yml`;
  - các workflow evidence;
  - `build-card-art.yml`;
  - **`demo-release.yml`**: APK `arm64-v8a` có `apksigner`; IPA `arm64` với `CFBundleIdentifier = com.nikstudiovn.xcity` và `CADisableMinimumFrameDurationOnPhone`. Nếu máy Mac của GitHub kẹt hàng đợi thì dùng đường Codemagic hoặc chạy lại riêng bước IPA.
- `verify-mobile-package.py` đạt: không có `XCityOpeningFrames.zip`, không có `CapturePreviewShots`.
- **Ghi kích thước APK và IPA**, so với bản #202 (APK 31,7 MB).
- Đánh dấu Bước 14 hoàn thành trong `docs/v2-gridless-plan.md`.
- **Không** mở PR `v2/gridless` → `main`. Anh NiK sẽ thử trên máy thật trước.

## Ràng buộc chung
- **Thành phố mẫu V2** giữ **30.812 dân, 4.732.004 tiền**, và hash benchmark `82B15844C28663ED`.
  - Nếu việc mở lại chức năng (ví dụ tuyến buýt trong thành phố mẫu) **buộc** phải đổi số liệu, ghi lý do, số mới và hash mới trong PR. Hash chỉ dùng **số nguyên hoặc giá trị đã làm tròn**, và phải ra cùng kết quả trên x64 lẫn ARM64.
- **Save V2:** giữ `FormatVersion = 2`. Chỉ **thêm** trường mới; null và mảng rỗng coi như nhau. Save V2 tạo trước lượt này phải tải được (có test).
- **Hiệu năng:**
  - không cấp phát bộ nhớ trong mỗi khung hình;
  - không dùng LINQ trong `Assets/Scripts/`, trừ file bọc `#if XCITY_CAPTURE_PREVIEW`;
  - giao diện không dựng lại chữ mỗi khung hình;
  - phương tiện dùng pool;
  - giới hạn phương tiện cho iPhone 11: khẩn cấp 12, hàng 16, buýt theo tuyến.
- **Chữ giao diện** bằng tiếng Việt, đặt trong `UiText.cs`. **Không hiện tên enum tiếng Anh.**
- **Không sửa** shader và hình dạng do các mesh factory dựng ra (ranh giới bảo toàn).

## Mô tả PR cuối cùng
1. Bảng tiến độ A–G, tất cả ✅.
2. Bảng "công cụ V1 → công cụ V2" cho **toàn bộ** thanh công cụ. Không còn dòng "ẩn".
3. Danh sách file đã xóa, tổng số dòng xóa, và các lệnh grep chứng minh tiêu chí.
4. Bảng đối chiếu test V1 → V2. Kết quả test, CompileCheck (2 chế độ), CI x64 và ARM64.
5. Số liệu thành phố mẫu và hash. Kích thước APK và IPA trước và sau.
6. Ảnh từng nhóm chức năng.
7. **Những gì chưa kiểm tra**, nhất là thao tác chạm, FPS và GC trên iPhone 11 và Android tầm trung.
