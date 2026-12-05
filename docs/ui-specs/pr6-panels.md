# PR 6: cài đặt, ngân sách, chính sách, thống kê

Các bảng này chuyển từ uGUI sang UI Toolkit. Cách chơi giữ nguyên. Kiểu chữ, màu và khoảng cách theo `docs/design-v2-ui-toolkit.md` mục 5. Kiểu viết trong `Assets/Resources/UI/XCityPanels.uss`.

## Chung
- Mỗi bảng là một tấm kính lớn (bo 16, đệm 14) nằm giữa vùng an toàn, cách mép 8. Sau bảng có lớp tối phủ cả màn hình. Chạm vào lớp tối thì bảng đóng.
- Bảng nằm ở lớp `XCityUiRoot.Top`. Ở Unity 2022.3, canvas uGUI luôn vẽ đè lên UI Toolkit, nên khi bảng mở thì canvas uGUI tạm ẩn (trừ lúc đang xem nhật ký lỗi). Bỏ cách này khi không còn màn uGUI nào. Bảng hiện ra mờ dần và trượt lên 12 trong 200ms, kiểu chậm dần ở cuối. Đổi trạng thái mất 150ms.
- Đầu bảng cao 44: tiêu đề hoặc các thẻ, phần thêm, rồi nút đóng 44×44.
- Mọi nút và lựa chọn cao ít nhất 44. Phần dài thì cuộn bên trong bảng. Thanh trượt không nằm trong vùng cuộn để kéo không bị nhầm thành cuộn.
- Số tiền, tỉ lệ và số liệu nằm trong khung rộng cố định, căn phải.
- Tên quận dài bị cắt bằng "…".

## Cài đặt
- Rộng tối đa 700, cao tối đa 440. Đầu bảng: "Cài đặt", nút "Về menu chính" (chỉ khi đang chơi một thành phố đã lưu), nút đóng.
- Bên trái là 4 thẻ dọc: Điều khiển, Đồ họa, Âm thanh, Trò chơi. Bên phải là trang của thẻ đang chọn.
- Điều khiển: 3 thanh trượt (xoay camera, kéo bản đồ, độ cao camera), số % ở khung rộng 48.
- Đồ họa: chất lượng (4 mức), tốc độ khung hình (30/60/120 FPS) kèm dòng giải thích, hiện FPS (Tắt/Bật), xe đỗ ban đêm (Tắt/Bật). Ở mức Thấp, lựa chọn xe đỗ bị khóa và có dòng "Luôn tắt ở đồ họa Thấp".
- Âm thanh: 4 thanh trượt âm lượng.
- Trò chơi: xây nhanh (Tắt/Bật), thời tiết (Tự động/Luôn nắng), nhật ký lỗi với nút Xem, Sao chép, Xóa.
- Bộ đếm FPS vẫn là nhãn uGUI ở góc dưới trái.
- Xem nhật ký lỗi thì bảng cài đặt tạm ẩn. Đóng nhật ký thì cài đặt hiện lại.

## Ngân sách
- Rộng tối đa 800, cao tối đa 600. Đầu bảng: 3 thẻ (Ngân sách, Chính sách, Thống kê), tổng thu, tổng chi, ròng mỗi lượt (xanh khi dương, đỏ khi âm; chỉ ở thẻ Ngân sách), nút đóng.
- Hai cột cuộn chung:
  - Thu: ngân quỹ (số dư, vận hành trung bình, chi xây dựng, cảnh báo phá sản, 3 khoản chi lớn nhất), 3 dòng thuế có nút − và +, ưu đãi thuế bị mất, tiền vé, nông sản, xuất khẩu, khoản vay và nút "Vay vốn", báo cáo vận tải.
  - Chi: 16 khoản chi, kinh phí 4 dịch vụ có nút − và +.

## Chính sách
- Trái (rộng 200): danh sách quận, mỗi dòng có ô màu và tên. Quận đang chọn có nền màu nhấn nhạt.
- Phải: tên quận, rồi 2 thẻ chính sách (tên, phí, mô tả, lựa chọn Tắt/Bật).
- Chưa có quận thì hiện "Chưa có quận".

## Thống kê
- 4 thẻ số: dân số, tiền, ròng mỗi lượt, hài lòng.
- 9 chỉ số dạng lựa chọn, tự xuống dòng.
- Biểu đồ đường 30 ngày, màu nhấn, vùng dưới đường mờ dần. Trục số bên trái rộng 76, ngày ở dưới. Chạm vào biểu đồ để chọn ngày gần nhất, dòng dưới biểu đồ ghi giá trị ngày đó.
- Nút "Dân cư theo quận" mở trang nhà ở: nút quay lại, mũi tên đổi quận, tóm tắt chỗ ở và chuyển cư, các nút lý do. Chạm vào lý do thì bảng đóng và camera tới lô nhà đó.
- Cơ cấu độ tuổi: một thanh chia 3 màu (trẻ em, lao động, cao tuổi).
- Bảng quận: chạm tiêu đề cột để sắp xếp (mũi tên chỉ chiều), chạm dòng để đóng bảng và xem quận trên bản đồ.

## Ảnh kiểm tra
`.github/ui-evidence-screens.txt` chụp `settings`, `budget` và `statistics` ở cỡ điện thoại và iPad. Mỗi lần chụp kiểm tra: bảng nằm trong vùng an toàn, phần tử không tràn khỏi cha và không đè nhau, chữ không bị cắt (trừ tên quận), nút từ 44 trở lên.
