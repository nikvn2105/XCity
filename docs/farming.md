# Nông nghiệp

Trong thanh xây dựng, mở **Nông nghiệp** để đặt trang trại lúa, trang trại rau hoặc kho nông sản. Hai nhà trại chiếm 1×1 và kho chiếm 2×2. Các công trình cần mặt đường cho xe cơ giới. Trại cần điện để thu hoạch.

Chạm vào trại hoặc một ô ruộng rồi chọn **Mở rộng ruộng**. Chạm hoặc kéo trên bản đồ để chọn vùng, xem giá rồi bấm **Thêm ruộng**. Mỗi trại quản lý tối đa 16 ô ruộng, có thể bố trí theo hình bất kỳ miễn các ô nối với nhà trại qua cạnh. Xóa nhà trại sẽ dọn hết ruộng. Khi xóa một ô ruộng, phần bị tách khỏi nhà trại cũng được dọn. Hoàn tác phục hồi toàn bộ thao tác.

Mở **Bản đồ → Đất nông nghiệp** để xem đất. Vùng gần nước ngọt ưu tiên phù sa. Các vùng còn lại lấy loại đất từ seed bản đồ.

| Đất | Trại lúa | Trại rau |
| --- | ---: | ---: |
| Phù sa | 4 | 3 |
| Đất thịt | 2 | 4 |
| Bạc màu | 1 | 1 |

Các con số trên là đơn vị thu hoạch mỗi ô mỗi lượt. Trại tạo 3 việc làm cơ bản và 1 việc làm cho mỗi 2 ô ruộng khi có đường và điện. Máy kéo đỗ tại sân trại.

## Từ trang trại đến chợ

1. Trại xét các kho theo độ dài đường đi, rồi theo chỉ số ô nếu bằng nhau. Các trại dùng chung mức nhập **96 đơn vị mỗi kho mỗi lượt**. Một kho 2×2 chứa tối đa **192 đơn vị**. Trại có thể chia hàng sang kho khác khi hết công suất nhập hoặc sức chứa.
2. Sau khi nhập, mỗi kho giao từ đường trước mặt tiền tới chợ gần nhất còn nhu cầu. Kho được xét theo thứ tự chỉ số ô. Mỗi chợ thường hoặc chợ đêm đã xây nhận tối đa **32 đơn vị mỗi lượt**. Nếu bằng quãng đường, chọn chợ có chỉ số ô nhỏ hơn. Kho tiếp tục giao sang chợ kế tiếp khi chợ trước đã đủ. Hai loại chợ dùng cùng luật ở mọi giờ.
3. Mỗi đơn vị tới chợ đem về **$1** ở mục **Thu nông sản**. Phần chưa giao nằm lại trong kho. Phần thu hoạch vượt giới hạn nhập hoặc sức chứa sẽ không vào kho. Chỗ trống do giao hàng tạo ra được dùng từ lượt thu hoạch kế tiếp.

Tuyến dùng đường xe chạy ngắn nhất theo số ô và tôn trọng hướng một chiều, cấm rẽ và phố đi bộ. Khi tháo đường, hàng chưa giao vẫn nằm trong kho. Lượt tiếp theo tìm tuyến mới nếu có đường nối. Phá chợ xóa nhu cầu của chợ ở lượt sau. Phá kho làm mất tồn kho của kho đó. Hoàn tác việc phá kho khôi phục lượng tồn chưa giao lúc phá. Tiền đã ghi nhận cho các lượt trước được giữ.

Tồn kho được lưu thưa theo ô chính trong schema 38. Save trước schema 38 tải với kho trống. Mỗi lượt ghi tồn kho và thu nhập khi giao hoàn tất. Xe trên màn hình là chuyến đại diện chạy theo tuyến từ lượt đã công bố. Số xe hiện tối đa theo mức đồ họa là 2, 3, 5 hoặc 8. Camera, tốc độ khung hình và việc xe có được vẽ không tham gia tính tồn kho hay doanh thu.

## Đọc bảng thông tin

- **Trại** hiện sản lượng hiện tại, lượng kho nhận lượt trước và nguyên nhân giao thiếu khi có. Các nguyên nhân gồm thiếu điện hoặc đường xe tải, chưa tới kho, kho đầy và giới hạn nhập.
- **Kho** hiện tồn kho trên 192, số nhập trên 96 và số giao ở lượt trước. **Kho đầy** nghĩa là tồn kho đã đạt 192. **Chưa có đường tới chợ** nghĩa là hiện không tìm được tuyến xe tải từ mặt tiền tới chợ đã xây. Kho còn hàng và mọi chợ có tuyến đã dùng hết nhu cầu sẽ hiện **Chợ trên tuyến đã đủ nhu cầu**.
- **Chợ** hiện nông sản đã nhận ở lượt trước trên nhu cầu 32. Sau khi tải game, các bộ đếm của lượt trước bắt đầu lại từ 0, còn tồn kho và tiền được khôi phục.

| Hạng mục | Giá | Duy trì mỗi lượt |
| --- | ---: | ---: |
| Trang trại lúa hoặc rau | $450 | $6 |
| Kho nông sản | $900 | $12 |
| Ô ruộng | $25 | $0 |

## Xem tuyến trên bản đồ

Dùng công cụ di chuyển để chạm vào kho nông sản, chợ khu phố hoặc chợ đêm, rồi chọn **Xem tuyến giao hàng** trong bảng công trình. Từ kho, danh sách hiện các chợ đã nhận hàng. Từ chợ, danh sách hiện các kho đã giao hàng và tổng nhận trên nhu cầu 32 đơn vị. Mỗi dòng lấy số đơn vị giao thành công trong lượt gần nhất. Bảng mở ở tuyến giao nhiều nhất. Chạm một dòng để đổi tuyến. Lựa chọn được giữ khi lượt sau vẫn có giao giữa hai điểm đó.

Viền vàng đánh dấu kho, viền xanh đánh dấu chợ và mũi tên chỉ chiều xe giao hàng. Kéo hoặc chụm hai ngón trên phần bản đồ bên ngoài bảng để di chuyển hay thu phóng. Bấm **Về bảng công trình** hoặc nút đóng để quay lại.

Có thể giữ bảng mở khi đổi công cụ để sửa đường. Bảng báo **Đang cập nhật tuyến** và ẩn đường cũ khi mạng đường hoặc điểm giao thay đổi. Sau lượt điều phối mới, bảng hiện các chuyến đã giao hoặc tình trạng đã xác định, như **Kho hết hàng**, **Chợ đã đủ hàng** hay **Chưa có đường tới chợ**. Khi chỉ biết chợ chưa nhận được hàng, bảng báo **Chưa có nông sản giao trong lượt**. Sau khi tải thành phố, bảng chờ lượt điều phối đầu tiên để hiện kết quả.

## Xưởng xay lúa

Mở **Khu xây dựng → Nông nghiệp → Xưởng xay lúa**. Xưởng chiếm 2×2 ô, cần mặt tiền có đường xe tải và điện. Giá xây $1.200 và phí duy trì $18 mỗi lượt. Mỗi xưởng có thể xay tối đa 24 đơn vị lúa thành 24 đơn vị gạo mỗi lượt và giữ tối đa 48 đơn vị gạo.

- Kho ưu tiên gửi lúa tới xưởng gần nhất còn công suất và sức chứa, có điện và có đường tới ít nhất một chợ. Khi bằng quãng đường, chọn theo chỉ số ô. Phần còn lại có thể bán trực tiếp như trước, gồm cả rau, lúa và tồn kho chưa phân loại từ save cũ.
- Xưởng giao gạo có sẵn từ đầu lượt tới chợ gần nhất còn nhu cầu. Gạo mới xay có thể được điều xe từ lượt sau. Gạo và hàng từ kho dùng chung hạn mức 32 đơn vị mỗi chợ mỗi lượt. Mỗi đơn vị gạo chợ nhận đem về $2, hàng bán trực tiếp đem về $1.
- Nếu mất đường tới chợ hoặc mất điện, xưởng giữ số gạo đã xay. Phá xưởng làm mất số đó, còn hoàn tác phục hồi phần tồn tại thời điểm phá. Save mới lưu thưa gạo trong xưởng và phần lúa còn trong từng kho. Save cũ giữ nguyên tổng tồn của kho, với tồn cũ được bán trực tiếp.
- Bảng xưởng hiện gạo đang tồn, lượng xay và lượng giao. Bảng chợ ghi riêng số gạo trong tổng hàng nhận. Trong **Xem tuyến giao hàng**, chọn kho để xem đoạn từ kho tới xưởng và chọn xưởng hoặc chợ để xem đoạn từ xưởng tới chợ.

### Chuyến xe từ xưởng tới chợ

Mỗi xưởng có một xe chở tối đa 24 đơn vị gạo. Xe chỉ nhận chuyến khi xưởng có gạo, có điện, chợ còn nhu cầu chưa được giữ và có đường đi lẫn đường về. Hạn mức 32 đơn vị của chợ tính chung hàng đã nhận trong lượt, hàng xe đang giữ chỗ và hàng giao trực tiếp. Tiền chỉ được cộng khi dỡ gạo tại chợ.

Xe bốc hàng tại xưởng, ra mặt tiền, đi một ô đường mỗi lượt, vào điểm giao, dừng dỡ rồi đi tìm đường về riêng. Xe chỉ nhận chuyến mới khi về bãi. Mạng đường thay đổi thì xe tìm đường lại từ ô đang đứng và hướng tiếp cận hiện tại. Xe chờ nếu chưa có đường; chợ bị phá thì xe chuyển sang chợ còn đủ chỗ hoặc mang hàng về. Nếu chính xưởng bị phá, chuyến của xưởng kết thúc và lô chưa giao không tính doanh thu. Hoàn tác trả lô chưa giao về kho xưởng.

Bảng xưởng hiện trạng thái xe. Bảng chợ hiện số hàng đã giữ cho xe đang giao; bảng tuyến phân biệt **Đã giữ** và **Đã giao**. Save lưu vị trí, lượng gạo và giai đoạn của chuyến. Xe có thể nằm ngoài vùng được vẽ, nhưng kết quả giao và việc quay về vẫn tiến triển theo lượt mô phỏng.
