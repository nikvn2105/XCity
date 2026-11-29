# Prompt cho Codex: Bước 3, đèn giao thông (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/traffic-lights` từ `main` mới nhất.

---

Repo `nikvn2105/XCity` là game xây thành phố viết trên Unity 2022.3, toàn bộ bằng code. Phần mô phỏng là C# thuần trong `Assets/Scripts/CitySimulation*.cs`, test bằng xUnit trong `Tests/XCity.Simulation.Tests`. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Đã có trên main
- **Bước 1 (PR #28):** đại lộ chạy đúng hai chiều. Các hàm có sẵn trong `RoadGraph`: `GetAvenueMedian`, `AvenueForward`, `IsAvenueCrossing`. Xe chỉ cắt dải phân cách ở điểm mở hợp lệ.
- **Bước 2 (PR #30):** xe buýt đón khách đúng lề và đúng chiều qua `TryGetBusBoarding`.
- Luật làn đường và cách dùng được ghi trong `docs/road-tools.md`.

## Việc cần làm: đèn giao thông

### Đặt đèn
- Trong nhóm **Đường** trên thanh xây dựng, thêm công cụ **Đèn giao thông** (`BuildTool` và `XCityBootstrap*`).
- Chạm vào một ô đường có từ 3 nhánh trở lên để bật hoặc tắt đèn. Ô không hợp lệ thì báo lý do.
- Giá lắp đèn là 120. Tháo đèn không hoàn tiền. Phá ô đường thì đèn mất theo.
- **Ngã tư trên đại lộ** gồm 2 đến 4 ô (dùng `IsAvenueCrossing` và `GetAvenueMedian`). Đặt đèn ở một ô thì **cả cụm** cùng có đèn và dùng chung một pha.

### Pha đèn
- Có hai pha: Bắc–Nam, rồi Đông–Tây. Mỗi pha khoảng 6 giây game. Giữa hai pha có 1 giây đèn vàng và đỏ chung.
- Mỗi cụm đèn lệch pha theo vị trí ô, để các đèn không đổi cùng một lúc.
- Pha đèn suy ra từ thời gian game và vị trí. Không lưu pha vào save.

### Xe trên màn hình
- Xe (`VehicleSystem`, `VehicleLaneRules`) dừng trước vạch dừng khi đèn đỏ hoặc vàng, và đi khi đèn xanh.
- Xe rẽ phải được đi khi đèn đỏ nếu ô phía trước trống.
- Xe không dừng giữa ngã tư. Xe đã vào ngã tư thì đi hết qua ngã tư.
- Không cấp phát bộ nhớ trong mỗi khung hình.

### Mô phỏng luồng xe (5a, `CitySimulation.Traffic.cs`)
- Ô có đèn tăng sức chứa khoảng 25%, vì xe đi lần lượt, không chen nhau. Chi phí đi qua ô tăng khoảng 15% vì phải chờ đèn.
- Nếu hiện có phạt kẹt ở góc ngã tư, ô có đèn bỏ khoản phạt đó.
- Đo lại bằng `EconomyReportTests` (kịch bản Metropolis), có đèn và không có đèn ở các ngã tư đông nhất. Chỉnh con số cho hợp lý rồi ghi bảng so sánh vào `docs/phase5-traffic.md`.

### Người đi bộ
- Ở ngã tư có đèn, người đi bộ (`CitizenSystem`) chỉ sang đường khi hướng của họ đang đèn đỏ cho xe. Lúc khác họ đứng chờ ở góc.

### Hình ảnh
- Mỗi góc ngã tư có một cột đèn với ba bóng đỏ, vàng, xanh, đổi màu theo pha.
- Ban đêm bóng đang sáng phát quầng nhẹ, dùng `XCityGlow` giống đèn đường.
- Chỉ cập nhật màu khi đổi pha. Không dựng lại mesh mỗi khung hình.

### Lưu game và hoàn tác
- Tăng `CurrentSchemaVersion` từ 20 lên 21.
- Lưu thưa: chỉ lưu danh sách chỉ số các ô có đèn.
- Save 20 trở xuống vẫn tải được, và coi như không có đèn.
- Đặt và tháo đèn đều hoàn tác được (undo).

### Ràng buộc
- Thành phố không có đèn phải cho kết quả mô phỏng **giữ nguyên**. Các golden test trong `UtilityPerfTests` không được đổi.
- Chữ giao diện tiếng Việt, đặt trong `UiText.cs`.
- Test cần có:
  - ô ít hơn 3 nhánh thì không đặt được đèn;
  - đặt một ô trong cụm ngã tư đại lộ thì cả cụm có đèn;
  - phá ô đường thì đèn mất;
  - lưu rồi tải lại giữ đúng đèn, và save 20 tải được;
  - hoàn tác đặt và tháo đèn;
  - sức chứa và chi phí đi qua ô có đèn khác ô không có đèn;
  - thành phố không có đèn ra kết quả y hệt trước.
- Thêm mục **Đèn giao thông** vào `docs/road-tools.md`.

### Không làm trong bước này
Vạch giữa đường liền hoặc đứt, vạch qua đường, biển cấm rẽ và chỉnh tỷ lệ thời gian đèn thuộc **bước 4**.
