# Giai đoạn 5: giao thông thật (bản thiết kế)

## Quyết định của Anh NiK (28/11)
- Kẹt xe phạt **cục bộ**: giảm hài lòng và giá đất ở ô cạnh đường kẹt.
- Đi làm xa hoặc đường kẹt → **không lấp được việc** (thiếu người làm, ít thuế).
- Xe buýt: **vé bù một phần phí** (~50–80%), lợi ích chính là giảm kẹt.
- Xe trên màn hình chỉ xuất hiện khi có công trình (đã sửa trước 5a).

## Hiện trạng trước 5a
- Kẹt xe tính **cho cả mạng đường**: `traffic = min(người đi làm, việc làm) × 100 / sức chứa mạng` (`RefreshTraffic`). Một con số cho cả thành phố liền mạch → không có "điểm nghẽn", người chơi không có gì để sửa ngoài xây thêm đường bất kỳ đâu.
- Hệ quả hiện có khi > 100%: −10 hài lòng, −12 giá đất cho mọi ô của mạng.
- Xe trên màn hình chỉ để nhìn (đi ngẫu nhiên/BFS), không phản ánh luồng thật.
- Sức chứa theo loại đường đã có (4a: đại lộ ×2, một chiều ×1,5).

## Hướng kỹ thuật
**Luồng theo ô đường, lấy mẫu chuyến đi** (rẻ, chạy được trên iPhone 11):
- Mỗi lần tính lại (khi đường/khu thay đổi, hoặc mỗi ~30 lượt): gom nhà và chỗ làm thành **cụm 8×8 ô**; mỗi cụm nhà gửi người đi làm tới các cụm việc gần nhất còn chỗ (theo khoảng cách đi đường). Tìm đường **một lần cho mỗi cụm nguồn** (Dijkstra trên đồ thị ô, trọng số = độ dài × hệ số kẹt), cộng luồng vào từng ô đường trên lộ trình.
- **Kẹt theo ô** = luồng / sức chứa loại đường. 2 vòng lặp (gán → tính kẹt → gán lại) để luồng tự né chỗ kẹt.
- **Thời gian đi làm** trung bình mỗi cụm → nhà quá xa/kẹt (> ngưỡng) không lấp được việc → giảm việc có người làm (đã có cơ chế `EmploymentAt`).
- Phạt hài lòng/giá đất **chỉ ở ô cạnh đường kẹt**, không cả mạng.
- Không lưu vào save (tính lại khi tải).

## Các bước
| Bước | Nội dung | Cỡ | Ai |
|---|---|---|---|
| 5a | Luồng theo ô + kẹt theo ô + thời gian đi làm; phạt cục bộ; lớp phủ **Giao thông** (xanh/vàng/đỏ trên từng ô đường); cân bằng lại kinh tế | L | Claude (mô phỏng) + Codex (lớp phủ) |
| 5b | **Xe buýt**: trạm (1 ô cạnh đường), công cụ vẽ tuyến (chạm các trạm theo thứ tự), xe buýt chạy theo tuyến; người trong bán kính trạm đi buýt → bớt luồng xe; vé + phí mỗi xe; bảng tuyến (số khách, lãi/lỗ) | L | Codex |
| 5c | Xe chở hàng: công nghiệp → thương mại/cảng, cộng luồng xe tải | M | Codex |
| 5d | Tàu điện ngầm: ga + đường hầm (không chiếm mặt đất), sức chở lớn | L | sau |

## Rủi ro
- Hiệu năng: số cụm nguồn × Dijkstra. Giới hạn ~300 cụm nguồn mỗi lần tính, chia nhiều khung hình.
- Cân bằng: kẹt cục bộ có thể làm thành phố cũ đột ngột kém vui → cần đo lại bằng `EconomyReportTests` (kịch bản Đô thị lớn) và chỉnh trước khi phát hành.
- Golden test `UtilityPerfTests` sẽ đổi (kẹt xe tham gia hài lòng) — ghi lại có chú thích.

## Triển khai 5a

- Mỗi cụm dùng điểm đại diện cho các lối vào đường đi được hai chiều với nhau trong cùng ô 8×8. Hai vòng định tuyến dùng cùng đồ thị có hướng. Các nhánh từ điểm đại diện tới lối vào thực tế cũng nhận tải. Giới hạn chuyến đi là chi phí tương đương 120 ô đường trống.
- Tải hiển thị là tỷ lệ giữa số chuyến trong một đợt khởi hành và sức chứa ô đường. Chia số chuyến thành ba đợt để cân bằng. Xanh dưới 70%, vàng từ 70% đến 100%, đỏ trên 100%. Ô cạnh đường đỏ chịu mức phạt −10 hài lòng và −12 giá đất.
- Unity thu thập dữ liệu theo từng khung hình. Từ 48 cụm trở lên, luồng nền định tuyến trên bản sao đồ thị. Kết quả chỉ công bố khi đủ hai vòng. Sửa đường hoặc thay đổi nguồn việc làm hủy phép tính cũ. Nếu tới lượt mô phỏng kế tiếp trong khi đang tính, lượt đó đợi kết quả, còn camera và giao diện vẫn hoạt động. Dữ liệu giao thông được tính lại khi tải save.

Bảng so sánh kết quả `EconomyReportTests` với `main` tại `6896352`, chạy .NET 8 Release với cùng kịch bản và thuế 10%.

| Kịch bản | Dân cuối kỳ | Hài lòng | Tỷ lệ lấp việc | Thuế thương mại + công nghiệp/lượt | Ròng/lượt |
|---|---:|---:|---:|---:|---:|
| Balanced | 180 → 180 | 20 → 13 | 81% → 79% | 153 → 154 | +208 → +189 |
| Metropolis | 20.196 → 16.588 | 77 → 68 | 100% → 86% | 15.672 → 11.547 | +11.830 → +5.636 |
| EarlyServices | 540 → 516 | 44 → 37 | 82% → 76% | 283 → 332 | −16 → −34 |

Balanced và Metropolis vẫn có lãi sau 2.000 lượt. EarlyServices phá sản ở lượt 691, so với 1.214 ở bản gốc. Cần chơi thử kịch bản mở rộng dịch vụ sớm khi kiểm tra cân bằng trên thiết bị.

Trên Windows, ca thử 89.771 ô đã sử dụng mất khoảng 1,49 giây để tính lại toàn bộ. Với ngân sách 4.096 bước mỗi phần, p90 là 0,44 ms và phần chậm nhất là 1,19 ms. Chưa đo trong Unity Player hoặc trên iPhone 11.

## Triển khai 5b

- Trong thanh xây dựng, mở **Xe buýt** để đặt **Trạm xe buýt** trên ô trống cạnh đường. Chọn **Tuyến xe buýt**, chạm ít nhất hai trạm theo thứ tự, xem đường nối rồi bấm **Tạo tuyến**. Các mũi tên duyệt những tuyến đã tạo. Mỗi tuyến là một vòng có một xe, tối đa 12 trạm và 1.024 bước đường. Một thành phố có tối đa 24 tuyến.
- Mỗi trạm dùng lối vào đường theo thứ tự ưu tiên ổn định của lưới. Tuyến tuân thủ lối ra có hướng, kể cả đường một chiều và cầu. Phá trạm hoặc cắt đường có thể làm tuyến gián đoạn. Tuyến được tính lại khi kết nối được khôi phục. Save 19 lưu ID và thứ tự trạm, rồi dựng lại lộ trình khi nạp. Save 18 trở xuống bắt đầu với danh sách tuyến trống.
- Hai đầu chuyến đi phải nằm trong bán kính 5 ô theo khoảng cách Manhattan và dùng được cùng một tuyến. Mỗi vòng tính của 5a gán chuyến theo chi phí đường và chi phí đi bộ, đợi, đi xe. Một tuyến nhận tối đa 24 lượt khách mỗi lượt mô phỏng. Xe buýt vẫn chiếm chỗ trên đường khi chạy rỗng. Dữ liệu khách và tải đường công bố cùng nhau.
- Trạm giá 150. Tuyến hoạt động chi 36 mỗi lượt và thu 1 cho mỗi khách. Tuyến đầy thu lại 24/36, khoảng 67% chi phí. Thu vé và chi vận hành hiển thị riêng trong ngân sách và bảng tuyến. Tuyến gián đoạn tạm ngừng cả thu lẫn chi.

## Triển khai 5d

- Chọn **Tàu điện ngầm → Ga metro** để đặt ga trên ô trống cạnh đường. Chọn **Tuyến metro**, chạm các ga theo thứ tự rồi xác nhận giá đường hầm. Mỗi tuyến phục vụ hai chiều, dài tối đa 512 ô và có tối đa 12 ga. Thành phố có tối đa 12 tuyến. Hầm đi dưới các ô mặt đất. Mất ga hoặc mất lối vào đường làm tuyến gián đoạn. Save 26 lưu ID và thứ tự ga, rồi dựng lại đường hầm khi tải. Save 25 từ bản thử 5d vẫn tải được.
- Vùng đi bộ tính theo khoảng cách Manhattan, tối đa 8 ô. Mỗi tuyến chở tối đa 120 khách mỗi lượt. Hai đầu chuyến đi dùng cùng một tuyến. Lớp phủ **Bản đồ → Giao thông công cộng** hiển thị tuyến, khách, trạng thái và ga có tổng lượt lên xuống cao nhất.
- Giá ga là 1.200, giá hầm là 40 mỗi ô. Vé là 1 mỗi khách. Mỗi tuyến hoạt động chi 120 cộng 2 mỗi ô hầm trong một lượt. Ga không tính thêm việc làm hay phí dịch vụ.
- Trong kịch bản Metropolis không lắp đèn, so sánh một lượt trên hai bản sao của cùng thành phố ở lượt 4.000. Tuyến 26 ô giữa hai ga (208, 417) và (234, 417) tốn 3.440 để xây, chở 120 khách và thu 120 trên phí vận hành 172. Tải trung bình tại 24 giao lộ đã chọn đi từ 687,54% xuống 567,50%. Tỷ lệ lấp việc tăng từ 86% lên 87% và ngân sách ròng tăng từ 4.558 lên 4.697 trong lượt đo. Đặt `XCITY_REPORT_METRO=1` khi chạy `EconomyReportTests` với console ở mức `detailed` để tái lập. Đây là phép đo mô phỏng một lượt.

## Đường sắt mặt đất

- Chọn **Công cộng → Đường ray** hoặc **Đường ray đôi** để kéo ray theo địa hình trên cạn. Hai tuyến tìm đường ngắn nhất qua các liên kết đã vẽ, kể cả qua cua. Có thể cắt nhau tại nút giao, nơi một tàu chờ cho đoàn kia qua hết. Các tuyến vẫn giữ riêng từng đoạn ray giữa hai ô.
- **Ga tàu hỏa** mới chiếm 3×2 ô. Chọn ô giữa ở mặt ray, chừa hai hàng ô trống giữa ray và đường bộ. Hai mặt tiếp giáp dài ba ô. Khi tạo tuyến có thể chạm bất kỳ ô nào trong ga. Ga 1×1 từ save thử nghiệm vẫn dùng được.
- Tàu khách có 4 toa, trong đó hai toa ở đầu và cuối có buồng lái. Tuyến chở thử tối đa 160 khách mỗi lượt, đi bộ tối đa 8 ô và thu 1 mỗi khách. Tàu hàng có 1 đầu máy và 4 toa, chở thử tối đa 12 lô hàng mỗi lượt. Lô đi tàu vẫn dùng xe tải ngắn ở cả hai đầu. Giao bằng đường bộ tiếp tục cạnh tranh theo chi phí.
- Ray giá 55 mỗi ô, ga giá 1.600. Phí mỗi lượt của tuyến khách là 155 cộng 2 mỗi bước ray và tuyến hàng là 90 cộng 2 mỗi bước. Mất kết nối thì dừng vận hành. Save 28 lưu cả sáu ô và hướng của ga mới. Lớp phủ **Giao thông công cộng** có mục **Tàu hỏa** để theo dõi hai loại tuyến.
- Với `XCITY_REPORT_RAIL=1`, `EconomyReportTests` thử một lượt trên hai bản sao Metropolis có cùng hành lang được dọn. Ca thử công nghiệp–thương mại có khoảng cách dài hơn xác nhận chuyển hàng sang ray làm giảm lượt xe tải trên chặng giữa, giữ xe tải ở hai đầu và trả hàng về đường bộ khi cắt ray.

## Đèn giao thông · bước 3 của công cụ đường

Ô có đèn tăng sức chứa **25%**. Sức chứa được tính theo phần tư để giữ nguyên phép làm tròn trên đường thường. Giá qua ô tăng **10% hoặc 20%** theo chẵn lẻ tọa độ, trung bình **15%**, để giữ độ phân giải chi phí hiện có. Nhánh main tại commit 956ba54 chưa tính khoản phạt riêng cho góc ngã tư trong định tuyến 5a. Phạt do quá sức chứa vẫn áp dụng theo tải sau khi tính sức chứa mới.

So sánh hai lượt EconomyReportTests Metropolis (.NET Release, thuế 10%, đến lượt 4.000). Chọn cùng 24 giao lộ có tải cao nhất ở đầu lượt 1.250. Chỉ lượt có đèn chi $2.880 để lắp ở các ô này.

| Chỉ số ở lượt 4.000 | Không lắp đèn | Lắp 24 cụm |
|---|---:|---:|
| Tải trung bình ở 24 giao lộ đã chọn | 687,54% | 549,33% |
| Số giao lộ đã chọn còn quá tải | 24 | 24 |
| Dân số | 16.332 | 16.332 |
| Tỷ lệ lấp việc | 86% | 86% |
| Thu nhập ròng mỗi lượt | $4.558 | $4.563 |
| Ngân quỹ | $16.874.376 | $16.885.441 |

Giữ mức tăng sức chứa 25%. Tải ở nhóm giao lộ giảm khoảng 20% trong phép đo, nhưng cả nhóm vẫn quá tải. Số liệu lấy từ mô phỏng, chưa bao gồm phép đo FPS hay quan sát hành vi xe trên thiết bị.


## Depot xe buýt và bãi đỗ xe

- **Xe buýt → Depot xe buýt** chiếm 2×2 ô, giá 1.200 và bảo trì 20 mỗi lượt. Depot phục vụ tối đa 6 tuyến. Theo thứ tự tạo tuyến, mỗi tuyến nhận depot còn chỗ có đường chạy ngắn nhất đến trạm đầu và có đường cho xe quay về. Các chặng tuân thủ chiều đường và hạn chế rẽ. Xe rời depot để vào vòng tuyến và quay về depot khi xóa tuyến, nếu đường về còn dùng được.
- Tuyến có vòng hợp lệ nhưng thiếu depot kết nối hoặc hết chỗ hiển thị **Chưa có depot**, không chạy xe, thu vé hay tính chi phí vận hành tuyến. Tuyến mất kết nối giữa các trạm hiển thị **Gián đoạn**. Phí bảo trì depot được tính riêng trong ngân sách công trình.
- Các tuyến có sẵn trong save từ schema 29 trở xuống dùng depot ảo cho đến lần đầu người chơi xây depot thật. Lưu lại thành phố vẫn giữ quyền dùng depot ảo của các tuyến đó. Tuyến tạo mới luôn cần depot thật. Sau lần xây đầu tiên, phá hoặc hoàn tác depot không làm depot ảo hoạt động lại.
- **Đường → Bãi đỗ xe** chiếm 2×2 ô, giá 400 và bảo trì 4 mỗi lượt. Phạm vi là 6 ô theo khoảng cách Manhattan tính từ ô gần nhất của bãi. Chuyến ô tô tới điểm làm việc thương mại hoặc văn phòng trong vùng tạo 85% tải giao thông thường trong mô phỏng 5a. Ô thương mại được tăng 5% hệ số thuế. Mỗi ô chỉ nhận một lần hai hiệu ứng này, kể cả khi nhiều bãi cùng phủ tới. Số xe đỗ hiển thị tăng theo tỷ lệ lấp việc của khu thương mại và văn phòng trong phạm vi.
- Save schema 30 lưu hai loại công trình bằng ô neo và kích thước. Khi tải, thành phố dựng lại ô phụ, vùng phục vụ của bãi đỗ và phân công depot theo đường hiện có.

## Phố đêm và xe đỗ

- Mật độ xe và người trên màn hình dùng giờ trên đồng hồ game. Một ngày dài 20 phút thực ở tốc độ 1× và 70% thời gian dành cho ban ngày. Xe thường ở mức 15% từ 23:00 đến 05:00, tăng từ 15% lên 100% trong khoảng 05:00–07:00, lên 125% giờ đi làm, về 90% giữa ngày và đạt 130% lúc tan tầm. Từ 19:00 đến 23:00 mật độ giảm từ 80% xuống 15%. Các mốc chuyển tiếp có đoạn nội suy mượt. Từ 22:00 đến 05:00, người đi bộ ở mức 15%, ưu tiên đường gần cửa hàng, chợ đêm và trạm buýt hoặc metro. Chuyến đang chạy hay đang đi bộ có thể đi tới nơi trước khi mật độ giảm hẳn. Metro và xe khẩn cấp có lịch riêng.
- Sau 19:00, xe con đi hết chuyến rồi tìm chỗ đỗ trong phạm vi 8 ô theo khoảng cách Manhattan từ một nhà đã phát triển gần điểm xuất phát hoặc điểm cuối. Xe ưu tiên bãi đỗ có chỗ trống và có đường tới, sau đó mới chọn lề đường. Một bãi 2×2 có 16 chỗ. Một ô đường thẳng có tối đa hai xe mỗi chiều. Lề bị loại khi ở đại lộ, phố đi bộ, vịnh xe buýt, vạch qua đường, giao lộ, cầu hoặc đường cong.
- Xe đỗ ban đêm được gộp theo chunk, với tổng giới hạn hiển thị khoảng 400 xe. Chunk bãi và lề được dựng lại khi có lượt vào, lượt ra hoặc khi địa hình và chỗ đỗ thay đổi. Từ 05:00 đến 09:00 xe có các đợt rời chỗ cách nhau 15 phút game. Trong mỗi đợt, các xe trong tầm nhìn nhập làn lần lượt khi đường trống. Trong ngày, lượng xe đỗ trước khu thương mại và văn phòng phản ánh tỷ lệ lấp việc. Mục **Xe đỗ ban đêm** trong Cài đặt mặc định bật và tự tắt khi chọn đồ họa **Thấp**.
- Khoảng 22:30, xe buýt ở tuyến có depot thật đi hết vòng rồi về đỗ trong nhà xe có đèn. Xe của tuyến dùng depot ảo kết thúc ở trạm cuối. Từ 05:00, xe rời depot hoặc xuất hiện lại cách nhau khoảng 2,5 giây ở tốc độ 1×. Những thay đổi trên chỉ áp dụng cho hình ảnh. Giao thông 5a, khách đi xe, giá vé và chi phí vẫn tính theo mức trung bình cả ngày.

## Vỉa hè mở rộng và lối đi bộ

- Chọn **Đường → Vỉa hè** rồi chạm hoặc kéo trên đất trống. Vỉa hè dùng một ô, giá $15 mỗi ô. Vỉa hè có thể nối hai vỉa hè đường phố để tạo lối đi tắt cho người đi bộ.
- Chọn **Chỉnh đường → Mở rộng vỉa hè** trên đoạn đường ô tô thẳng, chọn trái, phải hoặc cả hai. Có thể kéo dọc đoạn đường để chọn độ dài. Cả hai cách đều xem trước và xác nhận một lượt, hỗ trợ hoàn tác.
- Lô được tính có mặt tiền nếu có ít nhất một ô ở mép lô đứng sau đúng một ô vỉa hè và một ô đường ô tô trên cùng hàng hoặc cột. Mặt tiền lấy ô đường ô tô làm điểm kết nối điện, nước và giao thông. Đường nằm chéo, nối ở xa hoặc cách qua hai ô vỉa hè chỉ cho người đi bộ sử dụng lối đi. Xóa đường phía trước làm mất mặt tiền qua ô đó.
- Dải chọn chạm vào công trình đã xây sẽ bị chặn, và lô nhiều ô được đánh dấu toàn bộ. Ô phân khu đơn còn trống có thể dùng để lát vỉa hè. Vỉa hè nằm ngoài mạng xe cơ giới.

## Cảng hàng hóa, bến phà và bến du thuyền

Các công trình mới nằm trong nhóm **Đường thủy**. Chạm một góc lô sát biển.
Game thử các hướng để cầu cảng quay ra biển và tìm lối xe ở mép đối diện.
Khung xem trước hiển thị cả lô đất lẫn mặt nước. Cầu mới phải tránh vùng cập bến.

| Công trình | Lô đất | Vùng nước cập bến | Giá xây | Phí mỗi lượt |
|---|---:|---:|---:|---:|
| Cảng hàng hóa | 4×3, gồm bãi container 3×3 và dải cổng 1×3 | 6×3 thường, 9×3 siêu container | 4.600 | 48 |
| Bến phà | 3×2 | 4×2 | 1.650 | 12 |
| Bến du thuyền | 2×2 | 3×2 | 950 | 6 |

Cảng hàng hóa mở ở 2.000 dân. Tàu container 5×1,5 ô chở tối đa **8 đơn vị/chuyến**.
Tàu siêu container 7×2 ô chở tối đa **16 đơn vị/chuyến** và cần cầu bến 9×3
cùng đoạn luồng thẳng chạy dọc cầu bến. Tàu lùi ra theo hướng vừa cập bến.
Một cảng xử lý tối đa **24 đơn vị/lượt**, tính chung hàng nhập và hàng xuất.
Tuyến tàu hàng đường sắt vận chuyển tối đa **12 đơn vị/lượt**. Xe tải đi giữa
cảng và các ô sản xuất hoặc tiêu thụ bằng mạng đường hiện tại. Khi hai tàu lớn
cùng có đủ hàng, lượt đầu xử lý 16 + 8 đơn vị. 8 đơn vị còn lại được ghi vào
chuyến đang chờ và được tính trước khi xếp chuyến tiếp theo. Bảng thông tin cảng
hiện lượng nhập, xuất, hàng chờ và khả năng đón tàu siêu container.

Trong **Tuyến phà**, chạm hai bến có đường nối rồi xác nhận. Game tìm luồng biển
giữa hai bến và kiểm tra khoảng không khi đi dưới cầu. Tuyến tạm ngừng nếu mất
đường vào bến hoặc luồng nước bị chặn. Mỗi lượt tuyến chở tối đa 60 khách,
ước tính từ số dân và chỗ làm trong bán kính 6 ô quanh hai bến. Vé 1/khách và
phí vận hành 10/tuyến/lượt được ghi trong ngân sách. Nhu cầu phà hiện được tính theo
vùng quanh bến, trong khi bộ phân tuyến xe đường bộ tiếp tục tính theo mạng đường riêng.

Bến du thuyền có cầu nổi và chỗ cập cho du thuyền. Sáu nhóm tàu có hai mẫu mesh
dựng bằng code cho mỗi nhóm. Tàu kéo hỗ trợ tàu hàng dọc cầu cảng và cần cẩu
chuyển container trong lúc tàu neo. Bãi container, tàu hàng và toa hàng dùng
chung mô-đun hình học container.

Save schema 40 lưu tuyến phà và phần chuyến hàng chưa xử lý. Cảng 1×1 trong
save cũ giữ luật vận chuyển hiện có.
