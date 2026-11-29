# Prompt: nối âm thanh vào game (XCity)

Dán toàn bộ phần dưới vào Codex hoặc Antigravity. Antigravity hợp hơn vì cần nghe thử trong Unity. Tạo nhánh `<tên>/audio` từ `main` mới nhất.

---

Repo `nikvn2105/XCity`, Unity 2022.3, toàn bộ viết bằng code. Trước khi đẩy, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Đã có
- Các file âm thanh `.ogg` (44,1 kHz, stereo) nằm trong `Assets/Resources/Audio/`. Nạp bằng `Resources.Load<AudioClip>("Audio/<thư mục>/<tên>")`.
  - `ambience/`: 11 vòng lặp dài khoảng 18–20 giây. Hai đầu nối liền. Âm lượng trung bình khoảng −20 đến −28 dB.
  - `sfx/`: còi xe (3 tiếng), phanh xe buýt, cửa xe buýt, metro, 3 loại còi khẩn cấp, sấm (2 tiếng), chó sủa.
  - `ui/`: click, open, close, build, road, bulldoze, undo, terrain, money, alert, milestone.
  - `music/`: 3 bài ban ngày, 2 bài ban đêm, mỗi bài khoảng 2 phút.
- `XCityAudioSystem` hiện **tự tạo tiếng bằng code** (sóng, tiếng xây, phá, hoàn tác, cảnh báo). Thay bằng các file trên. Chỉ giữ tiếng tự tạo làm dự phòng khi không nạp được file.
- Đồng hồ game: một ngày dài 20 phút thật, ban ngày chiếm 70%.
- Xe và người đi bộ thưa dần ban đêm (PR #60). Thời tiết sẽ có biến `_XCityWetness` và trạng thái Mưa nếu việc thời tiết đã gộp. Nếu chưa có thì bỏ qua lớp mưa.

## Việc cần làm

### 1. Import
Đặt cho các clip qua script trong Editor (`AssetPostprocessor` trong thư mục `Assets/Editor`):
- `ambience` và `sfx`: **Force To Mono**, Load Type **Compressed In Memory**.
- `ui`: **Decompress On Load**.
- `music`: **Streaming**.

### 2. Bộ trộn âm nền
Tối đa khoảng 6 nguồn phát cùng lúc. Tăng giảm mượt, khoảng 1,5 giây.

| Lớp | Điều kiện |
|---|---|
| Phố đông / phố thưa | To nhỏ theo mật độ xe đang hiển thị quanh camera. Đông dùng `amb_traffic_busy`, thưa và ban đêm dùng `amb_traffic_light`. |
| Phố ban ngày | `amb_city_day` khi camera ở thấp trên khu thương mại, từ 7h đến 20h. |
| Chim | `amb_birds_morning` từ 5h đến 9h, mạnh hơn gần công viên và cây. |
| Dế | `amb_crickets_night` sau 20h, ở khu dân cư thấp tầng. |
| Gió | `amb_wind_high` to dần khi camera lên cao. |
| Sông | `amb_river` khi gần sông. |
| Biển | `amb_sea_waves` khi gần biển. Thay tiếng sóng đang tạo bằng code. |
| Mưa | `amb_rain_light` hoặc `amb_rain_heavy` theo thời tiết. Sấm ngẫu nhiên khi mưa to. |
| Công trường | `amb_construction` quanh nhà đang xây, mức nhỏ. |

Khi camera lên rất cao thì giảm tất cả các lớp, trừ gió.

### 3. Tiếng lẻ
- Còi xe phát ngẫu nhiên mỗi 30–90 giây, chỉ khi có xe ở gần.
- Phanh và cửa xe buýt phát khi một xe buýt dừng tại trạm gần camera.
- Metro phát khi camera ở gần ga.
- Còi khẩn cấp phát khi có xe cấp cứu, cứu hỏa hoặc cảnh sát đang chạy gần camera.
- Chó sủa rất hiếm, ở khu dân cư.
- Mỗi lần phát, lệch cao độ ngẫu nhiên ±5%.

### 4. Tiếng giao diện
Gắn vào các thao tác tương ứng: bấm nút, mở và đóng bảng, đặt công trình, xây đường, phá, hoàn tác, chỉnh địa hình, cảnh báo, đạt mốc dân số hoặc mở khóa.
- `ui_money` chỉ phát khi ngân sách chuyển từ âm sang dương. Không phát mỗi lượt.

### 5. Nhạc nền
- Phát lần lượt các bài ban ngày từ 6h đến 19h, các bài ban đêm từ 19h đến 6h.
- Khi đổi bài, chuyển dần trong 4 giây. Giữa hai bài có khoảng nghỉ 20–60 giây.

### 6. Cài đặt
- 4 thanh âm lượng: **Tổng**, **Hiệu ứng**, **Môi trường**, **Nhạc**. Lưu bằng `PlayerPrefs`.
- Giữ nút tắt tiếng đang có.

## Ràng buộc
- Không đổi mô phỏng. Golden test không được đổi.
- Không cấp phát bộ nhớ mỗi khung hình. Nạp mọi clip một lần khi vào game.
- Test thuần C#: hàm trộn nhận giờ, độ cao camera, mật độ xe, khoảng cách tới sông hoặc biển, trạng thái mưa, rồi trả về âm lượng từng lớp, mỗi lớp nằm trong 0..1, đúng theo các điều kiện ở bảng trên.

Mở PR. Không đẩy lên `main`.
