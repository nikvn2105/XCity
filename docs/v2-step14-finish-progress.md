# Bước 14 · Hoàn tất V2

PR #204 từ `v2/p6-step14-finish` vào `v2/gridless`. Mốc xuất phát là `93d77fb` (#202).

| Phần | Đã có trong nhánh | Trạng thái nghiệm thu |
|---|---|---|
| A | Công cụ nhánh, nút hình thoi, mặt cầu, vỉa hè, sửa đường, cổng ngoài bản đồ. Test định tuyến tại 30°, 45°, 60° và chiều ngược lại. | Có test, cần ảnh thao tác từng công cụ |
| B | Biên tập tuyến buýt, metro, phà, tàu khách và tàu hàng. Thêm bãi container. | Có test tuyến, bãi, save và hoàn tác. Đã chạy phà hai chiều. Cần số khách/hàng và ảnh từng tuyến |
| C | Quảng trường tự vẽ, nhu cầu văn phòng và điều xe thu hoạch có giới hạn. | Cần xác minh các ca thao tác và ảnh |
| D | Vay vốn, tài trợ dịch vụ, chính sách, báo cáo logistics, bản đồ vùng và lớp phủ. | Có test. Đã kiểm tra ảnh danh mục lớp phủ ở hai độ phân giải và kiểm tra chọn từng lớp qua workflow. Còn ca tương tác đầy đủ |
| E | Đã gỡ luồng nhập V1 và các panel tuyến cũ, card art dùng renderer V2. | Bootstrap đã về 0 dòng `_city`. Lõi lưới và các test còn tham chiếu vẫn mở |
| F | Có ca chụp HUD, công cụ, xem trước đường và kiểm tra save rời. | Ca kinh tế thành phố mẫu 200 + 50 tick đạt. Chưa có kịch bản mới với mọi công cụ và số lượt chở |
| G | Có workflow CI và đóng gói từ #202. | Chờ nghiệm thu phát hành của #204 |

## Sửa định tuyến nhánh cao tốc

Ở `479cb7a`, truy vấn từ tim đường chọn làn ngược chiều ở cả đầu và cuối. Nhánh lệch về phía bên kia dải phân cách so với chiều xe được mô phỏng. Log LaneGraph có connector từ ramp sang phố nhưng không có connector từ cao tốc vào ramp. Giữ hình học này làm ca xác nhận xe không cắt dải phân cách. Các ca dương bắt đầu ở làn trong, chuyển sang làn ngoài, qua connector vào nhánh rồi đến phố. Xe mô phỏng được quan sát trên ramp và đường phố sau khi chạy. Đồ thị cũng chỉ nhập cao tốc vào làn ngoài. Sửa ba cảnh báo xUnit2013 ở test tuyến. Kiểm thử tập trung đạt 24/24 trên Linux x64.

## Thanh xây dựng và lớp phủ

Đối chiếu các khai báo nhóm, danh mục và thẻ trong `XCityBootstrap.BuildBar.cs` với `origin/main`: cùng thứ tự và nội dung. Cả 14 lớp phủ có thẻ đều được `CityInfoOverlayV2.Supports` chấp nhận. `PollutedWater` là chế độ tô mặt nước nội bộ của V1, không có thẻ ở cả hai nhánh. Một số lớp phủ V2 dùng dữ liệu đại diện, ví dụ Tuổi dùng tỷ lệ dân trong độ tuổi lao động của toàn thành phố.

Kịch bản Unity kiểm tra mọi thẻ có hiện, chọn lần lượt từng lớp phủ qua cùng callback với người chơi, và lưu ảnh danh mục giao thông, danh mục lớp phủ và xem trước đường ở 1280×590 và 1120×840. Kịch bản này chưa bao phủ xác nhận và hoàn tác từng thẻ.

## Xóa mã lưới

`git grep -n -w _city -- 'Assets/Scripts/XCityBootstrap*.cs'` giảm từ 382 xuống 270 dòng ở `0255bb4`, sau đó xuống 167 dòng ở `eedb273`. BuildCardArt dùng hình học V2 cho ray và nút hình thoi, bỏ đường khởi tạo thế giới lưới dành cho capture. Đã xóa ba partial `BusTransit`, `MetroTransit`, `Ferries` cùng ba meta. Tìm nơi gọi qua `git grep -n -w -e SetupBusPanel -e SetupMetroPanel -e SetupFerryPanel -- Assets Tests .github` trước khi cắt. Hai csproj dùng glob hoặc tham chiếu assembly cho các file Unity này. Các lớp mô phỏng và kiểm thử V1 vẫn còn.

## Chạy tuyến và kiểm tra checkpoint

- Phà chạy qua các bến theo thứ tự và quay đầu ở hai đầu tuyến. Báo giá và xác nhận cùng kiểm tra đường nước thẳng giữa hai bến. Có test chặn luồng, khởi hành hai chiều và 0 byte trên luồng mô phỏng sau warmup. Mô phỏng chưa tính hành khách theo tuyến hay đường vòng qua đảo.
- Xác nhận tuyến V2 đi kèm hoàn tác. Hoàn tác xóa đúng tuyến vừa tạo, hoàn lại giá và khôi phục số chi đầu tư. Test bao phủ thiếu tiền và hoàn tác lặp.
- Thành phố mẫu chạy đủ 200 tick, lưu qua mô hình JSON tương đương Unity, rồi chạy 50 tick tiếp. Kết quả snapshot, dân và tiền khớp với lượt chạy liền mạch. Đây là ca kinh tế, chưa có thao tác xây đủ chức năng hay đo khách trên từng tuyến.

## Kết quả CI và ảnh

- `a9a7fb5`: CI x64 và ARM64, Unity Runtime, card art và evidence đạt. Đã mở artifact và kiểm tra ảnh menu lớp phủ, danh mục đường sắt và xem trước đường. [Artifact ảnh gốc](https://github.com/nikvn2105/XCity/actions/runs/47273668232/artifacts/15812527893)
- `1268aa6`: x64 và ARM64 đạt. Ảnh trước đó dễ đọc nhầm cao độ 0 m thành chiều dài. Bản sửa hiển thị riêng chiều dài và cao độ. Kịch bản gọi nút xác nhận và hoàn tác, kiểm tra đối chiếu tiền và số cạnh, rồi chụp ở hai kích thước.
- Một lượt chạy toàn bộ ở máy phát triển báo 973/974 do test đo GC của quận ghi 5.752 byte. Cùng test đó chạy riêng đạt ba lượt liên tiếp. CI x64/ARM64 ở `1268aa6` đạt, giữ nguyên ngưỡng GC của test.
- APK và IPA đang chờ gói kiểm tra mới nhất. Chưa có số byte đã xác minh cho cùng bản và chưa thử trên iPhone 11 hay Android tầm trung.

## Tiếp tục dọn mã và nghiệm thu

- `d841a24` giảm 167 → **0** dòng trong `git grep -n -w _city -- 'Assets/Scripts/XCityBootstrap*.cs'`. Xóa field lưới và các partial cho công cụ xây cũ, cùng file meta. Nút hút điểm nay điều khiển báo giá V2. Full test Linux đạt 975/975.
- `da6f68b` đưa chế độ theo xe và buồng lái sang đội xe V2. Xóa VehicleSystem, CitizenSystem, CurvedRoadMotion, ParkedVehicleRenderer, TrainSystem, TrafficLightRenderer, các overlay cũ và benchmark ghép V1 tại runtime. Benchmark dùng mốc 44 draw calls từ ảnh đối chiếu cũ. Các lớp lưới simulation, renderer bản đồ/công trình và hiệu ứng cũ cùng test còn tham chiếu vẫn tồn tại.
- Ca thành phố xây từ bản đồ trống có đường, cao tốc, nút hình thoi, phân khu, công trình, tiện ích, dịch vụ, quận, chính sách, khoản vay và tuyến buýt. Xe buýt dừng tại đúng làn. Sau 200 tick và lưu/tải, thêm 50 tick cho snapshot khớp lượt chạy liền mạch. Còn thiếu lượt chở khách/hàng và kịch bản gộp đủ phà, metro, tàu khách và tàu hàng.
- [Workflow demo của 649c511](https://github.com/nikvn2105/XCity/actions/runs/47275590245) đạt cả hai gói. [APK](https://github.com/nikvn2105/XCity/actions/runs/47275590245/artifacts/15814300816) **32.440.534 byte**, tăng 18.880 byte so với [APK #202](https://github.com/nikvn2105/XCity/actions/runs/47262192603/artifacts/15806894259). [IPA unsigned](https://github.com/nikvn2105/XCity/actions/runs/47275590245/artifacts/15813457212) **35.567.294 byte**. Số đo này là trước đợt xóa renderer mới. Chưa có IPA mốc #202 để so.
- `f88191e` bổ sung ca thành phố mới và sửa chọn làn ở điểm dừng theo phía đường, bao gồm kiểm tra xe dừng đón. Điểm dừng ở hai phía không dùng chung ID. Cấp tiền thiếu sẽ không thêm điểm dừng.
- `c8c0c85` dùng lại shader và hồ sơ khói công nghiệp trên vị trí, hướng xoay của công trình V2. CompileCheck thường và CapturePreview đều đạt. Tách thêm các hiệu ứng trực thăng/khẩn cấp khỏi renderer cũ vẫn chưa hoàn tất.
- Đã xóa CityChunkRenderer, BuildingChunkRenderer, bộ lập lịch chunk V1 và hai phép kéo giãn mesh theo ô. Cần giữ mã cũ phục vụ hiệu ứng khẩn cấp/trực thăng cho tới khi port xong. V2 đã có renderer công trình và hoạt cảnh công trường riêng.
- Bộ ghi/đọc CitySave V1 và các bài test chuyển slot V1 đã được bỏ. Header chỉ còn để nhận diện phiên bản. Save V2 kiểm tra khả năng phục hồi và ghi lại sau khi lỗi qua `CorruptPrimaryRecoversValidatedBackup`, cách ly slot/summary qua `VersionTwoSlotsKeepTheirOwnSummaryAndBackupWhenAnotherSlotIsDeleted`, tuyến qua `RoutesAndYardsSurviveSnapshotAndOldSavesLoad` và xử lý bản cũ qua `LegacyHeaderAndDamagedSlotAreSafeToInspectAndDelete`. Việc chuyển chỗ file V1 tự động thuộc luồng khởi động cũ đã bỏ.
