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
- Một ngày đủ dài 800 lượt (1.200 giây ở tốc độ 1×). Thành phố bắt đầu lúc 10:19, nên mẫu đầu chốt sau 456 lượt. Ròng/lượt lấy trung bình trên các lượt đã ghi, các chỉ số còn lại chụp ở lượt chốt ngày. Hài lòng của quận tính theo số cư dân.
- Save schema 27 lưu tối đa 30 mẫu thành phố và 30 mẫu cho từng quận còn tồn tại, kèm tổng ròng và số lượt của ngày đang chạy. Save cũ bắt đầu với lịch sử trống. Xóa quận xóa lịch sử của quận đó.

## Triển khai 6d

- **Tuổi theo ô nhà.** Trẻ em / đi làm / người già theo thứ tự là 30/55/15% ở nhà phố và biệt thự, 18/67/15% ở chung cư, 25/60/15% ở nhà mặc định. Y tế chuyển 5 điểm phần trăm từ nhóm đi làm sang nhóm người già. Số trẻ làm tròn xuống, số người già làm tròn đến gần nhất, nhóm đi làm nhận phần còn lại. Thiếu chỗ học hoặc thiếu y tế trừ 6 điểm hài lòng mỗi nhu cầu.
- **Học vấn theo ô nhà.** Cuối ngày, nhà có chỗ ở tiểu học hoặc trung học lên phổ thông từ mức 0 (100%). Nhà mức 1 có chỗ ở đại học có 75% cơ hội lên mức 2. Đo lại với ngày 800 lượt, cặp 70% và 50% chỉ cho 14.456 dân ở kịch bản không đèn và 14.376 dân ở kịch bản có đèn. Trường ưu tiên các hộ đủ điều kiện lên mức tiếp theo, xét hộ gần trước trong mỗi lượt xếp chỗ, sau đó dùng các ghế còn lại cho những hộ gần trường.
- **Việc làm.** Trong nhóm chỗ làm mà mô hình đi lại đã gán được chuyến, lao động có bằng đại học được ghép vào văn phòng trước. Lao động phổ thông và phần lao động đại học còn lại có thể vào thương mại, sau đó các lao động còn lại được ghép vào việc không yêu cầu bằng. Thuế kinh doanh dùng tỷ lệ đi làm được và tỷ lệ đủ học vấn trong số đó. Văn phòng chỉ phát triển khi còn lao động đại học ngoài số chỗ đã có. Công thức thuế nhà ở giữ nguyên.
- **Giao diện và save.** Xem tuổi và học vấn khi chạm ô nhà. Lớp phủ Giáo dục phân theo ba mức học vấn. Ba chỉ số dân số theo tuổi và học vấn có trong biểu đồ 30 ngày. % đại học là tỷ lệ cư dân sống trong những ô nhà ở mức 2. Save 28 ghi thưa ô nhà mức 1–2. Save 27 trở xuống bắt đầu ở mức 0, các mẫu lịch sử cũ để trống ba chỉ số mới.

### Đo Metropolis

Seed 1, 4.000 lượt, bộ dựng `EconomyReportTests` giữ nguyên. Dân giảm 9,92%, hài lòng giảm 2 điểm và ròng lượt cuối vẫn dương ở cả hai kịch bản.

| Kịch bản | Dân | Hài lòng | Ròng lượt cuối | % trẻ em | % người già | % đại học |
|---|---:|---:|---:|---:|---:|---:|
| Trước 6d, không đèn | 16.332 | 68 | +4.558 | 25,0 | — | — |
| Sau 6d, không đèn | 14.712 | 66 | +3.924 | 20,8 | 18,2 | 21,3 |
| Trước 6d, có đèn | 16.332 | 68 | +4.563 | 25,0 | — | — |
| Sau 6d, có đèn | 14.712 | 66 | +3.910 | 20,8 | 18,2 | 21,3 |

### Golden UtilityPerfTests

Tuổi thay đổi số lao động và số học sinh, làm đổi tải đường, tỷ lệ lấp việc và hài lòng. Yêu cầu tuyển dụng làm đổi thuế kinh doanh và tiền còn lại. Hash tuyến đường xa giữ nguyên `B130B91B09D9AA5B`. Fixture dưới đây chưa qua nửa đêm, nên cả 5 trạng thái RNG giữ nguyên. Ngày 800 lượt và xác suất mới cũng cho đúng các golden 6d ở cột sau.

| Mốc tiện ích | Hash trước | Hash sau |
|---|---|---|
| Khởi tạo | `488CBB6BDA343159` | `F6815806C6DB9FD0` |
| Xây đường | `90C7DE52A4B099A9` | `62CC8B31232452ED` |
| Phá đường | `701DCBFC6CF8090A` | `D6AFE0012C106EF5` |
| Hoàn tác phá | `90C7DE52A4B099A9` | `62CC8B31232452ED` |
| Hoàn tác xây | `488CBB6BDA343159` | `F6815806C6DB9FD0` |
| Sau một lượt | `A132897F21D5EE63` | `1E61B048319DD3A5` |

| Lượt | Hash trước | Hash sau | Tiền trước | Tiền sau | RNG trước và sau |
|---:|---|---|---:|---:|---:|
| 1 | `72223308B33E9371` | `A7547D42359C5CA3` | 584.756 | 500.629 | 2.647.435.461 |
| 2 | `0E837962E0CDDD8E` | `DC8A622C836A3FC7` | 169.612 | 1.358 | 307.599.695 |
| 3 | `0E837962E0CDDD8E` | `DC8A622C836A3FC7` | −245.532 | −497.913 | 2.398.689.233 |
| 4 | `0E837962E0CDDD8E` | `DC8A622C836A3FC7` | −660.676 | −997.184 | 745.495.504 |
| 5 | `0E837962E0CDDD8E` | `DC8A622C836A3FC7` | −1.075.820 | −1.496.455 | 632.435.482 |
