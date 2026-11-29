# Báo cáo kiểm tra XCity trong Unity 2022.3.47f1 (2026-11-29)

- **Repo / Commit kiểm tra:** `nikvn2105/XCity`, nhánh `main` tại commit `791cc0d` (đã gộp PR #32 `codex/traffic-lights`, PR #33 và PR #34 `codex/road-tools`).
- **Nhánh báo cáo:** `antigravity/unity-check` (chỉ thêm báo cáo và ảnh kiểm tra, không sửa đổi tính năng hay thiết kế).
- **Môi trường:** Unity `2022.3.47f1` (`Direct3D11`), GPU `NVIDIA GeForce GTX 1660 SUPER`, độ phân giải `1920x1080` (`Thành phố mẫu` — `Continent #3`, dân số ~10,340–13,588 khi chạy mô phỏng).

---

## 1. Kiểm tra biên dịch Shader & Console

Đã tắt biên dịch bất đồng bộ (`ShaderUtil.allowAsyncCompilation = false`) và ép biên dịch/render đồng bộ trên Direct3D11 qua mọi biến thể `_XCityQuality` (`0..3`), `_XCityNight` (`0`, `0.5`, `1`), `_XCityFreshWater` (`0`, `1`) và từ khóa `XCITY_ARCHITECTURE`:

| Shader | `isSupported` | Lỗi (`hasError`) | Cảnh báo (`hasWarnings`) | Số thông báo Console (`ShaderMessage`) | Kết luận |
| :--- | :---: | :---: | :---: | :---: | :--- |
| `Assets/Resources/XCityWater.shader` (`XCity/Water`) | `True` | `False` | `False` | `0` | Biên dịch sạch, không cần sửa |
| `Assets/Resources/XCitySky.shader` (`XCity/Sky`) | `True` | `False` | `False` | `0` | Biên dịch sạch, không cần sửa |
| `Assets/Resources/XCityVertexColor.shader` (`XCity/VertexColor`) | `True` | `False` | `False` | `0` | Biên dịch sạch (cả địa hình và `XCITY_ARCHITECTURE`), không cần sửa |
| `Assets/Resources/XCityWorld.shader` (`XCity/World`) | `True` | `False` | `False` | `0` | Biên dịch sạch |
| `Assets/Resources/XCityGlow.shader` (`XCity/Glow`) | `True` | `False` | `False` | `0` | Biên dịch sạch |
| `Assets/Resources/XCityOverlay.shader` (`XCity/Overlay`) | `True` | `False` | `False` | `0` | Biên dịch sạch |

- **Lỗi đã gặp & cách sửa:** Không phát sinh lỗi hay cảnh báo biên dịch C# hoặc shader nào trên Unity `2022.3.47f1`; không phải chỉnh sửa file mã nguồn/shader nào.

---

## 2. Danh sách ảnh chụp & Nhận xét chi tiết (Mức Thấp và Cao)

Toàn bộ ảnh chụp được lưu trong `docs/unity-check/`.

### 2.1. Toàn cảnh thành phố: Ngày, Hoàng hôn, Đêm (Mức Thấp & Cao)

| Ảnh | Mức | Thời điểm / Góc máy | Nhận xét ngắn (bao gồm chỗ xấu / sai lệch) |
| :--- | :---: | :--- | :--- |
| [01a-overview-day-low.png](unity-check/01a-overview-day-low.png) | Thấp | Ban ngày (`pitch = 8°`) | Bầu trời chuyển sắc đơn giản không mây, không bóng đổ, không cỏ loang lổ/sườn dốc; giữ đúng mục tiêu cắt hiệu ứng ở mức Thấp. |
| [01a-overview-day-high.png](unity-check/01a-overview-day-high.png) | Cao | Ban ngày (`pitch = 8°`) | Đổ bóng, ACES/Bloom, mây trôi mờ nhẹ, sông có sóng và cỏ có loang lổ/sườn dốc. **Chỗ xấu:** Bên bờ sông góc phải lộ một mảng nền ô đất/bờ cát bằng phẳng (`(254, 251)`) bị lớp phủ nước bẩn che thành màu xanh rêu khá thô. |
| [01b-overview-sunset-low.png](unity-check/01b-overview-sunset-low.png) | Thấp | Hoàng hôn (`pitch = 8°`) | Không có dải nắng hoàng hôn/mây trên `XCitySky` (đúng thiết kế mức Thấp); ánh sáng mặt trời ấm nhưng bầu trời hơi phẳng. Cửa sổ nhà cao tầng vẫn sáng bình thường. |
| [01b-overview-sunset-high.png](unity-check/01b-overview-sunset-high.png) | Cao | Hoàng hôn (`pitch = 8°`) | Dải cam hồng hoàng hôn quanh hướng mặt trời, mây và ánh sáng cửa sổ đa sắc (vàng ấm/trắng dịu/xanh mát) rất đẹp và ổn định. **Chỗ chưa đẹp:** Mặt trời ở `pitch = 8°` nằm đúng sau thanh TopBar UI. |
| [01c-overview-night-low.png](unity-check/01c-overview-night-low.png) | Thấp | Ban đêm (`pitch = 8°`) | Trời tối xanh tím phẳng, không có sao và không Bloom; cửa sổ sáng rõ và không nhấp nháy. |
| [01c-overview-night-high.png](unity-check/01c-overview-night-high.png) | Cao | Ban đêm (`pitch = 8°`) | Cửa sổ đa tông, quầng đèn đường và Bloom dịu mắt; bầu trời có sao lấp lánh nhưng **hơi mờ** ở độ phân giải 1080p, còn mặt trăng (`d.y >= 0.32`) nằm cao hơn khung hình góc `8°`. |
| [01d-overview-gameplay-pitch25-night-high.png](unity-check/01d-overview-gameplay-pitch25-night-high.png) | Cao | Ban đêm (`MinCamPitch = 25°`) | **Sai lệch trải nghiệm thực tế:** Do giới hạn góc nghiêng tối thiểu khi chơi là `MinCamPitch = 25°` (`XCityBootstrap.CameraTouch.cs`), góc nhìn thực tế hầu như **không thấy bầu trời** (ẩn mất sao, mặt trăng và phần lớn mây của `XCitySky.shader`, trừ lúc quay intro menu chính). |

### 2.2. Sông, ghềnh có bọt và hồ phẳng lặng (Mức Thấp & Cao)

Kiểm tra toàn bộ pixel ảnh mức Cao: `magenta = 0`, `pureBlack = 0`, không có vùng hồng (lỗi shader), đen hay nhấp nháy giữa các khung hình.

| Ảnh | Mức | Khu vực | Nhận xét ngắn (bao gồm chỗ xấu / sai lệch) |
| :--- | :---: | :--- | :--- |
| [02a-river-flow-low.png](unity-check/02a-river-flow-low.png) | Thấp | Sông bằng `(189, 315)` | Mặt nước xanh phẳng đồng nhất, cỏ là các ô màu rời rạc không noise (đúng thiết kế mức Thấp). |
| [02a-river-flow-high.png](unity-check/02a-river-flow-high.png) | Cao | Sông bằng `(189, 315)` | Hiện rõ vệt sóng kéo dọc theo dòng chảy, cỏ loang lổ tự nhiên kết hợp cây. **Chỗ xấu:** Vách bờ sông gấp khúc theo lưới ô vuông khá cứng, chỗ góc vát tam giác dưới mặt nước lộ nhẹ các mặt tam giác phẳng. |
| [02b-river-rapids-low.png](unity-check/02b-river-rapids-low.png) | Thấp | Ghềnh dốc `(162, 360)` | Mặt nước dốc phẳng không bọt, lộ rõ đường ghép tam giác khi nước đổ bậc. |
| [02b-river-rapids-high.png](unity-check/02b-river-rapids-high.png) | Cao | Ghềnh dốc `(162, 360)` | Bọt trắng nổi rõ trên đoạn ghềnh dốc, viền bờ có bọt mềm, sườn bờ có vằn địa tầng. **Chỗ chưa đẹp:** Vùng đỉnh dốc của mặt nước đôi chỗ tạo mảng sáng trắng hơi gắt theo lưới tam giác `FreshWaterMesh`. |
| [02c-lake-calm-low.png](unity-check/02c-lake-calm-low.png) | Thấp | Hồ sạch `(349, 170)` | Mặt hồ phẳng đồng màu, bờ cắt thẳng bậc thang. |
| [02c-lake-calm-high.png](unity-check/02c-lake-calm-high.png) | Cao | Hồ sạch `(349, 170)` | Mặt hồ lặng chuyển sắc xanh ngọc ở vùng nông ven bờ sang xanh thẫm giữa hồ, phản xạ bầu trời êm, không gợn sóng mạnh như ghềnh. |
| [02d-polluted-water-overlay-high.png](unity-check/02d-polluted-water-overlay-high.png) | Cao | Hồ ô nhiễm trong TP mẫu `(254, 251)` | **Lỗi hiển thị nghiêm trọng trong Thành phố mẫu:** Lớp phủ nước bẩn luôn bật (`CityOverlayMode.PollutedWater` trong `CityOverlaySystem.cs`) vẽ một mesh **đặc (opaque)** dùng `XCity/VertexColor` màu xanh rêu `(92, 98, 58)` cao hơn mặt nước `+0.012m` (`y = 2.98` đè lên `FreshWater_31_31` ở `y = 2.97`), **che mất hoàn toàn** shader `XCity/Water` (mất sóng, bọt, viền bờ, phản xạ) và tạo đường cắt đa giác cứng giữa hồ với sông sạch. |

### 2.3. Đại lộ trên đoạn dốc, chỗ nối bằng–dốc & người đi bộ

| Ảnh | Mức | Nội dung | Nhận xét ngắn (bao gồm chỗ xấu / sai lệch) |
| :--- | :---: | :--- | :--- |
| [03-avenue-slope-low.png](unity-check/03-avenue-slope-low.png) | Thấp | Đại lộ `(268, 261) → (268, 253)`, điểm nối `(268, 257)` | Người đi bộ đi hoàn toàn trên vỉa hè ngoài (`outerSidewalk=1..2`, `onMedian=0`). |
| [03-avenue-slope-high.png](unity-check/03-avenue-slope-high.png) | Cao | Đại lộ `(268, 261) → (268, 253)`, điểm nối `(268, 257)` | Người đi bộ đi đúng vỉa hè ngoài cả trên đoạn bằng lẫn đoạn dốc, không ai đi vào dải phân cách giữa (`onMedian = 0`). **Chỗ xấu ở chỗ nối bằng–dốc:** Đoạn dốc không thỏa `IsFlatAvenue` nên không vẽ chung kết cấu đại lộ 4 làn có dải vàng đôi ở tâm; tại mép nối có khe chuyển tiếp làm vạch vàng đôi bị ngắt và đổi sang vạch nét đứt đơn trên hai nửa làn dốc. |

### 2.4. Xe buýt: 2 trạm hai bên đại lộ, tuyến và mũi tên vàng

| Ảnh | Mức | Nội dung | Nhận xét ngắn (bao gồm chỗ xấu / sai lệch) |
| :--- | :---: | :--- | :--- |
| [04-bus-avenue-low.png](unity-check/04-bus-avenue-low.png) | Thấp | Trạm `(254, 259)` & `(258, 262)` hai bên đại lộ | Hai trạm đặt đối diện hai bên lề ngoài, tuyến khép kín màu xanh ngọc và hai mũi tên vàng hiện rõ. |
| [04-bus-avenue-high.png](unity-check/04-bus-avenue-high.png) | Cao | Trạm `(254, 259)` & `(258, 262)` hai bên đại lộ | Hai mũi tên vàng chỉ đúng chiều lưu thông từng bên đại lộ; xe buýt dừng đón khách (`BusDwellingAtCurb=True`) áp sát đúng lề ngoài cạnh nhà chờ trạm `(254, 259)`. Không có lỗi hình học. |

### 2.5. Đèn giao thông tại ngã tư (nhánh `codex/traffic-lights` đã gộp trên `main`)

| Ảnh | Mức | Trạng thái | Nhận xét ngắn (bao gồm chỗ xấu / sai lệch) |
| :--- | :---: | :--- | :--- |
| [05a-traffic-light-stop-day-low.png](unity-check/05a-traffic-light-stop-day-low.png) | Thấp | Ban ngày — Xe dừng ở vạch | Xe cứu thương dừng đúng trước vạch trắng trên hướng đèn đỏ (`EastWest` xanh, `NorthSouth` đỏ). |
| [05a-traffic-light-stop-day-high.png](unity-check/05a-traffic-light-stop-day-high.png) | Cao | Ban ngày — Xe dừng ở vạch | Hiển thị rõ 4 cột đèn ở 4 góc ngã tư, vạch dừng trắng và đèn tín hiệu đỏ/xanh đúng hướng. |
| [05b-traffic-light-switch-day-low.png](unity-check/05b-traffic-light-switch-day-low.png) | Thấp | Ban ngày — Sau khi đổi pha | Sau ~7 giây, đèn chuyển `EastWest → NorthSouth`, xe đã chạy qua ngã tư và dòng xe hướng cắt ngang bắt đầu dừng. |
| [05b-traffic-light-switch-day-high.png](unity-check/05b-traffic-light-switch-day-high.png) | Cao | Ban ngày — Sau khi đổi pha | Đổi màu đèn và điều tiết dòng xe chính xác; vạch dừng và hướng quay đầu mặt đèn nhất quán. |
| [05c-traffic-light-night-glow-low.png](unity-check/05c-traffic-light-night-glow-low.png) | Thấp | Ban đêm — Phát sáng đèn | **Chỗ yếu / chưa đạt:** Vào ban đêm, bóng đèn tín hiệu rất tối, gần như hòa vào thân cột đèn. |
| [05c-traffic-light-night-glow-high.png](unity-check/05c-traffic-light-night-glow-high.png) | Cao | Ban đêm — Phát sáng đèn | **Chỗ yếu / chưa đạt:** Vỏ đèn dùng `XCity/VertexColor` với `alpha = 255` (không tự phát sáng), còn quầng `SignalGlow` (`XCity/Glow`) chỉ đặt `alpha = 115/255` ở đỉnh tâm (`k ≈ 0.45² × 0.85 ≈ 17%`), nên **độ phát sáng ban đêm quá yếu** và rất khó nhận biết màu đèn tín hiệu cạnh quầng đèn đường và cửa sổ tòa nhà. |

---

## 3. Hiệu năng (Stats & CPU Profiler)

Đo trên góc nhìn toàn cảnh **Thành phố mẫu** (`1920x1080`, `distance = 120`, `pitch = 42°`, `yaw = 45°`, `NVIDIA GeForce GTX 1660 SUPER`, trung bình 90 khung hình sau 30 khung làm nóng).

> **Lưu ý:** Trong cài đặt mặc định, game khóa ở `30 FPS` (và menu Cài đặt cho phép chọn tối đa `120 FPS`). Số liệu dưới đây mở khóa giới hạn FPS (`targetFrameRate = -1`, `vSyncCount = 0`) để đo tải thực tế của CPU/GPU.

### 3.1. Chỉ số Render Stats

| Mức đồ họa | FPS trung bình (Uncapped) | Thời gian khung hình (TB / Chậm nhất) | Batches | Draw Calls | SetPass Calls | Triangles | Vertices |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Thấp** (`_XCityQuality = 0`, AA 1x, không bóng, không PP) | **954.6 FPS** | `1.05 ms` / `2.47 ms` | **232.0** | `232.0` | `12.0` | `149,028` | `303,796` |
| **Cao** (`_XCityQuality = 2`, AA 4x, Soft Shadows High 220m, ACES + Bloom + Vignette) | **519.3 FPS** | `1.93 ms` / `3.55 ms` | **482.0** | `482.0` | `40.0` | `293,808` | `594,872` |

### 3.2. Unity CPU Profiler — Top 3 hàm tốn CPU nhất (Play Mode, frame 13)

**Mức Cao (High — xếp theo Self-time trên Main Thread, bỏ qua bộ đếm nội bộ của Profiler):**
1. `PostProcessLayer.OnPreCull()` (`Unity.Postprocessing.Runtime`) — `0.144 ms` self (`0.173 ms` total, 1 call)
2. `BloomPyramid` — `0.095 ms` self (`0.096 ms` total, 1 call)
3. `XCityBootstrap.LateUpdate()` (`Assembly-CSharp.dll`) — `0.090 ms` self/total (1 call), theo sát bởi `Render.Mesh` (`0.082 ms` self, 112 calls)
*(Tính theo Total-time phân cấp: `Camera.Render` `0.917 ms` -> `Camera.CustomRender` `0.757 ms` -> `Drawing` `0.288 ms` / `Culling` `0.208 ms`.)*

**Mức Thấp (Low — xếp theo Self-time trên Main Thread, bỏ qua bộ đếm nội bộ của Profiler):**
1. `Render.Mesh` — `0.083 ms` self/total (113 calls)
2. `ExecuteRenderQueueJob` — `0.054 ms` self/total (1 call)
3. `RenderForward.RenderLoopJob` — `0.046 ms` self (`0.183 ms` total, 1 call)
*(Tính theo Total-time phân cấp: `Camera.Render` `0.478 ms` -> `Camera.CustomRender` `0.396 ms` -> `Drawing` `0.284 ms`.)*
