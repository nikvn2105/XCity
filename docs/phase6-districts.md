# Giai đoạn 6: quận, chính sách, thống kê, tuổi và học vấn

## Mục tiêu

Giúp người chơi quản lý thành phố trên 50.000 dân bằng quận, chính sách và số liệu theo khu vực.

## Quyết định của Anh NiK (29/11/2026)

1. Tô quận bằng cọ, kéo nhiều nét để cộng dồn. Có tẩy; tô đè sẽ chuyển ô sang quận đang chọn.
2. Ba chính sách đợt đầu: **ưu đãi thuế, phố đi bộ, phân loại rác**. Mỗi chính sách áp dụng được theo quận hoặc toàn thành phố và có phí mỗi lượt. Chưa làm cấm xe tải và đèn đường tiết kiệm.
3. Tuổi và học vấn nằm trong giai đoạn 6 nhưng làm sau cùng (6d). Thiết kế và đo riêng trước khi triển khai vì bước này làm thay đổi mô phỏng việc làm.

## Các bước

| Bước | Nội dung | Trạng thái |
|---|---|---|
| 6a | Dữ liệu quận, cọ tô/tẩy, lớp phủ và tên quận, lưu/tải | Đã gộp vào `main` (#35). Xem hướng dẫn bên dưới. |
| 6b | Ba chính sách theo quận hoặc toàn thành phố, phí mỗi lượt, bảng chính sách | Chốt luật mô phỏng, đo cân bằng rồi mới giao Codex làm giao diện. |
| 6c | Thống kê từng quận và biểu đồ 30 ngày cho dân số, tiền và hài lòng | Sau 6b. |
| 6d | Tuổi (trẻ em, đi làm, nghỉ hưu) và học vấn (không, phổ thông, đại học) | Làm sau cùng; thiết kế riêng tác động của trường học và yêu cầu học vấn của việc làm. |

## Chuẩn bị 6b

- **Ưu đãi thuế thương mại/công nghiệp:** đo tác động lên thuế thu được và nhu cầu.
- **Phố đi bộ:** đo tác động lên hài lòng, giá đất và sức chứa đường.
- **Phân loại rác:** đo lượng rác giảm so với phí mỗi lượt.
- Chưa chốt mức tác động, phí và cách phối hợp giữa chính sách quận với chính sách toàn thành phố. Đo kịch bản `Metropolis` trong `EconomyReportTests` với mọi chính sách tắt và với từng chính sách bật riêng. Khi tắt hết, kết quả mô phỏng và golden `UtilityPerfTests` phải giữ nguyên. Chỉ bắt đầu giao diện sau khi chốt luật và số liệu.

## Triển khai 6a

- Chọn **Quận** trên thanh xây dựng. Lớp phủ Quận bật ngay. **Bản đồ → Quận** mở riêng lớp phủ để xem khi dùng công cụ khác.
- Chọn **Quận mới**, hoặc chọn một quận trong danh sách. Thành phố có tối đa 16 quận. Tên ban đầu chọn theo seed bản đồ từ danh sách tên quận và phường Việt Nam. Có thể đổi tên, chọn một trong 16 màu hoặc xác nhận xóa quận.
- Chọn **Tô** hoặc **Tẩy** và cỡ cọ **1, 3 hoặc 5 ô**. Cọ hình vuông, điền cả các ô giữa hai vị trí lấy mẫu. Kéo nhiều nét để bổ sung ô vào cùng một quận. Tô đè chuyển ô từ quận cũ sang quận đang chọn. Tô và tẩy miễn phí. Mỗi nét hoàn thành là một bước hoàn tác.
- Tô được trên đất lẫn nước. Số ô trên bảng chỉ tính ô đất. Nhãn đặt tại ô thuộc quận gần trọng tâm nhất và ẩn khi camera thu quá xa. Công cụ **Xem** hiện tên quận trong thông tin ô.
- Save schema 23 lưu danh sách quận và các ô có quận. Save schema 22 trở xuống mở với bản đồ quận trống. Bước 6a chỉ lưu và hiển thị quận, mọi chỉ số thành phố vẫn dùng các quy tắc hiện tại.
