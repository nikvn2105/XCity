# Giai đoạn 6: quận, chính sách, thống kê (bản nháp, chờ Anh NiK duyệt)

## Mục tiêu
Thành phố 50.000+ dân vẫn quản lý được: chia thành quận, mỗi quận có chính sách riêng, có số liệu và biểu đồ để biết chỗ nào đang có vấn đề.

## Đề xuất
- **Quận**: tô quận bằng cọ trên lưới ô (giống công cụ địa hình), mỗi ô thuộc tối đa 1 quận; tên + màu; tối đa 16 quận. Lưu trong save (mảng thưa như chỉnh địa hình).
- **Chính sách theo quận** (mỗi cái có chi phí/lượt và tác dụng rõ):
  - Cấm xe tải (5c): xe tải đi vòng; +hài lòng, −hàng hóa tới thương mại trong quận.
  - Ưu đãi thuế thương mại/công nghiệp: −thuế quận đó, +nhu cầu.
  - Phố đi bộ cuối tuần: +hài lòng, +giá đất, −sức chứa đường trong quận.
  - Đèn đường tiết kiệm: −phí điện, vệt sáng đèn mờ hơn.
  - Phân loại rác: −rác 20%, tốn phí.
- **Chính sách toàn thành phố**: giống trên nhưng áp dụng mọi nơi (gộp vào bảng ngân sách).
- **Thống kê**: bảng Quận (dân, việc, hài lòng, kẹt xe, thu–chi theo quận) + biểu đồ 30 ngày gần nhất cho dân số, tiền, hài lòng (lưu một vòng đệm nhỏ trong save).
- **Tuổi và học vấn dân** (CS2 có): để sau giai đoạn 6, vì đụng lại toàn bộ mô phỏng việc làm.

## Các bước
| Bước | Nội dung | Ai |
|---|---|---|
| 6a | Dữ liệu quận + công cụ tô + lớp phủ Quận + tên/màu (save mới) | Codex |
| 6b | Chính sách theo quận/toàn thành phố + bảng chính sách | Claude (mô phỏng) + Codex (giao diện) |
| 6c | Bảng thống kê + biểu đồ 30 ngày | Codex |

## Cần Anh NiK chốt
1. Cách tạo quận: tô bằng cọ (đề xuất) hay vẽ đa giác?
2. Danh sách chính sách đợt đầu.
3. Có làm tuổi/học vấn dân trong giai đoạn 6 không.

## Triển khai 6a

- Chọn **Quận** trên thanh xây dựng. Lớp phủ Quận bật ngay. **Bản đồ → Quận** mở riêng lớp phủ để xem khi dùng công cụ khác.
- Chọn **Quận mới**, hoặc chọn một quận trong danh sách. Thành phố có tối đa 16 quận. Tên ban đầu chọn theo seed bản đồ từ danh sách tên quận và phường Việt Nam. Có thể đổi tên, chọn một trong 16 màu hoặc xác nhận xóa quận.
- Chọn **Tô** hoặc **Tẩy** và cỡ cọ **1, 3 hoặc 5 ô**. Cọ hình vuông, điền cả các ô giữa hai vị trí lấy mẫu. Kéo nhiều nét để bổ sung ô vào cùng một quận. Tô đè chuyển ô từ quận cũ sang quận đang chọn. Tô và tẩy miễn phí. Mỗi nét hoàn thành là một bước hoàn tác.
- Tô được trên đất lẫn nước. Số ô trên bảng chỉ tính ô đất. Nhãn đặt tại ô thuộc quận gần trọng tâm nhất và ẩn khi camera thu quá xa. Công cụ **Xem** hiện tên quận trong thông tin ô.
- Save schema 23 lưu danh sách quận và các ô có quận. Save schema 22 trở xuống mở với bản đồ quận trống. Bước 6a chỉ lưu và hiển thị quận, mọi chỉ số thành phố vẫn dùng các quy tắc hiện tại.
