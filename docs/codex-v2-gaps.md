# Codex: lấp các chỗ V2 chưa hoàn thiện (sau rà soát 04/12)

- **Nhánh:** `v2/gap-fixes` từ `v2/gridless` (`41a79cb`, đã có #205 tô khu). Gộp vào `v2/gridless`.
- **Cách làm:** mỗi mục một commit và giữ build xanh. Mở PR nháp ngay từ đầu, có bảng tiến độ 1–9.
- **Trước khi sửa mục nào, hãy kiểm tra lại.** Nếu thấy mục đó đã có ở chỗ khác thì ghi "đã có sẵn tại …" và bỏ qua.

## 1. Chế độ Thử nghiệm (Sandbox) không có tác dụng trong V2
- `XCityBootstrap.MainMenu.cs` có `_newSandbox` và nút bật/tắt, nhưng giá trị này **không được truyền vào thành phố V2**. Trong `Simulation/V2` và `V2/` không có chỗ nào dùng `Sandbox`.
- **Sửa:**
  - thêm cờ `Sandbox` cho thành phố V2 và lưu trong save V2 (trường mới, thiếu thì là false);
  - khi bật: tiền vô hạn (`TrySpend` luôn trả true, không trừ tiền), **mở khóa mọi công trình**, không phá sản;
  - HUD hiện nhãn "Thử nghiệm";
  - thành phố mẫu giữ nguyên.
- **Test:** tạo thành phố với Sandbox thì xây không trừ tiền và mọi mục đều mở. Lưu rồi tải lại vẫn giữ Sandbox.

## 2. Phá công trình không hoàn tác được và không hỏi xác nhận
- `EndWorldGestureV2` (khoảng dòng 440 của `XCityBootstrap.Gridless.cs`): Phá bỏ gọi `_worldV2.RemoveBuilding` ngay. `CityWorldV2.RemoveBuilding` chỉ ghi hoàn tác cho **ga tàu**.
- **Sửa:**
  - chạm vào đối tượng thì **chọn và tô viền đỏ**, hiện **Vùng thao tác: Hủy / Phá bỏ**, kèm số tiền hoàn lại nếu có;
  - mọi lần phá (công trình, đường, ray, trạm xe buýt, ga, quảng trường, công viên tự vẽ, quận) đều ghi vào lịch sử **hoàn tác/làm lại**, khôi phục đúng `EntityId`, cư dân và trạng thái;
  - "Xây nhanh" bật thì phá ngay nhưng **vẫn hoàn tác được**.
- **Test:** phá nhà → hoàn tác → nhà trở lại đúng mức và số dân; làm lại → nhà mất. Làm tương tự với trạm xe buýt và quảng trường.

## 3. Phá bỏ chưa dùng được cho nhiều loại đối tượng
- Hiện chỉ có `FindBuilding` rồi `FindRoad`.
- **Bổ sung:**
  - đoạn ray;
  - trạm xe buýt, bến phà, ga metro;
  - tuyến xe buýt, metro, phà, tàu (qua bảng thông tin tuyến, có xác nhận và hoàn trả xe);
  - quảng trường và công viên đa giác;
  - thửa ruộng;
  - quận (qua bảng quận).
- **Ưu tiên khi chạm chồng nhiều đối tượng:** công trình → trạm, ga → ray → đường. Nếu nhiều đối tượng ở cùng chỗ, cho chọn từ danh sách nhỏ.

## 4. Đèn giao thông
- Hiện chạm là bật/tắt ngay, không có hoàn tác, không tốn tiền.
- **Sửa:**
  - chạm vào nút giao thì hiện xem trước và **Xác nhận**;
  - tính giá đặt đèn như V1 (`TrafficLightCost` trong `Simulation/Rules`, nếu có);
  - ghi hoàn tác; nút giao chưa đủ điều kiện thì báo lý do.

## 5. Mở khóa theo dân số cao nhất
- `BuildUnlockPopulation => _worldV2.City.Economy.Population` dùng dân số **hiện tại**. V1 dùng **dân số cao nhất** (`PeakPopulation`).
- **Sửa:** thêm `PeakPopulation` vào kinh tế V2, lưu trong save, rồi dùng giá trị này để mở khóa.
- **Test:** dân giảm thì công trình đã mở không bị khóa lại.

## 6. Nợ và phá sản
- Kiểm tra V2 có cơ chế nợ và phá sản giống V1 không: tiền âm, đếm số tick nợ, cảnh báo, phá sản. Nếu chưa có thì làm theo quy tắc V1 (đã tách ở `Simulation/Rules`). Vay vốn (đã có ở D) phải tính vào.
- Sandbox không bao giờ phá sản.
- **Test:** chi tiêu vượt thu liên tục thì có cảnh báo, sau N tick thì phá sản. Vay vốn thì thoát nợ được.

## 7. Ray đôi
- Công cụ "Ray đôi" (`BuildTool.DoubleRail`) **không còn trên thanh công cụ**, chỉ còn trong code chọn icon và giá.
- **Sửa:** thêm lại công cụ, xây **hai ray song song** trong một lần kéo, với khoảng cách theo `TransportRules`. Phải khớp với phần mua đoàn tàu thứ hai trên ray riêng đã có.
- **Test:** ray đôi giữa hai ga thì mua được hai đoàn chạy song song.

## 8. Thống kê và lớp phủ còn thiếu
- **Thống kê giao thông** (`_statMetric == 5`) đang hiện "Chưa có dữ liệu":
  - ghi lịch sử theo ngày từ `TrafficCalculationV2` (độ tắc trung bình, số chuyến);
  - vẽ biểu đồ như các chỉ số khác.
- **Lớp phủ "Nước ô nhiễm"** (`CityInfoOverlayV2.Supports` đang trả false):
  - tô mặt nước theo ô nhiễm sông và hồ trong V2 (`Fields` hoặc trường ô nhiễm nước);
  - nếu V2 chưa mô phỏng ô nhiễm nước thì làm ở mức tối thiểu: nguồn là nhà máy xử lý nước thải và khu công nghiệp gần nước, lan theo dòng chảy.

## 9. Dọn code thừa
- Xóa `BuildTool.ExitRamp`, `EntranceRamp`, `FreeExitRamp`, `FreeEntranceRamp` và các `case` liên quan, vì đã thay bằng `UnifiedRamp`. Grep trước khi xóa.
- Rà các `BuildTool` còn lại: công cụ nào **không có trên thanh công cụ và không có xử lý trong V2** thì xóa hoặc ghi rõ lý do giữ.

## Ràng buộc
- Hai lệnh sau phải đạt, CompileCheck cả hai chế độ, `verify-unity-meta.py` đạt, CI x64 và ARM64 xanh:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- **Save V2:** giữ `FormatVersion = 2`, chỉ **thêm** trường (Sandbox, PeakPopulation, nợ...), coi null và mảng rỗng như nhau. Save V2 cũ phải tải được (có test, dùng `LikeJsonUtility`).
- **Thành phố mẫu và hash benchmark:** nếu đổi thì ghi số mới và lý do.
- Không cấp phát bộ nhớ trong mỗi khung hình. Không dùng LINQ. Chữ tiếng Việt đặt trong `UiText.cs`. Không hiện tên enum.
- **Ảnh Unity** ở 2 cỡ màn hình cho các mục 1, 2, 4, 7, 8.

## Mô tả PR
- Bảng tiến độ 1–9, mỗi mục ghi: đã sửa / đã có sẵn tại … / bỏ (kèm lý do).
- Kết quả test và CI. Số liệu thành phố mẫu và hash.
- Những gì chưa kiểm tra trên máy thật.
