# Kiểm định lối chơi V2 — bước 2a

Mỗi lượt dùng kịch bản mở rộng bước 1 với seed 42, 1337 và 2027. Sau 1.500 tick giống nhau trong từng seed, mọi nhánh vẽ cùng một quận bao khu nhà ở phía tây. Mỗi nhánh thử thêm đúng một quyết định từ tick 1.501. Tất cả tiếp tục mua theo cùng quy tắc nhu cầu. Bàn đo ghi và bỏ qua lô bị chắn khi mở rộng, gồm một lô ở lượt thêm trường của seed 2027. Chênh lệch cuối kỳ gồm cả tác động lên đầu tư và tăng trưởng. Mỗi thử nghiệm so với đối chứng cùng seed.

```sh
XCITY_BALANCE_BENCH=1 XCITY_BALANCE_OUT=/tmp/xcity-step2a \
  dotnet test Tests/XCity.Simulation.Tests --filter FullyQualifiedName~V2EconomyBalanceBench
```

CSV `gameplay-expansion.csv` có 33 hàng dữ liệu, mỗi hàng ứng với một seed và quyết định kể cả đối chứng. Hạnh phúc thành phố và lưu thông lấy trung bình tick 1.501–3.000. Dân, quỹ và chi xây dựng lấy ở tick 3.000. Các khoản hạnh phúc nhà, giá đất hiệu dụng và phủ dịch vụ được cân theo số dân từng nhà ở từng tick. Bàn đo tính lại `HomeHappiness` sau tick và đối chiếu tổng sau giới hạn 0–100 cho từng nhà. Tỷ lệ cảnh báo đọc từ cờ `HomeHappinessPenalty` thực tế.

## Đối chứng

Điểm theo khoản là trung bình cộng kết quả của ba seed. Tỷ lệ cảnh báo tính trên số lượt cư dân tại các tick lấy mẫu.

| Khoản hạnh phúc nhà ở | Điểm | Dân gặp cảnh báo (%) |
|---|---:|---:|
| Điểm gốc | +40,00 | — |
| Thiếu giáo dục | 0,00 | 0,00 |
| Thiếu y tế | −1,91 | 31,81 |
| Thuế | 0,00 | 0,00 |
| Tiện ích | 0,00 | 0,00 |
| Giá đất | +0,54 | 0,00 |
| Ô nhiễm | 0,00 | 0,00 |
| Chờ mai táng | −6,85 | 59,86 |
| Thất nghiệp | −0,31 | 31,31 |
| Giao thông | −10,00 | 100,00 |
| Ngân sách dịch vụ | 0,00 | 0,00 |
| Thiên tai | 0,00 | 0,00 |
| Bệnh | −0,15 | 2,23 |
| Tội phạm | −0,93 | 41,25 |
| Thưởng phủ trường, y tế, công an, cứu hỏa | +37,22 | — |
| Công viên, thưởng riêng từ trường, chính sách, nâng cấp, tiện ích cộng đồng, bù do giới hạn | 0 mỗi khoản | — |

| Chỉ số | Seed 42 | Seed 1337 | Seed 2027 |
|---|---:|---:|---:|
| Hạnh phúc thành phố (điểm) | 57,09 | 57,13 | 57,15 |
| Dân cuối kỳ | 2.024 | 2.024 | 2.094 |
| Quỹ cuối kỳ | 526.698 | 527.222 | 620.887 |
| Lưu thông hiệu dụng (%) | 20,90 | 20,87 | 20,90 |
| Lưu thông gốc (%) | 21,00 | 21,00 | 21,00 |
| Đoạn nghẽn trung bình | 11,89 | 11,89 | 12,00 |
| Chuyến tổng hợp/tick | 63,49 | 63,49 | 64,54 |
| Lượt khách buýt đến trạm | 0 | 0 | 0 |
| Giá đất nhà ở (0–100) | 44,47 | 44,47 | 44,50 |

Độ phủ dân cư trung bình qua ba seed gồm giáo dục 100,00%, y tế 68,19%, công an 43,09%, cứu hỏa 36,87%, công viên 0,00%, rác 38,20%, mai táng 100,00%. Dù phủ mai táng đủ, khoảng 60% lượt cư dân vẫn gặp cảnh báo chờ xe tang.

## Đòn bẩy người chơi

Bảng ghi khoảng nhỏ nhất–lớn nhất của chênh lệch ghép cặp qua ba seed. Đánh giá dựa trên mục tiêu của từng quyết định và quy mô chi phí hoặc hệ quả sinh hoạt quan sát được. Mỗi mức ngân sách y tế áp cho cả ngày và đêm.

| Quyết định | Δ hạnh phúc (điểm) | Δ dân cuối | Δ quỹ cuối | Δ lưu thông (điểm %) | Đánh giá |
|---|---:|---:|---:|---:|---|
| Mở tuyến buýt hai trạm khu tây | +0,08 đến +0,23 | −6 đến +58 | +1.356 đến +90.461 | 0,00 | Vô tác dụng lên lưu thông tổng hợp, có khách |
| Đổi đoạn tây đường chính thành đại lộ | −0,49 đến −0,38 | −1 đến +61 | −89.704 đến +624 | 0,00 | Vô tác dụng lên lưu thông tổng hợp |
| Thêm trường tiểu học | −1,12 đến +0,05 | +5 đến +127 | −36.232 đến +763 | 0,00 | Yếu, 0 điểm % phủ thêm |
| Thêm bệnh viện | +4,59 đến +5,79 | +258 đến +327 | −166.991 đến −158.431 | 0,00 | Rõ, phủ y tế tăng |
| Thêm đồn công an | +9,11 đến +9,99 | −4 đến +181 | −79.947 đến −62.087 | 0,00 | Rõ, phủ công an tăng |
| Thuế nhà ở 10% → 5% | −0,86 đến +1,12 | +181 đến +325 | −464.927 đến −377.459 | 0,00 | Rõ, dân tăng và quỹ giảm |
| Thuế nhà ở 10% → 15% | −10,33 đến −9,42 | −74 đến −4 | +167.697 đến +182.448 | 0,00 | Quá mạnh, hạnh phúc giảm |
| Ngân sách y tế 100% → 50% | −13,14 đến −12,17 | −89 đến +2 | +23.107 đến +134.112 | 0,00 | Quá mạnh, mất vùng phủ |
| Ngân sách y tế 100% → 150% | +5,79 đến +7,35 | +1 đến +71 | −53.322 đến −44.163 | 0,00 | Rõ, phủ y tế tăng |
| Bật Miễn phí xe công cộng ở quận chưa có tuyến | +5,04 đến +5,15 | 0 đến +6 | −393.413 đến −387.480 | 0,00 | Quá mạnh, thưởng và phí khi chưa phục vụ |

- Bệnh viện và đồn công an đưa độ phủ tương ứng lên 100%. Hạ thuế nhà ở cộng 5 điểm trực tiếp và kéo dân tăng, đồng thời làm tỷ lệ phủ y tế và công an giảm. Hạnh phúc chung dao động quanh đối chứng.
- Mức y tế 50% trừ 2 điểm trực tiếp từ ngân sách, giảm phủ y tế 36–38 điểm % và tăng mức phạt chờ mai táng khoảng 2 điểm. Mức 150% tăng vùng phủ và giảm phạt chờ xe tang.
- Tuyến thử chở 1.361 lượt mỗi seed trong 1.500 tick, dùng cơ chế xe xuất phát tại trạm. Các lượt dùng giao thông tổng hợp như bàn đo bước 1, có xe buýt, xe tang và xe ứng cứu. Chỉ số gốc đối chứng ở 21%, sát đáy 20% của công thức tổng hợp. Số đo này chưa kiểm định chuyển từ ô tô sang buýt, đèn giao thông hay độ trễ của xe trên từng làn.

## PR đề xuất theo thứ tự

| Ưu tiên | Thay đổi nhỏ và bằng chứng | File dự kiến | Rủi ro và cách đo |
|---:|---|---|---|
| 1 | Gắn thưởng và trợ giá **Miễn phí xe công cộng** với dịch vụ đang hoạt động trong quận. Hiện quận không có tuyến vẫn nhận gần 5 điểm và làm quỹ giảm 387–393 nghìn. | `CityEconomyV2.cs`, `TransitOperationsV2.cs` | Mới mở tuyến có thể chưa có khách. So bật/tắt trên cả quận có tuyến và quận trống. Quận trống phải có Δ thưởng và Δ trợ giá bằng 0. |
| 2 | Hiện tải và độ trễ từng đoạn khi nâng cấp đường. Lưu thông chung giữ nguyên ở cả ba seed sau khi nâng đoạn tây. | `TrafficCalculationV2.cs`, `XCityBootstrap.InfoView.cs` | Giá trị tức thời dễ nhiễu. Đo thêm tải/độ trễ ngay trên đoạn nâng cấp và một đường kề, đối chiếu với mô phỏng xe trước khi đổi giá hoặc luật. |
| 3 | Làm vùng phủ y tế giảm từ từ ở ngân sách thấp. Mốc 50% mất hơn 12 điểm hạnh phúc với tiền tiết kiệm, trong khi bán kính và công suất cùng giảm. | `ScalarFieldsV2.cs` | Có thể làm việc cắt ngân sách quá lời. So 50/100/150% và lượt trở về 100%, giữ chi phí vận hành theo mức chi, đo phủ y tế và chờ mai táng. |
| 4 | Làm nhẹ độ dốc phạt hạnh phúc khi tăng thuế nhà ở trên 10%. Ở 15% riêng khoản thuế đã trừ 10 điểm mỗi nhà. | `TaxRules.cs`, `CityEconomyV2.cs` | Thuế cao có thể thành lựa chọn mặc định. So 5/10/15% và thêm lượt hạ 15% về 10%, theo dõi thuế thu được, dân và mức hồi phục hạnh phúc. |
| 5 | Đo và hiển thị số chuyến ô tô đổi sang buýt theo hành lang có phục vụ. Tuyến chở được khách, chỉ số lưu thông tổng hợp hầu như đứng yên. | `AmbientTrafficV2.cs`, `TransitOperationsV2.cs`, `XCityBootstrap.InfoView.cs` | Đếm trùng lượt lên xe thành chuyến ô tô tránh được sẽ thổi phồng lợi ích. Ghép cặp có/không tuyến với luồng xe vật lý, so chuyến ô tô, khách xuống xe và độ trễ đoạn đường gần tuyến. |
| 6 | Hiện số dân dự kiến được phủ thêm khi đặt một công trình dịch vụ. Thêm trường ở vị trí thử cho 0 điểm % phủ giáo dục vì đối chứng đã phủ 100%. | `ScalarFieldsV2.cs`, `XCityBootstrap.Gridless.cs` | Bán kính hình học dễ đánh giá dư độ phủ khi thiếu kết nối hoặc ghế. So dự báo với chênh lệch thực của ba công trình và thêm một lô ở khu đang thiếu trường. |

## Kết quả PR đo và hiện số chuyến ô tô chuyển sang buýt

Bàn đo `bus-corridor.csv` dùng cùng tuyến hai trạm khu tây, lấy mẫu từ tick 1.501 đến 3.000 và giới hạn 72 xe đi lại. Các cặp ghép cùng seed có và không có tuyến. Tải `TrafficLoad` lấy trung bình mỗi 0,25 giây mô phỏng trên đoạn tây, đường nối về phía bắc, đường dãy đầu và đoạn đông đối chứng. Chuyến ô tô là số lần ô tô cá nhân thực sự khởi hành trong mô phỏng vật lý.

Mỗi lượt chuyển được ghi vào đúng một tuyến khi ô tô đang đỗ chuẩn bị đi từ nhà, có đường đi hợp lệ chung đoạn với buýt, hai đầu trong phạm vi 160 m của hai trạm khác nhau theo thứ tự phục vụ, và các chặng có buýt xuất phát trong 180 giây vừa qua. Một nửa lượt đủ điều kiện chuyển sang buýt, trong giới hạn 40 chuyến thay thế mỗi lần buýt xuất phát trên mỗi chặng. Ô tô được giữ tại chỗ đỗ. Chỉ chuyến đi được ghi nhận và lượt xuống buýt được đo riêng.

Các cột có mũi tên đọc từ không tuyến sang có tuyến trong từng lượt đo.

| Seed | Mốc | Chuyến ô tô | Chuyển sang buýt | Lượt xuống buýt | Tải đoạn tây | Tải nối bắc | Tải dãy 1 | Tải đoạn đông |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 42 | Trước | 499 → 652 | 0 | 1601 | 0,02932 → 0,03721 | 0,05762 → 0,06843 | 0,04200 → 0,05077 | 0,00812 → 0,00882 |
| 42 | Sau | 499 → 435 | 12 | 1681 | 0,02932 → 0,03806 | 0,05762 → 0,06479 | 0,04200 → 0,04697 | 0,00812 → 0,00818 |
| 1337 | Trước | 437 → 510 | 0 | 1601 | 0,02644 → 0,04380 | 0,05912 → 0,07393 | 0,04691 → 0,05189 | 0,00704 → 0,00911 |
| 1337 | Sau | 437 → 444 | 10 | 1561 | 0,02644 → 0,03956 | 0,05912 → 0,07732 | 0,04691 → 0,04923 | 0,00704 → 0,00793 |
| 2027 | Trước | 425 → 434 | 0 | 1561 | 0,02228 → 0,03720 | 0,05819 → 0,07535 | 0,04542 → 0,05015 | 0,00812 → 0,00811 |
| 2027 | Sau | 425 → 492 | 11 | 1601 | 0,02228 → 0,04055 | 0,05819 → 0,08017 | 0,04542 → 0,05519 | 0,00812 → 0,00863 |

Ba seed ghi nhận tổng cộng 33 chuyến chuyển sang buýt. Tổng chuyến ô tô ở các lượt có tuyến giảm từ 1.596 xuống 1.371 sau thay đổi. Các lượt không tuyến có 1.361 chuyến ô tô. Tải của cả đội xe, gồm buýt và xe dịch vụ, giảm ở 4 trong 9 cặp seed và đoạn hành lang so với lượt có tuyến trước thay đổi, và vẫn cao hơn đối chứng không tuyến.

Cả tám mục tiêu kinh tế của kịch bản mở rộng đều đạt ở từng seed trước và sau PR. Báo cáo `Expansion.csv` cho kết quả giống nhau ở hai mốc.
