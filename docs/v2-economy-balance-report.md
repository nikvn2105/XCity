# Báo cáo cân bằng kinh tế V2

Đợt đầu đo bản gốc `113a7f6` trước khi giảm phí duy trì phố và mở rộng bán kính dịch vụ, rồi chạy lại cùng dữ liệu trên nhánh `v2/economy-balance`. Ba kịch bản dài dùng seed 42 và cấu hình của `LongRunningCitiesStaySolventAndAuditable`. Mỗi hàng ghi số dư sau tick và các khoản thu, chi của riêng tick đó. Thuế theo thứ tự dân cư / thương mại / công nghiệp. Chi công trình gồm dịch vụ công và công trình khác. Chi tiện ích gồm điện, nước, nước thải và rác. Chi xây dựng đã trừ vào số dư.

## Thành phố mới

Dùng bản đồ Classic, cao tốc ban đầu và ba đoạn `Street` tổng chiều dài ngang 500 m. Xây qua công cụ báo giá và hạch toán của V2. Vốn ban đầu 50.000, chi xây đường 10.003, còn 39.997 trước tick đầu. Dân số, hạnh phúc hiển thị, thuế, chi công trình và chi tiện ích đều bằng 0 tại mọi mốc. Cao tốc ban đầu được miễn phí duy trì.

| Tick | Tiền trước | Tiền sau | Chi đường trước / sau | Ròng trước / sau |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 39.997 | 39.997 | 0 / 0 | 0 / 0 |
| 1 | 39.494 | 39.871 | 503 / 126 | −503 / −126 |
| 40 | 19.877 | 34.957 | 503 / 126 | −503 / −126 |
| 80 | −243 | 29.917 | 503 / 126 | −503 / −126 |
| 100 | −10.303 | 27.397 | 503 / 126 | −503 / −126 |
| 119 (phá sản trước chỉnh) | −19.860 | — | 503 / — | −503 / — |
| 200 | — | 14.797 | — / 126 | — / −126 |
| 300 | — | 2.197 | — / 126 | — / −126 |
| 318 (cạn tiền sau chỉnh) | — | −71 | — / 126 | — / −126 |
| 357 (phá sản sau chỉnh) | — | −4.985 | — / 126 | — / −126 |

Ở bản gốc, `UpkeepPerMeter = 1` cho `Street` và phí được làm tròn lên theo từng đoạn. Đây là toàn bộ chi phí vận hành trong bài đo. Mức −392/tick được báo từ Unity phù hợp với khoảng 390 m phố có thu phí theo đơn giá cũ. Bài đo dùng 500 m.

Với vốn 50.000 sau đợt đầu, thành phố giữ số dư dương đến hết tick 317, cạn tiền tại tick 318, tương đương 7 phút 57 giây ở tốc độ 1×. Test hồi quy kiểm tra số dư dương sau 200 tick, tương đương 5 phút. Ở mốc đó, kịch bản chỉ có đường còn 14.797. Phần bổ sung dưới đây đo cả thời gian xây dựng và vận hành tiện ích.

## Kịch bản dài

Trong bảng, `→` nối số đo trước và sau chỉnh. Chỉ ghi một số khi cả hai lần đo trùng nhau.

| Kịch bản | Tick | Tiền | Thuế dân cư / thương mại / công nghiệp | Chi đường | Chi công trình | Chi tiện ích | Tổng chi | Ròng | Dân | Hạnh phúc |
| --- | ---: | ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Starter | 1 | 2.981.900 → 2.982.215 | 0 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −575 → −260 | 0 | 0 |
| Starter | 500 | 2.734.375 → 2.920.773 | 95 → 168 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −480 → −92 | 86 → 150 | 50 → 61 |
| Starter | 1.000 | 2.498.134 → 2.877.855 | 94 → 170 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −481 → −90 | 85 → 151 | 50 → 61 |
| Starter | 2.000 | 2.025.616 → 2.792.055 | 96 → 170 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −479 → −90 | 87 → 151 | 50 → 61 |
| Growth | 1 | 2.981.725 → 2.982.040 | 0 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −575 → −260 | 0 | 0 |
| Growth | 500 | 2.736.098 → 2.925.275 | 88 → 170 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −487 → −90 | 81 → 154 | 51 → 61 |
| Growth | 1.000 | 2.500.258 → 2.887.233 | 88 → 168 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −487 → −92 | 81 → 153 | 51 → 61 |
| Growth | 3.000 | 1.556.858 → 2.735.116 | 88 → 171 / 76 / 290 | 420 → 105 | 81 | 440 | 941 → 626 | −487 → −89 | 81 → 155 | 51 → 60 |
| Metropolis | 1 | 2.976.695 → 2.977.011 | 0 / 62 → 63 / 290 | 420 → 105 | 317 | 440 | 1.177 → 862 | −825 → −509 | 0 | 0 |
| Metropolis | 500 | 2.658.075 → 2.823.094 | 215 → 234 / 62 → 63 / 290 | 420 → 105 | 317 | 440 | 1.177 → 862 | −610 → −275 | 159 → 168 | 60 → 73 |
| Metropolis | 600 | 2.599.395 → 2.797.856 | 285 → 306 / 62 → 63 / 290 | 420 → 105 | 317 | 440 | 1.177 → 862 | −540 → −203 | 227 → 237 | 60 → 73 |
| Metropolis | 1.000 | 2.399.608 → 2.734.178 | 338 → 368 / 62 → 63 / 290 | 420 → 105 | 317 | 440 | 1.177 → 862 | −487 → −141 | 276 → 300 | 60 → 71 |
| Metropolis | 2.000 | 1.917.751 → 2.593.178 | 341 → 368 / 62 → 63 / 290 | 420 → 105 | 317 | 440 | 1.177 → 862 | −484 → −141 | 279 → 300 | 59 → 71 |
| Metropolis | 4.000 | 954.151 → 2.311.178 | 341 → 368 / 62 → 63 / 290 | 420 → 105 | 317 | 440 | 1.177 → 862 | −484 → −141 | 279 → 300 | 59 → 71 |

Metropolis mở khu ở gần dãy nhà máy tại tick 501. Với bán kính dịch vụ V2 bằng `ServiceCatalog.Radius × 4 m`, 132/279 dân ở hộ có trẻ em thiếu giáo dục và 108/279 ở hộ có người cao tuổi thiếu y tế cuối kỳ. Mỗi thiếu hụt trừ 6 điểm cho hộ tương ứng, đồng thời hộ mất 15 điểm thưởng của từng dịch vụ chưa phủ. Cả 279 dân có công viên và đủ tiện ích. Không hộ nào có phủ cảnh sát. Công thức hạnh phúc V2 tính ô nhiễm và giá đất, với mức trừ ô nhiễm bình quân khoảng 2,3 điểm cuối kỳ. Giao thông và mật độ không có khoản phạt trực tiếp trong công thức.

Sáu nhà ống mới chiếm 108/279 dân cuối kỳ. Bốn căn ngoài tầm giáo dục, gần nhà máy hơn, chỉ đạt 48–52 điểm khi đọc từng căn sau tick 4.000. Công thức lấy trung bình theo số dân, vì vậy việc khu mới lấp nhanh bằng nhà ống làm các căn này có trọng số lớn. Sau chỉnh, chỉ còn 42/300 dân ở hộ có trẻ em thiếu giáo dục và 72/300 ở hộ có người cao tuổi thiếu y tế. Phạt ô nhiễm cuối kỳ vẫn khoảng 2,7 điểm bình quân. Starter và Growth trước chỉnh cũng có độ phủ giáo dục và y tế thấp. Test cũ chỉ áp dụng ngưỡng 60 cho Metropolis.

## Tham số và golden

- **Phí duy trì phố cơ bản V2 × 0,25** cho `Street` và `OneWay` để dành thêm thời gian xây khu ở. Chiều dài tính phí được làm tròn tới centimet rồi mới làm tròn tiền lên theo đoạn, tránh thêm một đồng do sai số số thực.
- **Bán kính dịch vụ công V2 × 5,5 m mỗi đơn vị của danh mục**, trước đây là × 4 m, để trường học, y tế, cảnh sát và cứu hỏa phục vụ xa hơn trên mạng phố mét. Ví dụ, trường tiểu học và phòng khám tăng từ 40 lên 55 m, đại học từ 80 lên 110 m. Bảng xây dựng hiển thị bán kính từ cùng tham số.

Metropolis vẫn chi 862/tick và thâm hụt 141/tick ở mốc 4.000. Thành phố mẫu có thuế suất cao và mạng đường lớn, ở tick 1 vẫn trả 24.303/tick trên 54.099 tiền thuế, khoảng 45% doanh thu. Trong đó phí đường là 18.102/tick, trước chỉnh là 27.300/tick. Sau 250 tick, nó thu 44.482 và chi 24.303 mỗi tick. Công trình, tiện ích và các loại đường lớn vẫn tạo áp lực chi phí.

- Snapshot thành phố mẫu ở tick 1 cập nhật từ **30.818 dân / 4.733.593 tiền** thành **30.818 dân / 4.742.791 tiền** do chi đường giảm 9.198 ở tick tạo snapshot. Snapshot dùng các số nguyên cho dân số, tiền và ngân sách.
- Benchmark FNV-1a cập nhật từ `82B15844C28663ED` sang `456F6A35674510F1`. Benchmark dùng 2.048 đoạn `Street` có tính phí và trộn số dư nguyên vào hash. Tick 64 vẫn có 112.640 dân.

## Bổ sung sau chơi thử: chuỗi khởi đầu đến hai hồ

Đo trên bản đồ Continent seed 7, có cao tốc tạo sẵn. Mạng phố thử nghiệm bắt đầu cách đầu đường miễn phí 24 m. Hai tuyến dùng chung 216 m đầu và dẫn tới hai hồ cách khoảng 390 m và 550 m theo đường. Cả nhà và tiện ích dùng chung mạng phố. Kịch bản xây tuyến thứ nhất ở tick 40, tuyến thứ hai và ba tiện ích ở tick 80, rồi xây bốn nhà phố và tô hai khu ở mật độ thấp tại tick 120. Sáu đoạn được xây qua báo giá V2, gồm 538 chi san nền. Mô phỏng chạy ở nhịp tương đương 6 phút ở tốc độ 1× đến tick 240.

| Khoản chi xây dựng | Vốn 50.000 | Vốn 80.000 |
| --- | ---: | ---: |
| Phố tới hai hồ, khoảng 730 m tổng cộng | 15.144 | 15.144 |
| Máy điện diesel | 700 | 700 |
| Trạm bơm nước nhỏ | 900 | 900 |
| Trạm xử lý nước thải | 1.000 | 1.000 |
| Bốn nhà phố xây tay | 200 | 200 |
| Bốn nhà tự mọc trong hai khu được tô | 175 | 175 |
| **Tổng chi xây dựng** | **18.119** | **18.119** |

| Mốc | Tiền với vốn 50.000 | Tiền với vốn 80.000 | Chi đường / điện / nước và thải mỗi tick | Thuế dân cư mỗi tick | Dân |
| --- | ---: | ---: | --- | ---: | ---: |
| 0, tạo thành phố | 50.000 | 80.000 | 0 / 0 / 0 | 0 | 0 |
| 40, vừa xây đường tới hồ thứ nhất | 41.819 | 71.819 | 0 / 0 / 0 | 0 | 0 |
| 80, vừa xây tuyến thứ hai và lắp tiện ích | 28.336 | 58.336 | 98 / 0 / 0 | 0 | 0 |
| 120, vừa xây nhà và tô hai khu ở | 17.016 | 47.016 | 183 / 50 / 45 | 0 | 0 |
| 140, có dân và thuế đầu tiên | 11.290 | 41.290 | 183 / 50 / 45 | 9 | 17 |
| 160 | 5.935 | 35.935 | 183 / 50 / 45 | 34 | 34 |
| 200 | −3.825 | 26.175 | 183 / 50 / 45 | 34 | 34 |
| 220 | −8.720 | 21.280 | 183 / 50 / 45 | 19 | 26 |
| 224, vốn 50.000 phá sản | −9.756 | — | 183 / 50 / 45 | 19 | 26 |
| 240 | — | **16.120** | 183 / 50 / 45 | 39 | 39 |

Ngân sách trong bảng là chi phí của tick vừa kết thúc. Đường và công trình đặt ngay sau tick đó bắt đầu tính phí ở tick kế tiếp. Hai lần đo có thuế thương mại, thuế công nghiệp và chi công trình ngoài tiện ích bằng 0 trong kịch bản này.

Với 50.000, thành phố sang âm tại tick 185 và phá sản tại tick 224. Đường chiếm 84% tiền xây dựng, còn nhà chỉ tốn 375. Vận hành đã tiêu ròng 45.761 đến tick 240 trong lần chạy hoàn chỉnh. Tăng **vốn khởi đầu từ 50.000 lên 80.000** cho thành phố mới tạo đủ dư địa cho khoản chi lặp lại. Mức vốn tối thiểu để kịch bản đã đo còn 10.000 ở tick 240 là 73.880. Chọn 80.000 để làm tròn và để lại thêm dự phòng cho cách xây khác.

Test hồi quy yêu cầu còn ít nhất 10.000 sau 240 tick, có thuế dân cư, có nhà tự mọc, ít nhất bốn nhà đã có dân và mọi nhà có dân đều được cấp điện, nước sạch và xử lý nước thải. Sổ ngân sách vẫn khớp với tiền mặt, với số dư vay bằng 0. Ở mốc 240, thành phố vẫn thâm hụt 239 mỗi tick, nên khu ở đầu tiên vẫn cần phát triển nguồn thu. Khoản tăng chỉ cấp khi tạo thành phố bằng vốn mặc định. Save và thành phố mẫu tiếp tục dùng số dư đã lưu.

## Kiểm chứng

- `dotnet test Tests/XCity.Simulation.Tests` qua đủ 367 test, gồm chuỗi khởi đầu, kiểm toán ngân sách, lưu/tải và benchmark không cấp phát trong tick.
- `dotnet build Tests/XCity.CompileCheck` và cùng lệnh với `-p:CapturePreview=true` đều build thành công.
- `python .github/scripts/verify-unity-meta.py` xác minh 262 GUID.

Số đo chạy trên .NET 8 Windows x64. Các lệnh .NET có cảnh báo `NU1900` do môi trường không truy cập được nguồn dữ liệu lỗ hổng NuGet.
