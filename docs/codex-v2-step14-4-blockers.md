# Codex: sửa 3 lỗi đang chặn gộp PR #202 (Bước 14.4)

Nhánh: `v2/p6-step14-4-gridless-bootstrap` (PR #202). Sửa ngay trên nhánh này.

## Lỗi 1: hai ga nằm giữa một đoạn ray dài thì không mua được tàu
**Nguyên nhân (theo code):**
- `RailNetworkV2.QuotePassenger(start, end, …)` nhận hai **node** ray (`_nodes.TryGet(start/end)`).
- Giao diện mua tàu lấy node gần ga. Nếu ga nằm giữa một `RailEdge` dài và không có node nào gần, thì không có điểm đầu hay điểm cuối nên báo `RailPurchaseIssue.Route`.

**Sửa (chọn cách gọn và đúng):**
- **Khi đặt ga lên ray, tách đoạn ray tại hình chiếu của ga xuống tim ray, tạo một node của ga** (giống `SplitEdge` của đường bộ). Lưu liên kết ga → node.
  - Ga 2 ray thì tách cả hai ray.
  - Ga nằm sát một node có sẵn (< ½ chiều dài sân ga) thì dùng lại node đó.
- **Save đã có ga mà chưa có node:** khi tải, tự tách ray tạo node cho từng ga. Chỉ thêm node, không đổi vị trí ga hay tuyến đang có.
- Mua tàu dùng **node của ga**, không tìm "node gần nhất" nữa.
- Kiểm tra chiều dài sân ga (`RailPurchaseIssue.Platform`) vẫn đúng sau khi tách.

**Test bắt buộc:**
- Đặt hai ga giữa một ray thẳng 800 m không có node trung gian: mua được tàu, và tàu chạy đúng giữa hai ga.
- Ga nằm sát node có sẵn: không tạo node thừa.
- Save cũ có ga giữa ray: tải lại thì mua được tàu, các tàu cũ vẫn chạy.
- Hoàn tác việc đặt ga: gộp lại đoạn ray như cũ (đúng `EntityId`).

## Lỗi 2: phá ga sau khi mua thì đoàn tàu vẫn còn và vẫn tính phí vận hành
**Sửa:**
- Khi một ga bị phá (hoặc node hay đoạn ray của tuyến bị phá làm đứt tuyến), mọi đoàn tàu dùng ga đó phải được **gỡ** bằng `RemoveTrain`. Trừ phí vận hành (`PassengerOperatingCost` và phí tàu hàng nếu có) đúng một lần.
  - Nếu tuyến chỉ đứt mà hai ga vẫn còn, có thể cho tàu **dừng chờ** thay vì gỡ, nhưng khi đó **không tính phí vận hành** trong lúc dừng.
  - Chọn một trong hai cách và ghi rõ trong PR.
- Hoàn tác việc phá ga: khôi phục đoàn tàu và phí như trước.
- Ngân sách và bảng thống kê cập nhật ngay.

**Test bắt buộc:**
- Mua tàu → phá một ga → không còn tàu, phí vận hành về 0.
- Hoàn tác → tàu và phí trở lại đúng.
- Tàu hàng cũng vậy, nếu có.
- Lưu và tải lại sau khi phá ga: không còn tàu "ma".

## Lỗi 3: dòng chi phí chồng lên nút chọn đầu máy và số toa (bảng mua tàu)
- File `XCityBootstrap.RailPurchase.cs` đặt vị trí bằng tọa độ tay (`Add(..., 12, 330, 204, ...)`), nên các dòng đè lên nhau.
- **Sửa:** dùng bố cục dọc (`VerticalLayoutGroup`) hoặc các thành phần dựng sẵn của UiKit cho bảng này: tiêu đề → chọn ga đến → hàng chọn đầu máy → hàng số toa → **dòng chi phí và phí vận hành ở một hàng riêng** → nút Mua.
- Kiểm tra ở cả 2 cỡ màn hình ngang (điện thoại 1280×590, tablet 1120×840) với chuỗi dài nhất, ví dụ giá lớn kèm phí vận hành.
- Đính ảnh chụp trước và sau vào PR.

## Ràng buộc
- Hai lệnh sau phải đạt. CI xanh trên x64 và ARM64, kể cả build Unity:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Thành phố mẫu giữ 30.812 dân và 4.732.004 tiền. Hash benchmark giữ `82B15844C28663ED`; nếu đổi vì thêm node ga thì ghi lý do.
- Không đổi định dạng save V2. Save cũ phải tải được.
- Chữ giao diện đặt trong `UiText.cs`. Không cấp phát bộ nhớ trong mỗi khung hình.

## Sau khi sửa
- Cập nhật mô tả PR #202: bỏ 3 mục "chặn gộp", ghi kết quả test và build APK.
- Ghi rõ những gì **chưa thử trên thiết bị**: cảm ứng, cuộn bảng, các thao tác với trường học, nông trại, tiện ích.
