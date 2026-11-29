# Luật đi làn và công cụ đường

## Bước 1 · Đại lộ 4 làn

Xây đại lộ như trước. Hai hàng ô song song được ghép qua `AvenueTwin`. Cầu và đoạn Bézier một ô tiếp tục dùng luật đường một ô ngang. Theo luật đi bên phải, mỗi nửa có một hướng dọc và hai làn. Xe đi thẳng giữ làn, rẽ phải chuẩn bị vào làn ngoài, rẽ trái hoặc quay đầu chuẩn bị vào làn trong từ ô trước.

Dải phân cách mở mặc định tại ngã ba, ngã tư và đầu đoạn ghép đôi. Đường nhỏ nối vào cuối đoạn có thể dùng điểm mở để tiếp tục theo nửa đúng chiều. Hướng đi giữ qua đường dốc. `RoadGraph.IsAvenueCrossing` là điểm đọc chung để công cụ chỉnh vạch ở bước 4 có thể thay luật mặc định.

Độ lệch từ tâm mỗi nửa là 0,25 ô về lề cho làn ngoài và 0,20 ô về dải phân cách cho làn trong. Sức chứa giữ 20 mỗi ô đại lộ. BFS và bản sao đồ thị tính luồng đọc cùng lối ra cho xe. Điện, nước và lối vào công trình vẫn đọc kết nối vật lý. Xe buýt dùng chung luật tìm đường, còn cách chọn lề trạm thuộc bước 2. Nhánh này suy hướng từ mạng đường hiện có và giữ schema 20.
