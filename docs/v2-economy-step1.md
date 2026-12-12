# Cân bằng kinh tế V2, bước 1

## Chẩn đoán trên bàn đo bước 0

Chạy 3.000 tick trên mỗi seed 42, 1337 và 2027. Log tạm theo từng tick xác nhận các kết quả sau.

- **Mở rộng chủ động.** Cả ba seed có cùng chuỗi sự cố. Trạm cứu hỏa nhỏ #32 được xây ở tick 540. Nhà máy Diesel #2 bắt lửa ở tick 656, có cờ phủ cứu hỏa. Bàn đo dựng trực tiếp `CityEconomyV2`, nên `Incidents.Dispatch` luôn rỗng. Cờ phủ chỉ phản ánh vùng phục vụ. `CityIncidentsV2.Call` cần bộ điều xe để cử phương tiện và bộ đếm 60 giây cứ giảm khi không có đội chữa cháy tại chỗ. Nhà máy sập ở tick 695. Seed 42 ngay lúc đó còn 855 kW được phục vụ theo lần cập nhật tiện ích đầu tick, thuế 1.099 và chi điện đã về 0. Tick 696 có 0 kW được phục vụ, thuế và phí tiện ích về 0. Cờ sập làm nhà máy mất công suất ngay, trước khi hết ba ngày dọn phế tích. Sau vụ cháy, các mốc giảm bộ đếm là tick 1.508, 2.468 và 3.428 nếu thành phố còn chạy. Cả ba seed phá sản khi chỉ qua một mốc, nên phế tích chưa bị dọn. Seed 42 còn 852 dân ở tick 696 và về 0 ở tick phá sản 2.057.
- **Nhiều dân, ít việc.** Các căn hộ vẫn có đường và đủ tiện ích. Ở seed 42, cả sáu tòa nhận 32 dân/tòa ở tick 20, hạnh phúc trung bình 41 và thất nghiệp 73%. Ở tick 40, cả sáu cùng tăng stress lên 1 và hạnh phúc trung bình còn 19. Mốc mở dịch vụ làm lộ thêm phạt thiếu trường học và y tế. Thất nghiệp cao góp mức phạt hạnh phúc tối đa 12 điểm. Ngưỡng 40 dùng chung cho cả đến lẫn ở lại khiến cả sáu tòa giảm dân từ chu kỳ stress thứ ba, trừ một người mỗi 20 tick, cộng tử vong tự nhiên. Khi nhóm lao động co lại, thất nghiệp giảm và dân có các đợt quay lại trước khi hạnh phúc tụt lần nữa. Đỉnh 215 dân và mẫu thất nghiệp tối đa 74%. Cuối cả ba seed còn 0 dân và 6/6 nhà bỏ hoang.
- **Nhiều công nghiệp.** Tick 3.000 có 40 dân, 25 lao động và 208 chỗ làm đang hoạt động. `SimulateEconomy` tính thuế theo `15 × cấp × max(1, chỗ làm) / 8` trước các hệ số thuế, dù toàn thành phố chỉ đủ lao động cho khoảng 12% số chỗ. Thuế công nghiệp 312/tick, thuế thương mại 15/tick, thu nhập khác 80/tick, ròng +421/tick, quỹ cuối 1.275.952.

## Các lượt đo từng thay đổi

Các số dưới đây dùng bố cục bước 0 và chưa gắn bộ điều xe. Giá trị dạng khoảng là kết quả qua ba seed. Mỗi dòng so với ngay trước thay đổi được nêu.

| Thay đổi | Chỉ số | Trước | Sau |
|---|---|---:|---:|
| Thiết bị điện, nước và nước thải được bảo vệ | Dân cuối khi mở rộng | 0 | 698–803 |
| Thiết bị điện, nước và nước thải được bảo vệ | Tick phá sản khi mở rộng | 2.032–2.057 | Không có |
| Tách điều kiện đến và ở lại, cho rời đi lệch pha khi thiếu việc | Dân cuối khi ít việc | 0 | 100 |
| Tính thuế theo lao động ở các chỗ làm | Thuế công nghiệp cuối lượt, nhiều công nghiệp | 312 | 32 |
| Tính thuế theo lao động ở các chỗ làm | Quỹ cuối, nhiều công nghiệp | 1.390.348 | 511.660 |
| Hộ đang ở không bị đánh dấu bỏ hoang trực tiếp khi xử lý tội phạm | Nhà bỏ hoang ở mẫu tick 1.500 của seed 42 khi mở rộng | 18 | 0 |
| Giảm 35% chi bảo trì đường khi lập thành phố, thu hồi dần tới mốc 500 dân đỉnh | Tick phá sản với 460 m đại lộ | 556 | 798 |
| Nâng ngưỡng thiếu việc nghiêm trọng từ 60% lên 65% | Dân cuối khi mở rộng | 721–776 | 774–883 |
| Hiệu chỉnh tỷ lệ thu thuế thực nhận | Quỹ giữa lượt mở rộng | 1.624.923–1.634.897 | 388.369–393.095 |

Lửa vẫn xuất hiện, lan và có thể được dập sớm. Công trình thiết yếu còn một nửa công suất khi cháy và trở lại công suất cũ khi đám cháy kết thúc. Nhà thường vẫn có thể sập. Trạng thái cháy và thông số đã lưu đủ để áp dụng công suất khi tải thành phố cũ.

Chỗ làm có điện, nước và đường tiếp tục tính vào nhu cầu và thất nghiệp. Ngân sách chia số người làm việc giữa việc làm công và tư theo tỷ lệ của chỗ hoạt động, rồi thu thuế trên số lao động được phân vào từng lô C/I. Phần lẻ được chuyển sang lô tiếp theo theo thứ tự ID để giữ tổng lao động nguyên. Thuế trên nhà ở vẫn dựa vào dân cư. Khoản xuất hàng của kịch bản nhiều công nghiệp giữ nguyên cơ chế và còn đóng góp 80/tick vào cuối lượt.

Giảm chi đường theo đỉnh dân số cho đô thị mới có thêm thời gian xây lưới và tạo nguồn thu. Đường vẫn mất phí ngay từ đầu. Vốn của kịch bản chỉ làm đại lộ xuống dưới 0 ở tick 679 (16,98 phút), so với tick 437 (10,93 phút) ở bước 0.

## Bàn đo mở rộng và hệ số thu cuối

Bàn đo giữ các đợt xây, tỷ lệ R/C/I, vị trí nhà và cơ chế giữ quỹ dự phòng của bước 0. Kịch bản mở rộng gắn bộ điều xe ứng cứu và chạy xe theo bước thời gian nhỏ giữa các tick. Với cấu hình vẫn chỉ có dịch vụ ở dải đầu, xe ứng cứu đưa đỉnh dân từ 1.350 lên 1.382. Log seed 42 ở tick 1.100 cho thấy điện 1.977/3.200 kW, nước 188/900 và tải thải 181/900 m³/h. Các dãy mới vẫn đủ tiện ích nhưng nhiều nhà có điểm hạnh phúc 0–3, chủ yếu do cộng dồn thiếu trường, thiếu y tế, tội phạm và giao thông. Dịch vụ có giới hạn số dân được phục vụ. Kịch bản xây thêm một phòng khám và một trạm công an từ đợt thứ ba để phản ánh việc mở rộng dịch vụ khi thêm nhà. Hai cơ sở được mua theo giá và điều kiện mở khóa hiện hành.

Mức thu chuẩn 34% trong lượt thử đầu vẫn cho quỹ giữa kỳ 388.369–393.095 khi chưa bổ sung dịch vụ và xe. Với lịch xây và xe của bản cuối, thử 20% cho quỹ giữa kỳ 345.964–348.357. Mức 18% đưa quỹ về 285.506–287.296 trước khi tăng hỗ trợ đầu kỳ, vẫn đủ tiền vận hành và xây tiếp. Tăng tỷ lệ thu lúc lập thành phố từ 65% lên 85%, giảm dần theo đỉnh dân tới mốc 500. Với tỷ lệ 75%, fixture 300 dân và thuế nhà ở 5% còn ròng −2/tick sau khi trừ trợ cấp ở mẫu đầu. Với tỷ lệ 85%, fixture giữ ròng dương sau khi trừ trợ cấp suốt một ngày. Quỹ thấp nhất khi mở rộng tăng từ 55.466 lên 57.511 và quỹ giữa kỳ là 296.699–298.492. Khung mục tiêu gốc được áp dụng dưới dạng kiểm định trong lượt đo đầy đủ.

| Mục tiêu mở rộng | Bước 0 | Bước 1 |
|---|---:|---:|
| Phá sản trong 75 phút | 3/3, phút 50,80–51,43 | 0/3 |
| Chạm 500 dân trong 5–25 phút | 9 phút | 9 phút |
| Chạm 1.500 dân trong 15–55 phút | Chưa chạm | 19 phút |
| Quỹ phút 37,5 ≤ 320.000 | 136.498–144.418 | 296.699–298.492 |
| Chuỗi ròng âm sau phút 15 ≤ 5 phút | 33,43–34,05 phút | 0–3,28 phút |

Chạy lại riêng mã bước 0 với cùng bộ điều xe và lịch xây dịch vụ của bước 1 để đo tác động của luật mô phỏng trong cùng điều kiện. Bước 0 cũng tránh phá sản và chạm 1.500 dân ở phút 19 với kế hoạch này, nhưng chỉ đạt 4/5 mục tiêu ở mỗi seed.

| Mở rộng với cùng xe và lịch dịch vụ | Luật bước 0 | Luật bước 1 |
|---|---:|---:|
| Quỹ giữa kỳ | 1.874.446–1.877.377 | 296.699–298.492 |
| Quỹ cuối | 4.174.729–4.363.897 | 409.539–415.519 |
| Dân đỉnh | 1.731 | 2.101 |
| Dân cuối | 1.228–1.340 | 1.408–1.487 |
| Ròng tick cuối | +1.451 đến +1.723 | +7 đến +11 |

## Kết quả trước và sau

| Kịch bản | Quỹ thấp nhất trước → sau | Quỹ cuối trước → sau | Dân đỉnh trước → sau | Dân cuối trước → sau | Ròng tick cuối trước → sau | Tick phá sản trước → sau |
|---|---:|---:|---:|---:|---:|---:|
| Thị trấn nhỏ | 67.194 → 66.757 | 193.643 → 228.522 | 40 → 50 | 40 → 50 | +57 → +44 | — |
| Nhiều dân, ít việc | 62.968 → 62.873 | 337.297–337.537 → 341.100–341.154 | 215 → 337 | 0 → 113 | −36 → +25 | — |
| Nhiều công nghiệp | 57.731 → 57.731 | 1.275.952 → 486.163 | 40 → 50 | 40 → 50 | +421 → +132 | — |
| Mở rộng chủ động | −39.552 đến −39.382 → 57.511 | −39.552 đến −39.382 → 409.539–415.519 | 913 → 2.101 | 0 → 1.408–1.487 | −330 → +7 đến +11 | 2.032–2.057 → — |
| Chỉ có đại lộ | −16.799 → −10.779 | −16.799 → −10.779 | 0 → 0 | 0 → 0 | −140 → −90 | 556 → 798 |

Ở kịch bản ít việc, cuối lượt còn 2/6 nhà bỏ hoang và thất nghiệp 53%. Mô phỏng vẫn cho phép thất nghiệp lên cao khi xây nhà nhanh hơn việc làm. Đợt kiểm định riêng thêm ba chợ sau tick 1.800 và kiểm tra dân hồi phục, tỷ lệ thất nghiệp giảm. Kịch bản công nghiệp cuối lượt có 208 chỗ làm, 25 lao động, thuế công nghiệp 25/tick và quỹ cuối giảm 62%.

## Test và thành phố mẫu

Bổ sung hồi quy cho công suất nửa tải và phục hồi sau cháy nhà máy khi không có xe tới, thuế bằng 0 trước khi có lao động và khả năng hồi phục sau khi mở thêm việc làm. Các fixture kiểm tra chính sách thuế, mở rộng doanh nghiệp và vùng ảnh hưởng sân bay có dân đi làm để phép đo vẫn quan sát được ưu đãi thuế. Fixture kiểm tra lên cấp có ngân sách đủ nuôi các cơ sở quá cỡ qua đủ số ngày. Kiểm định đường phản ánh mức giảm bảo trì ban đầu và vẫn kiểm tra ròng âm.

Sinh lại thành phố mẫu theo `CLAUDE.md`. Dân số giữ 19.958. Quỹ lưu giảm từ 7.659.649 xuống 3.975.376 do các dòng ngân sách mới. Giữ số liệu địa hình và hình học gốc ở các trường chênh lệch dưới dung sai của bộ so sánh do làm tròn khi sinh bằng môi trường .NET.

## Vòng 2

### Chẩn đoán trên phiên bản vòng 1

Đo lại từ commit `01565132` trên cả ba seed. Log tạm ghi từng tick ở nửa sau (1.501–3.000). Thống kê việc làm dùng đúng điều kiện hoạt động của vòng tính ngân sách. Trọng số từng khoản hạnh phúc là số dân ở nhà tại tick đó. Bảng tách phần bù do giới hạn điểm vào 0–100.

| Chỉ số mở rộng, trung bình nửa sau | Seed 42 | Seed 1337 | Seed 2027 |
|---|---:|---:|---:|
| Lao động | 1.065,87 | 1.064,98 | 1.039,86 |
| Việc hoạt động | 479,71 | 479,71 | 480,79 |
| Chỗ thương mại / công nghiệp đã xây, kể cả nhà bỏ hoang | 104 / 253,71 | 104 / 253,71 | 104 / 254,79 |
| Việc công hoạt động | 130 | 130 | 130 |
| Chỗ C/I mất do sập hoặc bỏ hoang | 8 | 8 | 8 |
| Chỗ C/I mất do thiếu đường, điện, nước sạch hoặc thoát nước | 0 | 0 | 0 |
| Nhu cầu R / C / I | −61,33 / +70,13 / +50,03 | −61,31 / +70,11 / +49,94 | −60,41 / +69,44 / +48,63 |
| Hạnh phúc / thất nghiệp (%) | 24,44 / 54,46 | 24,45 / 54,43 | 25,72 / 53,18 |

Bàn đo cũ tiếp tục thêm sáu căn hộ (384 chỗ ở, khoảng 270 lao động khi đầy) mỗi đợt cùng hai chợ (16 chỗ) và một cơ sở công nghiệp (10 hoặc 90 chỗ). Nhu cầu R âm và nhu cầu C/I dương đã báo đúng chiều lệch. Vòng đếm việc lấy chỗ có dịch vụ và lối vào, bỏ nhà sập hoặc bỏ hoang. Thiếu lao động tác động tới thuế C/I, còn hàng hóa được tính ở bước chuỗi cung ứng sau đó. Hai yếu tố này không tắt chỗ làm đã hoạt động. Lịch xây cứng tạo phần lớn thiếu hụt.

| Điểm hạnh phúc trên mỗi dân ở nửa sau | Mở rộng, khoảng qua ba seed | Nhiều dân, ít việc |
|---|---:|---:|
| Điểm gốc | +40 | +40 |
| Phủ dịch vụ | +26,26 đến +26,86 | 0 |
| Giá trị đất | +0,06 đến +0,08 | +0,27 |
| Bệnh | −0,13 đến −0,12 | −0,04 |
| Tội phạm | −3,48 đến −3,26 | 0 |
| Thiếu trường | −5,49 đến −5,47 | −5,60 |
| Thiếu y tế | −2,13 đến −2,03 | −5,99 |
| Chờ mai táng | −11,98 | −0,28 |
| Thất nghiệp | −10,30 đến −9,97 | −11,83 |
| Giao thông | −10,00 | −9,65 |
| Thuế, tiện ích, ô nhiễm, tài trợ, thiên tai | 0 mỗi khoản | 0 mỗi khoản |
| Công viên, thưởng từ trường, lưu thông tốt, chính sách và nâng cấp | 0 mỗi khoản | 0 mỗi khoản |
| Bù do giới hạn 0–100 | +1,86 đến +1,97 | 0 |

Kịch bản ít việc chủ ý thiếu việc. Hạnh phúc cuối là 9 ở cả ba seed, trung bình nửa sau 6,47. Ngưỡng theo dõi mới áp cho mở rộng.

### Thử từng thay đổi

- Chạy thử riêng lịch mua R/C/I theo nhu cầu. Mỗi chu kỳ nhà ở chọn nhu cầu dương cao nhất có lô phù hợp. Mỗi lượt vẫn kiểm tra giá, mở khóa, đường và khoảng cách ô nhiễm. Thất nghiệp trung bình nửa sau giảm từ 53,18–54,46% xuống 15,75–17,75%. Lộ ra nghẽn điện khi xây các công trình việc làm lớn hơn. Nhà máy 3.200 kW chịu tải đỉnh 6.815–7.301 kW. Trung bình 541–579 chỗ C/I thiếu điện ở nửa sau. Hai seed vượt giới hạn chuỗi ròng âm.
- Gắn xe tang theo mô phỏng game. Hạnh phúc trung bình nửa sau tăng từ 30,50–31,70 lên 33,72–34,66. Bàn đo trước đó đã xây nghĩa trang nhưng để danh sách chờ mai táng tồn đọng.
- Cho phép lắp hai máy phát dự phòng khi nhu cầu lên đến 85% công suất. Thất nghiệp trung bình còn 0,63–1,79%. Cả ba seed đạt lại giới hạn ròng âm, với chuỗi dài nhất 4,83 phút. Quỹ giữa kỳ 353.941–357.837 vẫn vượt trần.
- Kiểm tra khoản thiếu trường gần −6 điểm ngay cả khi có trường. Trước đó cấp tiểu học bị lọc khỏi hộ có trình độ 1 hoặc 2, kể cả khi hộ vẫn có trẻ. Giữ phủ tiểu học cho những hộ này theo ghế và đường đi. Phần ghi danh dùng để lên cấp học giữ điều kiện cũ. Sau sửa, hạnh phúc nửa sau lên 48,66–49,22 và tỷ lệ giữ dân lên 87,31–88,64%.
- Nối thêm trục phía tây cho hai khu đầu để có đường ra thứ hai. Lượt sau thay đổi này đạt lại 5/5 mục tiêu cũ, quỹ giữa kỳ từ 372.946–377.052 về 284.484–288.588. Chi phí mua và vận hành đường được tính thẳng vào quỹ. Hạnh phúc còn 47,91–49,02 và thất nghiệp 16,11–17,59%, nên vẫn cần bổ sung việc và dịch vụ.
- Bổ sung phòng khám thứ ba sau khi qua 1.000 dân để các khu mới có chỗ khám. Hạnh phúc nửa sau từ 47,91–49,02 lên 52,83–55,67. Thử tăng ba nhà máy cỡ nhỏ ở các lô còn trống làm quỹ giữa kỳ vượt 334.802; lịch xây cuối giữ các lô công nghiệp đã định và bảo vệ việc làm đang có.
- Đặt thêm trạm cứu hỏa cạnh cụm công nghiệp phía nam. Việc hoạt động cuối lượt tăng từ 971–1.046 lên 1.157–1.257, thất nghiệp trung bình còn 11,28–13,22% và giữ được 96,56–99,90% dân đỉnh. Quỹ giữa kỳ còn 251.210–254.754. Giao thông của bàn đo vẫn dùng mô hình tổng hợp, với xe ứng cứu và xe tang chạy theo bước thời gian của mô phỏng xe.

Cả ba seed giữ 5/5 mục tiêu gốc, chạm 500 dân ở phút 10 và 1.500 dân ở phút 21,5. Ba tiêu chí sinh hoạt mới chỉ được ghi vào báo cáo. Số hạnh phúc và thất nghiệp nửa sau là trung bình của từng tick, lấy từ thống kê thành phố.

### Kết quả trước → sau trên 5 kịch bản

| Kịch bản | Seed | Dân cuối | Dân đỉnh | Thất nghiệp cuối (%) | Hạnh phúc cuối | Quỹ cuối | Tick phá sản |
|---|---:|---:|---:|---:|---:|---:|---:|
| Thị trấn nhỏ | 42 | 50 → 50 | 50 → 50 | 0 → 0 | 34 → 34 | 228.522 → 228.522 | — → — |
| Thị trấn nhỏ | 1337 | 50 → 50 | 50 → 50 | 0 → 0 | 34 → 34 | 228.522 → 228.522 | — → — |
| Thị trấn nhỏ | 2027 | 50 → 50 | 50 → 50 | 0 → 0 | 34 → 34 | 228.522 → 228.522 | — → — |
| Nhiều dân, ít việc | 42 | 113 → 113 | 337 → 337 | 53 → 53 | 9 → 9 | 341.100 → 341.100 | — → — |
| Nhiều dân, ít việc | 1337 | 113 → 113 | 337 → 337 | 53 → 53 | 9 → 9 | 341.104 → 341.104 | — → — |
| Nhiều dân, ít việc | 2027 | 113 → 113 | 337 → 337 | 53 → 53 | 9 → 9 | 341.154 → 341.154 | — → — |
| Nhiều công nghiệp | 42 | 50 → 50 | 50 → 50 | 0 → 0 | 34 → 34 | 486.163 → 486.163 | — → — |
| Nhiều công nghiệp | 1337 | 50 → 50 | 50 → 50 | 0 → 0 | 34 → 34 | 486.163 → 486.163 | — → — |
| Nhiều công nghiệp | 2027 | 50 → 50 | 50 → 50 | 0 → 0 | 34 → 34 | 486.163 → 486.163 | — → — |
| Mở rộng chủ động | 42 | 1.487 → 2.024 | 2.101 → 2.096 | 58 → 16 | 25 → 57 | 415.519 → 526.698 | — → — |
| Mở rộng chủ động | 1337 | 1.478 → 2.024 | 2.101 → 2.096 | 57 → 16 | 26 → 57 | 415.179 → 527.222 | — → — |
| Mở rộng chủ động | 2027 | 1.408 → 2.094 | 2.101 → 2.096 | 54 → 12 | 29 → 57 | 409.539 → 620.887 | — → — |
| Chỉ có đại lộ | 42 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | −10.779 → −10.779 | 798 → 798 |
| Chỉ có đại lộ | 1337 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | −10.779 → −10.779 | 798 → 798 |
| Chỉ có đại lộ | 2027 | 0 → 0 | 0 → 0 | 0 → 0 | 0 → 0 | −10.779 → −10.779 | 798 → 798 |

### Chỉ số theo dõi của kịch bản mở rộng

| Seed | Hạnh phúc nửa sau ≥ 50 | Thất nghiệp nửa sau ≤ 15% | Giữ dân ≥ 85% | Quỹ giữa kỳ | Chuỗi ròng âm dài nhất (phút) |
|---:|---:|---:|---:|---:|---:|
| 42 | 24,44 → 57,09 | 54,46 → 13,22 | 70,78 → 96,56 | 296.789 → 251.210 | 0,23 → 0 |
| 1337 | 24,45 → 57,13 | 54,43 → 13,22 | 70,35 → 96,56 | 296.699 → 251.733 | 0 → 0 |
| 2027 | 25,72 → 57,15 | 53,18 → 11,28 | 67,02 → 99,90 | 298.492 → 254.754 | 3,28 → 0 |

Test hồi quy thêm hai trường hợp hộ có trình độ 1 và 2. Thành phố mẫu sinh lại theo `CLAUDE.md` vì tổng kết quả vận hành đổi 900. Dân số giữ 19.958, quỹ lưu đổi từ 3.975.376 thành 3.976.276.
