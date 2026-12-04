# Bước 14 · Hoàn tất V2

PR #204 từ `v2/p6-step14-finish` vào `v2/gridless`. Mốc xuất phát là `93d77fb` (#202).

| Phần | Đã có trong nhánh | Trạng thái nghiệm thu |
|---|---|---|
| A | Công cụ nhánh, nút hình thoi, mặt cầu, vỉa hè, sửa đường, cổng ngoài bản đồ. Test định tuyến tại 30°, 45°, 60° và chiều ngược lại. | Có test, cần ảnh thao tác từng công cụ |
| B | Biên tập tuyến buýt, metro, phà, tàu khách và tàu hàng. Thêm bãi container. | Có test tuyến, bãi và save. Cần ảnh và lượt chạy thực tế từng tuyến |
| C | Quảng trường tự vẽ, nhu cầu văn phòng và điều xe thu hoạch có giới hạn. | Cần xác minh các ca thao tác và ảnh |
| D | Vay vốn, tài trợ dịch vụ, chính sách, báo cáo logistics, bản đồ vùng và lớp phủ. | Có test. Cần xác minh các lớp phủ và ảnh |
| E | Các đường chạy tương tác V2 đã có. Mã lưới vẫn còn trong bootstrap, simulation, renderer và test. | Chưa gỡ |
| F | Có ca chụp HUD, công cụ, xem trước đường và kiểm tra save rời. | Chưa chạy kịch bản đủ chức năng 200 tick, lưu/tải và thêm 50 tick |
| G | Có workflow CI và đóng gói từ #202. | Chờ nghiệm thu phát hành của #204 |

## Sửa định tuyến nhánh cao tốc

Ở `479cb7a`, truy vấn từ tim đường chọn làn ngược chiều ở cả đầu và cuối. Nhánh lệch về phía bên kia dải phân cách so với chiều xe được mô phỏng. Log LaneGraph có connector từ ramp sang phố nhưng không có connector từ cao tốc vào ramp. Giữ hình học này làm ca xác nhận xe không cắt dải phân cách. Các ca dương bắt đầu ở làn trong, chuyển sang làn ngoài, qua connector vào nhánh rồi đến phố. Xe mô phỏng được quan sát trên ramp và đường phố sau khi chạy. Đồ thị cũng chỉ nhập cao tốc vào làn ngoài. Sửa ba cảnh báo xUnit2013 ở test tuyến. Kiểm thử tập trung đạt 24/24 trên Linux x64.

## Thanh xây dựng và lớp phủ

Đối chiếu các khai báo nhóm, danh mục và thẻ trong `XCityBootstrap.BuildBar.cs` với `origin/main`: cùng thứ tự và nội dung. Cả 14 lớp phủ có thẻ đều được `CityInfoOverlayV2.Supports` chấp nhận. `PollutedWater` là chế độ tô mặt nước nội bộ của V1, không có thẻ ở cả hai nhánh. Một số lớp phủ V2 dùng dữ liệu đại diện, ví dụ Tuổi dùng tỷ lệ dân trong độ tuổi lao động của toàn thành phố.

Kịch bản Unity kiểm tra mọi thẻ có hiện, chọn lần lượt từng lớp phủ qua cùng callback với người chơi, và lưu ảnh danh mục giao thông, danh mục lớp phủ và xem trước đường ở 1280×590 và 1120×840. Kịch bản này chưa bao phủ xác nhận và hoàn tác từng thẻ.

## Phụ thuộc V1

`git grep -n -w _city -- 'Assets/Scripts/XCityBootstrap*.cs'` vẫn có **382 dòng trong 33 file**. Bootstrap chính có 130 dòng, tiếp đến RoadEdits (31), RailTransit (29), BusTransit (23), MetroTransit (20). Các ca capture V1 còn gọi vào renderer và simulation V1. Chưa xóa field, lớp hay test V1 trong lượt sửa định tuyến.
