# Codex: tô khu V2: báo rõ lý do không mọc nhà, chỉnh cỡ cọ, xem trước và xác nhận

- **Nhánh:** `v2/zone-tool-fix` từ `v2/gridless` (`b41f02f`). Gộp vào `v2/gridless`.
- **Anh NiK báo, kèm ảnh:**
  - thành phố mới có một con đường;
  - chọn Nhà ở, mật độ "Tự động", kéo tô dọc đường (gợi ý "Kéo chọn vùng cạnh đường");
  - **không có công trình nào mọc**, **không có nút Xác nhận**, **không chỉnh được cỡ cọ**.

## Quyết định của Anh NiK
- **Giữ nguyên tốc độ mọc nhà** của V2: mỗi 40 tick mọc 1 công trình. **Không** làm mọc song song.
- Việc quan trọng là **báo rõ lý do** khi nhà chưa mọc.

## Hiện trạng trong code (Claude đọc)
- `CityEconomyV2.Grow()`: dòng đầu là
  `if (Money < ZoneCost || Utilities.UnpoweredZones != 0 || Utilities.UnwateredZones != 0) return;`
  - **Chỉ cần một công trình thiếu điện hoặc nước ở bất kỳ đâu là cả thành phố ngừng mọc.**
  - Mỗi lô còn phải qua `HasDevelopmentHeadroom`: mạng đường của lô phải đủ **điện, nước sạch và thoát nước thải**.
- HUD chỉ cảnh báo thiếu điện hoặc nước dựa trên **công trình đã có** (`UnpoweredZones`/`UnwateredZones`). Thành phố chưa có nhà thì **không có cảnh báo nào**.
- `XCityBootstrap.BuildingPicker.cs`: khi chọn Nhà ở thì `ZoneBrushDepth` luôn bằng `MaxZoneBrushDepth`, và hàng chọn độ sâu `_zoneDepthRow` bị ẩn.
- `XCityBootstrap.Gridless.cs`: `CommitZoneStrokeV2()` ghi luôn khi nhấc tay, **không có xem trước hay xác nhận**. Cách này trái với thiết kế đã chốt: mọi thao tác đặt tay đều phải bấm Xác nhận, trừ khi bật "Xây nhanh".

## Việc cần làm

### 1. Báo rõ lý do nhà chưa mọc (ưu tiên cao nhất)
- Mỗi lần `Grow()` chạy, **đếm các lô hàng đầu đã tô mà còn trống**, chia theo lý do:
  - **Thiếu điện** (mạng đường của lô không đủ điện);
  - **Thiếu nước sạch**;
  - **Thiếu thoát nước thải**;
  - **Chưa có nhu cầu** (nhu cầu R, C hoặc I ≤ 0);
  - **Không đủ tiền** (`Money < ZoneCost`);
  - **Đang chờ lượt mọc**: đủ mọi điều kiện, chỉ chờ tới lần `Grow()` sau. Ghi khoảng thời gian chờ, ví dụ "khoảng 1 phút ở tốc độ 1×".
  - Lưu các con số này để HUD và bảng thông tin đọc. Không cấp phát bộ nhớ mỗi lần đếm.
- **HUD:** cảnh báo điện, nước, thoát nước phải hiện khi **có lô đã tô đang chờ** vì lý do đó, kể cả khi thành phố chưa có nhà nào. Chạm vào cảnh báo thì mở lớp phủ tương ứng.
- **Bảng thông tin lô:** chạm vào lô đã tô mà còn trống thì hiện loại khu, mật độ, và **lý do** ("Cần điện", "Cần nước sạch", "Cần thoát nước thải", "Chưa có nhu cầu nhà ở", "Không đủ tiền", "Chờ mọc nhà").
- **Gợi ý cho thành phố đầu tiên:** sau lần tô khu đầu tiên, nếu thiếu điện hoặc nước thì nhắc xây nhà máy điện, trạm bơm và xử lý nước thải nối vào đường.
- **Sửa lỗi khóa toàn thành phố:** bỏ điều kiện `UnpoweredZones != 0 || UnwateredZones != 0` ở đầu `Grow()`. Việc này không làm nhà mọc nhanh hơn, chỉ để một nhà thiếu điện ở khu khác không chặn khu đang đủ điện. Lô nào thiếu thì đã có `HasDevelopmentHeadroom` chặn riêng.
  - Nếu việc này làm đổi số liệu thành phố mẫu hoặc hash benchmark, ghi số mới và lý do trong PR.

### 2. Chỉnh cỡ cọ
- Với **cả Nhà ở, Thương mại, Công nghiệp**: hiện hàng chọn **độ sâu cọ 1–4 hàng** (`CityBuildRules.MaxZoneBrushDepth`) cạnh hàng Mật độ.
- Nút **"Cả đoạn"** (`_zoneFillV2`, tô kín một bên đoạn đường) hiện cùng hàng.
- Lưu lựa chọn theo từng loại khu bằng `PlayerPrefs`.

### 3. Xem trước và xác nhận khi tô
- Khi kéo: chỉ **xem trước**. Ô sẽ được tô hiện màu loại khu, bán trong suốt (R xanh lá, C xanh dương, I vàng). Ô không hợp lệ hiện đỏ.
- Khi nhấc tay: hiện **Vùng thao tác** gồm **Hủy / Tô thêm / Xác nhận**, kèm số lô và chi phí nếu có.
  - **Xác nhận** mới gọi `CommitZoneStrokeV2()` và ghi vào hoàn tác.
  - **Hủy** thì không đổi gì.
- Bật **"Xây nhanh"** (Cài đặt → Trò chơi) thì ghi ngay khi nhấc tay như hiện nay.
- Nếu công cụ quận và cọ địa hình V2 cũng chưa có bước xác nhận, áp dụng cùng cơ chế.
- Kiểm tra `PaintZoneV2` trên điện thoại: kéo qua đầu và cuối đoạn đường, đường cong, hai bên đường đều tô đúng; mật độ "Tự động" ra đúng mật độ.

## Test bắt buộc
- Đường + tô 10 lô R, không có điện: không mọc nhà, và đếm được 10 lô chờ vì "Thiếu điện". HUD báo thiếu điện dù chưa có nhà.
- Thêm điện nhưng thiếu nước: lý do chuyển sang "Thiếu nước sạch".
- Hai khu ở hai mạng đường riêng, một khu thiếu điện: khu đủ điện vẫn mọc (không bị khóa toàn thành phố).
- Đổi độ sâu cọ 1 so với 4: số lô được tô khác nhau đúng.
- Kéo rồi Hủy thì không lô nào đổi. Kéo rồi Xác nhận thì đúng các lô đã xem trước và hoàn tác được. Bật "Xây nhanh" thì ghi ngay.

## Ràng buộc
- Hai lệnh sau phải đạt, CI x64 và ARM64 xanh:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- **Không đổi tốc độ mọc nhà.**
- Không đổi định dạng save V2.
- Chữ tiếng Việt đặt trong `UiText.cs`. Không hiện tên enum. Không cấp phát bộ nhớ trong mỗi khung hình.
- **Ảnh Unity** ở 2 cỡ màn hình:
  - cảnh báo thiếu điện khi mới tô khu;
  - bảng thông tin lô có lý do;
  - hàng chọn cỡ cọ;
  - vùng xem trước kèm nút Xác nhận.
