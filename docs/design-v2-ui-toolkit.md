# Thiết kế: dựng lại toàn bộ giao diện XCity bằng UI Toolkit

Trạng thái: **đã duyệt**. Kế hoạch PR 1: `docs/plan-v2-ui-toolkit-pr1.md`. Bản mẫu: https://claude.ai/artifact/T7g6QJXQL1M8YSKuFzcJm6 (chỉ Anh NiK mở được, nên tài liệu này ghi đủ thông số để làm mà không cần xem bản mẫu).

## 1. Vì sao làm
Anh NiK thấy giao diện hiện tại thô. Khi xem ảnh chụp CI (điện thoại và iPad), em thấy các nguyên nhân sau:
- **Không có điểm nhấn.** Thanh trên, thanh xây dựng, hộp thoại đều cùng một kiểu hộp xám đậm, cùng độ nổi.
- **Thanh trên chật.** Có hơn 15 mục ngang hàng nhau. R/C/I/O hiện bằng ô chữ cái tiếng Anh.
- **Cụm camera trông như công cụ dev.** Nút SloMo, cần lái và 2 thanh trượt chiếm cả một góc, và bị bảng thông tin đè lên.
- **Chữ:**
  - chỉ có một file font nét thường, nên chữ đậm là Unity làm đậm giả (33 chỗ);
  - phần lớn nhãn bật chế độ tự co chữ (`resizeTextForBestFit`), nên cùng một loại nhãn mà mỗi chỗ một cỡ.
- **Quá nhỏ trên điện thoại.** Canvas co theo chiều ngang 1280. Trên iPhone 12, nút chỉ khoảng 29pt (Apple khuyên 44pt), chữ nhỏ khoảng 10pt, chữ phụ khoảng 8,6pt.
- **Màu viết thẳng trong code.** Có 31 chỗ ghi màu trực tiếp, không lấy từ `UiTheme`.
- **Lộ thông tin nội bộ.** Bảng thông tin hiện mã "#666:1" và có ô biểu tượng rỗng. Câu nhắc còn dùng từ "ô" của bản lưới cũ.

Đã có một đợt làm lại giao diện trước đây (`docs/codex-ui-overhaul.md`). Đợt đó lo bố cục và bộ nút dùng chung, chưa lo phần nhìn. Lần này làm cả hai.

## 2. Mục tiêu, không làm, phản mục tiêu
**Mục tiêu**
- Giao diện tối, kính mờ, tinh tế, có một màu nhấn. Thành phố là nhân vật chính.
- Toàn bộ giao diện viết lại bằng UI Toolkit: màn chơi, công cụ, bảng thông tin, chọn công trình, menu, hộp thoại, cài đặt, thống kê, ngân sách, chính sách, quận, hướng dẫn.
- Đủ to để bấm trên iPhone 12: nút ít nhất 44pt, chữ ít nhất 11pt.

**Không làm**
- Không đổi luật mô phỏng, không thêm tính năng mới. Chỉ đổi cách trình bày.
- Không làm màn hình dọc, giao diện sáng, hay tiếng Anh.

**Phản mục tiêu** (làm xong mà dính một điều dưới đây là hỏng)
- FPS trên iPhone 12 ở mức Thấp và Trung bình tụt xuống dưới 30.
- Phần giữa màn hình bị che nhiều hơn bây giờ.
- Một bảng hay một thanh nửa cũ nửa mới. Mỗi lần chuyển phải chuyển trọn bảng hoặc thanh đó. Bảng cũ nằm cạnh thanh mới trong lúc chuyển thì chấp nhận được (xem mục 7).
- Hiện tên enum, chữ tiếng Anh, hay mã nội bộ cho người chơi.
- Nhìn như bộ giao diện mua sẵn, hoặc chép hình ảnh của CS2.

## 3. Ràng buộc
- Unity 2022.3.47f1. Giao diện dựng bằng code C# như bây giờ. Mọi chữ lấy từ `UiText.cs`.
- `Tests/XCity.CompileCheck` biên dịch với thư viện Unity **2021.3** (NuGet). Chỉ dùng API UI Toolkit đã có ở 2021.3. Nếu buộc phải dùng API của 2022, nâng thư viện tham chiếu trong cùng PR đó.
- Không cấp phát bộ nhớ trong mỗi khung hình. Chỉ đổi chữ khi giá trị thay đổi, không dựng lại cây giao diện mỗi khung hình.
- Chỉ màn hình ngang, có tính vùng tai thỏ. Hai cỡ chuẩn để chụp ảnh: điện thoại 19.5:9 và iPad 4:3.
- Mọi file asset mới phải có `.meta` (kiểm bằng `python3 .github/scripts/verify-unity-meta.py`).
- Các điều khiển dựng sẵn của UI Toolkit (ô nhập chữ, thanh cuộn, thanh trượt) cần một file theme `.tss` khi chạy trong game. Chỉ tạo `PanelSettings` bằng code mà không có theme thì các điều khiển này mất hình dáng, ví dụ thanh trượt và thanh cuộn không nhìn thấy. Có thể tự viết đủ USS cho chúng để thay theme.
- Biểu đồ thống kê không dùng được `Painter2D`, vì API này mới có từ 2022.1. Vẽ bằng `generateVisualContent` với API có ở 2021.3.
- Đợt 0+1 của Codex (khuôn viên và phần mở rộng) đụng tới bảng thông tin và thanh chọn công trình. Hai màn này làm sau khi đợt đó gộp (đã gộp ở PR #216).

## 4. Cách làm đã cân nhắc
1. **Làm mới phần nhìn trên nền uGUI hiện có, rồi sắp lại bố cục từng màn.** Rủi ro thấp, thấy kết quả sớm. Khuyết điểm: làm kính mờ và hiệu ứng tốn công hơn. (Em khuyên cách này.)
2. **Viết lại bằng UI Toolkit, kiểu HTML/CSS.** Tách rõ phần nhìn (USS) khỏi code, về lâu dài chỉnh dễ hơn. Khuyết điểm: phải viết lại khoảng 12.700 dòng, làm lại phần phân biệt chạm giao diện với chạm bản đồ, và lâu mới thấy kết quả.
3. **Mua bộ giao diện có sẵn.** Đã loại, vì nhìn giống trăm game khác mà vẫn phải nối lại từ đầu.

**Anh NiK chọn cách 2.** Đã chấp nhận các rủi ro: mất vài tuần, phải làm lại phần chạm, và đụng vào việc Codex đang làm.

## 5. Phần nhìn đã chốt
Phong cách tối, kính mờ, bố cục A (đảo nổi), màu nhấn xanh ngọc. Đơn vị dưới đây là pt, đo trên iPhone 12 nằm ngang (844×390pt).

**Màu**
| Vai trò | Giá trị |
|---|---|
| Nền kính (đảo, thanh) | `rgba(12,18,26,.64)`, bảng lớn `.70` |
| Viền kính | `rgba(255,255,255,.10)` 1pt, vệt sáng mép trên `rgba(255,255,255,.08)` |
| Bóng | đen 28%, lệch xuống 8, nhòe 24 (UI Toolkit không có bóng đổ, dùng ảnh 9 mảnh) |
| Chữ chính / chữ phụ | `#F3F6F8` / `#C9D3DA`. Không làm chữ phụ bằng cách giảm alpha |
| Nhấn | `#3CCFC0`. Nền nhấn nhạt: nhấn 20%. Chữ trên nền nhấn: `#0B1218` |
| Phá bỏ, lỗi | chữ `#FF9A80`, nền `rgba(255,122,89,.12)` |
| Tốt, số tăng | chữ `#6BE3A4`. Nhãn tốt: nền `rgba(107,227,164,.14)`, chữ `#8FF0BF` |
| Cảnh báo | chữ `#FFD97A`, nền `rgba(255,209,92,.14)` |
| Khu: ở, thương mại, công nghiệp, văn phòng | `#4ED37A`, `#4AA6F5`, `#F0AE3A`, `#A98BF5` |

**Chữ:** font Be Vietnam Pro (giấy phép OFL), 4 độ đậm thật: 400, 500, 600, 700. Kèm file giấy phép như `XCityIcons-LICENSE.txt`. Không làm đậm giả, không tự co chữ. Chữ quá dài thì xuống dòng hoặc cắt bằng "…".

| Dùng cho | Cỡ và độ đậm |
|---|---|
| Nhãn nút, nhãn phụ | 11, 500 |
| Chữ phụ | 12, 400 |
| Chữ thân | 13, 400 |
| Số liệu thanh trên | 14, 600 |
| Tiêu đề bảng | 15, 700 |
| Tiêu đề hộp thoại / màn | 18 / 22, 700 |

Số tiền, số dân và giờ không được nhảy độ rộng khi số thay đổi: đặt trong khung có độ rộng cố định.

**Bo góc:** đảo và bảng 14, thanh xây dựng và bảng lớn 16, nút 11, nút trong nhóm 8, nhãn tròn hết cỡ.

**Khoảng cách:** 4, 8, 12, 16.

**Chuyển động:** đổi trạng thái 150ms; bảng hiện ra hoặc trượt vào 200ms; kiểu chậm dần ở cuối.

**Biểu tượng:** kiểu nét mảnh bo tròn (gợi ý Material Symbols Rounded bản nét, giấy phép Apache 2.0). Chỉ cắt lấy các ký tự cần dùng, thay cho `XCityIcons.ttf`.

**Kính mờ:** làm nhòe thật chỉ ở mức đồ họa Cao. Mức Thấp và Trung bình chỉ dùng nền tối trong mờ. PR 1 làm thử cách làm nhòe trước. Nếu không đạt 30 FPS trên iPhone 12 ở mức Cao thì bỏ làm nhòe ở mọi mức, và báo Anh NiK.

## 6. Bố cục từng phần đã chốt
**Thanh trên** gồm 3 đảo kính, cao 44, cách mép trên 8:
- *Trái:*
  - ví + tiền (14/600), dưới là số tăng giảm (11, màu tốt hoặc lỗi);
  - vạch chia;
  - biểu tượng người + số dân;
  - vạch chia;
  - 4 cột nhu cầu (rộng 6, cao 22, màu theo khu). Chạm vào cột mở bảng nhỏ ghi tên khu bằng tiếng Việt.

  Các cảnh báo điện, nước, nước thải, kẹt xe hiện thành nhãn cảnh báo ngay dưới đảo trái.
- *Phải 1:*
  - "Ngày N" (13/600) và giờ (11, chữ phụ);
  - biểu tượng thời tiết;
  - nhóm 3 nút tốc độ (dừng, 1×, 3×), mỗi nút 36×30. Nút đang chọn có nền màu nhấn.
- *Phải 2:*
  - nút Hoàn tác (Làm lại hiện cạnh nó khi dùng được);
  - nút Lớp phủ;
  - nút Cài đặt;
  - nút "⋯" chứa: ánh sáng, theo dõi xe, âm thanh.

  Mỗi nút 40×38.
- Giữa màn hình để trống.

**Thanh xây dựng:** một đảo ở giữa đáy, cao 62, cách đáy 12.
- 8 nút 60×52, biểu tượng 20 ở trên, nhãn 11 ở dưới: Xem · Giao thông · Phân khu · Tiện ích · Dịch vụ · Công viên · Địa hình | Phá bỏ.
- "Phá bỏ" tách ra sau một vạch chia và dùng màu phá bỏ.
- Nút đang chọn có nền nhấn nhạt và chữ màu nhấn.

**Câu nhắc:** viên thuốc nhỏ (12pt) ở trên thanh xây dựng. Tự ẩn sau vài giây, hoặc khi người chơi đã làm theo.

**Cụm camera:** góc phải dưới, độ mờ 85%.
- Vòng xoay/nghiêng 76, có núm 26.
- Thanh độ cao 28×76, nằm bên trái vòng xoay; thanh thu phóng cùng cỡ nằm bên phải (Anh NiK giữ lại, 2026-12-05).
- Nút "Chậm" (thay chữ SloMo) nằm phía trên vòng xoay.
- Cả cụm ẩn khi bảng thông tin mở.

**Bảng thông tin công trình:** bên phải, rộng 252, từ dưới thanh trên tới trên thanh xây dựng, nền kính `.70`, đệm 14.
- *Đầu bảng:* ảnh công trình 44 (lấy từ ảnh thẻ công trình), tên (15/700), loại · cấp (11, chữ phụ), nút đóng.
- *Thân:*
  - thanh sức chứa (dân, học sinh, bệnh nhân…) có số "đang có / tối đa";
  - các nhãn trạng thái: có điện, có nước, nối đường, các thiếu hụt;
  - đội xe của trạm (từ PR #217): "Xe: x/y sẵn sàng" và lý do khi xe bị kẹt.
- *Chân bảng:* một nút chính màu nhấn (Nâng cấp, Xây cánh, Mở rộng…) và một nút Phá bỏ nhỏ.
- Không hiện mã nội bộ.
- Công trình đang chọn có viền màu nhấn 2pt, cộng một quầng nhấn nhạt 5pt.

**Các màn còn lại** (chọn công trình, thanh duyệt đường, menu, hộp thoại, cài đặt, thống kê, ngân sách, chính sách, quận, hướng dẫn) chưa có bản mẫu. Anh NiK không cần xem trước (2026-12-05): người làm tự dựng, dùng đúng màu, chữ, bo góc ở trên, rồi ghi thông số chính vào mục 6b.

## 6b. Thông số các màn tự dựng
Ghi dần theo từng PR.

**PR 2, màn chơi** (`XCityHud.uss`, `XCityBootstrap.Hud.cs`; đơn vị là pt):
- Thanh trên cách đỉnh 8, cao 44. Hàng nhãn cảnh báo cách đỉnh 58, nhãn cao 28. Nhãn "Dừng theo dõi" và nút bắt dính đường nằm chung hàng này để thanh trên vừa bề ngang iPhone (~750pt).
- Thông báo: lớp trên (`TopSafe`), cách đỉnh 58, rộng 340, tối đa 3 cái, 5 giây (8 giây nếu chạm để bay tới chỗ đó), mờ dần 200ms.
- Bảng nhỏ (nhu cầu, menu "⋯"): cách đỉnh 58; bên trái rộng 240, bên phải rộng 220. Chạm ra ngoài thì đóng.
- Câu nhắc cách đáy 82, tự ẩn sau 4 giây; ẩn khi đang mở bảng chọn công trình.
- Cụm camera: cách phải 8, cách đáy 82, rộng 148 (thanh 28, vòng 76, thanh 28, khe 8).
- Bảng uGUI chưa chuyển tránh HUD bằng `BuildBarTop`, `BuildPickerBottom`, `BuildPanelRightInset`, `HudSecondaryTop`, đổi pt ra đơn vị canvas bằng `HudFormat.CanvasUnits`.
- Tạm thời tới PR 3/4: thanh xây dựng ẩn khi thanh duyệt uGUI mở; cụm camera ẩn khi bảng thông tin uGUI mở.
- Nút trên thanh xây dựng chỉ có biểu tượng và nhãn; ảnh nhóm công trình cũ không dùng nữa.

**PR 3, thanh duyệt công cụ** (`XCityHud.uss`, `XCityBootstrap.Hud.cs`):
- Bảng kính cách trái 8pt và cách đáy 82pt. Bảng rộng tối đa 448pt hoặc 74% vùng an toàn, nằm trên thanh xây dựng và chừa cụm camera.
- Báo giá và trạng thái tự xuống dòng. Các nút Hủy, tùy chọn và Xác nhận có vùng chạm tối thiểu 44pt. Thanh độ cong và các tùy chọn sửa đường nằm trên hàng riêng.
- Khi chọn tuyến, bảng hiện ngay sau điểm dừng đầu tiên. Nút tạo tuyến chỉ bật khi tuyến hợp lệ và đủ tiền. Với đường ống, nút Hủy có ngay ở điểm nối đầu, rồi chuyển vào bảng khi đã báo giá.

**PR 4, bảng thông tin và thẻ công trình:**
- Bảng kính rộng 252pt, cách rìa phải 8pt, nội dung cuộn dọc. Hàng đầu có ảnh 44pt, tên, loại, cấp và nút đóng.
- Bảng hiển thị thanh dân cư hoặc khối mở rộng khi công trình có sức chứa tương ứng, kèm trạng thái kết nối và đội xe. Cụm camera dịch qua trái khi bảng mở.
- Bộ chọn dùng thẻ rộng 152pt, cuộn ngang và nhớ vị trí theo nhóm. Nút thông tin trên mỗi thẻ mở giá, chi phí duy trì và điều kiện xây dựng.

## 7. Cách chuyển đổi
- **Thay dần từng màn, không có công tắc bật/tắt giao diện mới.** Game mới mở thử nghiệm, chưa phát hành, nên chấp nhận giao diện cũ và mới cùng tồn tại trong vài tuần. Ví dụ: từ PR 2 tới PR 4, bảng thông tin cũ sẽ mở trên màn chơi mới. PR nào chuyển màn nào thì xóa luôn code uGUI của màn đó.
- **Thử trên máy thật:** CI không đo được FPS trên điện thoại. Anh NiK không cần thử trước khi gộp (2026-12-05): CI xanh và ảnh chụp CI đạt là gộp. FPS và độ dễ bấm Anh NiK báo sau khi chơi bản đã gộp.
- **Phân biệt chạm giao diện với chạm bản đồ:**
  - hiện nay dùng `_hudRaycaster` (uGUI);
  - trong lúc chuyển, mọi chỗ cần hỏi "ngón tay có đang trên giao diện không" phải gọi một hàm chung, kiểm cả hai hệ;
  - khi xong hết thì bỏ phần uGUI.
- **Bản chụp xem trước** (`*Preview.cs`, `GridlessEvidence`) chuyển theo từng màn để CI vẫn chụp được ảnh làm bằng chứng.
- **Hai lớp UI Toolkit** (`XCityUiRoot`, thêm 2026-12-05):
  - `Root`/`Safe` vẽ dưới mọi canvas uGUI: thanh HUD của màn chơi;
  - `Top`/`TopSafe` vẽ trên mọi canvas uGUI: thông báo, và các màn che màn chơi (menu, cài đặt, ngân sách, thống kê…) để phần uGUI cũ còn sót không đè lên;
  - tiếng bấm cho mọi nút UI Toolkit đi qua `XCityUiRoot.ButtonClicked`, không tự gắn riêng.
- **Ảnh chụp CI:** `.github/workflows/ui-evidence.yml` chụp mọi màn ghi trong `.github/ui-evidence-screens.txt` ở cỡ điện thoại 2000×923 và iPad 1120×840. PR nào đổi màn nào thì thêm dòng của màn đó.

## 8. Chia PR (thứ tự đề xuất)
1. **Nền:**
   - tạo `UIDocument` và `PanelSettings` bằng code; tính tỉ lệ sao cho trên iPhone 12 một đơn vị bằng khoảng 1pt, và trên iPad không nhỏ hơn về kích thước thật;
   - bộ màu, chữ, bo góc viết bằng USS;
   - font Be Vietnam Pro và bộ biểu tượng mới;
   - các thành phần dùng chung: nút, nút biểu tượng, nhóm nút tốc độ, đảo/bảng kính, nhãn, thanh tiến độ, hộp thoại;
   - hàm chung phân biệt chạm giao diện với chạm bản đồ;
   - làm thử kính mờ.

   Trang trưng bày thành phần đã bỏ (2026-12-05).
2. **Màn chơi:** thanh trên, thanh xây dựng, câu nhắc, cảnh báo, cụm camera.
3. **Công cụ:** thanh duyệt đường, công cụ giao thông công cộng, đường ống.
4. **Bảng thông tin và chọn công trình**, sau khi đợt 0+1 của Codex gộp.
5. **Menu chính, tạo thành phố, chỗ lưu, bản đồ thế giới.**
6. **Cài đặt, thống kê (biểu đồ), ngân sách, chính sách, quận.**
7. **Hướng dẫn, màn giới thiệu, thông báo, nhật ký lỗi.** Xóa `UiTheme`, `UiKit`, `NotoSans-Regular.ttf`, `XCityIcons.ttf` cũ.

**Mỗi PR phải đạt:**
- `dotnet test Tests/XCity.Simulation.Tests`;
- `dotnet build Tests/XCity.CompileCheck` (cả chế độ `-p:CapturePreview=true`);
- `verify-unity-meta.py`;
- bước biên dịch Unity trên CI;
- ảnh chụp điện thoại và iPad;
- không cấp phát bộ nhớ mỗi khung hình;
- ghi rõ những gì chưa kiểm.

Logic thuần (định dạng số và giờ, chia cột nhu cầu, tính bố cục vừa màn hình) viết C# thuần, có test xUnit.

## 9. Để người làm tự quyết
- Cách chia file USS và C#, hình dạng hàm của các thành phần.
- Cách tính tỉ lệ `PanelSettings`, miễn đạt mức nút 44pt và chữ 11pt ở trên.
- Cách làm nhòe kính, miễn giữ đúng mức FPS.
- Vị trí cụ thể trên iPad, miễn giữ bố cục đảo nổi và giữa màn hình để trống.
