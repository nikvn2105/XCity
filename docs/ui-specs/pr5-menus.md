# PR 5: menu chính, tạo thành phố, lưu, bản đồ vùng

Đơn vị là điểm iPhone. Kiểu chữ, màu và bo góc lấy từ `XCityTokens.uss`. Kiểu riêng của các màn này nằm trong `XCityMenus.uss`.

## Chung
- Menu nằm trong `TopSafe`, nên tránh tai thỏ và thanh home. Hộp thoại và lớp phủ tối nằm trong `Top`, phủ cả màn hình.
- Mọi nút cao 44, nút biểu tượng 44×44. Chữ trên nút không xuống dòng.
- Lớp phủ mờ dần trong 200 ms. Khung kính trượt lên 12 điểm, kiểu ease-out.
- Trong Unity 2022, mọi canvas uGUI đều vẽ đè lên UI Toolkit, kể cả lớp `Top`.
  - Vì vậy menu, bản đồ vùng và hộp phá sản phải ẩn HUD cũ trong lúc đang mở.
  - Lớp `Top` lại được nhận chạm trước uGUI. Màn cài đặt vẫn là uGUI, nên khi cài đặt mở thì menu tạm ẩn, để chạm không lọt xuống menu.

## Màn chính
- Lề 12 trên dưới, 16 trái phải. Hai khối bám đáy màn hình. Phần giữa và nửa trên để trống cho thành phố và thông báo nổi.
- Bên trái là bảng kính rộng 248:
  - logo 216×60;
  - các nút Tiếp tục (chính, chỉ hiện khi có bản lưu), Thành phố mới (là nút chính khi chưa có bản lưu), Tải thành phố, Thành phố mẫu, Cài đặt;
  - mỗi nút có biểu tượng bên trái, chữ 14, cách nhau 4.
- Bên phải là cột rộng 296 với hai thẻ kính, cách nhau 8:
  - thẻ "Thành phố gần nhất": tên cỡ 15, quá dài thì cắt bằng dấu ba chấm; dòng số liệu; nút vào thành phố;
  - thẻ "Thông báo": lời nhắc, màu cảnh báo khi có lỗi; số phiên bản; nút Nhật ký lỗi.

## Chọn ô lưu
- Rộng tối đa 960, đặt giữa màn hình.
- Đầu trang gồm nút Quay lại, tiêu đề cỡ 22 kèm dòng thông báo bên dưới, và nút Thành phố mẫu.
- Ba thẻ kính chia đều chiều ngang, cách nhau 8. Mỗi thẻ gồm:
  - tên và số ô lưu;
  - nút Đổi tên và Xóa, chỉ hiện khi đang tải thành phố;
  - phần tóm tắt;
  - một nút cuối thẻ: Tải, Tạo, hoặc Ghi đè (màu nguy hiểm).

## Hộp thoại
- Hộp thường rộng 340. Hộp tạo thành phố rộng 600:
  - bên trái là ảnh địa hình 156×156 và các số liệu bên dưới;
  - bên phải là ô tên, 6 kiểu bản đồ xếp 2 hàng × 3, và hàng mã bản đồ kèm nút Ngẫu nhiên;
  - hàng nút dưới cùng có Thử nghiệm ở bên trái, Hủy và Tạo ở bên phải.
- Ô tên cao 44, viền 1, khi đang gõ thì viền đổi sang màu nhấn. Khi bàn phím che ô tên, hộp thoại được đẩy lên để ô tên nằm cách mép trên bàn phím 8 điểm. Hộp không bao giờ bị đẩy lên quá mép trên vùng an toàn.
- Hộp phá sản chỉ có một nút: Thành phố mới.

## Bản đồ vùng
- Bảng kính cao 86% màn hình, tối đa 600, để không đè lên thanh home.
- Ảnh bản đồ vuông, cao bằng bảng.
- Cột bên phải rộng 168: tiêu đề, nút đóng, lời nhắc "Chạm vào bản đồ để đến nơi đó".
- Chạm vào bản đồ thì camera bay tới điểm đó và bảng đóng lại.
