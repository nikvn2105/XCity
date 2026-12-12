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

## Kết quả PR phạt hạnh phúc khi thuế nhà ở trên 10% nhẹ hơn

Cùng ba seed, áp thuế 5%, 10%, 15% hoặc 20% ở tick 1.501. Phạt hạnh phúc trực tiếp ở 15% giảm từ 10 còn 5 điểm mỗi nhà. Hạnh phúc thành phố trung bình tăng từ 46,80–47,68 lên 52,03–52,87 điểm. So với giữ 10%, mức 15% thu thêm 170.277–182.927 tiền thuế nhà ở qua 1.500 tick, giảm 18,32–19,88 điểm nhu cầu trung bình và có ít hơn 4–74 dân cuối kỳ. Ở 20%, hạnh phúc vẫn dưới 50 điểm cả ba seed.

Khi hạ từ 15% về 10% ở tick 2.251, hạnh phúc tăng 5–6 điểm và nhu cầu tăng 20 điểm ngay tick đầu so với tiếp tục giữ 15%. Cuối kỳ, seed 2027 có thêm 68 dân, hai seed còn lại có cùng dân số với lượt giữ 15%. Bàn đo ghi từng tick vào `residential-tax-expansion.csv`.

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

### Vòng 2 của PR #400

Mốc sau khi gộp `origin/main` vẫn dùng tuyến hai trạm khu tây và trần 72 xe. Bàn đo tách số mét chiếm làn trung bình của từng loại xe trên đoạn tây, đoạn nối về phía bắc và đường dãy đầu. Số mét gồm chiều dài xe và khoảng cách bám theo cùng công thức với tải vật lý. Mỗi lượt đo lấy mẫu 0,25 giây ở tick 1.501–3.000.

| Seed | Chuyến ô tô, không tuyến → có tuyến | Chuyến chuyển ghi theo luật cũ | Lượt xuống buýt | Tải trung bình ba đoạn | Mét làn của ô tô cá nhân | Mét làn thêm của buýt |
|---:|---:|---:|---:|---:|---:|---:|
| 42 | 339 → 315 | 12 | 1.601 | 0,03997 → 0,05070 | 12,44 → 13,27 | 6,79 |
| 1337 | 350 → 361 | 7 | 1.681 | 0,04200 → 0,04929 | 11,72 → 11,64 | 6,72 |
| 2027 | 325 → 296 | 5 | 1.681 | 0,04208 → 0,04293 | 11,72 → 8,32 | 6,88 |

Mẫu theo dõi trung bình 71,89 xe trên trần 72 ở cả sáu lượt, gồm cả xe đang đỗ. Phần đường buýt chiếm lớn hơn phần ô tô giảm trên hành lang, kể cả seed 2027, nơi số chuyến và số mét làn của ô tô cùng giảm. Seed 42 cho thấy ít chuyến ô tô hơn vẫn có thể đi kèm nhiều mét làn hơn trên đúng ba đoạn đó. Hai trạm đều ở phía tây, trong khi nhiều điểm đến việc làm ở phía đông. Luật cũ đòi ô tô đi chung đoạn với buýt rồi chỉ nhận một nửa số chuyến đủ điều kiện. Lượt khách tổng hợp quanh trạm được sinh độc lập với các chuyến ô tô.

Luật mới xét các chặng có buýt vừa phục vụ và chọn cặp trạm có tổng đường đi bộ ngắn nhất trong vùng phục vụ. Một chuyến ô tô chỉ giữ một chỗ trên một tuyến. Khách dùng sức chở chung, đi qua các trạm trung gian và được tính đúng một lần vào lượt khách buýt và chỉ số chuyển chuyến khi xuống đúng trạm. Nếu tuyến bị gỡ hoặc hết thời gian chờ trước khi lên xe, chỗ giữ được hủy. Chỉ số trong hàng tuyến và tổng quan giao thông dùng cùng số chuyến đã hoàn tất.

Đo cùng một tuyến vòng ba trạm ở cả hai phiên bản. Hai trạm nằm ở dãy nhà phía tây và một trạm ở đoạn nối, trong tầm đi bộ tới việc làm phía đông. Dùng trần 108 xe để tăng cỡ mẫu 50% so với mốc 72. Khi thử 144 xe, seed 2027 kẹt cứng ở cả hai nhánh và chỉ có 83 lượt ô tô.

Mũi tên đọc từ không tuyến sang có tuyến. Tải hành lang là trung bình của ba đoạn đo và gồm cả buýt lẫn xe dịch vụ. Cột chuyển chuyến ở bản cũ là số lần ô tô được giữ lại. Bản mới ghi số chuyến đã xuống đúng trạm trong số yêu cầu được nhận.

| Seed | Phiên bản | Chuyến ô tô | Chuyển chuyến | Tổng lượt xuống buýt | Tải hành lang | Tây | Đoạn nối | Dãy đầu | Đông (đối chứng) |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 42 | Trước | 936 → 795 | 73 | 1.878 | 0,11645 → 0,12184 | 0,05807 → 0,07601 | 0,18503 → 0,19706 | 0,10627 → 0,09246 | 0,01492 → 0,01664 |
| 42 | Sau | 936 → 639 | 107 / 120 | 1.854 | 0,11645 → 0,09258 | 0,05807 → 0,06318 | 0,18503 → 0,13328 | 0,10627 → 0,08129 | 0,01492 → 0,01229 |
| 1337 | Trước | 796 → 792 | 98 | 1.844 | 0,14878 → 0,12764 | 0,06534 → 0,07489 | 0,26495 → 0,20379 | 0,11604 → 0,10423 | 0,01257 → 0,01648 |
| 1337 | Sau | 796 → 596 | 115 / 124 | 1.735 | 0,14878 → 0,11162 | 0,06534 → 0,07240 | 0,26495 → 0,17228 | 0,11604 → 0,09019 | 0,01257 → 0,01316 |
| 2027 | Trước | 758 → 696 | 61 | 1.762 | 0,11566 → 0,11729 | 0,06428 → 0,07715 | 0,15753 → 0,18015 | 0,12518 → 0,09457 | 0,01914 → 0,01647 |
| 2027 | Sau | 758 → 639 | 106 / 121 | 1.788 | 0,11566 → 0,09774 | 0,06428 → 0,06288 | 0,15753 → 0,13903 | 0,12518 → 0,09131 | 0,01914 → 0,01621 |

Tải trung bình ba đoạn của bản sau giảm 15,5–25,0% so với đối chứng cùng seed. Đoạn tây riêng lẻ vẫn tăng tải ở seed 42 và 1337.

Cả tám mục tiêu của kịch bản mở rộng đều đạt ở mỗi seed trước và sau. Bàn đo kinh tế chuẩn cho cùng kết quả ở hai phiên bản.

| Seed | Phá sản | Mốc 500 dân (phút) | Mốc 1.500 dân (phút) | Quỹ giữa kỳ | Ròng âm dài nhất (phút) | Hạnh phúc nửa sau | Thất nghiệp nửa sau | Giữ dân |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 42 | 0 | 10 | 21 | 252.022 | 0 | 62,83 | 11,33% | 99,81% |
| 1337 | 0 | 10 | 21 | 252.623 | 0 | 62,92 | 11,33% | 99,81% |
| 2027 | 0 | 10 | 21 | 255.701 | 0 | 62,88 | 11,49% | 99,81% |

## Kết quả PR nâng cấp đường có tác dụng thật

Đo lại với cùng ba seed, nâng đoạn tây đường chính hoặc nhánh đông ngoài cùng phía nam ở tick 1.501. Các chênh lệch so với đối chứng cùng seed và cùng phiên bản. Lấy trung bình tick 1.501–3.000 cho tải, lưu thông và hạnh phúc. Khoản giao thông của nhà mặt đoạn tây được cân theo số dân.

Công thức cũ có đếm làn ô tô và xe tải, nhưng dùng tỷ lệ tải làm trọng số rồi chặn độ trễ ở 4. Vì vậy giảm tải ở đoạn đông vẫn có thể cho 0 điểm % lưu thông. Bản sửa lấy trung bình điểm từng đoạn theo số chuyến tổng hợp hoặc số xe đang chạy trên đoạn. Tải tổng hợp dùng sức chứa hiệu chỉnh theo làn và tốc độ giới hạn tham gia chọn tuyến. Khi có xe thực, tải lấy từ mật độ làn và tốc độ xe, nên hàng chờ do tín hiệu hoặc nút giao đi vào số đo qua chuyển động của xe. Bàn đo tổng hợp không mô phỏng pha đèn. Bảng đường hiển thị tải và thời gian đi tăng ước tính từ cùng tải mà nhà mặt đường dùng để tính phạt.

| Nâng cấp | Δ tải mới (điểm %) | Δ độ trễ mới (điểm %) | Δ lưu thông cũ → mới (điểm %) | Δ hạnh phúc cũ → mới (điểm) | Δ khoản giao thông nhà mặt đoạn tây sau sửa (điểm) |
|---|---:|---:|---:|---:|---:|
| Đoạn tây đang tắc | −37,81 | −30,27 | 0,00 → +1,97 đến +1,98 | −0,49 đến −0,38 → +0,20 đến +0,32 | +1,97 đến +1,98 |
| Đoạn đông ít xe hơn | −23,83 | −22,37 | +1,00 → +0,98 đến +1,00 | −0,33 đến +0,76 → −0,01 đến +0,03 | 0,00 |

Cả ba seed đều đạt 8 mục tiêu kinh tế mở rộng. Trung vị thời gian trung bình của `CityEconomyV2.Tick()` qua 36 lượt là 604,40 → 607,70 µs (+0,55%) trên .NET. Thời gian từng seed dao động và phép đo này chỉ bao gồm tick kinh tế.

Sinh lại thành phố mẫu do cách tính giao thông làm hạnh phúc mẫu tăng từ 98 lên 99 và thay đổi kết quả vận hành đã lưu.

## Kết quả PR miễn phí xe công cộng gắn với dịch vụ thật

Khi có trạm trong quận đã phục vụ một chặng khách, nhà có kết nối đường trong bán kính 100 m của trạm nhận +5 điểm. Trợ giá bằng tiền vé được miễn cho khách đã đến trạm. Nếu hai đầu chặng cùng miễn vé, quận xuất phát chịu chi phí. Chính sách toàn thành phố cũng dùng vùng phục vụ thực tế và ghi trợ giá vào quỹ chung nếu chặng chưa có quận tài trợ. Vùng phục vụ được xác nhận lại sau khi mạng lưới thay đổi.

Mỗi ô là chênh lệch bật trừ tắt, ghi theo thứ tự trước → sau sửa. Cùng seed và cùng tuyến trong từng cặp. Hạnh phúc trung bình và trợ giá cộng dồn lấy từ tick 1.501 đến 3.000. Điểm chính sách tính theo lượt cư dân, còn quỹ lấy ở cuối kỳ. Chênh lệch quỹ gồm cả thay đổi dân số, thuế và xây dựng trong kịch bản.

| Quận | Seed | Δ điểm chính sách | Δ hạnh phúc TP | Δ trợ giá | Δ quỹ cuối | Δ khách buýt |
|---|---:|---:|---:|---:|---:|---:|
| Trống | 42 | +5,00 → 0,00 | +5,06 → 0,00 | +388.904 → 0 | −387.480 → 0 | 0 → 0 |
| Trống | 1337 | +5,00 → 0,00 | +5,04 → 0,00 | +388.904 → 0 | −387.528 → 0 | 0 → 0 |
| Trống | 2027 | +5,00 → 0,00 | +5,15 → 0,00 | +395.248 → 0 | −393.413 → 0 | 0 → 0 |
| Có buýt | 42 | +5,00 → +2,01 | +4,96 → +1,91 | +388.904 → +2.644 | −476.411 → −91.518 | −39 → −39 |
| Có buýt | 1337 | +5,00 → +2,01 | +5,09 → +2,09 | +388.904 → +2.724 | −387.490 → −2.596 | +1 → +1 |
| Có buýt | 2027 | +5,00 → +2,02 | +5,18 → +2,10 | +395.248 → +2.724 | −393.484 → −2.573 | +1 → +1 |

Bàn đo mở rộng chuẩn đạt 8/8 mục tiêu ở từng seed trước và sau sửa.

## Kết quả PR vùng phủ y tế giảm từ từ khi ngân sách thấp

Ở ngân sách 50/100/150%, bán kính theo đường và công suất khám lần lượt bằng 75/100/125% mức chuẩn. Chi vận hành y tế trong kịch bản là 43/86/129 mỗi tick.

Đo ở seed 42, 1337 và 2027. `gameplay-expansion.csv` lấy mẫu tick 1.501–3.000. `health-funding-recovery.csv` lấy mẫu tick 2.251–3.000, từ lúc nhánh thử trở về 100%, cùng hai nhánh giữ 50% và 100%. Chờ xe tang là số tick chờ trung bình ở nhà đang có người mất, cân theo số cư dân. Quỹ lấy ở tick 3.000.

Đính chính đơn vị trong báo cáo y tế ở trên. Mỗi đơn vị của cột chờ cũ là một lần lấy mẫu theo chu kỳ nhà ở (20 tick mô phỏng), tính cả lần bắt đầu chờ. Bàn đo mai táng `deathcare-expansion.csv` đo tuổi tồn đọng của từng đợt chờ theo tick mô phỏng, từ mẫu đầu tiên thấy nhà còn người mất.

| Chênh lệch ghép cặp qua ba seed | Phủ y tế (điểm %) | Hạnh phúc (điểm) | Dân có cảnh báo chờ (điểm %) | Chờ xe tang (tick) | Quỹ cuối |
|---|---:|---:|---:|---:|---:|
| 50% so với 100%, trước sửa | −37,71 đến −36,11 | −13,14 đến −12,17 | +16,58 đến +18,10 | +0,70 đến +1,32 | +23.107 đến +134.112 |
| 50% so với 100%, sau sửa | −19,04 đến −17,45 | −8,91 đến −7,94 | +15,05 đến +16,01 | +0,68 đến +1,74 | −30.749 đến +144.192 |
| Về 100% so với giữ 50%, sau sửa, 750 tick cuối | +17,46 đến +18,82 | +6,20 đến +7,17 | −7,99 đến −4,87 | +0,11 đến +1,95 | −31.525 đến −27.251 |

Các lượt 100% và 150% cho cùng kết quả trước và sau. Sau khi khôi phục ngân sách, phủ y tế về gần đối chứng 100%. Tỷ lệ cư dân gặp cảnh báo giảm. Thời gian chờ trung bình ở các nhà còn tồn đọng tăng. Kịch bản mở rộng ở ngân sách mặc định đạt đủ 8 mục tiêu cho cả ba seed.

## Kết quả PR dự báo số dân được phủ thêm khi đặt công trình dịch vụ

Bàn đo ghi `coverage-preview.csv` ở tick 1.500. Mỗi phép thử giữ nguyên dân số, giờ và ngân sách, rồi đo lại độ phủ ngay sau khi xây. Ca thiếu trường dùng cùng lô ở khu tây sau khi đóng trường tiểu học hiện hữu. Cả ba seed cho cùng kết quả.

| Công trình | Dân được phủ trước → sau | Dự báo | Chênh lệch thực |
|---|---:|---:|---:|
| Trường tiểu học | 2.032 → 2.032 | 0 | 0 |
| Bệnh viện | 1.392 → 2.032 | +640 | +640 |
| Đồn công an | 881 → 2.032 | +1.151 | +1.151 |
| Trường tiểu học ở khu thiếu trường | 0 → 2.032 | +2.032 | +2.032 |

## Vòng 2 của PR thuế nhà ở

Nhu cầu âm làm giảm tần suất đón cư dân vào nhà đủ điều kiện. Sau ba chu kỳ nhà ở liên tiếp có nhu cầu dưới −12, cư dân có thể rời đi theo pha riêng của từng nhà. Nhu cầu càng thấp thì càng để lại nhiều chỗ trống, với dốc tăng thêm dưới −24. Nhà còn đủ điều kiện có thể đón cư dân trở lại khi nhu cầu hồi phục. Thống kê nhà ở ghi nhận lý do rời đi là nhu cầu thấp. Nhà đang có dân dùng bộ đếm đã có trong save để tiếp tục đúng nhịp khi nạp lại.

Ba seed 42, 1337 và 2027 áp thuế từ tick 1.501. Tổng thu là toàn bộ thu ngân sách cộng dồn qua tick 3.000. Các thay đổi dưới đây so với lượt giữ thuế nhà ở 10% cùng seed.

| Thuế nhà ở | Δ tổng thu trước sửa | Δ tổng thu sau sửa | Δ dân cuối trước sửa | Δ dân cuối sau sửa |
|---|---:|---:|---:|---:|
| 5% | −22,31% đến −20,64% | −22,31% đến −20,63% | +9,13% đến +12,18% | +9,13% đến +12,18% |
| 15% | +13,89% đến +14,09% | +11,30% đến +11,36% | −3,06% | −7,45% đến −7,26% |
| 20% | +27,50% đến +27,68% | +10,48% đến +10,59% | −3,06% | −22,84% đến −22,17% |

Hạ 15% về 10% ở tick 2.251 giúp cả ba seed tăng từ 1.938 lên 2.093 dân. Dân cuối cao hơn lượt tiếp tục giữ 15% từ 152 đến 156 người.

Kịch bản mở rộng giữ 10% đạt đủ tám mục tiêu ở cả ba seed. Bàn đo kiểm tra hạnh phúc và thất nghiệp trung bình nửa sau cùng tỷ lệ dân cuối kỳ so với đỉnh.
