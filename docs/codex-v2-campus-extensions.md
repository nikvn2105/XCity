# Codex: V2 đợt 0 + 1: khuôn viên đúng tỷ lệ và khung ô mở rộng

- **Nhánh:** `v2/campus-extensions` từ `main` mới nhất. Gộp vào `main`.
- **Thiết kế đã duyệt:** `docs/design-v2-campuses.md`, gồm bảng kích thước, cổng xe và ô mở rộng của 17 công trình. **Đọc file này trước khi làm.** Số liệu lấy đúng theo bảng.
- **Cách làm:**
  - mở PR nháp ngay từ đầu, có bảng tiến độ A–F;
  - mỗi phần một commit, giữ build xanh;
  - hết token thì cập nhật bảng tiến độ trước khi dừng.
- **Đợt này KHÔNG làm** đội xe, hoạt ảnh xe, xe rác hay chuỗi hàng. Đó là các đợt 2–4. Chỉ lưu **số xe tối đa** để đợt 2 dùng.

## Hiện trạng code (`main`)
- **Kích thước công trình:** `BuildingEntity.cs` (khoảng dòng 220–230) tính bằng `BuildingCatalog.Footprint(model)` (số ô) × `unit` (4 m, hoặc 8 m với trường học, trạm có bãi đáp, phòng khám, chốt công an, cứu hỏa nhỏ). Ga tàu dùng `CatalogLot` 3×2.
- **Đặt tay:** `TryQuoteManualPlacement` / `TryPlaceManual` (khoảng dòng 305 và 479), xoay theo `Obb2D`, san nền.
- **Đã có `ParentBuildingId`** trên `BuildingEntity`, đang dùng cho:
  - `TryAttachSchoolWing` (khoảng dòng 641): cánh trường đặt tự do trong bán kính `school.Width + 8`;
  - `TryAttachFarmField`: thửa ruộng đa giác;
  - `InstallUtilityModule` (khoảng dòng 159): cờ `HasUtilityModule`, không có khối riêng.
- **Bãi container** là thẻ rời trên thanh công cụ: `BuildTool.RailYard` / `PortYard` (`XCityBootstrap.BuildBar.cs`, `TapYardV2` trong `XCityBootstrap.Gridless.cs`). Giá ở `TransitSystemV2.RailYardCost` / `PortYardCost`.
- **Bãi đáp trực thăng:** hiện tự có khi `ServiceCatalog.HasHelipad(model)` (hạng ≥ 2).
- **Inspector:** `XCityBootstrap.InspectorActions.cs` và `RefreshInspectorV2` trong `XCityBootstrap.Gridless.cs`.
- **Save:** `CitySnapshotV2.FormatVersion = 2`, có kiểm `BuildingScaleVersion`.

## A. Dữ liệu khuôn viên (`Assets/Scripts/Simulation/Rules/CampusCatalog.cs`, C# thuần)
- Bảng tĩnh cho 17 công trình trong thiết kế. Mỗi công trình gồm:
  - `WidthM`, `DepthM`;
  - `Gates`: vị trí cổng trên mặt tiền (Trái / Giữa / Phải), riêng bến xe buýt có 2 cổng vào và ra;
  - `BaseVehicles`, `MaxVehicles`;
  - `Slots`: mảng ô mở rộng. Mỗi ô có tên T, P, S, T2, P2…, độ lệch (mét, hệ tọa độ cục bộ của công trình), kích thước, hướng, có mặt tiền riêng hay không, và các `BuildingExtensionKind` được đặt;
  - `RoofUpgrade`: kiểu nâng cấp trên mái. Hạng 1 là "+1 xe", hạng 2–3 là "Bãi đáp";
  - `ParkingSpots` (số chỗ đỗ vẽ trong sân).
- **`BuildingExtensionKind`:** `Garage`, `BusShed`, `ContainerYard`, `TractorGarage`, `Silo`, `GarbageGarage`, `ProcessingHall`, `PumpModule`, `SchoolWing`, `FarmField`.
  - Mỗi loại có giá, phí bảo trì và hiệu quả (số xe thêm, số container, % công suất). **Giá rẻ** theo yêu cầu, cân bằng sau.
- Thay phép tính kích thước cũ: công trình có trong `CampusCatalog` dùng `WidthM × DepthM`. Các công trình khác giữ cách cũ.
- Ga tàu hàng và cảng: giữ phần bám ray hoặc bờ, thêm **sân xe** 16×12 m phía đường như thiết kế.
- **Test:**
  - đủ 17 công trình;
  - mọi ô nằm ngoài thân công trình và không chồng lên nhau (SAT `Obb2D`);
  - mọi kích thước là bội số của 4;
  - `MaxVehicles` bằng `BaseVehicles` + tổng các khối gara tối đa.

## B. Đặt công trình mẹ và xem trước các ô
- Khi xem trước công trình mẹ, vẽ **mờ các ô mở rộng** quanh khuôn viên:
  - ô trống thì màu xám nhạt;
  - ô bị đường, nhà, nước hoặc dốc chiếm thì màu đỏ, kèm lý do khi chạm.
- Đặt công trình mẹ **không bắt buộc** các ô phải trống.
- Cổng xe là điểm `Access`. Mặt tiền phải quay ra đường. Bến xe buýt có 2 cổng, cả hai đều phải nối được đường.

## C. Khung ô mở rộng (`BuildingEntity` + `XCityBootstrap.InspectorActions.cs`)
- **API:**
  - `TryQuoteExtension(parentId, slotName, kind, out quote, out issue)`;
  - `TryAttachExtension(parentId, slotName, kind, out BuildingPlacementUndo)`.
- Khối mở rộng là một `BuildingEntity` với `ParentBuildingId`, `ExtensionKind` và `SlotName`. Vị trí và hướng **lấy từ ô**, không đặt tự do. Có san nền theo ô.
- **Inspector của công trình mẹ:**
  - danh sách nút `+ <khối>`, ghi giá và hiệu quả, ví dụ `+ Gara ($600 · +2 xe)`;
  - bấm nút thì sáng các ô hợp lệ, chạm một ô thì xem trước, rồi **Xác nhận**;
  - hiện `Khối mở rộng: N / Max` và `Đội xe tối đa: X`. Riêng ga và cảng hiện thêm `Container: A / B`.
- **Nâng cấp trên mái** (không cần ô):
  - hạng 1: nút `Nâng cấp (+1 xe)`, chỉ 1 lần;
  - hạng 2–3: nút `+ Bãi đáp trực thăng`, chỉ 1 lần.
  - Lưu bằng cờ trên công trình mẹ. Đổi hình mái theo mục E.
- **Hoàn tác / làm lại** cho đặt khối, nâng cấp mái, phá khối. Hoàn trả đúng số tiền.
- **Phá:**
  - phá một khối con thì giảm giới hạn tương ứng;
  - phá công trình mẹ thì hỏi xác nhận "xóa kèm N khối mở rộng", và hoàn tác khôi phục cả mẹ lẫn con.
- **Chuyển các cơ chế cũ sang khung chung:**
  - cánh trường: ô cố định theo cấp trường, bỏ đặt tự do. Nếu trường có nhiều cánh thì khai báo nhiều ô;
  - thửa ruộng: **giữ cách vẽ đa giác**, nhưng gắn vào khung chung (`ExtensionKind.FarmField`) để Inspector và phần phá/hoàn tác đi chung một đường;
  - mô-đun bơm / bể lọc: thành khối `PumpModule` đặt ở ô;
  - **bãi container ga và cảng:** thành khối `ContainerYard` đặt ở ô. **Gỡ thẻ `RailYard` / `PortYard` khỏi thanh công cụ.**
  - Bãi đáp tự có theo `HasHelipad` thay bằng nâng cấp mái.

## D. Đội xe tối đa (chỉ lưu số, chưa chạy xe)
- `CityFleetLimits.MaxVehicles(buildingId)` = gốc + các khối gara + nâng cấp mái hạng 1, sau đó nhân theo thanh công suất 50–200% (làm tròn, không vượt tối đa).
- Inspector hiện số này. **Đợt 2 sẽ dùng số này để điều xe.** Đợt này không đổi xe đang chạy.

## E. Hình ảnh (`BuildingMeshFactory`, dựng bằng `MeshBuilder`, phong cách hiện có)
- **17 khuôn viên mới** đúng kích thước:
  - sân bê tông, **vạch đỗ đúng số chỗ đỗ gốc**;
  - cổng xe (barie hoặc cửa cuốn);
  - tòa nhà chính lùi vào trong sân, **mái phẳng tối thiểu 10×10 m** ở hạng 2–3;
  - bến xe buýt có 2 cổng và vạch chạy một chiều trong sân.
- **Mô hình gốc cho từng loại khối:** gara, nhà để xe buýt, bãi container, gara đầu kéo, silo, gara xe rác, xưởng xử lý, mô-đun bơm. Co giãn theo kích thước ô.
- **Phần nối theo từng ô** (T, P, S…): tường chung, sân lát liền, cổng phụ cho ô có mặt tiền riêng. Khối đặt vào phải **liền khối** với khuôn viên.
- **Nâng cấp mái:**
  - hạng 1: cửa cuốn, mái che xe hoặc chỗ đỗ thêm, theo bảng thiết kế;
  - bãi đáp: sàn chữ H, đèn viền, cột gió.
- Có bản xem từ xa (LOD). Dùng lại các khối đã có trong `BuildingMeshFactory*` khi có thể.

## F. Save, thành phố mẫu, kiểm chứng
- `FormatVersion = 3`. Save 2 bị báo **không tương thích** và cho xóa, giống cách xử lý save V1. **Không cần chuyển đổi.**
- Lưu `ParentBuildingId`, `ExtensionKind`, `SlotName`, cờ nâng cấp mái. Null và mảng rỗng coi như nhau (`LikeJsonUtility`).
- **Dựng lại thành phố mẫu** với kích thước mới, và cập nhật hash benchmark. Ghi số dân, tiền và hash mới cùng lý do.
- **Test bắt buộc:**
  - đặt khối vào ô hợp lệ; từ chối ô bị chiếm, ô sai loại, vượt giới hạn;
  - hoàn tác và làm lại đúng `EntityId` và tiền;
  - phá mẹ thì xóa con, hoàn tác thì khôi phục cả hai;
  - nâng cấp mái chỉ 1 lần;
  - `MaxVehicles` đúng theo bảng;
  - lưu rồi tải lại giữ nguyên mọi khối;
  - save 2 trả về `Incompatible`.
- **Ảnh Unity** ở 2 cỡ màn hình:
  - mỗi khuôn viên, chưa có và có đủ khối;
  - Inspector khi chọn ô;
  - hạng 1 trước và sau nâng cấp;
  - bãi đáp trên mái;
  - bến xe buýt 2 cổng.

## Ràng buộc
- Hai lệnh sau phải đạt, CompileCheck cả hai chế độ, `verify-unity-meta.py` đạt, CI xanh trên x64 và ARM64, gồm cả job gate **"Run simulation unit tests"** (bắt buộc bởi ruleset của `main`, không được đổi tên):
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Không cấp phát bộ nhớ trong mỗi khung hình. Không dùng LINQ. Chữ tiếng Việt đặt trong `UiText.cs`. Không hiện tên enum.
- Máy tối thiểu là **iPhone 12**. Ghi số draw call và số đỉnh của thành phố mẫu trước và sau.
- Không sửa shader. Hình các công trình **không** thuộc 17 mẫu thì giữ nguyên.

## Mô tả PR
1. Bảng tiến độ A–F.
2. Bảng 17 khuôn viên kèm số liệu thực tế đã dùng.
3. Số liệu thành phố mẫu và hash mới.
4. Ảnh.
5. **Những gì chưa kiểm tra**, nhất là đặt khuôn viên to trên bản đồ thật và FPS trên iPhone 12.
