# Nghiệm thu nền địa hình

Mốc đối chiếu là `main` tại `6326532ae9d985403a21ffb592dda00a6d89e2a7`. Workflow **XCity Terrain Evidence** dùng cùng mã chụp trên cả hai commit với Unity 2022.3.47f1, Cực cao, trời nắng, ánh sáng ban ngày và ảnh 1280×720. Bản đồ Continent dùng seed 9. Artifact `XCity-terrain-evidence` chứa ảnh gần và toàn cảnh của sáu cảnh, video chuyển zoom, log, SHA và bảng `camera.csv` ghi vị trí đích, khoảng cách, góc chúc và hướng xoay của từng ảnh. CI đối chiếu hai bảng camera và mở `before/save/slot-3.json` bằng trình đọc bản lưu của game để xác minh đường, công trình và đất đã san sau hai lượt tải.

## Chỗ tinh chỉnh

- `Assets/Resources/XCityVertexColor.shader`, hàm `NaturalGround`, chứa bảng màu, ngưỡng chuyển vật liệu và độ hạt. Hai kênh khoảng cách đến nước và biển được tạo trong `CityChunkRenderer.Terrain.cs`. Phạm vi ảnh hưởng nằm ở `WetlandRange`.
- `CityChunkRenderer.Terrain.cs`, hàm `AddNaturalScenery`, chứa mật độ tán, bụi, hoa, cỏ và sỏi. `WorldTerrain.ScenerySite` lấy vị trí từ seed và tọa độ. `TreeMeshFactory` chứa các mẫu cây.
- `ChunkRenderScheduler.cs` chứa khoảng cách và độ cao đổi LOD. `TerrainPatch.GroundSubdivisions` và `CoarseGroundDivisions` điều khiển mật độ mesh của sườn dốc. Các mép dùng cùng cao độ và trường pháp tuyến.
- `FreshWaterGeometry.cs` chứa quy tắc tạo đường bờ và lấy cao độ nước mà mesh và phép chọn mặt đất cùng dùng.

## Bờ cát và bờ cảng trên bản đồ ngẫu nhiên

Các thành phố mới trên năm kiểu bản đồ có seed tự sinh bãi cát thấp và các đoạn bờ cao cách nhau. Bãi cát chuyển dần ra thềm nông. Bờ cao có nền đất cho cảng, đường ở phía sau và luồng tàu sâu ngay trước bờ. `ShapeCoasts` trong `MapGenerator.Terraces.cs` điều khiển độ sâu và cách chọn mặt bằng. Cảng vẫn cần đường kết nối và luồng tàu thông thoáng.

Hai kiểu bờ xuất hiện trong ảnh tại thư mục `coast-profiles/` của artifact Unity. Mở **Thành phố mới**, chọn một kiểu bản đồ có seed và bấm **Ngẫu nhiên** để thử bố trí khác. Bản đồ Cổ điển và bản lưu đời trước dùng quy tắc sinh map gốc.

## Chạy trên iPhone 14 Pro Max

Cấu hình đích do người dùng cung cấp là iOS 27.2 và đồ họa **Cực cao**. Chọn cùng một giới hạn FPS cho cả hai bản và ghi lại giá trị, chẳng hạn **60 FPS**. Workflow **Build XCity iOS (.ipa)** tạo gói chưa ký. Để chạy trên thiết bị, dùng quy trình ký iOS của dự án cho cả hai bản. Nếu đo qua Xcode, dùng gói Xcode từ cùng workflow, chọn team đã có quyền ký và cùng cấu hình build cho hai lượt.

1. Dùng cùng bản lưu nghiệm thu cho cả hai bản. Khi cài qua Xcode, mở **Window → Devices and Simulators**, chọn iPhone và ứng dụng, rồi dùng **Download Container** để tạo bản sao. Trong bản sao, đặt `before/save/slot-3.json` từ artifact vào `AppData/Documents` của một ô lưu trống. Nếu dùng ô 1 hoặc 2, đổi tên file thành `slot-1.json` hoặc `slot-2.json`. Dùng **Replace Container** để nạp bản sao vào ứng dụng. Giữ một bản container gốc nếu máy đang có thành phố khác.
2. Trước mỗi lượt, đóng ứng dụng nền và giữ cùng trạng thái sạc, chế độ nguồn và mức pin tương đương. Mở bản lưu và đợi cảnh tải xong. Bật chỉ số FPS trong cài đặt đồ họa hoặc mở Instruments trên Mac.
3. Chạy camera ngang vùng cây rồi thu nhỏ tới toàn cảnh và phóng trở lại. Dùng cùng điểm đầu, điểm cuối và tốc độ thao tác. Chạy ba lần trên mỗi bản. Ghi thời gian khung hình trung vị và P95 nếu dùng Instruments, hoặc FPS hiển thị trong game nếu chỉ có điện thoại.
4. Đưa camera về vùng san đất vắt qua ranh chunk. Dùng cùng một hình chữ nhật và cùng một bậc cao độ. Ghi kết quả xem trước, sau áp dụng và sau hoàn tác. Đo bộ nhớ đỉnh mỗi lượt bằng Instruments hoặc Xcode Memory Gauge.
5. Ghi kết quả vào bảng. Đính kèm một đoạn ghi màn hình hoặc trace Instruments cùng giới hạn FPS và tình huống gặp tụt khung hình.

| Bản | Commit | Giới hạn FPS | Lượt | FPS hoặc thời gian khung hình | Bộ nhớ đỉnh |
| --- | --- | --- | --- | --- | --- |
| Trước | `6326532` | | Camera qua vùng cây | | |
| Sau | | | Camera qua vùng cây | | |
| Trước | `6326532` | | San đất qua ranh chunk | | |
| Sau | | | San đất qua ranh chunk | | |
