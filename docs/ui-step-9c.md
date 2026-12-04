# Đối chiếu tính năng bước 9c

| Tính năng | Trước | Sau | Kiểm tra |
| --- | --- | --- | --- |
| Tiếp tục và tải | Menu mở bản lưu gần nhất hoặc ô được chọn | Ô lưu đưa tên, dân số, ngân sách và ngày lên trước thao tác tải | Preview kiểm tra trạng thái nút và mở luồng tải lỗi |
| Lỗi tải #99 | Thử bản chính, rồi bản dự phòng. Nếu cả hai không dùng được thì báo lỗi trong menu | Giữ nguyên thứ tự tải, câu lỗi và trạng thái ở menu | Preview chọn ô lỗi. Test CitySave kiểm tra khôi phục từ bản dự phòng |
| Xóa ô lưu | Hỏi trước khi xóa bản chính và bản dự phòng | Hộp thoại có Hủy bên trái và Xóa bên phải | Preview bấm Hủy rồi bấm Xóa |
| Đổi tên | Tên có thể nhập khi tạo thành phố | Ô đã lưu có nút Đổi tên. Đổi tên giữ tiến độ, thời điểm lưu và bản dự phòng hiện có | Preview đổi tên ô đang có dữ liệu. Test CitySave đổi tên từ bản dự phòng khi bản chính bị lỗi |
| Tạo thành phố và Thử nghiệm | Chọn ô, tên, kiểu bản đồ, mã và chế độ Thử nghiệm | Giữ đủ tùy chọn. Nút Tạo hoặc Ghi đè nằm bên phải | Preview mở hộp thoại và bật Thử nghiệm |
| Thành phố mẫu | Có ở menu chính và màn hình ô tiêplưu. Hỏi trước khi ghi đè ô cuối | Giữ cả hai lối vào và hộp thoại ghi đè | Preview mở hộp thoại và đọc dữ liệu thành phố mẫu |
| Nhật ký lỗi và sao chép | Tab Trò chơi có nút xem, sao chép và xóa nhật ký | Nút Cài đặt từ menu chính vẫn mở được các thao tác nhật ký | Preview mở trình xem và kiểm tra sự hiện diện của nút Sao chép |
| Phá sản rồi tạo thành phố mới | Mở lại menu và chọn ô tạo thành phố | Dùng cùng hộp thoại UiKit và giữ luồng chọn ô | Preview bấm Thành phố mới từ hộp thoại phá sản |
| Thông tin công trình | Xem chi tiết và thao tác theo loại công trình | Tiêu đề và nội dung ở trên, thao tác công trình ở cuối bảng | Preview chọn một ô nhà ở và kiểm tra nút nằm trong bảng |
| Tuyến xe buýt, metro, tàu hỏa, phà | Có tạo tuyến, hủy tuyến đang vẽ, chọn và xóa tuyến. Metro và tàu hỏa chuyển qua lại được | Bốn bảng dùng chung vị trí tiêu đề, nút đóng, điều hướng và nút tạo tuyến | Preview mở cả bốn bảng và kiểm tra bố cục. Test mô phỏng tiếp tục kiểm tra dữ liệu tuyến |
| Bàn phím khi nhập tên ngang | Bàn phím có thể che ô nhập | Dialog dịch lên theo `TouchScreenKeyboard.area` lúc ô tên có focus | Preview kiểm tra bằng vùng bàn phím mô phỏng. Kiểm tra bàn phím iOS cần iPhone thật |

Cờ `-xcityManagementPreview` chụp các màn hình ở 1560×720 và 1024×768.
