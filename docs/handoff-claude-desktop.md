# Bàn giao cho Claude Code Desktop: dự án XCity (04/12/2026, giờ Việt Nam)

Đọc hết file này trước khi trả lời Anh NiK.

## 1. Quy tắc làm việc với Anh NiK (bắt buộc)
1. Gọi là **"Anh NiK"**. Trả lời **ngắn, tiếng Việt**, theo **giờ Việt Nam**.
2. Có nhiều phương án thì **hỏi bằng hộp chọn** (AskUserQuestion), đặt phương án khuyên dùng lên đầu và ghi "(Recommended)".
3. Yêu cầu sai hoặc rủi ro thì **nói thẳng lại**, kèm lý do.
4. **Ổn định trước, tính năng sau.** Chọn thay đổi nhỏ nhất mà giải quyết trọn vấn đề (chế độ ponytail).
5. **Cuối mỗi câu trả lời** ghi những gì chưa kiểm tra hoặc đã bỏ qua.
6. **Chỉ gộp vào `main` hay `v2/*` khi Anh NiK nói "gộp"** (hoặc câu tương đương). Gộp qua `gh api` kèm `sha` đầy đủ 40 ký tự.
7. **Bảo mật:** không để Anh NiK dán token, key hay mật khẩu vào chat. Những thứ đó chỉ đưa vào GitHub Secrets. Không đưa thông tin cá nhân vào request ra ngoài.
8. Giao việc cho Codex bằng **file prompt `.md` trong `docs/`**, gửi kèm file cho Anh NiK. Mỗi prompt có:
   - hiện trạng, ghi rõ file và hàm;
   - việc cần làm;
   - ràng buộc;
   - test bắt buộc;
   - phần không làm.

## 2. Dự án
- **XCity:** game xây thành phố kiểu Cities: Skylines cho iPhone và Android.
  - Unity **2022.3.47f1**, viết 100% bằng code: không có scene, mọi mesh dựng bằng `MeshBuilder`.
  - Repo `nikvn2105/XCity` (public), nhánh chính `main`.
- **Từ 04/12, `main` là V2 "gridless"** (PR #208): đã bỏ lưới ô 512×512, thay bằng
  - đường Bezier 3D (`RoadNetworkV2`) và `JunctionSolver`;
  - dải phân khu bám đường (`ZoneStripSystem`), lô xoay (OBB);
  - đồ thị làn xe (`LaneGraph`);
  - save V2 (`CitySnapshotV2`, `FormatVersion = 2`).
  - Code V1 đã bị xóa. Save V1 chỉ còn được nhận diện để menu báo và cho xóa.
- **Thư mục chính:**
  - `Assets/Scripts/Simulation/V2` (mô phỏng, C# thuần);
  - `Assets/Scripts/V2` (renderer);
  - `Assets/Scripts/XCityBootstrap*.cs` (giao diện và thao tác);
  - `Assets/Scripts/Simulation/Rules` (công thức dùng chung);
  - `Assets/Scripts/Simulation/UiText.cs` (mọi chữ giao diện).
- **Kế hoạch V2:** `docs/v2-gridless-plan.md`, gồm 14 bước, đã xong hết.

## 3. Kiểm tra trước khi gộp mọi PR
```bash
dotnet test Tests/XCity.Simulation.Tests
```
```bash
dotnet build Tests/XCity.CompileCheck
```
```bash
dotnet build Tests/XCity.CompileCheck -p:CapturePreview=true
```
```bash
python3 .github/scripts/verify-unity-meta.py
```
- CI chạy test trên **x64 và ARM64**.
- **Ruleset "XCity - Protect main"** bắt buộc có check tên đúng **"Run simulation unit tests"**. Đây là job gate trong `simulation-tests.yml`. Không được đổi tên job này.
- **Số chuẩn hiện tại:** 290 test; thành phố mẫu **30.812 dân / 4.732.004 tiền**; hash benchmark tick 64 là `82B15844C28663ED`. PR nào làm đổi số chuẩn thì phải ghi lý do.
- **Bài học cũ:**
  - **`JsonUtility` biến mảng null thành `[]`.** Code save phải coi null và rỗng như nhau; test bằng `UnityJsonSaveTests.LikeJsonUtility`.
  - Hash và golden **không được dựa vào chữ số cuối của `float`**, vì x64 và ARM64 cho kết quả lệch nhau.
  - Mọi file trong `Assets/` phải có `.meta` với GUID riêng.
  - Không dùng LINQ trong `Assets/Scripts/`, trừ code bọc `#if XCITY_CAPTURE_PREVIEW`.
  - Không cấp phát bộ nhớ trong mỗi khung hình.
- Máy cloud không có Unity. Kiểm tra trong Unity dựa vào workflow capture (ảnh và log Player) hoặc Antigravity trên máy Anh NiK.

## 4. Phát hành
- **Tạo release với tag `vX.Y.Z`** (`v2.0.0`, `v2.0.1`...) thì `demo-release.yml` tự build và đăng **APK (có ký) + IPA (chưa ký)** lên release.
  - versionCode = X·100000 + Y·1000 + Z, nên `v2.0.0` = 200000. APK mới cài đè lên bản cũ và giữ save.
  - Tag kiểu cũ (`v0.2.xdemo`, `v0.1.0-demo.N`) vẫn build được.
- **IPA:** build trên Mac của GitHub. Nếu hàng đợi kẹt thì tự chuyển sang **Codemagic** (secret `CODEMAGIC_APP_ID` = mã sau `/app/`, đã đúng).
- **`v2.0.0` đã phát hành** (04/12, 16:25 giờ VN), có đủ APK và IPA. Run báo "failure" chỉ vì job Mac bị hủy do hàng đợi; Codemagic đã build thay.
- Cloud không đẩy được tag. **Anh NiK tạo tag trên GitHub web.**

## 5. Đội và cách giao việc
| Ai | Làm gì |
|---|---|
| Claude | Điều phối, review và gộp PR, viết prompt, sửa nhỏ |
| Codex (cloud) | Tính năng lớn, làm theo prompt trong `docs/codex-*.md` |
| Antigravity (máy Anh NiK, có Unity) | Kiểm tra trong Unity, đo FPS |
| Gemini | Shader, âm thanh (CC0) |
| QQBlack113 | Bạn Anh NiK, từng làm giao thông công cộng |

## 6. Tình trạng hiện tại
- `main` @ `d39ff82`. **Không có PR nào đang mở.**
- PR đã gộp hôm nay:
  - #197–#204: V2 bước 13–14;
  - #205: tô khu (lý do chờ mọc, cỡ cọ, xác nhận);
  - #206: 9 mục còn thiếu (Sandbox, phá có hoàn tác, đèn, mở khóa theo dân số cao nhất, nợ/phá sản, ray đôi, thống kê, lớp phủ, dọn code);
  - #207: góp ý thử máy (bảng thao tác gọn, chạm 2 lần vẽ đường, nối 2↔4 làn, bờ biển mượt, zoom xa, thanh Độ cong);
  - #208: V2 lên `main`;
  - #209: tag `vX.Y.Z`.
- Nhánh của Claude cloud: `claude/trusting-einstein-1p5whu`. Đã gộp vào main, chỉ còn docs.

## 7. Việc còn mở và lưu ý
1. **Chưa thử V2 trên máy thật** sau #207: FPS (mục tiêu ≥ 30 ở mức Thấp/Trung bình trên iPhone 11), GC, thao tác chạm, cuộn bảng, tai thỏ.
2. **Độ phủ test giảm** từ 968 xuống 290 sau khi xóa test V1. Nên bổ sung test V2 dần.
3. **Google Play** (nếu Anh NiK muốn phát hành):
   - cần target **API 36**, gói **AAB**, hỗ trợ **trang 16 KB**;
   - dự án đang ở API 34, Unity 2022.3.47, nhiều khả năng phải nâng Unity;
   - phí và luật thử nghiệm kín 12 người / 14 ngày **chưa xác minh** trên trang chính thức.
4. **Các prompt cũ viết cho V1**, nay **phải viết lại theo V2** nếu muốn làm: `codex-emergency-dispatch.md`, `codex-freight-missions.md`, `codex-import-share.md`, `codex-rail-upgrade.md`, `codex-roadmap-steps-3-6.md`, `codex-ui-overhaul.md`. Một phần đã được V2 làm, ví dụ xe khẩn cấp, cao tốc, nhánh, xe nâng. Hãy đối chiếu code trước.
5. **Lỗi LFS:** 7 ảnh trong `docs/road-join-validation/` và `docs/v2-review/` được lưu thẳng thay vì dạng con trỏ LFS, nên `git status` báo "modified". **Không commit** các file này. Dùng `git update-index --assume-unchanged` nếu cần sạch thư mục làm việc.
6. **Plugin `openai/codex-plugin-cc`:** Anh NiK muốn cài nhưng phiên cloud không chạy được `/plugin`. Trên Claude Code Desktop thì làm như sau (chưa xác minh tên lệnh):
   - cài Codex CLI và chạy `codex login`;
   - chạy `/plugin marketplace add openai/codex-plugin-cc` rồi `/plugin install codex@openai-codex`.

## 8. Tài liệu nên đọc
- `docs/v2-gridless-plan.md`: kiến trúc V2 và 14 bước.
- `docs/codex-v2-*.md`: các prompt V2 đã giao, để biết lịch sử quyết định.
- `docs/roadmap-next.md` và `docs/handoff-chatgpt.md`: bàn giao cũ của thời V1, nhiều chỗ đã lỗi thời.
