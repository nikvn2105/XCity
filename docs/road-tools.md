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
