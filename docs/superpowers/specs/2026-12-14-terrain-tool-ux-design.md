# Công cụ địa hình trực quan hơn — thiết kế ngắn

Ngày: 2026-12-14 · Anh duyệt: 2026-12-14

## Ý định
Người chơi nắn địa hình chính xác, thấy trước kết quả, không phải đoán. Hiện tại 5 công cụ (Nâng, Hạ, San phẳng, Tạo dốc, Làm mượt) dùng cọ cố định, không có số liệu, hướng dẫn sai.

## Hiện trạng (main `c195b635`)
- Cọ cố định 12 m: `TerrainBrushRadius = 3` × 4 (`XCityBootstrap.Gridless.cs`).
- Nâng/Hạ: mỗi lượt `oldH ± w * strengthScale`, `strengthScale` luôn = 1 (`TerrainTerraformV2.cs`).
- Gợi ý `TerraformHint`/`LevelTerrainHint` nói "chỉnh ▲▼" nhưng không có nút ▲▼ nào.
- San phẳng: độ cao đích = `_startV2?.Y` hoặc độ cao điểm chạm, không chỉnh được.
- Bóng mờ (`TerrainGhostPreviewV2`) chỉ là lớp phủ màu xanh/cam phẳng, không giống đất thật.
- Giá `TerraformCostPerLevel` hiện trong thẻ nhưng không thấy chỗ trừ tiền.

## Mục tiêu
1. Thanh trượt **kích thước cọ** 6–40 m và **cường độ** (0,25–2×), hiện khi chọn công cụ địa hình; nhớ giá trị theo phiên.
2. **Nhãn nổi cạnh ngón tay** khi kéo: độ cao tuyệt đối (m) và chênh lệch so với hiện tại.
3. **San phẳng:** chạm giữ để hút độ cao làm mức đích; nút ▲▼ chỉnh ±0,5 m; nhãn hiện mức đích.
4. **Tạo dốc:** nhãn hiện % dốc và độ chênh giữa hai điểm.
5. Sửa các câu gợi ý cho khớp thao tác thật.
6. **Trừ tiền thật** theo khối đất thay đổi (đắp + đào), hiện chi phí ở ô Áp dụng trước khi bấm; không đủ tiền thì không cho áp dụng. Cân lại giá **rẻ** vì đầu game dùng nhiều: một lượt cọ 12 m nâng ~1 m tốn khoảng ≤ 0,5% tiền khởi đầu; thay `TerraformCostPerLevel` và câu `TerraformPrice` cho khớp. Hoàn tác thì hoàn tiền.
7. **Ảnh ảo thực tế:** dựng mảnh địa hình dự kiến bằng chính cách vẽ địa hình thật (cùng màu đất/cỏ, pháp tuyến, đổ bóng nhẹ), hơi trong suốt, nhấp nháy nhẹ (alpha dao động chậm, ~1 Hz). Người chơi phải hình dung được mặt đất sau khi sửa. Có thể giữ viền màu (xanh đắp / cam đào) mỏng làm phụ.

## Không làm
- Không đổi thuật toán nắn đất, lưới độ cao, undo/redo.
- Không thêm công cụ mới (vẽ sông, xói mòn…).

## Ràng buộc
- UI dựng bằng code, dùng theme `UI/XCityTheme` và các control sẵn có của thanh xây dựng.
- 0 cấp phát mỗi frame khi kéo (cập nhật nhãn không tạo string mới mỗi frame nếu giá trị không đổi).
- Chạm được bằng ngón tay trên điện thoại; giữ 120 Hz.
- Logic tính toán (dốc %, chi phí, độ cao đích) đặt ở `XCity.Simulation` để test xUnit.

## Cách tiếp cận
- **Chọn: mở rộng luồng hiện có** (kéo → bóng mờ → Áp dụng), thêm bảng điều khiển nhỏ và nhãn nổi. Ít rủi ro, giữ undo.
- Bỏ: chế độ "nắn trực tiếp" không cần Áp dụng — khó hoàn tác, tốn tiền ngoài ý muốn.
- Bỏ: màn hình chỉnh địa hình riêng — nặng, tách khỏi lối chơi.

## Giao việc
Codex tài khoản 4, model `gpt-6.2-sol`, effort high. Một PR duy nhất khi xong toàn bộ.

## Để cho người làm quyết
Vị trí chính xác của thanh trượt, kiểu chữ nhãn, bước của thanh trượt.
