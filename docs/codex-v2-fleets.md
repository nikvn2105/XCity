# Codex: V2 đợt 2: đội xe khép kín cho xe khẩn cấp và xe buýt

- **Nhánh:** `v2/closed-fleets` từ `main`, **sau khi đợt 0 + 1** (`docs/codex-v2-campus-extensions.md`) đã gộp. Đợt này dùng **cổng xe**, **chỗ đỗ** và `CityFleetLimits.MaxVehicles` của đợt 0 + 1.
- **Thiết kế:** `docs/design-v2-campuses.md`, gồm số xe gốc và tối đa, cổng xe, bến xe buýt 2 cổng.
- **Cách làm:** PR nháp có bảng tiến độ A–G; mỗi phần một commit, giữ build xanh.
- **Đợt này KHÔNG làm:** chuỗi hàng, nông sản, xe rác, xe nhà máy (đợt 4–5), hoạt ảnh hiện trường chi tiết (đợt 3). Ở đợt này xe đến hiện trường chỉ **tấp lề và bật đèn nháy**.

## Quyết định của Anh NiK
1. Xe **chỉ biến mất ở hai nơi**:
   - **cổng công trình chủ** (xe vào gara);
   - **cổng cao tốc biên** (`IsMapGate`), chỉ khi công trình chủ đã bị phá.
2. **Đường bị cắt:**
   - xe dừng ở chỗ đứt, chờ **khoảng 20 giây**;
   - đường được nối lại thì đi tiếp; không thì **quay về công trình chủ**;
   - bấm vào công trình chủ thì thấy lý do.
3. **Ở điểm đích:** xe tấp sát lề, đứng xử lý (4–8 giây, chỉnh được), bật đèn nháy, **không chắn làn đang chạy**.
4. **Máy tối thiểu iPhone 12.** Giữ càng nhiều xe càng tốt. Giảm bóng đổ và chi tiết thay vì giảm xe. Vẫn có giới hạn cứng theo mức đồ họa.

## Hiện trạng code (`main`)
- `Simulation/V2/LogisticsAndEmergencyV2.cs`, lớp `EmergencyDispatchV2`:
  - **mỗi trạm chỉ có 1 xe** (`_busy` khóa cả trạm);
  - chọn trạm gần nhất theo `_trips.Plan`, rồi `_trips.Depart(access → site)`;
  - **xe tới nơi thì biến mất** (`AccessTrips.Arrived` → `Vehicle` invalid; `OnScene => !Vehicle.IsValid`), xử lý 4 giây rồi `Depart` xe mới quay về;
  - chưa có tuần tra, chưa xử lý đường bị cắt.
- `TransitOperationsV2.cs`: xe buýt bị `Despawn` ở 3 chỗ (khoảng dòng 61, 92, 128) khi tuyến đổi hoặc hết ca, có thể ngay giữa đường.
- `VehicleSimulationV2.Despawn`, `TryReserveParkingSlot` / `ParkAtSlot` (chỗ đỗ ven đường), `VehicleRole.Emergency`/`Bus`.
- `AmbientTrafficV2`: xe nền, vẫn `Despawn` giữa đường. **Đợt này giữ nguyên** xe nền, chỉ để giới hạn tổng số xe bớt xe nền trước.

## A. `BuildingFleetV2` (`Simulation/V2/BuildingFleetV2.cs`, C# thuần)
- Mỗi công trình chủ (17 mẫu ở đợt 0 + 1, nhóm khẩn cấp và bến xe buýt) có một đội gồm:
  - `OwnerBuildingId`;
  - số xe đang ở gara và đang chạy;
  - `MaxVehicles` lấy từ `CityFleetLimits` (gồm cả thanh công suất 50–200%).
- **Trạng thái xe:** `InGarage` → `Outbound` → `OnScene` (tấp lề) → `Returning` → `InGarage`. Thêm `Waiting` (chờ ở chỗ đường đứt), `Stranded` (không có đường về), `Exiting` (công trình chủ đã bị phá, đang chạy ra cổng biên).
- Xe ở gara **không vẽ, không mô phỏng**. Xe ra khỏi cổng thì mới tạo agent trong `VehicleSimulationV2`. Dùng pool.
- **Test:**
  - không xuất quá `MaxVehicles`;
  - xe về gara thì đội có lại xe;
  - đổi thanh công suất làm đổi số xe được xuất (không thu hồi xe đang chạy).

## B. Xe khẩn cấp (sửa `EmergencyDispatchV2`)
- **Bỏ khóa cả trạm** (`_busy`). Một trạm điều được nhiều xe, tối đa theo đội của nó.
- **Chọn xe:** chọn **xe rảnh có thời gian tới hiện trường ngắn nhất**, tính theo tuyến thật, gồm cả xe đang `Returning` ở gần.
- **Chi viện:** đám cháy ở công trình công nghiệp hoặc nhà cao thì gọi 2 xe, có thể từ 2 trạm khác nhau.
- **Ở hiện trường:**
  - xe **không biến mất**; tìm chỗ đỗ sát lề gần lối vào công trình sự cố (`TryReserveParkingSlot` hoặc điểm dừng ven làn ngoài);
  - đứng `ServiceTime` (Cháy 8 giây, Y tế 6 giây, Công an 5 giây; hằng số chỉnh được), bật đèn nháy, tắt còi;
  - nếu **không có chỗ tấp** (cao tốc, cầu, đường 1 làn): dừng ở điểm hợp lệ gần nhất trên đường địa phương liền kề. Nếu vẫn không có thì dừng ở làn ngoài và bật đèn, chấp nhận chắn tạm.
- **Xe cứu thương:** xử lý xong thì **chở bệnh nhân về bệnh viện gần nhất** có tuyến, rồi mới về trạm chủ, nếu trạm chủ khác bệnh viện đó.
- **Công an tuần tra:**
  - trạm có xe rảnh thì cho tối đa **một nửa số xe** (làm tròn lên) chạy vòng trong bán kính phục vụ, rồi về;
  - có sự cố thì ưu tiên xe tuần tra gần nhất.
- **Trực thăng:** dùng bãi đáp trên mái (nâng cấp ở đợt 1). Không có bãi đáp thì không điều trực thăng.
- **Test:**
  - 2 sự cố cùng lúc ở một trạm có 3 xe: 2 xe đi;
  - chọn xe theo tuyến ngắn hơn, không theo đường chim bay;
  - xe ở hiện trường vẫn tồn tại (vẫn đếm trong `VehicleSimulationV2`) và không nằm trên làn đang chạy khi có chỗ tấp;
  - chi viện cháy gọi 2 xe;
  - cứu thương về bệnh viện rồi mới về trạm;
  - tuần tra không vượt một nửa đội.

## C. Xe buýt
- Xe buýt thuộc **bến xe buýt chủ của tuyến**. Tuyến cần ít nhất một bến có tuyến đường tới. Nếu chưa có bến thì giữ cách hiện tại, nhưng ghi cảnh báo "Tuyến chưa có bến xe" trong bảng tuyến.
- **Xuất bến** qua cổng **ra**, **về bến** qua cổng **vào** (2 cổng, chạy một chiều trong sân).
- **Bỏ `Despawn` giữa đường** trong `TransitOperationsV2`. Khi tuyến bị xóa, đổi, hoặc giảm số xe thì xe chạy nốt tới trạm kế rồi **về bến**.
- Số xe trên tuyến không vượt quá số xe của bến (gốc 6, tối đa 14).
- **Ban đêm:** xe về bến từ 22:30 như V1 (nếu V2 đã có lịch đêm thì giữ nguyên).
- **Test:**
  - xóa tuyến khi xe đang chạy: xe về bến, không biến mất giữa đường;
  - bến hết xe thì tuyến mới chờ;
  - xe ra cổng ra, vào cổng vào.

## D. Đường bị cắt
- Khi đang chạy mà tuyến tới đích bị đứt, ví dụ người chơi phá đường:
  1. xe dừng ở **điểm hợp lệ gần nhất trước chỗ đứt**, trạng thái `Waiting`;
  2. thử tìm lại tuyến **mỗi 2 giây**, tối đa **20 giây**;
  3. có tuyến thì đi tiếp;
  4. hết 20 giây thì **quay về công trình chủ**, sự cố được giao lại cho xe khác hoặc chờ;
  5. nếu **đường về cũng bị cắt** thì `Stranded`: xe tấp lề, đèn nháy chậm, thử lại mỗi 10 giây.
- **Inspector của công trình chủ** hiện danh sách lý do, ví dụ "2 xe không tới được hiện trường: đường bị cắt" hoặc "1 xe không về được trạm".
- **Test:** cắt đường lúc xe đang chạy → chờ → nối lại thì đi tiếp. Cắt đường rồi để quá 20 giây → về trạm. Cắt cả đường về → `Stranded`. Có kiểm nội dung lý do trong Inspector.

## E. Phá công trình chủ khi xe đang chạy
- Xe của công trình đó chuyển sang `Exiting`, lái tới **cổng cao tốc biên gần nhất** (`IsMapGate`) rồi biến mất ở đó.
- Không có cổng hoặc không có tuyến tới cổng: chuyển xe sang **công trình cùng loại gần nhất** (nếu có), làm xe của đội đó cho tới khi về gara. Nếu không có cả hai thì **biến mất tại chỗ**. Đây là ngoại lệ duy nhất được ghi rõ.
- Hoàn tác việc phá: xe quay lại thuộc công trình cũ nếu còn trên bản đồ.

## F. Giới hạn số xe theo mức đồ họa
| Mức | Tổng xe hiện | Xe xa camera | Bóng đổ của xe |
|---|---|---|---|
| Thấp | 400 | Mô phỏng 1 lần / 4 khung hình, vẽ khối đơn giản | Tắt |
| Trung bình | 700 | 1 lần / 2 khung hình, khối đơn giản | Chỉ xe gần |
| Cao | 1.000 | LOD vừa | Xe gần |
| Rất cao | 1.400 | LOD đầy đủ | Tất cả |

- Khi chạm giới hạn: **bớt xe nền trước**, rồi mới tới xe buýt. **Xe khẩn cấp không bao giờ bị bớt.** Xe nhiệm vụ chờ thì xếp hàng ở gara.
- "Xa camera" là ngoài bán kính khoảng 250 m tính từ điểm nhìn (hằng số). Ở xa thì cập nhật thưa nhưng **vị trí vẫn đúng** (nội suy theo quãng đường).
- Ghi số xe, draw call và thời gian `Tick` vào bảng debug (FPS overlay đã có).
- **Test (C# thuần):** đủ giới hạn thì không tạo thêm xe nền; xe khẩn cấp vẫn được tạo khi đã chạm giới hạn; mô phỏng thưa cho cùng quãng đường sau N giây (sai số nhỏ).

## G. Save, kiểm chứng
- Lưu trạng thái đội: xe đang chạy (vị trí làn, quãng đường, trạng thái, đích). Tải lại thì xe tiếp tục, không nhảy về gara. Null và mảng rỗng coi như nhau. Giữ `FormatVersion = 3` của đợt 1, **chỉ thêm trường**.
- **Ảnh Unity** ở 2 cỡ màn hình:
  - xe cứu hỏa tấp lề, đèn nháy trước đám cháy;
  - 2 xe từ 2 trạm cùng tới;
  - xe chờ ở chỗ đường đứt;
  - Inspector báo lý do;
  - bến xe buýt xe ra và vào 2 cổng.
- Đo trên Unity Linux ở 4 mức đồ họa: số xe, draw call, thời gian `Tick` với thành phố mẫu.

## Ràng buộc
- Hai lệnh sau phải đạt, CompileCheck cả hai chế độ, `verify-unity-meta.py` đạt, CI xanh trên x64 và ARM64, gồm job gate **"Run simulation unit tests"**:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Không cấp phát bộ nhớ trong mỗi khung hình. Tìm đường chỉ khi có sự kiện (xuất xe, đường đổi, thử lại), không chạy mỗi khung hình. Không dùng LINQ.
- Chữ tiếng Việt đặt trong `UiText.cs`. Không hiện tên enum.
- Thành phố mẫu và hash: nếu đổi thì ghi lý do và số mới.

## Mô tả PR
1. Bảng tiến độ A–G.
2. Danh sách mọi chỗ trước đây gọi `Despawn` giữa đường, và cách xử lý mới.
3. Số đo 4 mức đồ họa.
4. Ảnh.
5. **Những gì chưa kiểm tra**, nhất là FPS trên iPhone 12.
