# Prompt cho Codex: loại đường **Phố đi bộ** (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/pedestrian-street` từ `main` mới nhất.

---

Repo `nikvn2105/XCity` là game xây thành phố trên Unity 2022.3, viết hoàn toàn bằng code. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Quyết định của Anh NiK
- Phố đi bộ là **một loại đường mới**, không phải chính sách quận.
- Đường chiếm **2 ô bề ngang giống đại lộ**:
  - **nửa ngoài** của mỗi ô là phố đi bộ rộng;
  - **hai nửa ở giữa** ghép lại thành đường xe **2 làn**, mỗi chiều 1 làn.
- **Mọi loại xe đều đi được**: xe con, xe buýt, xe tải.

## Đã có, nên dùng lại
- **Đại lộ 2 ô** (`RoadType.Avenue`):
  - xây cả hai hàng ô cùng lúc trong `CitySimulation.Avenues.cs`;
  - tìm ô đôi bằng `AvenueTwin`, `AvenueSeam`, `RoadGraph.GetAvenueMedian`;
  - vẽ ô rộng bằng `AddWideAvenueTile` trong `CityChunkRenderer.cs`, có xử lý dốc và chỗ nối bằng–dốc.
- **Luật làn** ở bước 1, đi theo chiều từng nửa (`AvenueForward`, `IsAvenueCrossing`, điểm mở dải phân cách).
  - Phố đi bộ **không có dải phân cách**. Xe được quay đầu và rẽ tự do như đường thường.
  - Chiều đi vẫn theo luật đi bên phải: mỗi ô là một chiều.

## Việc cần làm
1. **Mô phỏng.**
   - Thêm `RoadType.Pedestrian` vào **cuối** enum `RoadType`, để save cũ giữ nguyên các số đang có.
   - Cập nhật mọi chỗ đang giả định `Boulevard` là loại cuối cùng, ví dụ `segment.type > RoadType.Boulevard` khi tải đường cong, và `type <= RoadType.Boulevard` trong `RoadCatalog`.
   - Giá xây 220, phí bảo trì 3 mỗi ô.
   - **Sức chứa xe bằng đường thường (`Street`)**, vì chỉ có 2 làn.
   - Ô **nhà ở và thương mại** kề phố đi bộ được **+5 hài lòng** và **+8 giá đất**. Hằng số đặt trong `RoadCatalog`, cạnh `BoulevardLandBonus`.
   - Xây theo cặp 2 ô như đại lộ: dùng lại `TryBuildRoad` của đại lộ, chỉ đổi loại đường. Dốc vẫn xây được.
   - Một chuỗi phố đi bộ chỉ có thể đổi qua lại với chuỗi đại lộ khi **cả cặp ô** cùng đổi.
   - Đường cong của phố đi bộ giữ một bề rộng, như đại lộ cong đang làm.
2. **Hình ảnh** (`CityChunkRenderer`):
   - Mỗi ô: nửa ngoài lát gạch màu ấm, khác màu vỉa hè thường. Có cây xanh xen kẽ, ghế đá và đèn đường, dùng lại phần scenery đang có. Nửa trong là mặt đường nhựa.
   - Giữa hai ô có **vạch vàng đứt**, vì không có dải phân cách.
   - Vẽ được trên dốc và ở chỗ nối giữa đoạn bằng và đoạn dốc, giống cách đại lộ đang làm.
3. **Người đi bộ** (`CitizenSystem`): trên phố đi bộ, người đi bộ đi ở nửa ngoài. Mật độ người **gấp khoảng 2 lần** đường thường.
4. **Giao diện**:
   - Thêm "Phố đi bộ" vào nhóm Đường, có icon và giá.
   - Công cụ **Sửa đường** (bước 4) áp dụng được cho phố đi bộ.
   - Đèn giao thông và trạm xe buýt hoạt động bình thường.
5. **Save**:
   - Tăng `CurrentSchemaVersion` lên 1.
   - Save cũ không có loại đường này, tải bình thường.
   - Save có phố đi bộ mà mở ở bản cũ: không cần hỗ trợ.

## Ràng buộc
- Thành phố không có phố đi bộ phải cho kết quả mô phỏng **y hệt** trước. Golden test `UtilityPerfTests` không đổi.
- Không cấp phát bộ nhớ trong mỗi khung hình.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Test cần có:
  - xây cả cặp ô với giá đúng, hoàn tác được;
  - xây được trên dốc;
  - sức chứa bằng đường thường;
  - hài lòng và giá đất của ô kề phố đi bộ tăng;
  - xe được quay đầu (không có dải phân cách);
  - xe buýt và xe tải đi qua được;
  - lưu rồi tải lại, tải được save cũ;
  - thành phố không có phố đi bộ cho kết quả không đổi.
- Ghi luật và con số vào `docs/road-tools.md`, mục **Phố đi bộ**.

## Không làm
Chính sách quận (6b) do Claude làm riêng. Đừng sửa `CitySimulation.Districts.cs` ngoài những chỗ thật cần thiết.
