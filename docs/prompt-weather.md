# Prompt: thời tiết (XCity)

Giao cho Antigravity, Codex hoặc người bạn mới. Antigravity hợp nhất vì cần xem trong Unity. Tạo nhánh từ `main` mới nhất.

Luật chung cho việc này:
- Repo `nikvn2105/XCity`, Unity 2022.3, viết hoàn toàn bằng code, không dùng asset kéo thả. Trước khi đẩy, chạy `dotnet test Tests/XCity.Simulation.Tests` và `dotnet build Tests/XCity.CompileCheck`.
- **Chỉ đổi phần hình ảnh và âm thanh.** Mô phỏng và golden test `UtilityPerfTests` không được đổi.
- Không cấp phát bộ nhớ mỗi khung hình. Phải đạt ít nhất 30 FPS trên iPhone 11 ở mức đồ họa Thấp và Trung bình.
- Chữ giao diện viết bằng tiếng Việt, đặt trong `UiText.cs`.
- Đồng hồ game: một ngày dài 20 phút thật, ban ngày chiếm 70%. Lấy giờ từ `DayNightSystem` hoặc `GameClock`.

---

## Thời tiết (`<tên>/weather`)

### Các loại thời tiết
Có 4 trạng thái: **Nắng**, **Nhiều mây**, **Mưa**, **Sương sớm**.
- Trạng thái đổi ngẫu nhiên. Mỗi ngày game đổi tối đa 2 lần.
- Seed lấy theo số ngày và seed bản đồ, để hai người cùng bản đồ thấy cùng thời tiết.
- **Sương sớm** chỉ xuất hiện từ 05:00 đến 08:00.
- Chuyển trạng thái mượt trong khoảng **30 giây thật**.

### Hiển thị
- **Mưa**:
  - Vệt mưa là hệ hạt bám theo camera. Chỉ hiện quanh camera, không phủ cả bản đồ.
  - Bầu trời xám hơn (dùng `XCitySky`), mặt trời yếu đi khoảng 40%.
  - **Mặt đường ướt:** đường và vỉa hè tối hơn và bóng hơn, phản chiếu đèn đường vào ban đêm. Làm bằng một biến global `_XCityWetness` (0..1) trong shader `XCityVertexColor`, chỉ tác động lên bề mặt màu xám như đường và vỉa hè.
  - Mặt sông và hồ có gợn mưa nhẹ (biến global trong `XCityWater`).
- **Nhiều mây:** ánh nắng giảm khoảng 20%, mây trên trời dày hơn.
- **Sương sớm:** sương mù Unity dày hơn và màu sáng, tan dần khi gần 8 giờ.

### Ảnh hưởng mô phỏng
**Không có.** Có thể để lại chỗ cho việc mưa to gây ngập ven sông ở giai đoạn sau, nhưng chưa làm bây giờ.

### Giao diện
- Thanh trên có một biểu tượng thời tiết nhỏ cạnh đồng hồ.
- Trong Cài đặt thêm mục **"Thời tiết: Tự động / Luôn nắng"**.
- Ở mức đồ họa Thấp: không có hạt mưa, không có mặt đường bóng, chỉ đổi màu trời.

### Hiệu năng
- Hạt mưa tối đa **600 hạt** ở mức Cao và 300 ở mức Trung bình.
- Đo FPS khi mưa ban đêm ở mức Cao rồi ghi vào PR.

### Test
Test thuần C# cho bộ chọn thời tiết:
- cùng seed thì cùng chuỗi thời tiết;
- sương chỉ xuất hiện trong giờ sáng;
- mỗi ngày đổi không quá 2 lần.

Mở PR. Không đẩy lên `main`.
