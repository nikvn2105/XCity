# Codex: chọn mô hình nhà, chỉ xây cạnh đường, vùng xây được sáng lên (PR 3 của 3)

Nhánh: `codex/building-picker`. Thứ tự đã chốt: PR 1 (`codex/building-variety`) → **PR 3** → PR 2 (`codex/zone-lots`). Chỉ bắt đầu khi PR 1 đã lên main, vì PR này dùng `BuildingStyleCatalog` của PR 1.

## Hiện trạng
- `XCityBootstrap.BuildBar.cs` `SetupBuildBar`:
  - nhóm **Nhà ở** có 3 lựa chọn: RowHouse, Villa, Apartment;
  - nhóm Thương mại có 6 lựa chọn, nhóm Công nghiệp có 3.
- Mỗi lựa chọn là một `ModelOption(BuildTool, BuildingModel)`.
- Kiểu nhìn cụ thể đang chọn tự động theo hash (PR 1).
- Ô xây được ở bất kỳ đâu. Ô không có đường chỉ báo `ZoneStatus.NeedsRoad` trong `GetZoneStatus`.
- Lối vào chỉ tính ô **sát đường**, qua `BuildingAccessRoad`.

## Việc cần làm
1. **Luồng chọn 3 bước:** Nhóm (Nhà ở / Thương mại / Công nghiệp) → Loại (RowHouse, Villa...) → **Mô hình**.
   - Bước 3 là một hàng ô nhỏ có tên kiểu, lấy từ `BuildingStyleCatalog` của PR 1.
   - Ô đầu tiên là **"Tự động"**: kiểu chọn theo hash như hiện nay, và là mặc định.
   - Giữ cách bấm và giao diện của thanh xây dựng hiện có. Bảng mô hình dùng lại kiểu nút `DistrictButton` / `BuildLabel` như bảng san nền.
2. **Xây đồng loạt:** kéo tay theo cách đang có của công cụ nhà. Mọi ô xây trong lần kéo đó dùng **cùng một mô hình** đã chọn. Đặt sai thì hoàn tác theo cơ chế hiện có.
3. **Chỉ xây cạnh đường:**
   - nhóm Nhà ở, Thương mại, Công nghiệp chỉ xây được ở ô có lối vào đường (`BuildingAccessRoad >= 0`, tính cho cả lô nếu nhiều ô);
   - khi kéo qua ô không hợp lệ thì bỏ qua ô đó, không trừ tiền;
   - nếu cả lần kéo không xây được ô nào thì báo một dòng tiếng Việt, ví dụ "Chỉ xây được cạnh đường".
   - Công trình dịch vụ không đổi luật.
4. **Vùng xây được sáng lên (kiểu CS2):**
   - khi đang chọn công cụ Nhà ở, Thương mại hoặc Công nghiệp, các ô trống xây được tô một lớp sáng mờ theo màu nhóm (`UiTheme.Residential` / `Commercial` / `Industrial`);
   - ô gần đường sáng hơn, nhạt dần ra xa;
   - ô dưới ngón tay hiện rõ: xanh là xây được, đỏ là không;
   - độ sâu vùng sáng bằng kích thước mô hình đang chọn: 1×1 thì chỉ 1 ô sát đường; khi PR 2 thêm mô hình N×N thì sâu N ô;
   - lớp này chỉ dựng lại khi đường hoặc ô thay đổi, hoặc khi đổi công cụ. Không dựng lại mỗi khung hình.
   - Dùng lại cách vẽ lớp phủ đang có (`CityOverlayMode` / lớp tô quận), không thêm shader mới.
5. **Lưu kiểu đã chọn:**
   - thêm 1 byte `Style` vào `CityCell` (0 = Tự động, 1..N = kiểu trong bảng);
   - nhà nâng cấp lên mức mới vẫn giữ kiểu đã chọn nếu mức đó có kiểu tương ứng, không có thì về Tự động.

## Save
- `CurrentSchemaVersion` lên 32.
- Chỉ lưu thưa các ô có `Style != 0`.
- Save 31 tải được, mọi ô là Tự động.

## Ràng buộc
- Golden `UtilityPerfTests` không đổi.
  - Luật "chỉ xây cạnh đường" chỉ chặn **lệnh xây mới** của người chơi, không đổi luật mọc nhà hiện có.
  - Nếu golden hay test cũ có đặt nhà ở ô không có đường, ghi rõ trong PR và sửa test cho đúng luật mới. Không sửa số golden.
- Không cấp phát bộ nhớ trong mỗi khung hình.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Máy yếu nhất là iPhone 11: Thấp và Trung bình đạt ít nhất 30 FPS khi đang bật vùng sáng.

## Test bắt buộc
- Xây ô không có đường thì thất bại, không trừ tiền. Ô sát đường thì thành công.
- Kéo một hàng 6 ô với mô hình đã chọn: cả 6 ô có cùng `Style`.
- "Tự động" cho `Style = 0` và kiểu chọn theo hash như cũ.
- Lưu rồi tải lại giữ `Style`. Save 31 tải được.
- Nâng cấp mức giữ hoặc trả kiểu đúng luật ở mục 5.
- Hàm tính vùng xây được (thuần C#): đúng độ sâu theo kích thước, không tính ô nước, ô dốc hay ô đã có nhà.
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```

## Không làm
- Không làm lô 2×2 đến 4×4. Phần đó là PR 2.
- Không đổi công cụ của dịch vụ, công viên hay giao thông.
- Không thêm vẽ vùng (zoning) kiểu CS2 tách rời khỏi việc chọn mô hình.
