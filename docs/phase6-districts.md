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
