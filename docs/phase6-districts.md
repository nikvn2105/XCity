# Giai đoạn 6: quận, chính sách, thống kê, tuổi và học vấn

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

## Quyết định của Anh NiK (29/11)
1. **Tô quận bằng cọ, tô được nhiều lần.** Mỗi nét cọ cộng thêm ô vào quận đang chọn. Có cục tẩy để bớt ô. Tô đè lên quận khác thì ô chuyển sang quận đang chọn.
2. **Chính sách đợt đầu:** ưu đãi thuế, phố đi bộ, phân loại rác. Chưa làm cấm xe tải và đèn tiết kiệm.
3. **Làm luôn tuổi và học vấn dân.** Việc này để thành bước 6d, làm sau cùng, và Claude thiết kế mô phỏng trước khi giao.

## Các bước
| Bước | Nội dung | Ai |
|---|---|---|
| 6a | Dữ liệu quận, cọ tô/tẩy nhiều nét, tạo/đổi tên/màu/xóa quận, lớp phủ Quận, nhãn tên trên bản đồ, save | Codex |
| 6b | Ba chính sách (theo quận và toàn thành phố), bảng chính sách, phí mỗi lượt | Claude (luật mô phỏng) + Codex (giao diện) |
| 6c | Bảng thống kê theo quận, biểu đồ 30 ngày (dân, tiền, hài lòng) | Codex |
| 6d | Tuổi (trẻ em, đi làm, nghỉ hưu) và học vấn (không, phổ thông, đại học). Việc làm đòi học vấn, trường học có tác dụng thật | Claude thiết kế, rồi Codex làm |
