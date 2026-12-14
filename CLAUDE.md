# XCity — hướng dẫn cho phiên Claude Code

Game xây dựng thành phố 3D tỷ lệ 1:1, viết hoàn toàn bằng code trên **Unity 6000.3.29f1**, chạy iOS (ProMotion 120Hz) và Android. Không có scene/prefab vẽ tay: mọi mesh, UI, âm thanh đều nạp/dựng từ code.

## Cách làm việc với chủ dự án

- Trả lời **tiếng Việt, ngắn**, gọi chủ dự án là **"anh"**. Cuối mỗi câu trả lời ghi rõ **điều gì chưa kiểm tra**.
- Thấy anh sai thì nói thẳng, có bằng chứng.
- Chỉ dùng AskUserQuestion khi thật sự bị chặn.
- **Bí mật** (token, key, mật khẩu, keystore) không bao giờ dán vào chat — chỉ đưa vào GitHub Secrets.
- **Không merge PR** khi anh chưa bảo. Không bình luận lên GitHub khi anh chưa đồng ý.
- Không ghi tên/định danh model trong commit, PR, comment code.
- Khi CI đang chạy, nhắc anh **đừng bấm "Update branch"**.

## Cấu trúc repo

| Đường dẫn | Nội dung |
|---|---|
| `Assets/Scripts/Simulation/V2/` | Mô phỏng không lưới (gridless) — C# thuần, asmdef `XCity.Simulation`. `AssemblyInfo.cs` có `InternalsVisibleTo` cho `Assembly-CSharp` và `XCity.EditModeTests`. |
| `Assets/Scripts/Simulation/Rules/` | Luật chung: `BuildingModel`, `ServiceCoverage`, `CityPolicy`… |
| `Assets/Scripts/XCityBootstrap*.cs` | ~52 file partial của lớp chính (UI, công cụ đường, inspector, menu, capture…). |
| `Assets/Scripts/BuildingMeshFactory.*.cs` | Dựng mesh công trình bằng code. |
| `Assets/Tests/EditMode/` | Test NUnit chạy trong Unity (CI), truy cập kiểu Assembly-CSharp qua reflection. |
| `Tests/XCity.Simulation.Tests/` | Test xUnit .NET cho mô phỏng (~1268 test). |
| `Tests/XCity.CompileCheck/` | Biên dịch toàn bộ `Assets/Scripts/**` ngoài Unity. |
| `.github/workflows/` | CI, build, release, evidence. |
| `docs/` | Bàn giao, prompt cho Codex, ghi chú thiết kế. |

## Kiểm tra trước khi mở PR (chạy **2 lần**)

```bash
python3 .github/scripts/verify-unity-meta.py
dotnet build Tests/XCity.CompileCheck --no-incremental
dotnet build Tests/XCity.CompileCheck --no-incremental -p:CapturePreview=true
dotnet test Tests/XCity.Simulation.Tests
```

- Mỗi file mới trong `Assets/` phải có `.meta` (GUID duy nhất), nếu không `verify-unity-meta.py` báo lỗi.
- Test NUnit trong `Assets/Tests/EditMode` **không** biên dịch được trong project xUnit — bình thường, CI job "Run NUnit EditMode tests in Unity" sẽ chạy.
- Đừng chạy hai lượt `dotnet test` song song (từng gây 1 lỗi giả).
- Môi trường cloud: `.agents/environment.json` đã `dotnet restore` cả hai project test.

## Capture / evidence

- Code chụp ảnh/quay nằm trong `#if XCITY_CAPTURE_PREVIEW`. Workflow bật define bằng cách ghi `Assets/csc.rsp`.
- Chạy chế độ bằng `-xcityPreview "<thư mục>"` + cờ chế độ (vd `-xcityLightingEvidence`).
- Thành phố mẫu: sinh bởi `XCityPreviewCityV2.BuildDemoCity()` → `Assets/Resources/XCityDemoCityV2.json`; menu nạp trong `XCityBootstrap.MainMenu.cs` (`LoadSampleCity`). Sinh lại: đặt `XCITY_REGENERATE_DEMO_V2=1` rồi chạy test `DemoAssetHasStablePopulationAndMatchesGenerator`.

## Build & phát hành

- Đẩy tag `v*.*.*` từ `main` → `demo-release.yml` build APK + IPA (chưa ký) và tạo pre-release. Codemagic là đường dự phòng cho IPA.
- Build iOS tay: `build-ios-ipa.yml` (máy Mac GitHub) hoặc `build-ios-codemagic.yml` (GitHub dựng Xcode project, Codemagic workflow `ios-unsigned-ipa` đóng gói; input `clean_library` để bỏ cache Library; secrets `CODEMAGIC_API_TOKEN`, `CODEMAGIC_APP_ID`).
- Android: `build-android-apk.yml`, `build-android-aab.yml`.
- `workflow_dispatch` chỉ chạy được khi file workflow đã có trên `main`.

## Git & GitHub

- GitHub GraphQL bị chặn: `gh pr/issue/repo view` không chạy. Dùng **`gh api` REST** (`repos/nikvn2105/XCity/...`).
- **Không bao giờ commit** ảnh LFS: `docs/road-join-validation/*`, `docs/v2-review/*`, `Assets/Resources/BuildCardArt/build-card-art-{0,1,2}.png`. Không commit `.claude/worktrees/`.
- Một số file âm thanh là con trỏ Git LFS, không có nội dung khi clone — đừng "sửa" chúng.
- Mỗi PR một việc, nhỏ nhất có thể; không tự gộp nhiều thay đổi không liên quan.

## Giao việc cho Codex

**Phân vai:** Claude chỉ **tư vấn** và **ra lệnh cho Codex**; **Codex thực hiện** (sửa code, chạy test, mở PR). Claude không tự ý làm gì — kể cả giao việc cho Codex — khi chưa được anh cho phép.

Anh có 4 tài khoản Codex, mỗi tài khoản một thư mục: `~/.codex-1` … `~/.codex-4` (CLI: `npm i -g @openai/codex`).

- Khi anh bảo **"giao cho Codex"**: tạo worktree riêng từ `origin/main`, rồi chạy trong đó (ghi log ra file):
  `CODEX_HOME=~/.codex-N codex exec --dangerously-bypass-approvals-and-sandbox "<việc>" < /dev/null`
  (bản Codex hiện tại đã bỏ `--full-auto`; anh chọn tắt sandbox vì sandbox `workspace-write` luôn khóa `.git` → Codex không commit được. Máy cloud là tạm, tự cô lập).
- Chạy Codex bằng Bash `run_in_background` (Claude theo dõi được), **không** dùng `nohup … &`: máy cloud tạm ngừng ~4 phút sau khi Claude trả lời xong nếu không còn tác vụ được theo dõi, giết luôn Codex.
- Codex dừng giữa chừng (máy khởi động lại, mất mạng): chạy tiếp bằng `CODEX_HOME=~/.codex-N codex exec resume --last --dangerously-bypass-approvals-and-sandbox "<nhắc tiếp>"` trong cùng worktree.
- Anh không chỉ định N → chọn tài khoản có **% hạn mức tuần thấp nhất**: đọc dòng `rate_limits` cuối cùng trong file `~/.codex-N/sessions/**/rollout-*.jsonl` mới nhất (hoặc tool `codex_usage` của plugin `codex-usage`). Tài khoản chưa có số liệu thì chạy thử một lệnh nhỏ để lấy số.
- **Chỉ tự chọn tài khoản khi chắc nó còn đủ hạn mức (cả 5 giờ lẫn tuần) để làm xong việc.** Không chắc thì báo anh số % các tài khoản, ước lượng việc tốn bao nhiêu, và hỏi anh chọn.
- Được chạy song song nhiều tài khoản.
- **Chọn model theo độ khó** (áp dụng cho Codex, agy, subagent Claude): mỗi lần đề xuất giao việc, ghi kèm model + mức effort đề xuất và lý do ngắn, tối ưu chi phí/hiệu năng — việc dễ (tra cứu, đọc log, sửa vặt) dùng model nhẹ/effort thấp; việc khó (hình học đường, lỗi nhiều tầng, kiến trúc) dùng model mạnh/effort cao. Anh duyệt rồi mới chạy. Cờ: `codex exec -m <model> -c model_reasoning_effort=<mức>`, `agy --model <model>` (`agy models` để liệt kê).
- Đầu phiên kiểm tra bằng `CODEX_HOME=~/.codex-N codex login status`. Container cloud là tạm: nếu thiếu `codex` hoặc báo `Not logged in` thì cài lại, rồi chạy nền `CODEX_HOME=~/.codex-N codex login --device-auth > ~/login-N.log 2>&1` và đưa anh bảng link + mã. Không tự mở link, không nhập gì thay anh. Anh đăng nhập xong thì kiểm tra lại; tài khoản nào lỗi/hết hạn mã thì chạy lại riêng nó.
- Sau đăng nhập, so băm email trong `id_token` (`auth.json`) giữa 4 tài khoản để chắc không trùng người; không in email ra chat.
- Lỗi mạng tới openai.com / auth.openai.com → dừng, báo anh cần mở quyền mạng cho môi trường cloud.

## Giao việc cho agy

Ngoài 4 tài khoản Codex, anh có thêm **1 tài khoản Antigravity CLI (agy)** để giao việc (CLI ở `~/.local/bin/agy`). Cùng phân vai và cùng quy tắc xin phép như Codex.

- Gọi agy nguyên bản ở chế độ headless: `agy -p "<việc>"` (chạy nền, ghi log ra file). Không lấy token đăng nhập của agy dùng cho công cụ khác.
- Container cloud là tạm: nếu thiếu `agy` hoặc chưa đăng nhập thì cài lại theo hướng dẫn chính thức, chạy đăng nhập và đưa anh link. Không tự mở link, không nhập gì thay anh; anh gửi mã thì mới dán.

## Lỗi/điểm cần biết (tính đến 2026-12-10)

- **Cache mặt cắt đường** (`RoadProfile.Get`): trên iOS từng trả về profile tùy chỉnh đầu tiên đã dựng (4↔6 làn). Đã sửa ở #359 bằng kiểm tra `_customSpec`. Còn code chẩn đoán tạm: `ProbeLaneCountV2` / `_laneProbeLastV2` (`XCityBootstrap.Gridless.cs`) và `RoadProfile.LastLaneTrace` — **xóa khi anh xác nhận trên máy thật**. Xem `docs/handoff-codex-lane-cache.md`.
- **Vòng xuyến bán kính nhỏ**: `JunctionSolver.TryRoundaboutShoulder` lấn vào trong ở R14 (4 làn lấn lề 1.06 m, 6 làn 2.34 m); R ≥ 17 ổn. Xem `docs/handoff-codex-roundabout-shoulder.md`.
- Workflow chết (chỉ trigger trên nhánh `v2/gridless`): `device-feedback-evidence.yml`, `road-ribbon-evidence.yml`.
- Âm thanh nạp theo mảng tên trong `XCityAudioSystem.cs`; font và USS nạp qua theme `UI/XCityTheme` — grep tên file trước khi coi là "không dùng".
