# Prompt: vịnh dừng xe buýt (tiếp PR #47)

Dán cho QQBlack113 (hoặc Codex). Làm tiếp trên nhánh `codex/bus-curbside-passing` (PR #47), hoặc mở nhánh mới từ `main` sau khi PR #47 đã gộp.

---

## Vấn đề
Trên đường thường mỗi chiều 1 làn, xe buýt tấp sát lề để đón khách nhưng vẫn **chắn làn**, nên xe phía sau bị kẹt. Ảnh của Anh NiK cho thấy xe buýt đứng choán gần hết làn xe cạnh nhà chờ.

## Quyết định của Anh NiK: tự động, và tắt được
- Trạm xe buýt đặt cạnh **đường thường** (Street, OneWay, Boulevard) thì ô đường đón khách của trạm **tự có vịnh dừng**: vỉa hè phía trạm thụt vào để xe buýt đỗ hẳn ra ngoài làn. Ô đón khách lấy theo `TryGetBusBoarding` (bước 2).
- **Đại lộ không cần vịnh**, vì xe buýt đã đỗ ở làn ngoài và xe khác vượt qua bằng làn trong.
- Công cụ **Sửa đường** có thêm nút **Vịnh dừng xe buýt: Bật/Tắt** ở ô đón khách. Người chơi tắt được khi muốn giữ vỉa hè rộng.

## Việc cần làm
1. **Dữ liệu**
   - Vịnh dừng **suy ra** từ trạm, không lưu riêng: ô đường là ô đón khách của một trạm, loại đường không phải đại lộ, và không bị tắt.
   - Chỉ lưu cờ **"tắt vịnh"** vào dữ liệu Sửa đường (bước 4, `RoadEditRules`), thưa như các cờ khác. Nếu phải đổi save thì tăng schema lên 1. Save cũ vẫn tải được: mặc định có vịnh.
   - Phá trạm thì vịnh mất. Phá ô đường thì cờ "tắt vịnh" mất theo.
2. **Mô phỏng và xe**
   - Xe buýt dừng **trong vịnh** thì **không chiếm làn**. Xe phía sau đi thẳng qua, không chờ.
   - Không có vịnh (đã tắt, hoặc chỗ không đặt được vịnh) thì giữ cách làm hiện tại của PR #47: tấp sát lề, xe sau chờ.
   - Luồng xe 5a: ô đường có vịnh không bị tính phạt hay giảm sức chứa do xe buýt dừng, nếu hiện đang có khoản phạt đó.
3. **Hình ảnh** (`CityChunkRenderer.AddStreet` và các phần liên quan)
   - Ở phía trạm của ô đường: vỉa hè thụt vào khoảng **60% bề rộng vỉa hè**, dọc khoảng **70% chiều dài ô**, hai đầu vát chéo.
   - Mép thụt có bó vỉa (curb) như mép đường thường. Mặt vịnh là nhựa đường, có vạch trắng hoặc vàng ghi "BUS", hoặc khung ô dừng.
   - Vẽ đúng trên dốc giống các phần đường khác. Nếu dốc khó làm thì tạm **không tạo vịnh trên ô dốc** và ghi rõ điều này trong PR.
4. **Người đi bộ**: vỉa hè đoạn có vịnh hẹp hơn, nên người đi bộ đi sát phía nhà, không bước xuống vịnh.

## Ràng buộc
- Thành phố không có trạm xe buýt thì kết quả mô phỏng giữ nguyên. Golden test `UtilityPerfTests` không được đổi.
- Không cấp phát bộ nhớ mỗi khung hình. Chỉ dựng lại chunk có trạm vừa đặt hoặc vừa phá.
- Test cần có:
  - đặt trạm cạnh đường thường thì có vịnh;
  - đặt trạm cạnh đại lộ thì không có vịnh;
  - tắt vịnh bằng Sửa đường thì xe sau phải chờ, bật lại thì xe sau đi qua được;
  - phá trạm thì vịnh mất;
  - lưu rồi tải lại giữ đúng trạng thái.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`. Ghi luật mới vào `docs/road-tools.md`.
