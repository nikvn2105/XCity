# Prompt cho Codex: bờ sông mềm (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/smooth-riverbanks` từ `main` mới nhất.

---

Repo `nikvn2105/XCity`, Unity 2022.3, viết hoàn toàn bằng code. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Vấn đề
Theo báo cáo kiểm tra trong Unity (`docs/unity-check-2026-11-29.md`, mục 2.2):
- Vách bờ sông và bờ hồ gấp khúc theo lưới ô vuông, nhìn cứng.
- Ở các góc vát tam giác dưới mặt nước lộ ra những mặt phẳng tam giác.
- Ở mức đồ họa Thấp, hồ có bờ cắt thẳng thành bậc thang.

Hình học hiện nằm ở:
- `Assets/Scripts/FreshWaterGeometry.cs`: `FreshWaterOutline`, `Patch`, `FreshWaterPatch`, `FreshWaterProfile`;
- `Assets/Scripts/CityChunkRenderer.FreshWater.cs`: `AddFreshWaterBanks`, `FreshWaterMesh.AddSurface`.

## Việc cần làm
1. **Đường bờ cong mềm**: mép nước và mép bờ đi theo đường cong trơn chứ không bám lưới.
   - Gợi ý cách làm: chia mỗi ô thành lưới 4×4 hoặc dùng marching squares trên giá trị "độ ướt" của các góc ô, rồi làm mượt đường biên bằng một lần lọc Chaikin, hoặc nội suy góc bo tròn bán kính khoảng 0,35 ô.
   - Hai ô kề nhau phải **khớp tuyệt đối ở cạnh chung**: không hở, không chồng lên nhau.
2. **Vách bờ**: mặt dốc từ mép cỏ xuống mặt nước liên tục, không lộ mặt tam giác phẳng gắt.
   - Dải đất ẩm ngay mép nước giữ màu `wetEarth` hiện có.
   - Sườn bờ vẫn để shader `XCityVertexColor` vẽ vân đất như hiện nay. Chỉ cần normal đúng.
3. **Mặt nước khớp với bờ mới**:
   - Giữ dữ liệu đỉnh mà shader nước đang đọc: kênh R là độ gần bờ, G là ghềnh, B và A là hướng dòng chảy.
   - Giữ việc mặt nước liền mạch dọc dòng chảy (`StreamLevel`, `Downstream`).
4. **Lớp phủ nước bẩn** (`CityOverlaySystem`, đang dùng `FreshWaterMesh.AddSurface` với màu riêng) phải khớp đúng mặt nước mới.
5. Mức đồ họa **Thấp** có thể dùng ít đỉnh hơn, nhưng bờ vẫn không được thành bậc thang.

## Ràng buộc
- **Chỉ sửa phần hình ảnh.** Không đổi phần mô phỏng: ô nào là nước, ô nào xây được vẫn như cũ.
- Số tam giác của chunk có nước tăng không quá khoảng 2 lần. Đo trước và sau rồi ghi vào PR.
- Không cấp phát bộ nhớ trong mỗi khung hình. Mesh chỉ dựng lại khi chunk đó thay đổi.
- Thêm test thuần C# trong `FreshWaterGeometryTests` cho các điều sau:
  - hai ô kề nhau có đỉnh trùng nhau ở cạnh chung;
  - đường bờ không tự cắt nhau;
  - kênh dữ liệu dòng chảy vẫn đúng.
- Nếu có Unity thì chụp ảnh trước và sau ở cùng vị trí như báo cáo: sông `(189, 315)`, ghềnh `(162, 360)`, hồ `(349, 170)`.

## Báo cáo
Ghi vào mô tả PR:
- cách làm mượt đã chọn;
- số tam giác trước và sau;
- những gì chưa kiểm tra.
