# Kiểm chứng bản đồ 5 km

## Unity Player trên GitHub Actions

Chạy workflow **XCity maps, rivers and bridges evidence** trên commit có đoạn cao tốc và sông ngoài biên. Chế độ `-xcityMap5kBorders` dựng Thung lũng cao nguyên seed 295, xác nhận bản đồ rộng 5.120 m và tìm cổng cao tốc bằng dữ liệu mạng đường. Một góc nhìn hướng ra đường tại cổng, góc kia hướng ra cửa sông phía bắc hoặc phía đông tùy hướng sông. Camera dừng ở cùng vị trí khi đổi mức đồ họa.

Artifact chứa hai ảnh ngang cho mỗi góc nhìn, ở 2000 × 923 và 1120 × 840. Ảnh dùng mức Rất cao. Workflow cũng lưu `map5k-metrics.tsv`, `peak-rss-kib.txt` và `player.log`. TSV ghi thời gian tạo thành phố, độ phân giải đo, giới hạn FPS, FPS trung bình, p95 thời gian khung hình, bộ nhớ Unity đã cấp phát và bộ đếm lệnh vẽ/đỉnh của Unity. Sau mỗi lần đổi mức đồ họa, bỏ qua 45 khung hình rồi lấy 120 mẫu. Cả hai góc đều đo ở 2000 × 923. RSS ghi mức bộ nhớ lưu trú cao nhất của Unity Player trong lượt chạy Linux. Giá trị bộ đếm Unity có thể bằng 0 nếu Player không cung cấp bộ đếm đó.

Dùng kết quả Linux để đối chiếu hình ảnh và các lần chạy cùng cấu hình trên CI. Đo GPU bằng Mesa phần mềm phụ thuộc runner. So sánh draw call với bản 2 km cần cùng góc nhìn, độ phân giải và mức đồ họa trên hai bản.

## Đo trên iPhone 12

1. Ghi commit, phiên bản iOS, bản build, dung lượng RAM ban đầu và mức nhiệt thiết bị. Dùng cùng seed 295 và cấu hình khung hình cho cả bốn mức đồ họa.
2. Tạo thành phố mới và lấy thời gian từ lúc bắt đầu sinh đến khi thành phố có thể tương tác. Chạy lại với tiến trình mới để tách số lần đầu và lần sau.
3. Dùng Xcode Instruments đo resident memory, FPS và p95 thời gian khung hình ở hai vị trí tương ứng. Giữ mỗi góc ít nhất 10 giây sau khi hình ảnh ổn định. Lặp lại ở mức Thấp, Trung bình, Cao, Rất cao. Ghi cả mức độ phân giải và tình trạng nhiệt.
4. Chụp cổng cao tốc có xe vào và ra, rồi chụp cửa sông có tàu. Quan sát điểm nối đường, mép nước, cao độ và việc xe/tàu mờ dần ngoài biên.

Tại thời điểm viết hồ sơ đo này, chưa có số liệu iPhone 12.
