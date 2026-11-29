# Prompt: chuyển mức chi tiết mượt (crossfade LOD) cho XCity

Dán toàn bộ phần dưới vào **Antigravity**, vì cần Unity để chỉnh bằng mắt, hoặc vào Codex nếu Antigravity bận. Tạo nhánh `<agent>/lod-crossfade` từ `main` mới nhất.

---

Repo `nikvn2105/XCity`, Unity 2022.3, toàn bộ viết bằng code. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Vấn đề
Khi kéo camera ra xa, chi tiết (cây, đèn đường, xe đỗ, nhà đầy đủ) **biến mất đột ngột**. Anh NiK muốn chi tiết mờ dần hoặc tan dần cho mượt.

Cơ chế hiện tại:
- `ChunkRenderScheduler` chọn mức chi tiết cho từng chunk theo khoảng cách:
  - `Full`: dưới 54–64 đơn vị;
  - `Overview`: dưới 210–240 đơn vị;
  - `Far`: xa hơn nữa;
  - `Hidden`: ngoài tầm nhìn.
- Hàm `SetDetail` của `CityChunkRenderer` và `BuildingChunkRenderer` **hủy layer ngay lập tức** qua `ReleaseLayer` và `ReleaseChunk`, gồm:
  - layer cảnh vật (scenery) và layer phát sáng khi rời `Full`;
  - mặt đất và nhà khi xuống `Far`;
  - rồi dựng layer mới ngay. Vì vậy hình ảnh đổi trong một khung hình.

## Việc cần làm: tan dần bằng dither
1. **Shader**: thêm biến `_XCityFade` (0..1, mặc định 1) vào `XCityVertexColor.shader` và `XCityGlow.shader`.
   - Trong `XCityVertexColor`, khi `_XCityFade < 1` thì `clip()` theo mẫu dither 4×4 Bayer trên tọa độ màn hình. Pixel nào có ngưỡng lớn hơn `_XCityFade` thì bị bỏ. Cách này không cần chuyển sang shader trong suốt, nên không có lỗi sắp xếp và đổ bóng vẫn đúng.
   - Pass đổ bóng (`addshadow`) cũng phải dùng cùng phép clip đó.
   - `XCityGlow` thì chỉ nhân độ sáng với `_XCityFade`.
   - Khi `_XCityFade = 1`, kết quả phải **y hệt** hiện tại: bọc phần dither trong điều kiện để không tốn thêm chi phí.
2. **Renderer**: khi một chunk đổi mức chi tiết:
   - Layer cũ **chưa bị hủy ngay**. Nó được đưa vào danh sách "đang tan", và `_XCityFade` giảm từ 1 về 0 trong khoảng **0,35 giây**, đặt qua `MaterialPropertyBlock` của renderer, không tạo material mới.
   - Layer mới mọc dần từ 0 lên 1 cũng trong 0,35 giây.
   - Hết thời gian thì hủy layer cũ như `ReleaseLayer` đang làm.
   - Áp dụng cho: scenery, glow, mặt đất ở mức Overview và Far, nhà (`BuildingChunkRenderer`), và nếu được thì cả cây trong `TreeMeshFactory`.
   - Nếu chunk đổi mức lần nữa trong lúc đang tan, xử lý đúng: không rò mesh, không nhấp nháy.
3. **Hysteresis**: giữ khoảng cách vào và ra như hiện tại, để camera đứng ở ranh giới không làm chunk tan rồi hiện liên tục.
4. Ở mức đồ họa **Thấp**, có thể rút thời gian tan còn 0,2 giây. **Không được tắt** hiệu ứng tan ở mức Thấp, vì Anh NiK muốn mượt ở mọi mức.

## Ràng buộc
- Không cấp phát bộ nhớ trong mỗi khung hình: dùng danh sách tái sử dụng và `MaterialPropertyBlock` dùng chung.
- Không đổi phần mô phỏng. Golden test không đổi.
- Đo FPS và số batch lúc phóng to và thu nhỏ liên tục, trước và sau khi sửa, ở mức đồ họa Thấp và Cao. Trong 0,35 giây tan, số batch có thể tăng tạm thời, nhưng không được gây giật.
- Thử với cả chế độ xem thông tin (`_XCityInfoView`) và ban đêm.

## Báo cáo
Ghi vào PR:
- cách làm;
- FPS và số batch trước và sau;
- một đoạn quay ngắn hoặc ảnh chụp liên tiếp lúc thu nhỏ;
- những gì chưa kiểm tra.

Không đẩy lên `main`.
