# Codex: phần còn lại để hoàn tất V2 (tiếp PR #204)

- **Nhánh:** `v2/p6-step14-finish` (PR #204, nháp). Làm tiếp ngay trên nhánh này.
- **Prompt gốc:** `docs/codex-v2-finish-all.md`, phần A–G. File này chỉ ghi những gì **còn thiếu**.

## Hiện trạng (Claude kiểm tra 04/12, commit `479cb7a`)
**Đã làm (10 commit, +1.534 / −69 dòng):**
- **A1–A3:** sửa đường có hoàn tác, giá nút kim cương, điểm neo cao tốc và cổng ngoài map, các công cụ nhánh / kim cương / vỉa hè / sửa đường, gợi ý trên HUD.
- **B:** hệ thống công cộng sửa được (buýt, metro, phà, tàu khách và tàu hàng), bãi hàng, công cụ tuyến.
- **C:** công cụ quảng trường tự vẽ, nhu cầu văn phòng, điều xe thu hoạch nông trại (giới hạn 16 xe).
- **D:** vay vốn, tài trợ dịch vụ, báo cáo logistics, bản đồ vùng, mọi lớp phủ chạy trên V2.
- `AvailableInWorldV2` giờ chỉ còn ẩn các lớp phủ mà `CityInfoOverlayV2.Supports` chưa hỗ trợ.

**Vấn đề:**
1. **Test đỏ, tái hiện được 100%** (không phải lỗi chập chờn): `V2RoadRoutingTests.CarLeavesHighwayThroughFreeRampOntoStreet` hỏng ở `Assert.True`.
   - Thất bại trên CI x64 và trên máy Claude (4/4 lần chạy). Hiện **967/968 test đạt**.
   - Commit `479cb7a` ("ramp test leaves the highway at 45 degrees") **chưa sửa được**.
2. **Chưa gỡ `_city`:** vẫn **382 dòng trong 33 file**, đúng bằng con số trước khi bắt đầu. Các phần A–D mới thêm đường chạy V2, chưa xóa đường chạy V1.
3. **Bảng tiến độ** (`docs/v2-step14-finish-progress.md` và mô tả PR) vẫn ghi A "đang làm", B–D "⬜", trong khi đã có commit cho cả A–D. **Phải cập nhật.**
4. Cảnh báo xUnit2013 trong `V2TransitSystemTests.cs` (dòng 35, 65, 71): dùng `Assert.Single` / `Assert.Empty` thay cho `Assert.Equal` khi kiểm số phần tử.
5. File `docs/codex-v2-step14-remaining.md` có trên nhánh `claude/trusting-einstein-1p5whu`, chưa có trên `v2/gridless`. Danh sách xóa ở phần E bên dưới đã đủ, không cần file đó.

## Việc cần làm theo thứ tự (mỗi mục commit và push riêng, giữ build xanh)

### 1. Sửa test nhánh cao tốc (làm trước tiên)
- Chạy riêng test, in ra tuyến làn xe đi qua, tìm **nguyên nhân thật**: có thể nhánh không nối vào `LaneGraph`, chiều làn sai, góc nhập làn, hoặc `JunctionSolver` từ chối nút.
- **Sửa code, không nới điều kiện test.** Xe phải đi: cao tốc → làn giảm tốc → nhánh → đường phố, đúng chiều.
- Thêm một test cho góc tách khác (ví dụ 30° và 60°) để chắc không chỉ đúng ở một góc.
- Sửa luôn 3 cảnh báo xUnit2013.

### 2. Kiểm lại A–D trên giao diện thật
- Mỗi công cụ trên thanh xây dựng: chọn → xem trước → xác nhận → hoàn tác. Chụp ảnh ở 2 cỡ màn hình ngang (1280×590, 1120×840).
- **Đối chiếu đủ danh sách công cụ của V1 trên `main`.** Liệt kê mọi lớp phủ `CityInfoOverlayV2.Supports == false` còn bị ẩn, rồi **làm cho chúng hỗ trợ**, vì mục tiêu là không còn mục nào bị ẩn.
- Cập nhật bảng tiến độ A–D thành ✅. Chỉ đánh ✅ khi có test và ảnh.

### 3. Phần E: gỡ `_city` và mã V1
- Đi lần lượt 33 file, nhiều dòng nhất trước: `XCityBootstrap.cs` (khoảng 130), `RoadEdits`, `RailTransit`, `BusTransit`, `MetroTransit`, `RoadTaps`, `BuildReview`, `FreeRamps`, `Sidewalks`, `Ferries`, `Preview`, `UX`, `FarmDeliveryInspection`, `SchoolCampuses`, `Farms`, `ConstructionGhost`, `WorldMap`, `Terraform`, `MapConnections`, `BuildBar`, `PresetRamps`, `Intro`, `Diamonds`, `Audio`, `TrafficInspection`, `ElevatedHighways`, `DeepZoning`, `CustomParks`, `Weather`, `InfoView`, `GridlessEvidence`, `Gridless`, `BuildCardArtwork`.
- Ở mỗi file, **xóa nhánh V1** (`_worldV2 == null` / `_city`), chỉ giữ nhánh V2. Chia **2–3 commit**, mỗi commit giảm ít nhất 100 dòng `_city`, và ghi số dòng còn lại vào commit.
- Khi về 0: **xóa field `_city`**, rồi xóa mã V1 không còn ai dùng:
  - `CityChunkRenderer*`, `BuildingChunkRenderer*`, `VehicleSystem*`, `CitizenSystem*`, `CurvedRoadMotion`, `ParkedVehicleRenderer`, `ZoneBuildOverlay`;
  - `Simulation/CitySimulation*.cs`, `RoadGraph.cs`, `RoadCurveGeometry.cs`, `StreetJunction*.cs`, `HighwayGeometry.cs`, `ElevatedHighway.cs`, `RailGraph.cs`, cùng các renderer và hệ thống V1 khác nếu không còn được dùng.
  - `ConstructionSystem`, `CityEmergencySystem`, `HelicopterSystem`, `IndustrialSmokeSystem`: **giữ hiệu ứng**, chuyển sang dữ liệu V2.
  - `Simulation/CitySave.cs`: **chỉ giữ phần nhận diện save V1** để menu báo và cho xóa.
- **Mỗi file xóa thì xóa luôn `.meta`.** Bỏ dòng `Compile Include` trong **cả hai** csproj. Grep trước khi xóa, ghi lệnh grep vào PR.
- Test V1 lỗi thời thì xóa, kèm **bảng đối chiếu V1 → V2**.
- **Tiêu chí:**
  - `git grep -n "\b_city\b" -- 'Assets/Scripts/XCityBootstrap*.cs'` trả về **0 dòng**;
  - `git grep -n "class CitySimulation\b\|\bCityCell\b\|\bRoadGraph\b" -- Assets Tests` không còn kết quả, trừ fixture nhận diện V1.

### 4. Phần F: kịch bản toàn bộ chức năng
Theo prompt gốc:
- map mới → đường, cao tốc, nhánh, kim cương;
- R/C/I + văn phòng;
- tiện ích; dịch vụ;
- buýt, metro, phà, tàu khách, tàu hàng có bãi container;
- quận, chính sách, vay vốn;
- chạy 200 tick, lưu, tải lại, chạy thêm 50 tick.

Khẳng định:
- dân > 0;
- mọi tuyến có lượt chở > 0;
- không ném lỗi;
- chạy liền mạch và chạy có lưu/tải lại cho kết quả giống nhau.

### 5. Phần G: nghiệm thu phát hành
- Mọi workflow xanh trên x64 và ARM64. Build Unity, các workflow evidence, card art.
- `demo-release.yml` ra **APK và IPA**. Máy Mac của GitHub kẹt thì dùng Codemagic hoặc chạy lại riêng bước IPA.
- `verify-mobile-package.py` đạt.
- Ghi kích thước APK và IPA (so với APK 31,7 MB của #202).
- Đánh dấu Bước 14 hoàn thành trong `docs/v2-gridless-plan.md`.
- Gỡ trạng thái nháp của PR #204. **Không** mở PR vào `main`.

## Ràng buộc (giữ nguyên prompt gốc)
- Thành phố mẫu **30.812 dân, 4.732.004 tiền**, hash `82B15844C28663ED`. Nếu đổi phải ghi lý do và số mới. Hash chỉ dùng số nguyên hoặc giá trị đã làm tròn, và cùng kết quả trên x64 và ARM64.
- Save V2 giữ `FormatVersion = 2`, chỉ thêm trường, null và mảng rỗng coi như nhau. Save V2 cũ phải tải được.
- Không cấp phát bộ nhớ trong mỗi khung hình. Không dùng LINQ. Chữ tiếng Việt đặt trong `UiText.cs`. Không hiện tên enum.
- **Mỗi commit để build xanh. Hết token thì cập nhật bảng tiến độ trước khi dừng.**
