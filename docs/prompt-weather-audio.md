# Prompt: thời tiết và âm thanh (XCity)

Hai việc độc lập, mỗi việc một PR. Giao cho Codex, Antigravity hoặc người bạn mới. Antigravity hợp nhất vì cần nghe, nhìn trong Unity. Mỗi việc tạo nhánh từ `main` mới nhất.

Luật chung cho cả hai việc:
- Repo `nikvn2105/XCity`, Unity 2022.3, viết hoàn toàn bằng code, không dùng asset kéo thả. Trước khi đẩy, chạy `dotnet test Tests/XCity.Simulation.Tests` và `dotnet build Tests/XCity.CompileCheck`.
- **Chỉ đổi phần hình ảnh và âm thanh.** Mô phỏng và golden test `UtilityPerfTests` không được đổi.
- Không cấp phát bộ nhớ mỗi khung hình. Phải đạt ít nhất 30 FPS trên iPhone 11 ở mức đồ họa Thấp và Trung bình.
- Chữ giao diện viết bằng tiếng Việt, đặt trong `UiText.cs`.
- Đồng hồ game: một ngày dài 20 phút thật, ban ngày chiếm 70%. Lấy giờ từ `DayNightSystem` hoặc `GameClock`.

---

## Việc 1: Thời tiết (`<tên>/weather`)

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

---

## Việc 2: Âm thanh (`<tên>/audio`)

### Hiện trạng
`XCityAudioSystem` **tự tạo âm thanh bằng code**, không có file âm thanh:
- `CreateSurfLoop`: tiếng sóng;
- `CreateTone`, `CreateNoiseBurst`, `CreateAlertChime`: tiếng khi xây, phá, hoàn tác, cảnh báo.

**Giữ cách làm này** (tạo âm bằng `AudioClip.Create`). Lý do: không lo bản quyền và file game nhẹ.

### Âm thanh nền theo vị trí camera
Các lớp âm trộn mượt với nhau theo vị trí và độ cao của camera:
- **Xe cộ**:
  - Tiếng ồn trầm, to nhỏ theo mật độ xe đang hiển thị quanh camera (đã có hệ số theo giờ của PR #60).
  - Thỉnh thoảng có tiếng còi xa, ngẫu nhiên khoảng 30–90 giây một lần.
- **Thiên nhiên**:
  - Tiếng chim buổi sáng (05:00–09:00), tổng hợp bằng tiếng hót ngắn có tần số đổi lên xuống.
  - Tiếng gió nhẹ khi camera ở cao.
  - Tiếng sóng (đã có) khi gần biển. Tiếng nước chảy khi gần sông.
- **Thành phố đêm**: tiếng dế sau 20:00 ở khu dân cư thấp tầng.
- **Mưa**: tiếng mưa rơi khi đang mưa (nếu đã có việc 1), to hơn khi camera ở thấp.
- Âm lượng các lớp giảm khi camera lên rất cao, để lúc nhìn toàn cảnh thành phố thì yên tĩnh.

### Tiếng khi thao tác
Làm phong phú hơn tiếng đặt và phá công trình. Mỗi lần phát lệch cao độ ngẫu nhiên ±5% để không bị nhàm.

### Cài đặt
Thêm 3 thanh âm lượng: **Tổng**, **Hiệu ứng**, **Môi trường**, và giữ nút tắt tiếng đang có. Lưu bằng `PlayerPrefs`.

### Hiệu năng
- Tạo sẵn tất cả clip **một lần lúc mở game**, không tạo trong khi chơi.
- Tối đa khoảng **6 AudioSource** chạy cùng lúc.

### Test
Test thuần C# cho bảng trộn âm lượng: đầu vào là giờ, độ cao camera, mật độ xe, mưa. Đầu ra là âm lượng từng lớp, mỗi lớp nằm trong 0..1.

Mở PR. Không đẩy lên `main`.
