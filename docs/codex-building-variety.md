# Codex: thêm kiểu nhà 1×1 cho đỡ lặp (PR 1 của 2)

Nhánh: `codex/building-variety`. Đây là PR chỉ sửa **hình ảnh**: không sửa mô phỏng, không đổi save.

## Hiện trạng
Nhà tự mọc dùng `Default` model, dựng ở các chỗ sau:
- `BuildingMeshFactory.BuildResidential` và `BuildCommercial`: chỉ đổi màu, kích thước và một vài chi tiết, nên nhìn rất giống nhau.
- `IndustrialMeshFactory.Build`: có 6 `IndustrialArchetype`.
- Nhà theo danh mục dùng `CatalogVariant(x, z)`, chỉ có 3 biến thể.

## Việc cần làm
1. **Thêm kiểu dáng** cho mỗi loại khu, chia theo mức (`Level`) và mật độ:
   - **Dân cư:**
     - mật độ thấp: ít nhất 6 kiểu nhà, ví dụ nhà mái thái, nhà mái bằng có sân thượng, nhà ống 3 tầng, biệt thự nhỏ có gara, nhà góc có ban công, nhà có hiên;
     - mật độ trung bình: ít nhất 4 kiểu (dãy nhà liền kề, chung cư thấp tầng có cầu thang ngoài...);
     - mật độ cao: ít nhất 4 kiểu tháp, khác nhau ở mặt bằng (vuông, chữ L, bậc thang, hai khối) và kiểu mái.
   - **Thương mại:**
     - mật độ thấp: ít nhất 5 kiểu (cửa hàng mái hiên, quán cà phê có bàn ngoài, cửa hàng tiện lợi, nhà phố có biển lớn...);
     - mật độ trung bình và cao: ít nhất 4 kiểu (văn phòng kính, khối đế thương mại với tháp, khách sạn...).
   - **Công nghiệp:** thêm ít nhất 4 archetype mới, ví dụ xưởng gỗ, kho lạnh, bãi container, nhà máy in.
2. **Tránh lặp cạnh nhau:** chọn kiểu theo hash của `(x, z)`. Nếu ô kề bên (4 hướng) có cùng loại và cùng mức mà ra cùng kiểu, thì đổi sang kiểu kế tiếp. Kết quả phải tất định: cùng bản đồ luôn ra cùng hình.
3. **Đa dạng màu:**
   - mỗi kiểu có bảng màu riêng (tường, mái, cửa sổ);
   - không dùng màu chói;
   - giữ hệ màu hiện tại của thành phố.
4. **Danh mục kiểu dùng chung:** gom các kiểu vào một bảng tĩnh `BuildingStyleCatalog`, gồm:
   - `Count(type, model, density)`;
   - tên tiếng Việt của từng kiểu, đặt trong `UiText.cs`;
   - hàm dựng theo chỉ số kiểu.

   Hàm chọn tự động dùng lại bảng này. PR 3 (`docs/codex-building-picker.md`) sẽ cho người chơi chọn kiểu theo chỉ số trong bảng.
5. **Bản xem từ xa** (`BuildOverview` / LOD) phải theo kịp mỗi kiểu mới: cùng khối dáng, ít tam giác.

## Ràng buộc
- Golden `UtilityPerfTests` không đổi. PR này **không** sửa `CitySimulation*.cs`.
- Không cấp phát bộ nhớ trong mỗi khung hình. Mesh chỉ dựng lại khi chunk bẩn, như hiện nay.
- Mỗi nhà 1×1 bản chi tiết tối đa khoảng 600 tam giác, bản từ xa tối đa khoảng 60.
- Máy yếu nhất là iPhone 11: Thấp và Trung bình đạt ít nhất 30 FPS.

## Test bắt buộc
- Thêm test thuần C# cho hàm chọn kiểu:
  - tất định;
  - hai ô kề nhau cùng loại và cùng mức không ra cùng kiểu;
  - mọi kiểu đều có thể được chọn.
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Mô tả PR có ảnh chụp từ workflow Linux preview, gồm một khu nhà dân, một khu thương mại và một khu công nghiệp.

## Không làm
- Không làm công trình nhiều ô. Phần đó là PR 2 (`docs/codex-zone-lots.md`).
- Không dùng file .fbx hay texture mới.
- Không đổi nhà theo danh mục (trường học, dịch vụ...).
