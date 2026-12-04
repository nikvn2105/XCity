# Codex: sửa theo góp ý thử trên máy thật (V2, 04/12)

- **Nhánh:** `v2/device-feedback-1` từ `v2/gridless` mới nhất. Gộp vào `v2/gridless`.
- **Cách làm:** mỗi mục một commit, giữ build xanh. Mở PR nháp với bảng tiến độ 1–6.
- Anh NiK thử trên điện thoại (màn ngang ~2000×923) và gửi 4 ảnh. Tóm tắt từng ảnh nằm trong từng mục.

## 1. Các bảng thao tác quá to, che nhiều màn hình
**Hiện tượng:** khi xây đường, Vùng thao tác (dòng giá "$7.084 · Dài 71 m · Cao độ 0 m · Vẽ tự do" và 5 nút Hủy / Xây đường / −2 m / +2 m / Cong) rộng gần 55% màn hình. Cộng với thanh công cụ bên dưới, hai hàng nút chiếm khoảng 1/3 chiều cao màn hình.

**Sửa:**
- Tạo phiên bản **gọn** cho `CreateUiActionArea` (`XCityBootstrap.UiKit.cs`) và mọi bảng xem trước (đường, tô khu, công trình, địa hình, quận, đèn, phá bỏ):
  - chiều cao nút khoảng 44 px. Giữ vùng chạm ≥ `UiTheme.MinTouch` bằng vùng bấm vô hình nếu cần;
  - nút rộng theo chữ, không chia đều cả hàng;
  - cỡ chữ `SmallSize`;
  - nút phụ (−2 m, +2 m, Độ cong) **chỉ hiện biểu tượng** kèm nhãn nhỏ.
- **Vị trí:** đặt bảng sát trên thanh công cụ, **căn trái hoặc phải** để giữa màn hình (nơi đang xây) không bị che. Không nằm đè lên cụm camera bên phải.
- **Thanh công cụ dưới:** giảm khoảng 20% chiều cao và cỡ chữ. Khi đang có bản xem trước thì **thu gọn** thanh công cụ (chỉ còn biểu tượng), để bản đồ rộng hơn.
- Nhãn "Hút điểm bật" đang **đè lên chữ FPS**: dời vị trí, hoặc gộp vào nút bật/tắt hút điểm.
- Thay nút "Cong" bằng **thanh Độ cong**: giữa là đường thẳng, kéo trái/phải để cong về phía đó, hai đầu giữ nguyên. Claude đã viết sẵn patch: `docs/patches/v2-curve-slider.patch` trên nhánh `claude/trusting-einstein-1p5whu`. Áp patch này rồi chỉnh theo cỡ gọn.
- **Ảnh trước và sau** ở 2 cỡ màn hình ngang. Phần màn hình bị bảng che phải **giảm ít nhất 40%**.

## 2. Chạm một lần không còn giữ điểm đầu của đường
**Hiện tượng:** gợi ý ghi "Chạm điểm đầu rồi điểm cuối, hoặc kéo để vẽ đường", nhưng chạm điểm đầu xong rồi chạm điểm cuối thì điểm đầu bị mất.

**Nguyên nhân có thể (`XCityBootstrap.Gridless.cs`):**
- `BeginWorldGestureV2` gọi `CancelWorldGestureV2()` ở đầu mỗi lần chạm, nên xóa luôn `_startV2` của lần chạm trước.
- `EndWorldGestureV2` với lần chạm không kéo (độ dài < 1 m) làm `RequoteRoadV2` trả `_roadPlanV2 = null`.

**Sửa:**
- Với công cụ đường, ray, nhánh: **lần chạm không kéo đầu tiên đặt điểm đầu** (hiện chấm đánh dấu và đường dẫn chạy theo ngón tay). **Lần chạm thứ hai đặt điểm cuối** và mở bảng xem trước. Kéo liền một lần thì vẫn chạy như hiện nay.
- Điểm đầu hút vào đường hoặc nút có sẵn như khi kéo.
- **Hủy** hoặc đổi công cụ thì xóa điểm đầu.
- **Test:** chạm–chạm tạo đúng đoạn đường giữa hai điểm; kéo vẫn đúng; Hủy thì xóa điểm đầu.

## 3. Chỗ nối đường 2 làn với đường 4 làn bị méo
**Hiện tượng (ảnh 1 và 2):**
- Đại lộ 4 làn có dải phân cách nối thẳng vào đường 2 làn thì mép đường gãy, lệch một bên, dải xanh giữa bị cắt cụt.
- Ở ngã ba giữa đại lộ và 2 đường 2 làn, nút giao có một mảng đa giác lạ (hình như bùng binh) và vỉa hè gãy góc.

**Sửa (`JunctionSolver`, `RoadRibbonRenderer`):**
- **Nối thẳng hai loại đường khác bề rộng** (nút bậc 2): tạo **đoạn chuyển tiếp thu hẹp đối xứng** dài khoảng 1,5–2 lần chênh lệch bề rộng.
  - Mép đường và vỉa hè vuốt thẳng, không gãy.
  - Dải phân cách **thu nhọn** về 0 trong đoạn chuyển tiếp.
  - Vạch làn: làn ngoài kết thúc bằng vạch nhập làn.
- **Ngã ba hoặc ngã tư có đại lộ:** mặt nút giao phải là đa giác lồi và đối xứng theo tim các nhánh. Không sinh mảng hình bùng binh khi chưa đặt bùng binh. Dải phân cách dừng trước vạch qua đường và bo đầu.
- **Test:** quét góc 120°–240° cho Street↔Avenue nối thẳng. Kiểm tra mép trái và phải đối xứng (sai số < 0,05 m), không có tam giác thoái hóa, độ dài đoạn chuyển tiếp đúng.
- **Ảnh** trước và sau cho 2 trường hợp trong ảnh của Anh NiK.

## 4. Bờ biển răng cưa giữa sóng và cát
**Hiện tượng (ảnh 3):** đường bờ biển thành các bậc răng cưa theo lưới đỉnh 4 m. Bọt sóng và mép nước bám theo bậc, nhìn rất thô.

**Sửa (`TerrainChunkRendererV2`, shader nước và bờ):**
- Đường bờ lấy theo **mức nước nội suy** trên `ContinuousHeightmap`, tức đường đồng mức `height = mực nước`, nội suy trong từng tam giác, chứ không theo cạnh ô.
- Mặt nước và dải cát ướt **cắt theo đường đồng mức đó** (marching squares trên lưới đỉnh), hoặc tính trong shader từ trường khoảng cách đến bờ (`_XCityShoreTex`) đã được làm mượt.
- Bọt sóng chạy **song song** với đường bờ đã làm mượt.
- **Giữ hiệu năng:** không tăng quá 20% số đỉnh của chunk địa hình. Mức Thấp có thể dùng bản đơn giản nhưng vẫn không răng cưa.
- **Ảnh** trước và sau ở đúng góc nhìn của Anh NiK, ở mức đồ họa Thấp và Cao.

## 5. Nhìn từ xa bị cắt xéo, mất nửa trên màn hình
**Hiện tượng (ảnh 4):** zoom ra xa thì chỉ còn một mảnh địa hình hình tam giác ở giữa. Nửa trên màn hình chỉ có màu trời, mất hẳn đất và biển.

**Nguyên nhân có thể:**
- `farClipPlane` bị giới hạn (`XCityBootstrap.InfoView.cs`, khoảng dòng 50–63: `horizonFar` tối đa 380–500 m) trong khi khoảng cách camera lớn hơn;
- các trang chunk địa hình và đường V2 (`RibbonChunkPages`, `TerrainChunkRendererV2`) chỉ dựng trong bán kính quanh điểm nhìn, nên phần xa không có mesh;
- frustum culling dùng bounds sai.

**Sửa:**
- `farClipPlane` và sương mù tính theo **khoảng cách camera + độ cao**, đủ để thấy toàn bộ phần bản đồ trong khung hình ở mức zoom xa nhất.
- Phần xa dùng LOD thô:
  - địa hình bằng `FarBlock` hoặc một mesh toàn bản đồ độ phân giải thấp;
  - biển bằng mặt phẳng `Ocean` (đã có).
- Giới hạn zoom ra để không lộ mép bản đồ, hoặc cho mép bản đồ hòa vào biển hay sương mù.
- **Giữ hiệu năng:** ở zoom xa, mức Thấp vẫn ≥ 30 FPS. Ghi số draw call và số đỉnh trước và sau.
- **Ảnh** ở zoom xa nhất trên 2 cỡ màn hình, trên bản đồ Classic và bản đồ Quần đảo.

## 6. Kiểm tra lại sau khi sửa
- Chạy cảnh chụp Unity cho mọi bảng thao tác đã thu gọn, nút giao đã sửa, bờ biển, và zoom xa.
- Liệt kê trong PR những gì cần Anh NiK thử lại trên máy.

## Ràng buộc
- Hai lệnh sau phải đạt, CompileCheck cả hai chế độ, `verify-unity-meta.py` đạt, CI x64 và ARM64 xanh, build APK và IPA chạy được:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Không đổi định dạng save V2. Nếu nút giao hoặc bờ biển đổi dữ liệu dẫn xuất, dựng lại khi tải.
- Thành phố mẫu và hash benchmark: nếu đổi thì ghi lý do.
- Không cấp phát bộ nhớ trong mỗi khung hình. Không dùng LINQ. Chữ tiếng Việt đặt trong `UiText.cs`.
- Không sửa shader ngoài phạm vi mục 4, và không sửa hình dạng do các mesh factory dựng.
