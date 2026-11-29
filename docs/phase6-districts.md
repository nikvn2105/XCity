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

## Triển khai 6b (luật mô phỏng, Claude)

Phố đi bộ chuyển thành một loại đường riêng (`docs/codex-pedestrian-street.md`), không còn là chính sách. 6b còn hai chính sách, nằm trong `CitySimulation.Policies.cs`:

| Chính sách | Hiệu ứng | Chi phí |
|---|---|---|
| **Ưu đãi thuế** | Thuế thương mại và công nghiệp ở ô được áp dụng giảm 3 điểm. Ô C/I được áp dụng có thêm nhu cầu cục bộ bằng `3 × DemandPerTaxPoint` khi xét xây mới. Nhu cầu chung của thành phố không đổi. | Không có phí riêng, chỉ mất tiền thuế. Số tiền mất hiện ở `BudgetReport.TaxIncentiveLoss`. |
| **Phân loại rác** | Rác của mỗi ô được áp dụng chỉ còn 80%. Phần lẻ khi làm tròn được rải theo vị trí ô, nên tổng toàn thành phố đúng bằng 80%. | 25 cho mỗi 100 đơn vị rác **trước khi giảm**, tính mỗi lượt, ghi ở `BudgetReport.Policies`. |

**Phạm vi:** một ô được áp dụng chính sách khi chính sách đó bật cho cả thành phố (scope 0) **hoặc** bật cho quận chứa ô đó. Hiệu ứng không cộng dồn, phí không thu hai lần. Xóa quận thì tắt luôn các chính sách của quận đó. Save 24 lưu mảng 17 byte (`policies`), chỉ ghi khi có ít nhất một chính sách đang bật.

**Đo thử trên Thành phố mẫu:** bật cho toàn thành phố, chạy 400 lượt, lấy trung bình 100 lượt cuối. Thành phố mẫu đã xây gần kín đất nên chưa thấy rõ lợi ích tăng trưởng. Cần đo lại bằng kịch bản Metropolis.

| Bật | Dân | Thuế C | Thuế I | Thuế mất / phí | Rác sinh ra | Ròng/lượt |
|---|---:|---:|---:|---:|---:|---:|
| Không bật | 25.580 | 7.243 | 2.213 | 0 | 11.550 | −11.661 |
| Ưu đãi thuế | 25.712 | 5.143 | 1.451 | 2.826 | 11.588 | −14.414 |
| Phân loại rác | 25.580 | 7.243 | 2.213 | 2.882 | 9.238 | −14.538 |

**Nhận xét, chưa chốt:**
- −3 điểm thuế làm mất khoảng 30% thuế C/I, trong khi dân chỉ tăng 0,5% vì không còn đất trống. Có thể giảm còn −2 điểm, hoặc chỉ nên dùng cho quận mới mở.
- Phân loại rác giảm 20% rác nhưng ở thành phố mẫu không làm tăng hài lòng. Lý do là các bãi rác nằm dồn ở một góc, nên phần lớn thành phố không được thu gom: thiếu là do bán kính phục vụ, không phải do sức chứa. Phí 25 trên 100 đơn vị có thể cao. Đề xuất 15 sau khi đo Metropolis.
- Thành phố mẫu thiếu bãi rác ở khu dân cư. Đây là việc riêng, sửa khi dựng lại thành phố mẫu.

## Triển khai 6c

- Chạm số tiền trên thanh trên rồi chọn **Thống kê**, cạnh **Chính sách**. Bốn ô tổng quan hiển thị mẫu cuối ngày mới nhất và so sánh với đúng 7 ngày trước khi có đủ dữ liệu. Trước mẫu đầu tiên, các ô hiển thị số liệu hiện tại tại lúc mở tab.
- Chọn **Dân số**, **Tiền**, **Hài lòng**, **Kẹt xe**, **Thu gom rác** hoặc **Khách công cộng** để đổi biểu đồ 30 ngày. Chạm trong biểu đồ để xem ngày gần điểm chạm. Rác hiển thị tỷ lệ thu gom, điểm được chọn hiện số đã thu và số sinh ra. Khách công cộng là tổng khách xe buýt và metro, có số riêng khi chọn ngày.
- Chạm tiêu đề cột để sắp xếp bảng quận. Chạm hàng của quận đã tô để camera bay tới tâm quận. **Ròng** của quận bằng thuế sau ưu đãi trừ chi dịch vụ ước tính. Chi phí từ các dòng dịch vụ trong ngân sách được chia theo số ô dịch vụ, kể cả ô chưa thuộc quận. Chỉ tính đường có tải trên 100% là đường kẹt.
- Một ngày đủ dài 400 lượt (600 giây ở tốc độ 1×). Thành phố bắt đầu lúc 10:19, nên mẫu đầu chốt sau 228 lượt. Ròng/lượt lấy trung bình trên các lượt đã ghi, các chỉ số còn lại chụp ở lượt chốt ngày. Hài lòng của quận tính theo số cư dân.
- Save schema 27 lưu tối đa 30 mẫu thành phố và 30 mẫu cho từng quận còn tồn tại, kèm tổng ròng và số lượt của ngày đang chạy. Save cũ bắt đầu với lịch sử trống. Xóa quận xóa lịch sử của quận đó.
