# Codex: chợ và cửa hàng cần một phần hàng nhập (`codex/import-share`)

## Vấn đề (Anh NiK báo)
Xây đủ cảng, ga tàu và chợ, nhưng tàu thủy cập cảng mà **không dỡ hàng**, còn tàu hàng đường sắt **chạy rỗng**.

## Nguyên nhân (`CitySimulation.Cargo.cs`, `CitySimulation.RailTraffic.cs`)
- `AdvanceCargo` chạy lượt **nhà máy trước** (`_imports = false`): xe tải chở hàng từ công nghiệp trong map lấp hết cửa hàng.
- Lượt **hàng nhập từ cảng** (`_imports = true`) chỉ lấp các cửa hàng còn thiếu (`_shopsLeft`). Khi công nghiệp đủ hàng thì cảng không có lô nhập nào.
- Tàu hàng chỉ được chọn khi `_freightOffers.Min.Cost < _frontier[0].Cost`, tức là phải rẻ hơn xe tải chạy thẳng. Trong thành phố nhỏ, xe tải luôn thắng, nên tàu chạy rỗng.

## Luật mới (Anh NiK đã chọn)
Giống Cities: Skylines, **mỗi cửa hàng cần một phần hàng nhập**.
- Mỗi cửa hàng (thương mại, mức > 0) chia nhu cầu thành 2 phần:
  - **hàng địa phương:** khoảng 70%, lấy từ công nghiệp trong map như hiện nay;
  - **hàng nhập:** khoảng 30%, lấy từ cảng hàng (`CargoPort`/`Harbor`, có bãi thì lấy từ kho nhập) hoặc từ **tàu hàng** chở hàng cảng hay hàng công nghiệp xa.

  Tỉ lệ đặt thành hằng số `ImportSharepercent`, chốt sau khi đo.
- **Phần hàng nhập không được lấp bằng xe tải công nghiệp gần.** Nếu thành phố không có cảng hay ga hàng nào nối được, phần này **được miễn**, để thành phố chưa có cảng không bị phạt. Nhờ vậy golden của thành phố không có cảng giữ nguyên.
- **Tàu hàng:** khi phần hàng nhập của một cửa hàng gần ga đến chưa được lấp, cho tàu nhận lô đó ngay cả khi xe tải đi thẳng rẻ hơn, miễn là tổng chi phí ≤ `MaxCommuteCost`.
- **Cảng có bãi:** lô hàng nhập trừ dần kho nhập (`PortYardInventory`). Từ đó tàu thủy có container để dỡ, và hoạt ảnh cần trục (`PortCargoTransfer`) chạy theo.

## Ràng buộc
- **Golden `UtilityPerfTests`:**
  - thành phố không có cảng hay ga hàng phải chạy **y hệt**;
  - nếu thành phố mẫu hoặc golden có cảng mà số liệu đổi, ghi lý do và số mới trong PR.
- Đo bằng `EconomyReportTests` (Metropolis): thuế thương mại, tỉ lệ cửa hàng thiếu hàng, số chuyến cảng và tàu. Ghi số trước và sau vào PR.
- Không đổi save, trừ khi cần lưu thêm trạng thái. Nếu có, tăng schema, lưu thưa, và coi mảng null hay rỗng như nhau (bài học từ `UnityJsonSaveTests`).
- Không cấp phát bộ nhớ trong mỗi khung hình. Lượt tính chạy trên luồng nền như hiện nay.

## Test bắt buộc
- Thành phố không có cảng hay ga: kết quả giống hệt trước khi sửa.
- Thành phố có công nghiệp sát chợ và có cảng nối đường: **cảng có lô nhập** (> 0) và kho nhập giảm.
- Có tuyến tàu hàng giữa hai ga, cửa hàng thiếu hàng nhập gần ga đến: **tàu có hàng** (`RailDeliveries` > 0), kể cả khi xe tải đi thẳng rẻ hơn.
- Cảng bị cắt đường: phần hàng nhập được miễn, cửa hàng không bị đánh dấu thiếu hàng chỉ vì lý do này.
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```

## Không làm
- Không thêm nguồn hàng ngoài map. Đó là bước 4 của lộ trình.
- Không sửa hình ảnh tàu, cảng hay cần trục.
