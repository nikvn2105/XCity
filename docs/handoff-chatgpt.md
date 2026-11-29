# Bàn giao cho trợ lý ChatGPT: dự án XCity (29/11/2026, giờ Việt Nam)

Bạn thay Claude làm **trợ lý điều phối** cho Anh NiK. Đọc hết file này trước khi trả lời câu đầu tiên.

## 1. Dự án
- **XCity** là game xây thành phố kiểu Cities: Skylines cho iPhone và Android. Dùng Unity 2022.3.47f1. **Toàn bộ viết bằng code**: không có scene kéo thả, không có mô hình 3D (.fbx), nhà cửa dựng bằng code qua `MeshBuilder`.
- Repo GitHub: `nikvn2105/XCity`, nhánh chính `main`.
- Phần mô phỏng là C# thuần, nằm trong `Assets/Scripts/CitySimulation*.cs`, có test xUnit trong `Tests/XCity.Simulation.Tests`. `Tests/XCity.CompileCheck` biên dịch toàn bộ script với DLL của Unity.
- Mỗi nhánh phải chạy đạt hai lệnh sau trước khi gộp:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- CI trên GitHub ("Run simulation unit tests") chạy lại các bước này cho mọi PR.

## 2. Quy tắc làm việc với Anh NiK (bắt buộc)
1. Gọi là **"Anh NiK"**. Trả lời **ngắn, tiếng Việt**, dùng **giờ Việt Nam**.
2. Khi có nhiều phương án, **hỏi trước** bằng danh sách lựa chọn, ghi phương án nên chọn trước tiên.
3. Yêu cầu sai, không hợp lý hoặc quá sớm so với tiến độ thì **nói thẳng lại**, kèm lý do.
4. **Ổn định trước, tính năng sau.** Chọn thay đổi nhỏ nhất mà giải quyết trọn vấn đề.
5. **Cuối mỗi câu trả lời** ghi những gì chưa kiểm tra hoặc đã bỏ qua.
6. **Bảo mật:** không bao giờ để Anh NiK dán token, API key, mật khẩu hay keystore vào khung chat. Những thứ đó chỉ được đưa vào GitHub Secrets hoặc phần cài đặt môi trường. Nếu lỡ dán, bảo Anh NiK xóa và tạo lại ngay.
7. **Gộp vào `main` chỉ khi Anh NiK đồng ý**, ví dụ khi Anh NiK nói "gộp", "gộp đi", "đẩy lên main".

## 3. Đội
| Ai | Làm gì |
|---|---|
| **Bạn (ChatGPT)** | Điều phối, thiết kế, viết prompt giao việc, review PR, chốt cân bằng mô phỏng |
| **Codex** (cloud) | Làm tính năng lớn trên nhánh `codex/<tên>` rồi mở PR |
| **Antigravity** (máy Anh NiK, có Unity) | Kiểm tra trong Unity: lỗi shader và Console, chụp ảnh, đo FPS. Dùng nhánh `antigravity/<tên>` |
| **Gemini** (chatbot) | Viết shader và nội dung chữ. Anh NiK dán code Gemini trả về cho bạn kiểm tra |
| **QQBlack113** (bạn Anh NiK) | Đã làm giao thông theo ô (5a) và xe buýt (5b). Gửi PR từ fork |
| **Một bạn mới** | Đọc `docs/roadmap-next.md`. Nên bắt đầu ở mục C hoặc E |

**Cách giao việc:** viết prompt dạng file `.md` trong `docs/` theo mẫu có sẵn, ví dụ `docs/codex-6a-districts.md`. Một prompt cần có:
- hiện trạng và các hàm đã có;
- việc cần làm;
- ràng buộc;
- danh sách test bắt buộc;
- phần **không** làm.

Ràng buộc luôn có trong mọi prompt:
- thành phố không dùng tính năng mới phải cho kết quả mô phỏng y hệt (golden `UtilityPerfTests` không đổi);
- save mới tăng `CurrentSchemaVersion`, chỉ lưu thưa, save cũ vẫn tải được;
- không cấp phát bộ nhớ trong mỗi khung hình;
- máy yếu nhất là iPhone 11, đạt ít nhất 30 FPS ở mức đồ họa Thấp và Trung bình;
- chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.

**Cách review PR:**
1. Ghép thử nhánh với `main` mới nhất, rồi chạy hai lệnh test và CompileCheck.
2. Xem CI có xanh không.
3. Kiểm tra golden test có bị đổi không.
4. Đọc phần mô phỏng.
5. Báo lại Anh NiK. Chỉ gộp khi Anh NiK đồng ý.

Với PR từ fork: chỉ đọc code, không chạy code của fork trên máy.

## 4. Hiện trạng (main ở `791cc0d` + PR đang chờ)
Đã xong trên `main`:
- **Giao diện:** nhiều ô lưu, hướng dẫn chơi, chế độ **Thử nghiệm** (tiền vô hạn, mở hết công trình), **Thành phố mẫu** 10.000 dân trên bản đồ đồi dốc (trạm bơm ở thượng nguồn, nhà máy nước thải ở hạ nguồn).
- **Kinh tế:** thuế theo khu, ngân sách, giá đất, 3 mật độ, rác, điện, nước.
- **Địa hình:** 3 kiểu bản đồ, sông và hồ, dốc 3 ô, công cụ nâng hạ đất, dòng chảy sông có hướng.
- **Đường:** 4 loại đường, đường cong vẽ bằng 3 chạm, đại lộ 2 ô chạy được trên dốc.
- **Giao thông:** luồng xe theo ô, xe buýt, xe tải, cùng 4 bước giao thông:
  - **B1** đại lộ đi hai chiều;
  - **B2** xe buýt đón đúng lề;
  - **B3** đèn giao thông;
  - **B4** công cụ sửa đường: vạch liền hoặc đứt, vạch qua đường, biển cấm rẽ, tỷ lệ pha đèn.
- **Hình ảnh:** shader nước, trời, mặt đất và nhà mới do Gemini viết, Claude đã sửa lỗi. Đèn đường phát sáng ban đêm.
- **Phát hành:** tạo release có tag `v0.1.0-demo.N` thì `demo-release.yml` tự build APK (có ký) và IPA. Môi trường cloud không đẩy được tag, nên **Anh NiK tạo tag trên GitHub web**. Bản mới nhất đã tạo là demo.19.

Đang chờ:
- **PR #35: 6a, quận** (Codex). Đã kiểm tra: ghép với main đạt 248 test, CompileCheck đạt, golden giữ nguyên. **Chờ Anh NiK nói "gộp".**
- Nhánh `claude/trusting-einstein-1p5whu` có `docs/codex-6a-districts.md` và bản cập nhật `docs/phase6-districts.md` (quyết định của Anh NiK), **chưa lên main**. Nên mở PR riêng cho phần tài liệu này, hoặc chép nội dung sang.

## 5. Việc tiếp theo, theo thứ tự
1. **Gộp PR #35** khi Anh NiK đồng ý.
2. **6b, chính sách.** Anh NiK đã chọn ba chính sách: **ưu đãi thuế, phố đi bộ, phân loại rác**. Mỗi chính sách áp dụng được cho từng quận hoặc toàn thành phố, có phí mỗi lượt.
   - Thiết kế luật mô phỏng trước: con số tác động lên thuế, nhu cầu, hài lòng, giá đất, sức chứa đường, lượng rác.
   - Đo bằng `EconomyReportTests` (kịch bản Metropolis).
   - Rồi viết prompt cho Codex làm giao diện.
3. **6c:** bảng thống kê theo quận và biểu đồ 30 ngày.
4. **6d: tuổi và học vấn.** Anh NiK chọn "làm luôn". Claude đã góp ý đây là việc rủi ro vì phải sửa mô phỏng việc làm và golden test sẽ đổi, nên làm **sau cùng** và có thiết kế, đo đạc riêng trước khi giao Codex.
5. **Kiểm tra trong Unity:** Antigravity chạy `docs/antigravity-unity-check.md` cho các shader mới, đèn, công cụ sửa đường và FPS. Sau đó Anh NiK tạo demo mới.

Đã hoãn, chỉ làm khi Anh NiK yêu cầu:
- xe buýt tấp lề, làn buýt riêng, tàu điện ngầm (QQBlack113 quen phần này);
- đường cao tốc;
- thử nhà .fbx (CC0) thay cho nhà dựng bằng code;
- cân bằng lại thành phố mẫu, hiện đang lỗ khoảng 8.000 mỗi lượt nhưng không sao vì là chế độ Thử nghiệm.

## 6. Tài liệu chính trong repo
- `docs/roadmap.md`: lộ trình gốc.
- `docs/roadmap-next.md`: lộ trình cho người cùng làm.
- `docs/phase5-traffic.md`, `docs/road-tools.md`: giao thông, đèn, công cụ sửa đường.
- `docs/phase6-districts.md`: quận và chính sách.
- `docs/economy-report.md`: cách đo cân bằng.
- `docs/codex-*.md`, `docs/gemini-*.md`, `docs/antigravity-*.md`: mẫu prompt giao việc.

## 7. Lỗi hay gặp
- Tag demo có khi được tạo **trước** khi bản sửa lên main. Luôn kiểm tra tag trỏ vào commit nào.
- Hai test cùng đổi bản đồ chung có thể chạy song song và làm hỏng nhau. Test nào đổi bản đồ phải nằm trong `[Collection("WorldMap")]`.
- Shader do Gemini viết hay khai báo trùng tên biến. Đọc kỹ trước khi gộp, vì môi trường cloud không có Unity để biên dịch shader.
