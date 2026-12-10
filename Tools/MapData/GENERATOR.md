# Bước 3 · Nạp địa hình thật

Khi tạo thành phố theo kiểu RiverDelta, CoastalBay, HighlandValley, Continent hoặc Islands, Unity đọc chỉ mục tại `Resources/Terrain/catalog` và nạp tệp `.bytes` của mảnh được chọn. Bộ sinh C# thuần kiểm checksum và giải nén dữ liệu. Bộ kiểm thử dùng chính các tệp đó từ đĩa.

- Seed và kiểu map cho một lựa chọn tất định gồm mảnh, góc xoay 0/90/180/270°, phép lật và tọa độ cắt trong mảnh 8 km. Thứ tự trong chỉ mục được giữ nguyên.
- Tọa độ cắt giữ ô xuất phát và vùng nước gần đó trong bản đồ 5.120 m. Bộ sinh kiểm dấu độ cao và giới hạn độ dốc trong một vùng rộng hơn ô 160 m. Nếu vị trí gợi ý không đạt sau kiểm tra chặt hơn, bộ sinh tìm quanh vị trí đó rồi thử mảnh tiếp theo trong cùng nhóm.
- Độ cao được nội suy song tuyến tính từ lưới nguồn khoảng 30 m thành lưới đỉnh 4 m. Nhiễu xác định theo seed có biên độ tối đa 0,16 m trên đất dốc, cách ô xuất phát. Mặt nước ở 0 m và nhãn nước tại bờ lấy theo mẫu chìm gần nhất.
- Map thật lưu `SavedMap.GeneratorVersion = 2` và `TerrainRevision = 2`. Save sinh theo thuật toán cũ thiếu `GeneratorVersion` được đọc là 0 và giữ `TerrainRevision = 1`. Classic luôn dùng thuật toán cũ. Save địa hình thật không đổi sang thuật toán cũ khi thiếu dữ liệu.
- Các trường save hiện tại tiếp tục lưu phần thay đổi cao độ. Những thay đổi đó vẫn được lượng tử hóa tới 1 mm như trước.

Kiểm thử dùng 100 seed mỗi nhóm để lấy mẫu ô 160 m trên lưới 4 m và xác nhận có nước trong 300 m. Các ca riêng so toàn bộ lưới của hai lần sinh cùng seed, kiểm lưu/tải và nhập bản lưu, và đối chiếu mẫu độ cao từ bản dựng trước Bước 3.

Việc đặt tuyến cao tốc trên mọi map, dò luồng tàu và dựng cảnh ngoài rìa lấy từ phần đất dư thuộc Bước 4.
