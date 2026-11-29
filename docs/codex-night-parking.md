# Prompt cho Codex: phố đêm vắng, xe đỗ bãi và đỗ lề (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/night-parking` từ `main` mới nhất. **Làm sau PR depot và bãi đỗ xe** (`docs/codex-multitile-depot-parking.md`), vì việc này dùng bãi đỗ 2×2.

---

Repo `nikvn2105/XCity`, Unity 2022.3, toàn bộ viết bằng code. Trước khi đẩy, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Mục tiêu (Anh NiK)
- Buổi tối ít người và ít xe ngoài đường.
- Ban đêm xe về đỗ trong **bãi đỗ xe**. Không đủ chỗ trong bãi thì xe **đỗ dọc lề đường**.

## Quyết định thiết kế (Claude đề xuất)
- **Chỉ đổi phần hiển thị.** Mô phỏng giao thông 5a, kinh tế và golden test **giữ nguyên**: luồng xe vẫn tính trung bình cả ngày. Như vậy cân bằng không đổi và không rủi ro.
- Mật độ người và xe hiển thị **theo giờ trong ngày**. Giờ lấy từ đồng hồ game (`GameClock` qua `DayNightSystem.FormatClock`; một ngày dài 20 phút thật, ban ngày chiếm 70%).

## Việc cần làm

### 1. Mật độ theo giờ
- Thêm một **đường cong hệ số** áp lên số xe (`VehicleSystem`) và số người đi bộ (`CitizenSystem`) đang được hiển thị:

  | Giờ | Hệ số |
  |---|---:|
  | 23:00–05:00 | 0,15 |
  | 05:00–07:00 | tăng dần lên 1,0 |
  | 07:00–09:00 (giờ đi làm) | 1,25 |
  | 09:00–16:30 | 0,9 |
  | 16:30–19:00 (giờ tan tầm) | 1,3 |
  | 19:00–23:00 | giảm dần từ 0,8 xuống 0,15 |

- Nội suy mượt giữa các mốc giờ. Không được xóa hàng loạt cùng lúc: xe và người **đi hết chuyến** rồi mới không sinh lại, nên đường thưa dần.
- Metro, xe cứu thương, cứu hỏa và cảnh sát **không** áp hệ số này.
- **Xe buýt về depot ban đêm (Anh NiK yêu cầu):** khoảng 22:30, mỗi xe buýt chạy hết vòng hiện tại rồi chạy về **depot** của tuyến (xem PR depot). Ở depot, xe đỗ thành hàng trong các làn đỗ của mô hình depot, và đèn nhà xe sáng. Khoảng 05:00, xe rời depot lần lượt cách nhau vài giây rồi vào tuyến.
  - Tuyến dùng depot ảo (save cũ chưa có depot) thì xe buýt biến mất ở trạm cuối và hiện lại lúc 05:00.
  - Đây chỉ là phần hiển thị. Mô phỏng xe buýt (khách, vé, chi phí) vẫn tính trung bình cả ngày, nên kinh tế không đổi.

### 2. Xe về đỗ ban đêm
- Từ khoảng 19:00, xe con đang chạy được ưu tiên **chạy về một chỗ đỗ** gần nhà ở, trong bán kính khoảng 8 ô. Thứ tự ưu tiên:
  1. **Bãi đỗ xe** còn chỗ trống. Mỗi bãi 2×2 chứa khoảng 16 xe.
  2. Nếu không có bãi, hoặc bãi đã đầy: **đỗ dọc lề** của ô đường thường gần nhà.
- **Không đỗ lề** ở: đại lộ (làn ngoài cho xe chạy), vịnh xe buýt, ô có vạch qua đường, giao lộ, cầu, ô đường cong, phố đi bộ.
- Vị trí xe đỗ lề nằm sát mép vỉa hè, theo chiều xe chạy của nửa đường đó. Mỗi ô đường đỗ tối đa 2 xe mỗi bên.
- Xe đang đỗ là **mesh tĩnh, gộp theo chunk** giống cảnh vật. Không phải xe đang chạy, nên không tốn chi phí cập nhật mỗi khung hình.
- **Buổi sáng** (khoảng 05:00–09:00), xe đỗ lần lượt rời chỗ và vào đường. Bãi và lề vắng dần trong giờ đi làm.
- Ban ngày, bãi đỗ cạnh khu thương mại và văn phòng **đầy hơn**. Đây là phần "số xe đỗ theo độ đông" của bãi đỗ ở PR trước.

### 3. Người đi bộ ban đêm
- Từ 22:00 đến 05:00 còn khoảng 15% người đi bộ, chủ yếu quanh khu thương mại, chợ đêm và trạm xe buýt hoặc metro.

## Ràng buộc
- Không đổi mô phỏng, golden test giữ nguyên. Phần mới chỉ nằm ở `VehicleSystem`, `CitizenSystem` và phần dựng mesh xe đỗ.
- Hiệu năng iPhone 11:
  - không cấp phát bộ nhớ mỗi khung hình;
  - mesh xe đỗ chỉ dựng lại khi số xe đỗ của một chunk thay đổi theo bậc, ví dụ mỗi 15 phút game;
  - số xe đỗ hiển thị tối đa khoảng 400.
- Có tùy chọn trong Cài đặt: **"Xe đỗ ban đêm: Bật/Tắt"**, mặc định Bật, và tự tắt ở mức đồ họa Thấp.
- Test thuần C# cho đường cong hệ số theo giờ, gồm điểm đầu mút và các đoạn nội suy, và cho thứ tự chọn chỗ đỗ: bãi trước, lề sau, bỏ qua các ô bị cấm.
- Ghi vào `docs/phase5-traffic.md` mục **Phố đêm và xe đỗ**.

Mở PR. Không đẩy lên `main`.
