# Baseline kinh tế V2

Đo trên mã mô phỏng của `origin/main` tại commit `6b48ca5ebba7edab5472506b98c75973987dc94d`. Bộ đo đọc tổng việc làm từ vòng tính ngân sách V2. Mỗi kịch bản dùng vốn đầu 80.000, chạy seed 42, 1337 và 2027, với 3.000 tick theo lịch đo. [GameClock](../Assets/Scripts/Simulation/GameClock.cs) quy định 1 tick bằng 1,5 giây ở tốc độ 1×, tức 40 tick/phút và 75 phút cho cả lượt. V2 dừng cập nhật ở tick phá sản.

Kịch bản mở rộng thử xây mỗi 180 tick (4,5 phút), tối đa sáu đợt theo tỷ lệ 6 nhà ở : 2 thương mại : 1 công nghiệp, giữ lại 5.000 và xây cơ sở dịch vụ khi mở khóa. Bản đồ bờ sông dùng bố cục cố định. Chính sách xây dựng của bộ đo hiện chỉ bổ sung công trình theo lịch, chưa thay thế công trình hỏng.

| Kịch bản | Quỹ thấp nhất | Quỹ cuối | Dân đỉnh → cuối | Việc làm cuối | Ròng tick cuối | Tick phá sản |
|---|---:|---:|---:|---:|---:|---:|
| Thị trấn nhỏ | 67.194 | 193.643 | 40 → 40 | 48 | +57 | — |
| Nhiều dân, ít việc | 62.968 | 337.297–337.537 | 215 → 0 | 38 | −36 | — |
| Nhiều công nghiệp | 57.731 | 1.275.952 | 40 → 40 | 208 | +421 | — |
| Mở rộng chủ động | −39.552 đến −39.382 | −39.552 đến −39.382 | 913 → 0 | 12 | −330 | 2.032–2.057 |
| Chỉ có 460 m đại lộ | −16.799 | −16.799 | 0 → 0 | 0 | −140 | 556 |

Số trong bảng là khoảng qua ba seed hoặc giá trị chung. Cột cuối kỳ dùng trạng thái tại tick phá sản nếu mô phỏng dừng sớm. Kịch bản chỉ có đường cạn quỹ lần đầu ở tick 437 (10,93 phút), phá sản ở phút 13,90. Kịch bản nhiều dân có mẫu thất nghiệp lên đến 74% và cả sáu nhà bỏ hoang vào cuối lượt.

## Khung mục tiêu cho kịch bản mở rộng

| Mục tiêu | Quan sát | Đạt |
|---|---|---:|
| Không phá sản trong 75 phút | Cả ba seed phá sản ở phút 50,80–51,43 | 0/3 |
| 500 dân trong 5–25 phút | Cả ba chạm ở tick 360 (9 phút) | 3/3 |
| 1.500 dân trong 15–55 phút | Đỉnh 913 dân, chưa chạm mốc | 0/3 |
| Quỹ ở phút 37,5 ≤ 4× vốn đầu (320.000) | 136.498–144.418 | 3/3 |
| Sau phút 15, chuỗi ròng vận hành âm dài nhất ≤ 5 phút | 33,43–34,05 phút | 0/3 |

Trần quỹ áp dụng tại thời điểm giữa lượt. Mức quỹ cao nhất trong các mẫu mở rộng là 439.673–440.997 ở tick 700.

Ở mẫu tick 700, cả ba seed mở rộng mất thuế R/C/I, phí tiện ích và chi điện cùng về 0, còn chi đường và dịch vụ. Nên đối chiếu vòng đời công trình ở [CityIncidentsV2](../Assets/Scripts/Simulation/V2/CityIncidentsV2.cs), cách [UtilitiesV2](../Assets/Scripts/Simulation/V2/UtilitiesV2.cs) ngừng tính công suất cho công trình sập, và điều kiện đủ điện, nước sạch, nước thải để thu thuế trong [CityEconomyV2](../Assets/Scripts/Simulation/V2/CityEconomyV2.cs). Mẫu ngân sách chưa xác định được sự cố cụ thể ở nhà máy. Ở kịch bản nhiều công nghiệp, thuế công nghiệp riêng đã đạt 312/tick ở mẫu cuối với 40 dân. Cơ sở tính thuế C/I trong `SimulateEconomy` dùng số việc làm hoạt động, nên đáng đối chiếu với chênh lệch giữa 25 lao động và 208 việc làm ở mẫu đó.

```bash
XCITY_BALANCE_BENCH=1 XCITY_BALANCE_OUT=/tmp/xcity-balance-bench \
  dotnet test Tests/XCity.Simulation.Tests --filter FullyQualifiedName~V2EconomyBalanceBench
```
