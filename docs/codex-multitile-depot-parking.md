# Prompt cho Codex: công trình nhiều ô, depot xe buýt, bãi đỗ xe (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Làm **2 PR nối tiếp nhau**, mỗi PR một nhánh tạo từ `main` mới nhất.

---

Repo `nikvn2105/XCity` là game Unity 2022.3, viết hoàn toàn bằng code. Trước khi đẩy, chạy `dotnet test Tests/XCity.Simulation.Tests` và `dotnet build Tests/XCity.CompileCheck`.

Hiện mọi công trình chỉ chiếm 1 ô (`CityCell` có `Type` và `Model`). Đại lộ là thứ 2 ô duy nhất: `CitySimulation.Avenues.cs` xây cả cặp ô cùng lúc, dùng `GetAvenueFootprint`.

## PR 1: nền móng công trình nhiều ô (`codex/multi-tile`)
- **Danh mục**: `BuildingCatalog` có thêm `Footprint` (rộng × sâu, mặc định 1×1). **Làm tổng quát cho mọi kích thước từ 1×1 đến 8×8, kể cả hình chữ nhật** (ví dụ 2×3, 4×6), để sau này dùng ngay cho sân vận động, bệnh viện lớn, ga tàu, sân bay mà không phải sửa lại nền móng.
  - Hình chữ nhật **xoay được 4 hướng** theo phía có đường: khi xoay thì đổi rộng và sâu cho nhau, mô hình xoay theo.
  - Mọi chỗ trong code dùng kích thước khối, **không** viết cứng số 2 hay 4.
  - Kiểm tra đặt khối chạy nhanh với khối lớn: chỉ duyệt các ô trong khối, không quét cả bản đồ.
- **Đặt công trình**:
  - Ô được chạm là **ô neo** (góc gần đường). Xoay hướng theo phía có đường, dùng lại cách các công trình 1 ô đang chọn hướng.
  - Mọi ô trong khối phải trống, xây được và bằng phẳng, hoặc dốc thoải như nhà đang được phép.
  - Ít nhất một ô ở mép khối phải có lối ra đường.
  - Tiền trừ **một lần** cho cả khối. Đặt cả khối là **một bước hoàn tác**.
- **Dữ liệu**:
  - Ô neo giữ `Model` và tọa độ khối.
  - Các ô còn lại là "ô phụ", mỗi ô trỏ về ô neo, ví dụ bằng cờ cùng chỉ số ô neo.
  - Điện, nước, dịch vụ, rác, việc làm chỉ tính ở ô neo. Ô phụ chỉ chiếm đất và nhận vùng phủ như ô thường.
- **Phá**: phá bất kỳ ô nào trong khối thì mất cả khối. Hoàn tác thì cả khối quay lại.
- **Hiển thị**: `BuildingChunkRenderer` vẽ **một mô hình trải trên cả khối** từ ô neo. Ô phụ không vẽ gì. Nếu khối nằm vắt qua ranh giới chunk thì chunk chứa ô neo vẽ, và cả hai chunk đều được dựng lại khi khối thay đổi.
- **Xem trước khi đặt**: hiện khung đúng kích thước khối, màu xanh nếu hợp lệ, đỏ nếu không, kèm lý do bằng chữ (ví dụ "Cần đất bằng", "Cần đường").
- **Save**:
  - Tăng `CurrentSchemaVersion` lên 1.
  - Lưu ô neo cùng kích thước khối. Ô phụ được dựng lại khi tải save.
  - Save cũ không có khối nhiều ô, tải bình thường.
- **Test**: chạy với các khối 2×2, 3×3, 2×3 xoay 4 hướng, và 6×6.
  - đặt hợp lệ và không hợp lệ (chạm nước, chạm dốc, không có đường, đè lên công trình khác);
  - phá một ô thì mất cả khối, hoàn tác thì khối quay lại;
  - lưu rồi tải lại;
  - golden test `UtilityPerfTests` không đổi.

## PR 2: Depot xe buýt và Bãi đỗ xe (`codex/depot-parking`)

### Depot xe buýt (2×2), nhóm **Xe buýt**
- Là nơi xe buýt "ngủ". **Một tuyến chỉ chạy khi nối được tới một depot** qua đường đi được.
- Mỗi depot nuôi tối đa **6 tuyến**. Mỗi tuyến dùng depot gần nhất còn chỗ.
- Tuyến không có depot thì ở trạng thái **"Chưa có depot"**: báo trong bảng tuyến, không thu vé, không chạy xe.
- **Tương thích save cũ:** tuyến trong save cũ được coi như có depot ảo cho tới khi người chơi xây depot đầu tiên. Có như vậy thành phố cũ mới không bị dừng hết xe buýt. Ghi rõ luật này trong tài liệu.
- Xe buýt xuất phát từ depot, chạy vào tuyến, rồi về depot khi tuyến bị xóa.
- Giá 1.200, bảo trì 20 mỗi lượt.
- **Mô hình**: nhà xe có mái dài, 3–4 làn đỗ có vạch, xe buýt đỗ thành hàng (dùng `VehicleMeshFactory.RouteBus`), cổng ra vào, văn phòng nhỏ. Ban đêm có đèn.

### Bãi đỗ xe (2×2), nhóm **Đường**
- Trong bán kính **6 ô**, các chuyến đi tới thương mại hoặc văn phòng không phải chạy vòng tìm chỗ đỗ. Trong mô phỏng 5a, giảm **15% tải** của những chuyến kết thúc trong bán kính đó.
- Ô thương mại trong bán kính có **+5% khách**, tức hệ số thuế thương mại tăng 5%.
- Hiệu ứng **không cộng dồn** khi có nhiều bãi đỗ trong cùng bán kính.
- Giá 400, bảo trì 4 mỗi lượt.
- **Mô hình**: mặt nhựa có vạch ô đỗ, vài xe con đỗ ngẫu nhiên theo seed của ô, cây ở viền và đèn. Số xe đỗ tăng theo mức lấp việc của khu xung quanh.

### Ràng buộc chung
- Thành phố không có depot hay bãi đỗ thì giữ nguyên mô phỏng, nhờ luật depot ảo cho save cũ. Golden test không đổi.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Test:
  - tuyến không có depot thì không chạy;
  - một depot nuôi tối đa 6 tuyến;
  - save cũ vẫn chạy nhờ depot ảo;
  - bãi đỗ làm giảm tải trong bán kính và hiệu ứng không cộng dồn;
  - lưu rồi tải lại.
- Ghi luật và con số vào `docs/phase5-traffic.md`.

Mở PR cho từng phần. Không đẩy lên `main`.
