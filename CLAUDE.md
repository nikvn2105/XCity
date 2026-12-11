# XCity — hướng dẫn cho phiên Claude Code

Game xây dựng thành phố 3D Việt Nam tỷ lệ 1:1, viết hoàn toàn bằng code trên **Unity 6000.3.29f1** (**Built-in Render Pipeline**, không bật custom Gradle template), chạy iOS (15+, ProMotion 120Hz) và Android (min SDK 25, target SDK 36). Không có scene/prefab vẽ tay: mọi mesh, UI, âm thanh đều nạp/dựng từ code.

## Cách làm việc với chủ dự án

- Trả lời **tiếng Việt, ngắn**, gọi chủ dự án là **"anh"**. Cuối mỗi câu trả lời ghi rõ **điều gì chưa kiểm tra**.
- Khi anh nói **"tư vấn"** hoặc **"bàn bạc"**, chỉ phân tích và đề xuất — không sửa file, không chạy lệnh thay đổi repo cho tới khi anh chốt.
- Thấy anh sai thì nói thẳng, có bằng chứng.
- Chỉ dùng `AskUserQuestion` khi thật sự bị chặn.
- **Bí mật** (token, key, mật khẩu, keystore) không bao giờ dán vào chat — chỉ đưa vào GitHub Secrets.
- **Không merge PR** khi anh chưa bảo. Không bình luận lên GitHub khi anh chưa đồng ý.
- Không ghi tên/định danh model trong commit, PR, comment code.
- Khi CI đang chạy, nhắc anh **đừng bấm "Update branch"**.

## Cấu trúc repo & quy tắc lõi

| Đường dẫn | Nội dung |
|---|---|
| `Assets/Scripts/Simulation/V2/` | Mô phỏng không lưới (gridless) — **C# thuần (không `using UnityEngine`)**, asmdef `XCity.Simulation`. `AssemblyInfo.cs` có `InternalsVisibleTo` cho `Assembly-CSharp` và `XCity.EditModeTests`. |
| `Assets/Scripts/Simulation/Rules/` | Luật chung: `BuildingModel`, `ServiceCoverage`, `CityPolicy`… |
| `Assets/Scripts/XCityBootstrap*.cs` | Các file partial của lớp chính (UI, công cụ đường, inspector, menu, capture…). |
| `Assets/Scripts/BuildingMeshFactory.*.cs` | Dựng mesh công trình bằng code. |
| `Assets/Tests/EditMode/` | Test NUnit chạy trong Unity (CI), truy cập kiểu `Assembly-CSharp` qua reflection. |
| `Tests/XCity.Simulation.Tests/` | Test xUnit .NET cho mô phỏng. |
| `Tests/XCity.CompileCheck/` | Biên dịch toàn bộ `Assets/Scripts/**` ngoài Unity. |
| `.github/workflows/` | CI, build, release, evidence. |
| `docs/` | Bàn giao, prompt cho Codex, ghi chú thiết kế. |

- **Hiệu năng & Save V2:** Hot path mô phỏng (`StepTick`, `Step(dt)`) phải **0-alloc** (không `new List`/LINQ trong vòng lặp) và **deterministic** (không dùng `UnityEngine.Random` hay `System.Random` trôi nổi). Mọi field mới trong `CitySnapshotV2` phải **tương thích ngược** với save V2 cũ (có giá trị mặc định an toàn khi thiếu trong JSON).
- **Bẫy Unity 6.3 (`CS0104`):** Unity 6.3 có `UnityEngine.EntityId` trùng tên với `XCity.V2.EntityId`. File nào có cả `using UnityEngine;` và `using XCity.V2;` bắt buộc dùng alias `using EntityId = XCity.V2.EntityId;` hoặc gọi tường minh `XCity.V2.EntityId`.

## Kiểm tra trước khi mở PR

Chạy đủ 4 lệnh sau lần chỉnh sửa cuối cùng (chỉ cần chạy lại `dotnet test` lần 2 nếu nghi ngờ flaky hoặc có sửa thêm):

```bash
python3 .github/scripts/verify-unity-meta.py
dotnet build Tests/XCity.CompileCheck --no-incremental
dotnet build Tests/XCity.CompileCheck --no-incremental -p:CapturePreview=true
dotnet test Tests/XCity.Simulation.Tests
```

- Mỗi file mới trong `Assets/` phải có `.meta` (GUID duy nhất), nếu không `verify-unity-meta.py` báo lỗi.
- `Tests/XCity.CompileCheck` dùng bộ reference assemblies cũ hơn Unity 6.3 nên có thể pass local nhưng lỗi trên CI Unity 6.3 (đặc biệt lỗi API mới hoặc trùng tên `EntityId`).
- Test NUnit trong `Assets/Tests/EditMode` **không** biên dịch được trong project xUnit — bình thường, CI job "Run NUnit EditMode tests in Unity 6.3" sẽ chạy.
- Đừng chạy hai lượt `dotnet test` song song (từng gây lỗi giả).
- Môi trường cloud: `.agents/environment.json` đã `dotnet restore` cả hai project test.

## Capture / evidence

- Code chụp ảnh/quay nằm trong `#if XCITY_CAPTURE_PREVIEW`. Workflow bật define bằng cách ghi `Assets/csc.rsp`.
- Chạy chế độ bằng `-xcityPreview "<thư mục>"` + cờ chế độ (vd `-xcityLightingEvidence`).
- Thành phố mẫu: sinh bởi `XCityPreviewCityV2.BuildDemoCity()` → `Assets/Resources/XCityDemoCityV2.json`; menu nạp trong `XCityBootstrap.MainMenu.cs` (`LoadSampleCity`). Sinh lại: đặt `XCITY_REGENERATE_DEMO_V2=1` rồi chạy test `DemoAssetHasStablePopulationAndMatchesGenerator`.

## Build & phát hành

- Workflow GameCI dùng `unityVersion: 6000.3.29f1` và `containerRegistryImageVersion: '4'`.
- Đẩy tag `v*.*.*` từ `main` → `demo-release.yml` build APK + IPA (chưa ký) và tạo pre-release. Codemagic là đường dự phòng cho IPA.
- Build iOS tay: `build-ios-ipa.yml` (máy Mac GitHub) hoặc `build-ios-codemagic.yml` (GitHub dựng Xcode project, Codemagic workflow `ios-unsigned-ipa` đóng gói; input `clean_library` để bỏ cache Library; secrets `CODEMAGIC_API_TOKEN`, `CODEMAGIC_APP_ID`).
- Android: `build-android-apk.yml`, `build-android-aab.yml`.
- `workflow_dispatch` chỉ chạy được khi file workflow đã có trên `main`.

## Git & GitHub

- GitHub GraphQL bị chặn: `gh pr/issue/repo view` không chạy. Dùng **`gh api` REST** (`repos/nikvn2105/XCity/...`).
- `*.png`/`*.jpg` đi qua Git LFS (`.gitattributes`): chỉ commit ảnh dưới dạng **con trỏ LFS** (cần `git lfs`); kiểm tra `git diff --cached --stat` thấy ~130 byte là đúng. Nếu sau khi clone `git status` báo ảnh "đã sửa" kèm `should have been pointers, but weren't` thì đó là ảnh bị commit dạng nhị phân — sửa bằng `git add --renormalize <file>` trong PR riêng, đừng commit lẫn vào PR khác (đã sửa 7 ảnh `docs/` ở #384). Không commit `.claude/worktrees/`.
- Một số file âm thanh là con trỏ Git LFS, không có nội dung khi clone — đừng "sửa" chúng.
- Mỗi PR một việc, nhỏ nhất có thể; không tự gộp nhiều thay đổi không liên quan.

## Lỗi/điểm cần biết (tính đến 2026-12-10)

- **Cache mặt cắt đường** (`RoadProfile.Get`): trên iOS từng trả về profile tùy chỉnh đầu tiên đã dựng (4↔6 làn). Đã sửa ở #359 bằng kiểm tra `_customSpec`. Còn code chẩn đoán tạm: `ProbeLaneCountV2` / `_laneProbeLastV2` (`XCityBootstrap.Gridless.cs`) và `RoadProfile.LastLaneTrace` — **xóa khi anh xác nhận trên máy thật**. Xem `docs/handoff-codex-lane-cache.md`.
- **Vòng xuyến bán kính nhỏ**: `JunctionSolver.TryRoundaboutShoulder` lấn vào trong ở R14 (4 làn lấn lề 1.06 m, 6 làn 2.34 m); R ≥ 17 ổn. Xem `docs/handoff-codex-roundabout-shoulder.md`.
- Workflow chết (chỉ trigger trên nhánh `v2/gridless`): `device-feedback-evidence.yml`, `road-ribbon-evidence.yml`.
- Âm thanh nạp theo mảng tên trong `XCityAudioSystem.cs`; font và USS nạp qua theme `UI/XCityTheme` — grep tên file trước khi coi là "không dùng".
