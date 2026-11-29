# Luật đi làn và công cụ đường

## Bước 1 · Đại lộ 4 làn

Xây đại lộ như trước. Hai hàng ô song song được ghép qua `AvenueTwin`. Cầu và đoạn Bézier một ô tiếp tục dùng luật đường một ô ngang. Theo luật đi bên phải, mỗi nửa có một hướng dọc và hai làn. Xe đi thẳng giữ làn, rẽ phải chuẩn bị vào làn ngoài, rẽ trái hoặc quay đầu chuẩn bị vào làn trong từ ô trước.

Dải phân cách mở mặc định tại ngã ba, ngã tư và đầu đoạn ghép đôi. Đường nhỏ nối vào cuối đoạn có thể dùng điểm mở để tiếp tục theo nửa đúng chiều. Hướng đi giữ qua đường dốc. `RoadGraph.IsAvenueCrossing` là điểm đọc chung để công cụ chỉnh vạch ở bước 4 có thể thay luật mặc định.

Độ lệch từ tâm mỗi nửa là 0,25 ô về lề cho làn ngoài và 0,20 ô về dải phân cách cho làn trong. Sức chứa giữ 20 mỗi ô đại lộ. BFS và bản sao đồ thị tính luồng đọc cùng lối ra cho xe. Điện, nước và lối vào công trình vẫn đọc kết nối vật lý. Xe buýt dùng chung luật tìm đường, còn cách chọn lề trạm thuộc bước 2. Nhánh này suy hướng từ mạng đường hiện có và giữ schema 20.

## Bước 2 · Lề và chiều đón xe buýt

Đặt **Trạm xe buýt** ngoài lề đại lộ. Muốn đón hai chiều, đặt một trạm ở mỗi bên và chọn cả hai khi vẽ **Tuyến xe buýt**. Trạm ưu tiên ô đường thẳng ngoài giao lộ. Khi các ô kề có cùng ưu tiên, thứ tự chọn cố định là Tây, Đông, Nam, Bắc.

Trên đại lộ, xe đến và rời ô đón cùng chiều với nửa sát trạm. Khi cần đổi chiều, tuyến dùng điểm mở dải phân cách của bước 1. Mũi tên vàng cạnh trạm cho biết hướng xe đến theo tuyến, hoặc hướng dự kiến trong lúc chọn trạm. Nếu tuyến đứt, bảng hiện số thứ tự của hai trạm ở chặng đứt đầu tiên, kể cả chặng từ trạm cuối về trạm đầu.

Save giữ schema 20 và danh sách trạm hiện có. Ô đón và hướng đón được suy lại khi tải hoặc khi sửa đường. Giá trạm, cước và sức chứa giữ như bước 5b.

## Bước 3 · Đèn giao thông

Mở nhóm **Đường**, chọn **Đèn giao thông** rồi chạm giao lộ từ ba nhánh trở lên. Lắp tốn **$120 cho cả cụm**, tháo không hoàn tiền. Cụm đại lộ 2–4 ô dùng chung một pha. Chạm lại để tháo. Có thể hoàn tác cả lắp, tháo và phá ô đường mang đèn.

Chu kỳ **14 giây game** gồm xanh Bắc–Nam 6 giây, vàng 0,5 giây, đỏ chung 0,5 giây, rồi lặp cho Đông–Tây. Vị trí cụm xác định độ lệch pha. Xe chờ sau vạch nếu chưa được đi hoặc cụm và lối ra chưa thoáng. Rẽ phải khi đỏ chỉ áp dụng khi hướng rẽ ra ngoài cụm và đường trống. Người đi bộ chờ ở góc rồi qua khi hướng đó đang đỏ cho xe. Xe buýt có trạm ngay trong cụm đón khách ở lối vào để xe không dừng giữa giao lộ.

Save **schema 21** chỉ lưu chỉ số ô có đèn. Save 20 trở xuống tải với danh sách đèn trống. Sức chứa giao lộ có đèn tăng 25%, chi phí qua ô tăng trung bình khoảng 15%.

## Bước 4 – Sửa đường

Chọn **Đường → Sửa đường**, rồi chạm vào một ô đường. Các nút đang bật hiện màu xanh. Hoàn tác từng lần chỉnh bằng nút hoàn tác xây dựng. Cầu và đoạn Bézier hỗ trợ sửa vạch giữa. Vạch qua đường dành cho ô thẳng ngoài cầu và ngoài đoạn Bézier.

- **Vạch giữa đường.** Mặc định giữ luật mở dải phân cách của bước 1. Trên đại lộ, vạch đứt mở điểm cắt ở cả hai nửa, vạch liền đóng điểm cắt. Có thể chỉnh cùng một vạch từ bất kỳ nửa đường nào. Trên đường một ô, vạch liền cấm quay đầu tại ô đó.
- **Vạch qua đường.** Chỉ đặt trên ô thẳng. Người đi bộ có thể qua đường ở vạch hoặc ở giao lộ. Trên đoạn đại lộ hai nửa, đặt vạch trên cả hai nửa để mở lối qua giữa đoạn. Xe thường và xe buýt giảm mục tiêu tốc độ qua ô có vạch còn 75%. Bước tính luồng cộng 1 đơn vị vào chi phí cơ sở 10 đơn vị mỗi ô (+10% trước khi cộng chờ đèn và kẹt xe).
- **Biển cấm rẽ.** Chọn theo hướng xe đi vào. Cấm rẽ trái loại bỏ hướng trái, cấm quay đầu loại bỏ hướng quay ngược. Ở giao lộ đại lộ hai nửa, xe giữ hướng vào khi băng qua dải phân cách để phân biệt rẽ trái với quay đầu. Khi một cặp trạm mất đường nối, bộ lập tuyến báo cặp đó trong bảng tuyến. Điện, nước và lối vào công trình vẫn dùng các kết nối vật lý.
- **Pha đèn.** 50/50 là 6/6 giây xanh. 65/35 cho Bắc–Nam 7,8 giây xanh và Đông–Tây 4,2 giây, 35/65 đảo lại. Mỗi hướng vẫn có 0,5 giây vàng và 0,5 giây đỏ chung, tổng chu kỳ 14 giây. Chỉnh từ bất kỳ ô có đèn nào trong cùng cụm.
- **Lưu game.** Schema 22 lưu thưa các ô đã chỉnh và tỷ lệ đèn khác mặc định theo cụm. Save 21 trở xuống dùng giá trị mặc định. Phá hoặc nâng cấp ô đường xóa tùy chọn của ô đó, hoàn tác khôi phục chúng.

## Phố đi bộ

Phố đi bộ là một loại đường trong nhóm **Đường**. Kéo trên đất để xây hai hàng ô cùng lúc, kể cả trên dốc. Mỗi ô giá **220**, bảo trì **3/lượt** và có sức chứa bằng đường thường (**10**). Khi đổi giữa Đại lộ và Phố đi bộ, trò chơi đổi cả hai ô của cặp trong cùng bước hoàn tác. Chi phí nâng cấp là phần chênh lệch giá xây, tối thiểu bằng 0.

Một nửa phía ngoài của mỗi ô dành cho người đi bộ, lát gạch màu ấm và xen kẽ cây, ghế và đèn. Hai nửa trong ghép thành đường xe hai làn, mỗi chiều một làn theo luật đi bên phải. Vạch vàng đứt mặc định cho phép xe rẽ hoặc quay đầu qua vạch. Xe con, xe buýt và xe tải cùng dùng đường. Công cụ **Sửa đường**, đèn giao thông tại giao lộ và trạm xe buýt liền kề vẫn dùng được. Công cụ vẽ đường cong giữ bề rộng một ô như đại lộ cong. Loại đường này dùng trên đất.

Nhà ở và thương mại chung cạnh Phố đi bộ được **+5 hài lòng** và **+8 giá đất**, tính một lần mỗi ô dù có nhiều cạnh kề. Phố đi bộ có trọng số xuất hiện người đi bộ gấp đôi đường thường, trong giới hạn số người hiển thị. Save mới dùng schema **25**, còn save cũ vẫn tải được.

## Vịnh dừng xe buýt

Trạm cạnh đường thường, đường một chiều hoặc đường hàng cây tự tạo vịnh ở ô đón khách trên đoạn thẳng, bằng phẳng. Vỉa hè thụt khoảng hai phần ba bề rộng ở đoạn giữa dài 70% ô, với hai đầu vát và khung dừng màu trắng. Người đi bộ đi trên phần vỉa hè sát nhà. Mỗi ô có tối đa một vịnh. Trên đường một chiều, trạm phải nằm bên phải theo hướng xe chạy.

Ở ô đón khách, mở **Sửa đường → Vịnh dừng xe buýt: Bật/Tắt** để chọn có vịnh hay giữ vỉa hè rộng. Xe buýt đang đón khách trong vịnh nhường làn cho xe sau và chờ khoảng trống trước khi nhập lại làn. Trên đại lộ, xe buýt vẫn dùng làn ngoài. Trên Phố đi bộ, xe buýt dừng đón ở làn theo chiều đi của ô đón khách. Nếu vịnh đã tắt, ô dốc, ô cầu, đường cong, giao lộ, vạch qua đường hoặc chuyến buýt đến từ hướng không vào được vịnh, xe dùng cách dừng thông thường.

Vịnh được suy ra từ trạm và mất khi phá trạm. Save 25 lưu cờ tắt trong dữ liệu Sửa đường. Phá ô đường xóa cờ này; save cũ mặc định bật vịnh ở ô đủ điều kiện.
