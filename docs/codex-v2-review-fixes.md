# Codex: sửa các điểm rà soát code V2 (`v2/gridless` + Bước 13)

Nhánh: `v2/review-fixes`, mở từ `v2/gridless` **sau khi PR #197 (Bước 13) đã gộp**. PR gộp vào `v2/gridless`. Có thể làm chung với Bước 14 nếu tiện, nhưng nên tách PR riêng cho dễ review.

## Kết quả rà soát (Claude, 04/12)
**Nhìn chung tốt:**
- Phần mô phỏng V2 không dùng `UnityEngine`, không dùng LINQ ngoài các file preview (đã bọc trong `#if XCITY_CAPTURE_PREVIEW`), và không có TODO bỏ dở.
- Các danh sách tạm được tái sử dụng, tính luồng xe chạy trên luồng nền.
- Save V2 ghi nguyên tử, có `.bak` và xử lý được mảng rỗng của `JsonUtility`.
- Save V1 vẫn mở được bằng chế độ V1.

**CI xanh**, nhưng khi ghép thử trên máy khác thì có **946/947 test** đạt. Danh sách việc cần sửa bên dưới.

## 1. Test thành phố mẫu không ổn định giữa các máy (ưu tiên cao)
- Test `V2SnapshotAndDemoCityTests.DemoAssetHasStablePopulationAndMatchesGenerator` so **nguyên văn chuỗi JSON** của `XCityDemoCityV2.json` với bản dựng lại.
- Trên máy khác CI, kết quả lệch ở chữ số cuối: `"Radians":-0.012120619` so với `-0.0121206185`. Nguyên nhân là `sin`, `cos`, `atan2` dạng `float` cho kết quả hơi khác nhau theo CPU và runtime.
- **Sửa:**
  - Khi sinh file mẫu, **làm tròn mọi số thực đã lưu** (gợi ý 4 chữ số cho góc radian, 3 cho mét), qua một hàm `Quantize` dùng chung trong `CitySnapshotV2`.
  - Test so sánh **theo giá trị có sai số cho phép** (ví dụ 1e-3), hoặc so chuỗi **sau khi** đã làm tròn.
  - Tạo lại file mẫu bằng `XCITY_REGENERATE_DEMO_V2=1`.
- **Lưu ý:** làm tròn khi lưu không được làm lệch vị trí công trình so với lô đất. Có test: tải lại thì mọi công trình vẫn nằm trong lô của nó (`Obb2D`).

## 2. HUD cấp phát chuỗi mỗi khung hình (hiệu năng)
- `XCityBootstrap.Gridless.cs`: `UpdateWorldV2()` gọi `RefreshTopBarV2()` **mỗi frame**, và hàm này dựng lại chuỗi tiền và dân số (`$"<b>${economy.Money:N0}</b>..."`). Kết quả là rác bộ nhớ mỗi khung hình, iPhone sẽ bị giật do GC.
- **Sửa:** chỉ cập nhật chữ khi giá trị đổi, tức là lưu lại tiền, dân, hài lòng, thu chi lần trước để so; hoặc chỉ cập nhật sau mỗi tick, giống V1. Cảnh báo điện và nước cũng chỉ đổi khi trạng thái đổi.
- Rà luôn các chỗ khác đang gán `text` trong `Update`/`LateUpdate` của V2.

## 3. Chữ giao diện viết thẳng trong code, chưa đưa vào `UiText.cs`
Chuyển hết vào `UiText.cs`, giữ nguyên nội dung tiếng Việt:
- `XCityBootstrap.Gridless.cs`:
  - "Quận " (tên quận mới), "Cần một ranh giới kín có ít nhất ba điểm.", "Vị trí không đủ điều kiện xây dựng.";
  - "{n} dân\nĐiện ✓/× Nước ✓/×";
  - "Xây đường", "Cong", "Kéo để chọn chiều dài.".
- `XCityBootstrap.BuildReview.cs`: "Cao tốc trên cao · Đường chui gầm", "Cao tốc mặt đất · Cầu vượt".
- `XCityBootstrap.MainMenu.cs`: "Bản lưu V1 dùng bản đồ dạng ô. Mở bằng chế độ V1?", thông báo "Phiên bản lưu..." và nhãn " · V1"/" · V2".

## 4. Hiện tên enum tiếng Anh cho người chơi
- `XCityBootstrap.Gridless.cs`, khoảng các dòng 266–274 và 422: `edge.Kind.ToString()`, `edge.Elevation.ToString()`, `slot.Category.ToString()`, `slot.Density.ToString()`, `_roadPlanV2.Failure.ToString()` đang hiện thẳng lên giao diện. Người chơi sẽ thấy chữ kiểu `Elevated`, `TooSteep`.
- **Sửa:**
  - thêm các hàm `UiText.RoadKind(...)`, `UiText.Elevation(...)`, `UiText.ZoneCategory(...)`, `UiText.Density(...)`, `UiText.RoadFailure(...)` trả về tiếng Việt;
  - **riêng lý do lỗi khi xây đường** phải ghi rõ, ví dụ "Quá dốc", "Góc giao quá nhọn", "Vướng công trình", "Thiếu tiền";
  - `_lastSnapKindV2` cũng phải đổi sang chữ tiếng Việt.
- Thêm test: mọi giá trị của các enum trên đều có chữ tiếng Việt, không trả về chuỗi rỗng.

## 5. Cấp phát nhỏ khi tạo chuyến xe (ưu tiên thấp)
- `VehicleSimulationV2.Spawn` tạo `new LaneId[route.Count]` cho mỗi chuyến. Chấp nhận được, vì chỉ chạy khi sinh xe. Nhưng thành phố lớn sinh nhiều xe nên vẫn tạo rác.
- **Sửa nếu đơn giản:** dùng lại mảng tuyến của chuyến đã kết thúc (pool theo độ dài, hoặc một bộ đệm chung kèm offset). Không đổi hành vi.
- `XCityBootstrap.Gridless.cs` dòng ~146 `new List<V2.EntityId>()` và `BuildingRendererV2` dòng ~495 `new List<EntityId>()`: kiểm tra xem có chạy mỗi frame không; nếu có thì đổi sang list dùng lại.

## Ràng buộc
- Hai lệnh sau phải đạt, **trên 2 máy hoặc runner khác nhau nếu được** (ví dụ thêm một job CI chạy `ubuntu-24.04-arm` hoặc `macos`), để chắc lỗi số thực ở mục 1 đã hết:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Chạy `python3 .github/scripts/verify-unity-meta.py`.
- Không đổi luật mô phỏng. Nếu số liệu thành phố mẫu đổi vì làm tròn, ghi dân số và tiền trước và sau vào PR.
- Mô tả PR có ảnh bảng thông tin công trình, bảng thông tin đường và lỗi xây đường, để chứng minh đã hiện tiếng Việt.

## Không làm
- Không xóa code V1 (đó là Bước 14).
- Không đổi định dạng save V2, ngoài việc làm tròn giá trị khi ghi.
