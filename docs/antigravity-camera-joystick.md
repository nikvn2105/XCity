# Prompt cho Antigravity: cần điều khiển camera (XCity)

Dán toàn bộ phần dưới vào Antigravity (máy có Unity 2022.3.47f1). Tạo nhánh `antigravity/camera-joystick` từ `main` mới nhất.

---

Repo `nikvn2105/XCity`, Unity 2022.3, toàn bộ viết bằng code. Trước khi đẩy, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

Sau đó **thử trong Unity**, chụp ảnh và quay ngắn nếu được.

## Hiện trạng (`Assets/Scripts/XCityBootstrap.CameraTouch.cs`)
- Góc nghiêng camera bị giới hạn ở `MinCamPitch = 25°` và `MaxCamPitch = 80°`, nên lúc chơi gần như không thấy bầu trời.
- Bản đồ được xoay bằng thao tác hai ngón:
  - `TwoFingerMode.Rotate`: xoay ngang;
  - `TwoFingerMode.Zoom`: phóng to, thu nhỏ;
  - `TwoFingerMode.Tilt`: hai ngón vuốt dọc để chỉnh góc lên xuống;
  - `TwoFingerMode.Pan`: kéo bản đồ.
- Panel `Rotate` có 2 nút `RotateLeft` và `RotateRight`, xử lý trong `AddRotateHold`:
  - chạm nhanh: xoay 45°;
  - giữ: xoay chậm theo kiểu điện ảnh, 14°/giây, có tăng tốc mềm và quán tính khi thả tay.

## Việc cần làm (yêu cầu của Anh NiK)
1. **Bỏ thao tác hai ngón vuốt dọc để nghiêng camera** (`Tilt`). Phải giữ nguyên các thao tác hai ngón còn lại: phóng to/thu nhỏ, xoay, kéo. Kiểm tra kỹ để zoom không bị nhầm thành tilt hoặc ngược lại.
2. **Thay 2 nút xoay bằng một cần điều khiển (joystick)**, đặt đúng chỗ panel `Rotate` hiện tại:
   - Kéo ngang thì xoay camera trái hoặc phải (yaw). Kéo dọc thì nghiêng camera lên hoặc xuống (pitch).
   - **Kéo chéo thì xoay ngang và nghiêng cùng lúc**, chuyển động mượt.
   - Tốc độ giống cách giữ nút xoay hiện tại: 14°/giây khi kéo hết cỡ, tỷ lệ theo độ lệch của cần, có tăng tốc mềm. Thả tay thì quán tính dừng dần, dùng lại `_yawVelocity` và thêm một biến tương tự cho pitch.
   - Giữ tính năng **chạm nhanh để xoay 45°**: chạm và nhả ở rìa trái hoặc phải của cần mà không kéo thì xoay 45° như nút cũ.
   - Có vùng chết ở giữa cần khoảng 15%. Nút tròn của cần tự trở về tâm khi thả tay.
   - Vùng chạm đủ lớn, tối thiểu `UiTheme.MinTouch × 2`. Màu dùng `UiTheme`.
3. **Camera tự do hơn:** hạ `MinCamPitch` xuống **10°** để nhìn thấy chân trời và bầu trời. Giữ `MaxCamPitch = 80°`.
   - Khi camera nhìn thấp, giới hạn tầm nhìn xa (far clip, hoặc độ sương mù) để giữ FPS. Đo FPS và số batch ở góc 10° và góc 45°, mức đồ họa Thấp và Cao.
   - Camera không được chui xuống dưới mặt đất hoặc xuyên vào đồi. Nếu gần mặt địa hình thì tự đẩy camera lên.
4. Chế độ camera đi theo đối tượng (follow) đang có: khi người dùng dùng cần thì thoát follow, giống `ClearFollow()` hiện nay.

## Ràng buộc
- Không cấp phát bộ nhớ trong mỗi khung hình.
- Không sửa phần mô phỏng (`CitySimulation*`).
- Chữ trên giao diện, nếu có, viết bằng tiếng Việt và đặt trong `UiText.cs`.
- Phần hướng dẫn chơi nào đang nhắc "vuốt hai ngón để nghiêng" thì sửa lại nội dung đó.

## Báo cáo
Ghi vào mô tả PR:
- cách dùng cần điều khiển;
- FPS ở góc 10° và 45°;
- ảnh chụp góc thấp thấy bầu trời, ban ngày và ban đêm.

Đẩy lên nhánh `antigravity/camera-joystick` rồi mở PR. **Không đẩy lên `main`.**
