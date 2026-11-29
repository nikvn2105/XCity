# XCity: lộ trình tiếp theo (cho người cùng làm)

Cập nhật 29/11. Tài liệu này dành cho bạn cùng làm: hiện trạng dự án, việc nào đang mở để nhận, việc nào đang có người làm, và cách gửi PR để không giẫm chân nhau.

## 1. Hiện trạng (main)
XCity là game xây thành phố cho iPhone và Android, chạy Unity 2022.3.47f1, viết **100% bằng code**: không có scene và không có asset kéo thả.

Đã xong:
- **Giao diện:** nhiều ô lưu, hướng dẫn chơi, chế độ **Thử nghiệm** (tiền vô hạn) và **Thành phố mẫu** 10.000 dân.
- **Kinh tế:** thuế theo từng khu, ngân sách, giá đất, 3 mật độ, rác, điện và nước.
- **Địa hình:** 3 kiểu bản đồ, sông và hồ có dòng chảy, dốc 3 ô, công cụ nâng hạ đất, ô nhiễm sông.
- **Đường:** 4 loại (đường thường, đại lộ 2 ô, một chiều, đường có cây), đường cong vẽ bằng 3 chạm.
- **Giao thông:**
  - Luồng xe tính theo ô (5a), xe buýt (5b) do QQBlack113 làm. Xe tải (5c) do Codex làm.
  - Đại lộ chạy đúng hai chiều.
  - Xe buýt đón đúng lề.
  - Đèn giao thông đang ở PR #32.
- **Hình ảnh:** shader nước, trời, mặt đất và nhà mới, đèn đường sáng ban đêm.
- **Phát hành:** khi tạo tag `v*-demo.N`, GitHub tự build APK và IPA, có ký APK.

## 2. Ai đang làm gì (đừng sửa trùng)
| Phần | Người | Trạng thái |
|---|---|---|
| Đèn giao thông (bước 3) | Codex | PR #32, chờ gộp |
| Công cụ sửa đường (bước 4): vạch liền/đứt, vạch qua đường, biển cấm rẽ, tỷ lệ pha đèn | Codex | Sắp làm |
| Kiểm tra trong Unity, đo FPS | Antigravity | Đang làm |
| Shader | Gemini (qua Claude) | Xong đợt này |
| Review, gộp, sửa nhỏ, cân bằng | Claude | Thường trực |
| Giao thông công cộng (đã làm 5a, 5b) | QQBlack113 | Hỏi trước khi nhận mục A |

Các file Codex sắp sửa nhiều: `RoadGraph.cs`, `VehicleSystem.cs`, `CitySimulation.TrafficLights.cs`, `CitySimulation.Traffic.cs`, `XCityBootstrap.BuildBar.cs`. Nếu việc của bạn cũng chạm các file này, nhắn Anh NiK trước để xếp lượt.

## 3. Việc mở cho bạn nhận
Xếp theo mức độ hợp để bắt đầu. Mỗi việc là **một nhánh và một PR**. Người mới nên bắt đầu ở **C** hoặc **E**: hai mục này ít đụng code của người khác, dễ làm quen.

### A. Giao thông công cộng, đợt 2 (QQBlack113 quen phần này nhất, hỏi bạn ấy trước)
1. **Xe buýt tấp lề.** Xe vào làn ngoài trước trạm, dừng đón khách, rồi nhập lại dòng xe. Ô tô được vượt xe buýt đang dừng nếu làn trong còn trống. *Làm sau khi PR bước 4 đã gộp.*
2. **Làn buýt riêng.** Trên đại lộ, chọn một làn ngoài chỉ cho xe buýt. Luồng xe 5a giảm sức chứa của ô đó cho xe con, còn xe buýt đi nhanh hơn.
3. **Tàu điện ngầm (5d).**
   - Ga chiếm 1 ô cạnh đường. Đường hầm vẽ như tuyến buýt và không chiếm mặt đất.
   - Sức chở lớn, giá đắt.
   - Bán kính đi bộ tới ga lớn hơn trạm buýt.
   - Lưu save mới, có test.
   - Có lớp phủ **Giao thông công cộng**: số khách mỗi tuyến, ga đông nhất.

### B. Giai đoạn 6: quận, chính sách, thống kê
Bản thiết kế ở `docs/phase6-districts.md`. **Anh NiK cần chốt 3 câu hỏi cuối file trước khi bắt đầu.**
- 6a: dữ liệu quận, công cụ tô quận, lớp phủ Quận, tên và màu quận.
- 6b: chính sách theo quận và toàn thành phố (cấm xe tải, ưu đãi thuế, phố đi bộ, đèn tiết kiệm, phân loại rác).
- 6c: bảng thống kê và biểu đồ 30 ngày.

### C. Nội dung và cảm giác (giai đoạn 7, chia đợt nhỏ)
- **Thời tiết:** mưa (vệt mưa, mặt đường ướt bóng), sương sớm. Có tùy chọn tắt ở mức đồ họa Thấp.
- **Âm thanh:** tiếng xe theo mật độ giao thông, chim buổi sáng, mưa. Có nút tắt riêng.
- **Sự kiện:** cháy, ngập khi mưa lớn gần sông, lễ hội. Dùng lại hệ thống thông báo đang có.
- **Công trình mới:** danh sách ý tưởng ở `docs/phase7-buildings.md`.

### D. Đường cao tốc (đường thế hệ 2)
Cao tốc 2 ô không có lối vào nhà, nút giao, cầu vượt. Đây là việc to và rủi ro, nên **bàn thiết kế với Claude trước khi viết code**.

### E. Ổn định cho bản cài ngoài (giai đoạn 8)
- Đo hiệu năng trên iPhone 11 và máy Android tầm trung với Profiler. Sửa 3 điểm nóng nhất.
- Bản tiếng Anh: hiện mọi chữ nằm trong `UiText.cs`, cần thêm lớp chọn ngôn ngữ.

## 4. Cách làm và gửi PR
1. Fork repo, tạo nhánh từ `main` mới nhất. Đặt tên nhánh `<tên-bạn>/<việc>`, ví dụ `minh/weather-rain`.
2. Trước khi đẩy, chạy hai lệnh này và cả hai phải qua:
   ```bash
   dotnet test Tests/XCity.Simulation.Tests
   ```
   ```bash
   dotnet build Tests/XCity.CompileCheck
   ```
   CI trên GitHub chạy lại hai lệnh này cho mỗi PR.
3. **Luật mô phỏng mới phải có test xUnit.** Phần mô phỏng là C# thuần trong `Assets/Scripts/CitySimulation*.cs`.
4. **Thành phố không dùng tính năng mới phải cho kết quả y hệt cũ.** Các golden test trong `UtilityPerfTests` không được đổi. Nếu buộc phải đổi, ghi lý do và số mới trong PR.
5. **Save:** khi thêm dữ liệu, tăng `CurrentSchemaVersion` và chỉ lưu thưa (những ô đã đổi). Save cũ phải tải được, và phải có test cho việc này.
6. **Hiệu năng:**
   - Máy thấp nhất là iPhone 11. Mức đồ họa Thấp và Trung bình phải đạt ít nhất 30 FPS.
   - Không cấp phát bộ nhớ trong mỗi khung hình.
   - Tính toán nặng chạy trên luồng nền giống 5a.
7. Chữ trên giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
8. Mô tả PR ghi rõ: làm gì, test gì, **chưa kiểm tra gì** (ví dụ chưa chạy trên máy thật).
9. Mỗi PR chỉ làm một việc. Đừng sửa lan sang file khác cho gọn.

Claude sẽ review PR, chạy test trên bản ghép với main, rồi gộp khi Anh NiK đồng ý.

## 5. Tài liệu nên đọc trước
- `docs/roadmap.md`: lộ trình gốc và lý do xếp thứ tự các giai đoạn.
- `docs/phase5-traffic.md`: luồng xe, xe buýt, đèn giao thông, kèm các con số cân bằng.
- `docs/road-tools.md`: luật làn đại lộ, trạm xe buýt, đèn giao thông.
- `docs/economy-report.md`: cách đo cân bằng kinh tế bằng `EconomyReportTests`.
