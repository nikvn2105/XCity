# Codex: ghép main vào PR #64 (gắn âm thanh)

Nhánh `codex/audio` (PR #64) đang xung đột với `main`. Lý do: `main` vừa nhận PR #61 (đường sắt), #62 (thời tiết) và #63 (gói âm thanh).

## Việc cần làm
1. `git fetch origin main`, sau đó `git merge origin/main` vào `codex/audio`. Không rebase, không force-push.
2. Gỡ xung đột ở 4 file sau:
   - `Assets/Scripts/XCityAudioSystem.cs`: PR #62 đã thêm khoảng 45 dòng cho **tiếng mưa theo thời tiết**. Giữ hành vi đó: mưa to thì tiếng to, tắt khi trời tạnh. Gộp vào kiến trúc mới của #64, dùng clip `ambience` mưa trong gói âm thanh nếu có. Không để hai nguồn mưa phát cùng lúc.
   - `Assets/Scripts/XCityBootstrap.Settings.cs`: giữ cả tùy chọn thời tiết của #62 lẫn các thanh âm lượng của #64.
   - `Assets/Scripts/XCityBootstrap.cs`: giữ phần khởi tạo của đường sắt (#61), thời tiết (#62) và âm thanh (#64).
   - `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`: giữ mọi dòng `Compile Include` của cả hai bên.
3. Cân nhắc cho tàu hỏa có tiếng chạy, nếu gói âm thanh có clip hợp. Không có thì bỏ qua và ghi vào mô tả PR.

## Ràng buộc
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
- Golden `UtilityPerfTests` không đổi.
- Không cấp phát bộ nhớ trong mỗi khung hình.

## Không làm
- Không thêm file âm thanh mới.
- Không sửa luật mô phỏng.
