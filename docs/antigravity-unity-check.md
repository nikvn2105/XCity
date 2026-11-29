# Prompt cho Antigravity: kiểm tra XCity trong Unity

Dán toàn bộ phần dưới vào Antigravity, trên máy có Unity 2022.3.47f1.

---

Mở project Unity `XCity` (repo `nikvn2105/XCity`, nhánh `main`, chạy `git pull` trước). Nhiệm vụ: **kiểm tra, không viết tính năng mới**. Chỉ sửa lỗi biên dịch, và mỗi sửa đổi phải thật nhỏ.

## 1. Shader (quan trọng nhất)
Ba shader mới do Gemini viết, Claude đã đọc lại nhưng chưa biên dịch thử:
- `Assets/Resources/XCityWater.shader`
- `Assets/Resources/XCitySky.shader`
- `Assets/Resources/XCityVertexColor.shader`

Mở Console, xem có lỗi hoặc cảnh báo shader không. Nếu có lỗi:
- sửa ít nhất có thể;
- ghi lại nguyên văn lỗi;
- không đổi thiết kế, không xóa hiệu ứng.

## 2. Chạy game và chụp ảnh
Bấm Play, vào menu chính, chọn **Thành phố mẫu**. Chụp ảnh ở mức đồ họa **Thấp** và **Cao**:
1. Toàn cảnh thành phố ban ngày, ban đêm và lúc hoàng hôn. Xem mây, sao, cửa sổ sáng, cỏ loang lổ và sườn dốc.
2. Sông: dòng chảy, ghềnh có bọt, hồ phẳng lặng. Xem có chỗ nào màu hồng, đen hoặc nhấp nháy không.
3. Đại lộ trên đoạn dốc và chỗ nối giữa đoạn bằng với đoạn dốc. Người đi bộ phải đi trên vỉa hè ngoài, không đi giữa dải phân cách.
4. Xe buýt: đặt hai trạm hai bên đại lộ, vẽ một tuyến. Xem mũi tên vàng và xe đón khách đúng lề.
5. Nếu nhánh đèn giao thông đã được gộp: đặt đèn ở một ngã tư. Xem xe dừng ở vạch và đèn đổi màu, ban đêm đèn có phát sáng.

## 3. Hiệu năng
- Bật Stats, ghi lại FPS và số batch ở mức Thấp và Cao, với thành phố mẫu nhìn toàn cảnh.
- Nếu có thời gian, mở Profiler và ghi 3 hàm tốn CPU nhất.

## 4. Báo cáo
Tạo file `docs/unity-check-YYYY-MM-DD.md` với các nội dung:
- lỗi đã gặp, nguyên văn, và cách đã sửa;
- danh sách ảnh chụp kèm nhận xét ngắn, nêu rõ chỗ nào xấu hoặc sai;
- FPS và số batch.

Lưu ảnh vào `docs/unity-check/`. Đẩy lên nhánh `antigravity/unity-check` và mở PR. **Không đẩy thẳng lên `main`.**
