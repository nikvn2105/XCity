# Codex: nâng cấp đường sắt (sau PR #61), chia 3 PR

PR #61 (đường sắt mặt đất) đã lên main đầy đủ, không mất file nào. Prompt này làm những phần **còn thiếu** so với thiết kế. Chia làm 3 PR và làm tuần tự: **R1 → R2 → R3**. Mỗi PR mở từ `main` mới nhất.

## Hiện trạng (main)
- **Mô phỏng:**
  - `CitySimulation.RailTransit.cs`: hằng số `RailStationCost`, `RailPassengerCapacity = 160`, `RailFreightCapacity = 12`, `MaxRailRoutes = 12`, `MaxRailStations = 12`.
  - `CitySimulation.RailStations.cs`: `TryQuoteRailStation`, `RailStationTile`, `ResolveRailStation`.
  - `CitySimulation.RailTraffic.cs`: chặng xe tải → tàu → xe tải, đếm `RailDeliveries`.
  - `RailGraph.cs`: tìm đường.
- **Ga 3×2:** có mái che và mép sân ga, nhưng **ray chạy dọc cạnh ngoài**. Game chọn một điểm dừng trên ô ray kề ga. Mỗi ga phục vụ một tuyến.
- **Tàu (`TrainSystem.cs`):** đoàn cố định, tạo tự động khi tuyến hợp lệ (khách 4 toa, hàng 1 đầu máy + 4 toa). Chưa có bước mua tàu.
- **Container:** bãi container 3×3 đã có ở PR #82, nhưng thuộc cảng biển (`CitySimulation.Harbors.cs`). Ga tàu chưa có bãi.
- **Schema:** hiện là 42 (`AvenueOverpassSchemaVersion`). Mỗi PR lấy số kế tiếp **tại thời điểm làm**, vì còn các PR khác đang mở.

## R1: ga có ray chạy xuyên (`codex/rail-station-through`)
1. **Ray trong ga:**
   - ga 3×2 có **hai đường ray chạy xuyên** theo chiều dài 3 ô;
   - cửa ray nằm ở **hai đầu ngắn**: ray ngoài nối vào ga từ hai đầu, không nối từ cạnh dài;
   - một cạnh dài vẫn giáp đường bộ để làm lối vào.
2. **Hai vị trí dừng:** mỗi ray trong ga là một vị trí dừng. Hai tuyến dùng chung một ga được; tuyến thứ ba trở đi thì phải chờ.
   - Bỏ giới hạn "mỗi ga một tuyến". Thay bằng tối đa 2 tàu cùng đỗ, và tối đa 4 tuyến mỗi ga.
3. **Ga hàng:** thêm biến thể ga hàng (`RailFreightStation`). Ga hàng có khu bốc dỡ, gồm cần trục cổng hoặc xe nâng (dựng bằng `MeshBuilder`) và sàn bốc hàng cạnh ray.
4. **Save cũ:**
   - ga ray cạnh ngoài (schema ≤ 42) vẫn tải được và chạy như cũ;
   - người chơi xây ga mới thì dùng kiểu xuyên ray;
   - **không tự chuyển** ga cũ sang kiểu mới.
5. **Test bắt buộc:**
   - đặt ga khi ray vào từ đầu ngắn thì được, khi ray chỉ chạm cạnh dài thì bị từ chối;
   - hai tuyến cùng dừng một ga, mỗi tuyến một ray;
   - tuyến thứ ba phải chờ;
   - tải save cũ có ga cạnh ngoài;
   - golden `UtilityPerfTests` không đổi.

## R2: bãi container theo ga và luồng hàng nhìn thấy được (`codex/rail-freight-yard`)
1. **Bãi container 2×2:**
   - đặt sát ga hàng; mỗi ga có tối đa 2 bãi;
   - dùng lại hình bãi container của cảng (#82), thu nhỏ còn 2×2;
   - mỗi bãi chứa **8 container**.
2. **Chọn ga quản lý:** khi đặt bãi, bản xem trước tô sáng ga hàng gần nhất trong bán kính 3 ô, và gắn bãi vào ga đó. Không có ga hàng nào thì không cho đặt.
3. **Tồn kho:**
   - mỗi ga hàng có kho bằng tổng sức chứa các bãi;
   - xe tải giao hàng tới thì +1 container, tàu nhận đi thì −1;
   - **bãi đích hết chỗ thì không nhận thêm hàng**: tuyến tạm dừng nhận và hiện thông báo tiếng Việt.
4. **Hiển thị:**
   - số container trên bãi bằng tồn kho thật, xếp chồng tối đa 2 tầng;
   - bảng thông tin ga hiện "Kho: 5/16 container".
5. **Lưu:** tồn kho và bãi của từng ga được lưu thưa.
6. **Test bắt buộc:**
   - kho tăng khi xe giao, giảm khi tàu nhận;
   - đầy kho thì chặn nhận;
   - không có ga thì không đặt được bãi;
   - lưu rồi tải giữ nguyên kho;
   - save cũ tải được với kho rỗng;
   - golden không đổi.

## R3: mua đầu máy và chọn số toa (`codex/rail-buy-trains`)
1. **Mua tàu:**
   - bảng tuyến có nút **Mua tàu**. Tuyến không có tàu thì không chạy, nên không còn tự tạo đoàn;
   - **save cũ:** mỗi tuyến đang chạy được tặng một đoàn giống đoàn hiện tại, để thành phố cũ không bị đứng tàu.
2. **Ba hạng đầu máy:**

   | Hạng | Giá (gợi ý) | Tốc độ | Toa tối đa |
   |---|---|---|---|
   | Diesel | 2.000 | chậm | 4 |
   | Điện | 4.500 | vừa | 6 |
   | Cao tốc (chỉ chở khách) | 9.000 | nhanh | 6 |

   Mỗi đầu máy có phí bảo trì theo lượt. Giá và phí chốt sau khi đo bằng `EconomyReportTests`.
3. **Số toa:**
   - chọn 2, 4 hoặc 6 toa;
   - sức chở theo số toa: khách 40 người mỗi toa; hàng 3 container mỗi toa, giữ `RailFreightCapacity` cho đoàn 4 toa;
   - **đoàn dài hơn sân ga thì không cho chọn**. Ga 3×2 chứa đoàn tối đa 6 toa; ga cũ cạnh ngoài tối đa 4 toa.
4. **Hiển thị:**
   - toa hàng hiện số container theo lượng hàng đang chở thật;
   - toa trống thì để sàn trống.
5. **Test bắt buộc:**
   - tuyến không có tàu thì không chở;
   - mua tàu thì trừ tiền;
   - sức chở đúng theo số toa;
   - chặn đoàn quá dài so với sân ga;
   - save cũ có đúng một đoàn mặc định mỗi tuyến;
   - golden không đổi.

## Ràng buộc chung
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Golden `UtilityPerfTests` không đổi: thành phố không có đường sắt phải chạy y hệt.
- Tăng `CurrentSchemaVersion` và lưu thưa. Save cũ phải tải được, và phải có test cho việc đó.
- Không cấp phát bộ nhớ trong mỗi khung hình. Container và toa dùng pool, không `Instantiate` mỗi lần giao hàng.
- Máy yếu nhất là iPhone 11: Thấp và Trung bình đạt ít nhất 30 FPS.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Mô tả PR ghi rõ những gì chưa kiểm tra.

## Không làm
- Không làm tàu điện ngầm, cầu cạn hay đường sắt trên cao.
- Không làm lịch chạy tàu theo giờ.
- Không sửa bãi container của cảng biển (#82), chỉ dùng lại phần hình.
