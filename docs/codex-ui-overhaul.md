# Bàn giao: làm lại giao diện và công cụ xây dựng XCity (9 PR)

Anh NiK đã chốt bản thiết kế. Tài liệu này gom toàn bộ việc, chia thành 9 PR, **làm tuần tự** (PR 1 và PR 2 làm song song được). Mỗi PR mở từ `main` mới nhất, và **chỉ gộp khi Anh NiK đồng ý**.

## 0. Quyết định đã chốt
- **Ảnh thẻ công trình:** workflow `preview-screenshots.yml` chụp sẵn rồi ghép thành một **atlas** (một ảnh lớn) đưa vào repo. Không render khi chạy game.
- **Xác nhận khi xây:** mặc định mọi thao tác đặt tay đều phải bấm **Xây/Áp dụng**. Trong Cài đặt → Trò chơi có công tắc **"Xây nhanh"**: bật thì đường thẳng xây luôn khi nhấc tay.
- **Màn hình:** game đã khóa xoay ngang (`allowedAutorotateToPortrait: 0`), nên mọi bảng thiết kế cho màn hình **ngang**.
- **Phong cách:** lấy cảm hứng CS2 ở cách phân nhóm, thẻ công trình và bản xem trước, nhưng XCity có bố cục, màu sắc và bộ biểu tượng riêng. Không sao chép hình ảnh của CS2.

## Ràng buộc chung (mọi PR)
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
  CI GitHub cũng phải xanh.
- **Golden `UtilityPerfTests` không đổi.** Các PR này là giao diện, không sửa luật mô phỏng.
- **Save cũ phải tải được.** Nếu đổi dữ liệu save thì tăng schema và lưu thưa. **Mảng null và mảng rỗng phải coi như nhau**, vì `JsonUtility` trên máy thật biến null thành `[]`; kiểm bằng `UnityJsonSaveTests.LikeJsonUtility`.
- **Hiệu năng:** không cấp phát bộ nhớ trong mỗi khung hình. Giao diện không dựng lại layout mỗi khung hình. iPhone 11 ở mức Thấp và Trung bình phải đạt ≥ 30 FPS.
- **Chữ:** mọi chữ trên giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- **Màu, cỡ chữ, vùng chạm:** dùng `UiTheme`. Vùng chạm nhỏ nhất là `UiTheme.MinTouch`. Bản đồ tính theo `_safeAreaRoot`, có tính vùng tai thỏ.
- **Mỗi PR phải có ảnh chụp màn hình** từ workflow preview, ở màn hình ngang 2 cỡ: điện thoại 19.5:9 và iPad 4:3. Giao diện không viết test tự động được, nên **ảnh là bằng chứng chính**. Ghi rõ những gì **chưa kiểm tra**.
- Logic thuần (tính nhánh, chia lô, chọn mẫu, bố cục thẻ) viết C# thuần, có test xUnit.
- **Mỗi PR chỉ làm việc của mình.** Không sửa lan sang mục khác cho gọn.

---

## PR 1. Gộp công cụ Lối ra/vào cao tốc (`codex/unified-ramp-tool`)
**Hiện trạng:** `BuildTool` có 4 công cụ: `ExitRamp`, `EntranceRamp`, `FreeExitRamp`, `FreeEntranceRamp`. Code liên quan: `XCityBootstrap.PresetRamps.cs`, `XCityBootstrap.PresetRampPreview.cs`, `XCityBootstrap.Preview.cs`, nhánh 3 điểm của #115, sửa trên điện thoại và nối đầu đường cụt của #120.

**Việc làm:**
1. **Chuyển Cao tốc vào nhóm Đường bộ.** Trên thanh xây dựng chỉ còn **một** công cụ "Lối ra/vào cao tốc". Bỏ 4 nút cũ. Không xóa giá trị enum cũ nếu có code hoặc save còn dùng tới.
2. **Chọn hai điểm:**
   - chạm cao tốc trước thì là **lối ra**; chạm đường địa phương trước thì là **lối vào**;
   - game tự nhận chiều xe và chọn làn nối phù hợp.
3. **Tự dựng hình nhánh:**
   - đường đích **vuông góc**: nhánh bo cong rồi nhập xuôi chiều;
   - **đường gom song song**: nhánh uốn chữ S, nối vào làn gần nhất có chiều phù hợp;
   - **cao tốc trên cao**: tự tính dốc lên hoặc xuống, đưa nhánh về đúng cao độ **trước khi** nhập làn.
4. **Xem trước:** dựng mô hình 3D bán trong suốt của toàn nhánh, gồm mặt đường, đoạn dốc, mũi tên chiều xe và giá xây.
   - Người chơi đổi được điểm nối.
   - Thanh **Độ cong** chỉnh nhánh ôm sát hơn hoặc vòng rộng hơn. Khi kéo thanh, hai điểm nối và chiều xe giữ nguyên.
   - Nút **Tự động** đưa nhánh về phương án ban đầu.
5. **Báo lỗi:** tô đỏ đúng đoạn lỗi và ghi lý do, ví dụ "Đường một chiều ngược hướng", "Thiếu chiều dài để xuống dốc", "Nhánh vướng công trình". Chỉ thi công khi bấm **Xây**.

**Lưu ý:**
- Nhánh và nút giao trong **save cũ** (cả nhánh đặt sẵn lẫn nhánh 3 điểm) phải tải được và chạy như cũ. Có test cho việc này.
- Thanh Độ cong thay cho điểm giữa của nhánh 3 điểm (#115). Hãy lưu nhánh theo dạng mà dữ liệu cũ vẫn đọc được.
- **Ca khó cần test:** hai đầu đều là đường một chiều; chạm trúng ô đang là nhánh; chạm đầu đường cụt (#120); khi cùng lúc có nhiều làn hợp lệ.
- **Ưu tiên thử nối vào đầu đường cụt:** thao tác chọn điểm, rồi kiểm tra xe chạy đúng chiều sau khi xây.
- **Test bắt buộc:**
  - nhận đúng lối ra hay lối vào theo điểm chạm đầu tiên;
  - nhánh chữ S nối đúng chiều;
  - kéo Độ cong không đổi hai đầu nút;
  - nối ngược chiều thì bị từ chối;
  - xe chạy đúng chiều qua nhánh;
  - save cũ tải được.

## PR 2. Camera (`codex/camera-controls`), làm song song với PR 1 được
**Hiện trạng:** `XCityBootstrap.CameraTouch.cs` có `CameraJoystickSize = UiTheme.MinTouch * 2f + 12f`, `RotateStepSpeed`, `PitchStepSpeed`, `CameraTurnScale` (SloMo = 1, còn lại theo `_cameraSensitivity`). Ngoài ra có `XCityBootstrap.CameraHeight.cs`.

**Việc làm:**
1. Cần lia góc camera bên phải **to hơn khoảng 25%**, cả hình lẫn vùng chạm.
2. **Tốc độ xoay ngang và nghiêng gấp đôi** ở chế độ thường. **SloMo giữ nguyên** tốc độ cũ.
3. Ba điều khiển có **độ nhạy riêng**: lia góc camera, kéo bản đồ, cần độ cao. Lưu bằng `PlayerPrefs`. Thanh chỉnh độ nhạy sẽ được đưa vào Cài đặt ở PR 9; trong PR này chỉ cần biến và giá trị mặc định.
4. Cụm điều khiển camera **giữ vị trí ổn định** khi mở bảng xây dựng: không nhảy chỗ, không bị bảng che.

**Lưu ý:**
- Không làm hỏng chế độ theo dõi xe hay góc nhìn tài xế (#87).
- Thử trên máy thật xem nhanh gấp đôi có quá không, và ghi kết quả vào PR.

## PR 3. Bộ thành phần giao diện dùng chung (`codex/ui-kit`)
Đây là nền cho mọi PR giao diện sau. **PR này không đổi bố cục màn hình nào**, chỉ tạo bộ thành phần, rồi thay thử ở 1–2 chỗ nhỏ để chứng minh dùng được.

**Việc làm:**
- **Bộ thông số trong `UiTheme`:** cỡ chữ (tiêu đề, thân, chú thích), khoảng cách, bo góc, vùng chạm, màu nền bảng, và màu trạng thái (hợp lệ, lỗi, cảnh báo, đang chọn, khóa).
- **Các thành phần dựng sẵn**, mỗi loại một hàm tạo:
  - nút chính (Xây, Áp dụng, Lưu), nút phụ (Hủy), nút biểu tượng kèm chữ (Xoay, Hủy, Xây);
  - thẻ công trình: ảnh, tên, kích thước, giá, trạng thái khóa kèm điều kiện mở khóa;
  - thanh trượt có nhãn;
  - hộp thoại xác nhận;
  - **"Vùng thao tác"**: một chỗ cố định trên màn hình chứa Hủy / Chỉnh hoặc Xoay / Xây. Nút xác nhận chỉ bật khi phương án hợp lệ.
- Quy ước vị trí: **nút chính luôn ở góc phải dưới** của bảng hoặc vùng thao tác, Hủy nằm bên trái nó.

**Lưu ý:** dùng `Image`/`Text` của uGUI như code hiện tại. Không thêm thư viện UI ngoài.

## PR 4. Thanh công cụ mới (`codex/build-bar-v2`)
**Hiện trạng:** `XCityBootstrap.BuildBar.cs` (`SetupBuildBar`, `_buildCategories`, `BuildOption`, `ModelOption`). Thanh hiện đã cuộn ngang được (#69).

**Việc làm:**
1. Nút **Xem / Di chuyển** luôn ghim ở đầu bên trái, kể cả khi đổi tab hay cuộn. Khi đang xem trước, bấm nút này để điều khiển camera, rồi quay lại chỉnh tiếp mà **không mất bản xem trước**.
2. Thứ tự nhóm sau nút ghim: **Giao thông → Khu xây dựng → Tiện ích → Dịch vụ → Công viên → Địa hình**.
   - **Giao thông:** Đường bộ (có Cao tốc và công cụ Lối ra/vào của PR 1), Xe buýt, Đường sắt, Metro, Đường thủy.
   - **Khu xây dựng:** Nhà ở, Thương mại, Công nghiệp, Nông nghiệp.
   - **Tiện ích:** Điện, Nước sạch, Nước thải, Rác.
   - **Dịch vụ:** Giáo dục, Y tế, Công an, Cứu hỏa, Hành chính.
   - **Công viên:** công viên, quảng trường, cây xanh.
   - **Địa hình:** nâng đất, hạ đất, san phẳng.
3. Công cụ cơ bản đứng trước. Công cụ hay dùng cùng nhau đặt cạnh nhau, ví dụ **Ray → Ga khách → Ga hàng → Bãi container**.
4. Danh sách thẻ **cuộn ngang**, và **thu gọn sau khi chọn** công trình để bản đồ rộng ra. Mở lại thì về đúng vị trí đang xem.
5. Lớp phủ bản đồ (đang nằm trong nhóm Bản đồ) chuyển sang **một nút lớp phủ** ở HUD. Phần HUD làm ở PR 9; trong PR này giữ một nút tạm.

**Lưu ý:**
- Không mất công cụ nào khi sắp xếp lại. Đối chiếu danh sách công cụ trước và sau, ghi vào PR.
- Nhóm "Hành chính" hiện có thể chưa có công trình nào. Nếu nhóm trống thì ẩn nhóm.
- Hướng dẫn chơi (tutorial) đang trỏ tới vị trí nút cũ. Sửa lại cho đúng.

## PR 5. Khung xem trước + xác nhận chung (`codex/preview-confirm`)
**Hiện trạng:** mỗi công cụ tự xem trước theo cách riêng (`XCityBootstrap.Preview.cs`, `ShowBuildingLotPreview`, `QuoteStrokeMarker`, phần san nền ở `XCityBootstrap.Terraform.cs`). Nhiều thao tác xây ngay khi nhấc tay.

**Việc làm:**
1. Lần chạm đầu tiên **bắt đầu xem trước**. Game chỉ xây, sửa đất và trừ tiền sau khi bấm **Xây/Áp dụng** ở Vùng thao tác (PR 3).
2. **Công trình riêng lẻ:**
   - mô hình 3D bán trong suốt, viền vùng chiếm đất, mũi tên hướng mặt tiền;
   - chạm ô khác để dời mô hình; vẫn xoay và zoom camera được;
   - công trình **không cần mặt đường** thì có nút **Xoay 90°**;
   - công trình **cần mặt đường** thì tự quay lối vào về cạnh hợp lệ; nếu có nhiều cạnh hợp lệ thì người chơi chọn mặt tiền.
3. **Đường, ray, cầu:** hiện toàn tuyến, gồm đường cong, dốc và chiều xe. Đoạn hợp lệ màu xanh. Đoạn lỗi màu đỏ, **kèm lý do cụ thể**: vướng công trình, quá dốc, thiếu kết nối, thiếu tiền.
4. **Tô khu và quét hàng loạt:** xem trước theo vùng, đánh dấu **ô hợp lệ / ô dư / ô lỗi**. Game tự chia lô và chọn mẫu theo diện tích đã tô và các mẫu đã mở khóa.
5. **"Xây nhanh"** (công tắc trong Cài đặt, mặc định tắt): bật thì **đường thẳng** xây luôn khi nhấc tay như hiện nay.

**Lưu ý:**
- Hoàn tác (undo) vẫn hoạt động sau khi bấm Xây.
- Hủy thì không trừ tiền, không đổi gì trên bản đồ.
- Ghi lý do lỗi bằng mã (enum), ví dụ đã có `LotIssue`. Phần chữ hiển thị đặt trong `UiText`.
- Bản xem trước không được rò bộ nhớ: dùng lại mesh và material, không tạo mới mỗi lần chạm.

## PR 6. Đường thẳng / cong với thanh Độ cong (`codex/curve-slider`)
**Hiện trạng:** đường cong vẽ bằng 3 chạm (`RoadSegment`, `CitySimulation.RoadSegments.cs`).

**Việc làm:**
1. Nút **Thẳng** và **Cong** nằm cạnh nhau trong bảng thao tác, hiện ngay khi chọn loại đường.
2. Ở chế độ Cong: chọn **điểm đầu và điểm cuối**, rồi chỉnh thanh **Độ cong**.
   - Vị trí giữa của thanh là đường thẳng.
   - Kéo trái hoặc phải thì đường cong về phía tương ứng.
   - Hai đầu đường giữ nguyên khi chỉnh.
3. Xem trước 3D cập nhật mặt đường, vạch làn và chỗ nối ở hai đầu. Cua quá gắt, vướng công trình hay dốc không hợp lệ thì tô đỏ đúng đoạn và báo lý do.
4. Dùng chung thanh trượt Độ cong với PR 1.

**Lưu ý:**
- Đường cong trong **save cũ** (lưu theo 3 điểm) phải tải được. Thanh Độ cong chỉ là cách nhập mới; hãy quy đổi ra điểm giữa để giữ nguyên định dạng lưu, nếu làm được.
- Cao tốc 3 ô và đại lộ 2 ô cũng phải cong được qua thanh này.
- **Test bắt buộc:** đường cong dựng từ thanh Độ cong cho cùng các ô với cách vẽ 3 chạm tương ứng; vị trí giữa của thanh cho đường thẳng; save cũ tải được.

## PR 7. Xem trước mặt đất khi nâng / hạ / san (`codex/terrain-preview`)
**Hiện trạng:** `XCityBootstrap.Terraform.cs` có chọn vùng tối đa 16×16, nút ▲/▼ chọn tầng, `TryTerraform(points, tool, levelTier)`.

**Việc làm:**
1. Hiện **mặt đất sau khi chỉnh** ngay trên bản đồ, bằng một lưới bán trong suốt, để thấy dốc, bậc và mặt bằng sắp tạo.
2. Tô màu **vùng nâng** và **vùng hạ** khác nhau, và ghi chênh lệch cao độ ở mép vùng.
3. Đổi vùng hoặc mức chỉnh thì bản xem trước cập nhật ngay.
4. Hiện chi phí. Thao tác bị chặn thì báo lý do cụ thể: vướng đường, nhà, nước, hoặc thiếu tiền.
5. Chỉ thay đổi địa hình khi bấm **Áp dụng**.

**Lưu ý:**
- Tính địa hình sau khi chỉnh bằng **cùng hàm** với lúc áp dụng thật, chỉ là không ghi vào bản đồ. Như vậy bản xem trước luôn khớp với kết quả.
- **Test bắt buộc:** chạy xem trước rồi áp dụng thì ra cùng một độ cao.

## PR 8. Icon mới + ảnh render công trình + ảnh luân phiên (`codex/build-cards-art`)
**Việc làm:**
1. **Icon:**
   - vẽ lại icon nhóm và icon công cụ cho đúng công dụng, nhìn rõ ở cỡ nhỏ;
   - icon Đường cong thấy rõ vạch làn và hình tuyến; icon Ga hàng có ray và container; Nâng, Hạ, San đất mỗi cái một dấu hiệu riêng.
   - Dùng font icon đang có (`UiTheme.IconFont`) hoặc sprite vector. Không dùng icon có bản quyền.
2. **Ảnh render thật của công trình:**
   - workflow `preview-screenshots.yml` thêm bước chụp từng mẫu từ chính mô hình XCity, với **góc nhìn và ánh sáng cố định** cho mọi mẫu cùng nhóm;
   - ga thấy sân ga và cửa ray; cảng thấy cầu bến; nút giao thấy hướng nối;
   - ghép thành **atlas** đưa vào `Assets/Resources/`, kèm một file chỉ mục mẫu → vị trí trong atlas;
   - kích thước atlas vừa phải: ô 128×128 hoặc 160×160, dùng nén ETC2/ASTC phù hợp điện thoại.
3. **Thẻ công trình:** ảnh, tên, kích thước, giá. Mẫu khóa vẫn hiện ảnh kèm điều kiện mở khóa. Công suất, bảo trì và yêu cầu kết nối nằm trong phần chi tiết.
4. **Ảnh luân phiên:** công cụ "Nhà tự động" và các công cụ tương tự đổi **mỗi giây một ảnh**, lần lượt qua các mẫu xây được theo mật độ đang chọn và theo mở khóa.
   - Chỉ ảnh đổi; tên, nút và kích thước thẻ giữ nguyên.
   - Ảnh ngừng đổi khi đóng tab hoặc thẻ cuộn ra khỏi màn hình.
5. Công cụ đang chọn có viền và nền riêng.

**Lưu ý:**
- Thêm mô hình mới thì phải chạy lại bước chụp. Ghi cách chạy vào README hoặc vào workflow.
- Ảnh luân phiên không được cấp phát bộ nhớ: chỉ đổi UV hoặc sprite trên atlas có sẵn.
- Tên mẫu nào không có trong chỉ mục thì hiện icon dự phòng, không được văng lỗi.

## PR 9. HUD, cài đặt, menu và bảng quản lý (`codex/hud-settings-v2`)
**Hiện trạng:** `XCityBootstrap.TopBar.cs`, `XCityBootstrap.Settings.cs`, `XCityBootstrap.MainMenu.cs`, `XCityBootstrap.InfoView.cs`, cùng các bảng tuyến xe buýt, metro và đường sắt.

**Việc làm:**
1. **HUD** luôn hiện tiền, dân số, thời gian và tốc độ mô phỏng.
   - Chạm tiền mở Ngân sách; chạm dân số mở Nhu cầu phát triển.
   - Cảnh báo điện, nước, giao thông chỉ hiện khi cần chú ý; chạm vào thì mở bảng chi tiết hoặc lớp phủ tương ứng.
   - Mọi lớp phủ dùng chung **một nút**.
2. **Cài đặt** chia 4 tab: **Điều khiển, Đồ họa, Âm thanh, Trò chơi**.
   - Tab Điều khiển có 3 thanh độ nhạy của PR 2.
   - Tab Trò chơi có công tắc "Xây nhanh" của PR 5.
   - Giữ nguyên các tùy chọn đang có, như mức đồ họa, FPS, âm lượng và thời tiết.
3. **Menu chính, chọn save, bảng thông tin công trình, bảng quản lý tuyến, hộp thoại xác nhận** dùng chung bố cục của PR 3. Thông tin cần để quyết định đặt lên đầu, nút thao tác chính đặt cùng một vị trí.

**Lưu ý:**
- Không mất tính năng đang có: xóa ô lưu, đổi tên, Thử nghiệm, Thành phố mẫu, Nhật ký lỗi, sao chép nhật ký... Lập danh sách đối chiếu trong PR.
- Bàn phím ảo khi đặt tên thành phố không được che ô nhập ở màn hình ngang.
- Thông báo lỗi tải save phải giữ nguyên, kể cả bản sửa của #99.

---

## Thứ tự gộp
1. PR 1 và PR 2 (song song).
2. PR 3.
3. PR 4.
4. PR 5.
5. PR 6 và PR 7 (song song được, sau PR 5).
6. PR 8.
7. PR 9.

Sau mỗi PR giao diện: Anh NiK tạo bản demo (`vX.Y.Zdemo`) để thử trên máy thật, nhất là các vùng chạm, màn hình ngang và FPS.

## Những điều dễ sai (đọc trước khi làm)
- **Save:** mảng null và rỗng phải coi như nhau; save cũ luôn phải tải được.
- **Undo:** mọi thao tác xây qua bước xác nhận vẫn phải hoàn tác được.
- **Tutorial:** đổi vị trí nút thì sửa luôn bước hướng dẫn trỏ tới nút đó.
- **Không mất công cụ hay tùy chọn** khi sắp xếp lại. Luôn có danh sách đối chiếu trước và sau.
- **Hiệu năng:** giao diện không dựng lại mỗi khung hình. Atlas ảnh nén. Bản xem trước dùng lại mesh.
- **Mỗi PR có ảnh màn hình ngang**, ghi rõ những gì chưa thử trên máy thật.
