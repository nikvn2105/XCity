# Bàn giao: giao diện UI Toolkit

Cập nhật 2026-12-05 05:20 UTC. Thiết kế: `docs/design-v2-ui-toolkit.md` (mục 8 chia PR, mục 6b thông số từng màn).

## Tổng quan

| PR | Nội dung | Tình trạng |
|---|---|---|
| 1 | Nền: tỉ lệ, font Be Vietnam Pro, theme, kính mờ, thành phần dùng chung | ✅ Đã gộp (#218) |
| 2 | Màn chơi: thanh trên, thanh xây dựng, câu nhắc, cảnh báo, cụm camera | ✅ Đã gộp (#219) |
| 3 | Công cụ: thanh duyệt đường, công cụ giao thông công cộng, đường ống | ❌ Chưa làm |
| 4 | Bảng thông tin và chọn công trình | ❌ Chưa làm |
| 5 | Menu chính, tạo thành phố, chỗ lưu, bản đồ vùng | 🟡 PR #222 mở, CI xanh, **đang xung đột với main** |
| 6 | Cài đặt, thống kê, ngân sách, chính sách, quận | 🟡 PR #221 mở, CI xanh, cần trộn main mới |
| 7 | Hướng dẫn, màn giới thiệu, thông báo, nhật ký lỗi; xoá `UiTheme`, `UiKit`, `NotoSans-Regular.ttf`, `XCityIcons.ttf` cũ | ❌ Chưa làm, làm cuối |

## Đã làm

### PR 1 (#218)
- `XCityUiRoot` dựng `UIDocument` và `PanelSettings` bằng code. Có hai lớp:
  - `Root`/`Safe`: vẽ dưới mọi canvas uGUI.
  - `Top`/`TopSafe`: vẽ trên mọi canvas uGUI.
- Bộ màu, chữ và bo góc viết bằng USS.
- Font Be Vietnam Pro và `XCitySymbols.ttf`.
- Các thành phần `XUi`: nút, nút biểu tượng, nhóm nút, đảo kính, bảng.

### PR 2 (#219)
- **Thanh trên** gồm 3 đảo:
  - tiền, dân số, 4 cột nhu cầu;
  - ngày, giờ, thời tiết, nút tốc độ;
  - hoàn tác, lớp phủ, cài đặt, nút "⋯".
- **Hàng nhãn cảnh báo:** điện, nước, nước thải, kẹt xe, và nhãn "Dừng theo dõi".
- **Thông báo (toast)** ở lớp `TopSafe`.
- **Thanh xây dựng:** 8 nút, Phá bỏ tách riêng.
- **Câu nhắc:** tự ẩn sau 4 giây.
- **Cụm camera:** thanh độ cao, vòng xoay, thanh thu phóng (giữ lại theo ý Anh NiK), nút "Chậm".
- **Bảng nhỏ:** bảng nhu cầu và menu "⋯".
- **Hướng dẫn chơi:** chuyển sang dùng viền sáng trên thanh xây dựng.
- **Ảnh chụp CI:** `hud`, `camera`, `buildbar`. Có kiểm tra bố cục: không ra ngoài vùng an toàn, không đè nhau.
- **Hai lỗi chụp ảnh đã sửa** (c9a2491):
  - Bản chụp camera thiếu `runInBackground` nên bị treo.
  - Bản chụp HUD đo cảnh báo sau khi chúng đã bị ẩn lại.

## Đang mở (trợ lý nền đang làm)
- **#222 (PR 5, nhánh `claude/ui-pr5-menus`):**
  - Đã chuyển menu chính, ô lưu, các hộp thoại tạo, đổi tên và xoá thành phố, phá sản, bản đồ vùng, màn mở đầu.
  - CI xanh trên 34526b6, nhưng **xung đột với main** sau khi #219 vào. Phải trộn main vào và sửa xung đột rồi mới gộp được.
- **#221 (PR 6, nhánh `claude/ui-pr6-panels`):**
  - Đã chuyển cài đặt (4 thẻ), ngân sách, chính sách, thống kê có biểu đồ, danh sách quận.
  - CI xanh trên 90d2456. Cần trộn main mới vào và chờ CI xanh lại.

**Hai lỗi nền tảng #221 tìm ra. Chưa có trên main cho tới khi #221 gộp:**
1. Trong bản chạy (Player), gốc `UIDocument` cao 0, nên lớp `Top` bị dẹp lại. Đã sửa trong #221 (`root.style.flexGrow = 1` ở `XCityUiRoot.Layer`).
2. Ở Unity 2022.3, canvas uGUI dạng overlay **luôn vẽ đè** lên UI Toolkit, kể cả lớp `Top`.
   - #221 dùng cách tạm: tắt canvas uGUI khi bảng toàn màn hình mở.
   - **Hệ quả cho PR 2:** thông báo ở `TopSafe` có thể bị bảng uGUI cũ còn sót đè lên. Lỗi này hết khi mọi màn đã chuyển sang UI Toolkit (PR 3, 4, 7).

## Chưa làm

### PR 3: công cụ
Ba phần cần chuyển từ uGUI:
- thanh duyệt đường (Xác nhận / Huỷ);
- công cụ giao thông công cộng: chọn điểm dừng, ô báo giá tuyến (`XCityBootstrap.TransitToolsV2.cs`, `CreateUiActionArea`);
- công cụ đường ống.

Đi kèm:
- Bỏ cách tạm "thanh xây dựng ẩn khi thanh duyệt uGUI mở" trong `SyncHud()`.
- Thêm màn chụp vào `.github/ui-evidence-screens.txt`.

### PR 4: bảng thông tin và chọn công trình
- **Bảng thông tin** bên phải, rộng 252:
  - ảnh 44, tên, loại và cấp;
  - thanh sức chứa, nhãn trạng thái;
  - đội xe "Xe: x/y sẵn sàng" và lý do khi kẹt;
  - nút chính (Nâng cấp, Xây cánh…) và nút Phá bỏ.
- **Bộ chọn công trình:** thẻ công trình của thanh xây dựng.
- Bỏ cách tạm "cụm camera ẩn khi bảng thông tin uGUI mở".
- Sau PR này mới xoá được code yard cũ (`TapYardV2`). Xem bản bàn giao nâng cấp công trình.

### PR 7: dọn cuối
- Chuyển hướng dẫn, màn giới thiệu, thông báo còn lại, trình xem nhật ký lỗi.
- Xoá `UiTheme`, `UiKit`, font cũ, `_hudRaycaster`.
- Bỏ cách tạm tắt canvas uGUI của #221.

## Thứ tự đề xuất
1. Trộn main vào #221 và gộp.
2. Trộn main vào #222, sửa xung đột (chủ yếu ở `XCityBootstrap*.cs` và `UiText.cs`), gộp.
3. PR 3, rồi PR 4, rồi PR 7.

## Mỗi PR phải đạt
- Các lệnh:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck -p:CapturePreview=true
  ```
  ```bash
  python3 .github/scripts/verify-unity-meta.py
  ```
- Bước biên dịch Unity trên CI.
- Ảnh chụp CI ở cỡ điện thoại 2000×923 và iPad 1120×840 (workflow `ui-evidence.yml`).
- Nếu bước chụp ảnh lỗi: tải artifact `ui-evidence` và đọc `*/player.log`, ngay sau dòng `XCITY_PREVIEW_START`. Mọi coroutine chụp ảnh phải đặt `Application.runInBackground = true`.
- Gộp khi CI xanh, kiểu merge commit. Main có luật bắt PR phải theo kịp main, nên sau mỗi lần gộp phải trộn main vào các PR còn lại.

## Chưa kiểm tra
- Chưa thử trên iPhone 12 hay iPad thật: độ mượt khi bật kính mờ, độ dễ bấm.
- Nội dung #221 và #222 mới đọc qua mô tả PR, chưa xem từng dòng code.
