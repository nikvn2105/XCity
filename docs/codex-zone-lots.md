# Codex: nhà tự mọc 2×2, 3×3, 4×4 gộp thật trong mô phỏng (PR 2 của 2)

Nhánh: `codex/zone-lots`. Thứ tự Anh NiK đã chốt: PR 1 → PR 3 → PR 2. Chỉ bắt đầu **sau khi PR 1 (`codex/building-variety`) và PR 3 (`codex/building-picker`) đã lên main**.

## Hiện trạng
- Đã có hệ thống lô nhiều ô ở `CitySimulation.BuildingLots.cs` (schema 29):
  - `BuildingFootprint` (tối đa 8×8), `BuildingLot`;
  - `TryBuildLot`, `SetBuildingLot`, `RestoreBuildingLot`;
  - ô phụ có `CellType.BuildingPart`, tham chiếu về ô gốc qua `LotAnchor`.
- Bến xe buýt và bãi đỗ xe đang dùng hệ thống này.
- Nhà khu dân cư, thương mại và công nghiệp hiện mọc và nâng cấp theo từng ô, ở vòng lặp tăng trưởng trong `CitySimulation.cs` (khoảng dòng 800–830).

## Luật mô phỏng (Anh NiK đã chọn: gộp thật)
1. **Khi nào gộp:** một khối N×N ô (N = 2, 3 hoặc 4) được gộp khi đủ cả các điều kiện sau:
   - cùng loại khu và cùng mật độ;
   - **mọi ô đã đạt mức tối đa** của mật độ đó;
   - không ô nào đã thuộc lô khác;
   - mặt đất đủ phẳng (`CheckLotGround`);
   - có ít nhất một cạnh giáp đường.

   Đây là bước "nâng cấp cuối". Nhờ vậy, thành phố chưa có khối nào đạt mức tối đa sẽ chạy y hệt cũ.
2. **Kích thước theo mật độ:**

   | Loại | Thấp | Trung bình | Cao |
   |---|---|---|---|
   | Dân cư | 2×2 | 2×2, 3×3 | 3×3, 4×4 |
   | Thương mại | 2×2 | 2×2, 3×3 | 3×3, 4×4 |
   | Công nghiệp | 2×2, 3×3 | 3×3, 4×4 | 3×3, 4×4 |

   Ưu tiên khối lớn nhất vừa chỗ.
3. **Tần suất:** mỗi lượt xét tối đa 1 lần gộp cho cả thành phố, xác suất nhỏ (gợi ý 3%). Dùng **luồng ngẫu nhiên riêng**, hash theo `(tick, x, z)`, để không lấy số từ `NextRandom()` và không làm lệch phần còn lại của mô phỏng.
4. **Sức chứa:**
   - dân, chỗ làm và thuế của lô **bằng tổng các ô cũ**, cộng thêm thưởng nhỏ (gợi ý +10%);
   - đo bằng `EconomyReportTests` (Metropolis) rồi chốt con số trong mô tả PR;
   - dân và việc làm của ô phụ dồn về ô gốc, không ai biến mất.
5. **Phá dỡ:**
   - phá bất kỳ ô nào của lô thì phá cả lô, giống Cities: Skylines;
   - các ô trở lại thành khu đất trống **vẫn giữ loại khu** để nhà mọc lại;
   - dân chuyển đi theo luật hiện có khi phá nhà.
6. **Dịch vụ, điện và nước:** lô được tính phủ sóng nếu **bất kỳ** ô nào của lô được phủ. Lô thiếu điện hoặc nước thì xử lý như một ô thiếu.
7. **Quận và chính sách:** lô thuộc quận của ô gốc.

## Hình ảnh
- Mỗi ô (loại khu × mật độ × kích thước) có **ít nhất 3 kiểu**, chọn theo hash. Ví dụ:
  - dân cư 2×2: biệt thự có vườn và hồ bơi, dãy nhà phố quanh sân chung;
  - dân cư 4×4: cụm 2–3 tháp chung đế, có sân trên mái;
  - thương mại 3×3: trung tâm thương mại có bãi đỗ trên mái;
  - thương mại 4×4: tháp văn phòng có quảng trường;
  - công nghiệp 3×3 và 4×4: nhà máy lớn có bãi xe tải, khu bồn chứa.
- Khi có PR 3: chỉ gộp các ô **cùng kiểu người chơi đã chọn**, hoặc cùng chế độ "Tự động". Kiểu của lô lớn chọn theo kiểu của ô gốc nếu có kiểu lớn tương ứng.
- Sau khi PR 2 xong, bảng chọn mô hình của PR 3 hiện thêm các mô hình 2×2, 3×3, 4×4 để người chơi tự đặt, qua `TryBuildLot`.
- Mặt tiền quay ra đường (`FindAdjacentBuildingFacing`).
- Có bản xem từ xa (LOD) cho mỗi kiểu.

## Save
- Tăng `CurrentSchemaVersion` lên 33 (PR 3 dùng 32).
- Lưu thưa, chỉ những lô khu đã gộp.
- Save cũ (32 trở xuống) vẫn tải được, và không tự gộp khi vừa tải.

## Ràng buộc
- Golden `UtilityPerfTests` không đổi. Nếu buộc phải đổi, ghi lý do và số mới trong PR.
- Không cấp phát bộ nhớ trong mỗi khung hình.
- Lượt tìm khối để gộp không được quét toàn bản đồ mỗi lượt. Quét dần theo vùng, hoặc chỉ xét ô vừa đạt mức tối đa.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`. Bảng thông tin của lô ghi kích thước, ví dụ "Chung cư 3×3".

## Test bắt buộc
- Khối 2×2 đều ở mức tối đa thì gộp. Thiếu một ô chưa đạt mức tối đa thì không gộp.
- Sức chứa sau khi gộp bằng tổng các ô cộng phần thưởng. Không mất dân.
- Phá một ô thì cả lô thành khu đất trống, vẫn giữ loại khu.
- Không gộp qua đường, qua ô đang thuộc lô khác hay ô ngoài bản đồ.
- Lưu rồi tải lại giữ nguyên lô. Save 32 tải được.
- Tất định: cùng seed ra cùng kết quả.
- Lô nằm trong `[Collection("WorldMap")]` nếu test có đổi bản đồ chung.
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```

## Không làm
- Không gộp nhà theo danh mục, trường học hay dịch vụ.
- Không thêm công cụ để người chơi tự tay gộp.
- Không đổi luật mọc nhà 1×1.
