# Kế hoạch PR 1: phần nền UI Toolkit

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Mục tiêu:** dựng phần nền UI Toolkit: panel tự co theo màn hình, font, icon, theme, bộ thành phần, kính mờ. Kèm một trang mẫu để Anh NiK thử trên iPhone. Chưa thay màn hình nào của game.

**Kiến trúc:**
- `XCityUiRoot` (MonoBehaviour) tạo `UIDocument` với `PanelSettings` ở chế độ `ConstantPixelSize`.
- Hệ số `scale` do hàm thuần `UiScale` tính, để 1 đơn vị ≈ 1pt trên iPhone 12.
- Giao diện dựng bằng C# qua `XUi`; kiểu dáng nằm trong USS, token đặt ở `:root`.
- Kính là phần tử `Glass`, có bóng đổ và nền vẽ bằng mesh (`generateVisualContent`).
- Khi bật làm mờ, nền kính lấy từ RenderTexture do `UiBlur` làm mờ sau khi camera vẽ xong.

**Công nghệ:**
- Unity 2022.3.47f1 UI Toolkit runtime (chỉ dùng API có trong 2021.3).
- CommandBuffer của Built-in RP.
- fontTools (Python) để cắt font icon.

**Thiết kế gốc:** `docs/design-v2-ui-toolkit.md` (mục 3, 5, 7, 8).

## Ràng buộc chung
- **API:** chỉ dùng API UI Toolkit có trong 2021.3.33, vì CompileCheck biên dịch theo bản này. Không dùng `Painter2D`, `style.backgroundPosition*`, `style.backgroundSize`.
- **Chữ hiển thị:** mọi chữ nằm trong `UiText`. Không hiện tên enum, chữ tiếng Anh hay ID nội bộ.
- **Bộ nhớ:** `Update`, vẽ kính và làm mờ không cấp phát bộ nhớ mỗi khung hình.
- **Màn hình:**
  - chỉ màn ngang;
  - nội dung nằm trong vùng an toàn;
  - nền tối của hộp thoại phủ cả màn.
- **File .meta:** file và thư mục mới trong `Assets/` phải có `.meta`, GUID không trùng (`verify-unity-meta.py`).
- **Theme:** `.tss` nhập `unity-theme://default`, để control dựng sẵn (ScrollView, Slider) giữ hình dạng.
- **Token** (đúng mục 5 thiết kế):
  - kính `rgba(12,18,26,.64)`, bảng lớn `.70`;
  - viền `rgba(255,255,255,.10)`, cộng sáng đỉnh `.08`;
  - bóng 28% đen, lệch 8, nhòe 24;
  - chữ `#F3F6F8` / `#C9D3DA`;
  - nhấn `#3CCFC0`, nhấn nhạt 20%, chữ trên nền nhấn `#0B1218`;
  - nguy hiểm: chữ `#FF9A80` trên `rgba(255,122,89,.12)`;
  - tốt `#6BE3A4`; chip tốt: nền `rgba(107,227,164,.14)`, chữ `#8FF0BF`;
  - cảnh báo: chữ `#FFD97A` trên `rgba(255,209,92,.14)`;
  - khu: ở `#4ED37A`, thương mại `#4AA6F5`, công nghiệp `#F0AE3A`, văn phòng `#A98BF5`.
- **Chữ:** Be Vietnam Pro 400/500/600/700.
  - 11/500: nhãn;
  - 12: chữ phụ;
  - 13: chữ thân;
  - 14/600: số;
  - 15/700: tiêu đề bảng;
  - 18 và 22, cùng 700: tiêu đề hộp thoại và tiêu đề màn hình.
- **Hình dạng:**
  - bo góc: 14 đảo, 16 bảng, 11 nút, 8 chip, tròn;
  - khoảng cách: 4 / 8 / 12 / 16;
  - chuyển động: 150 ms khi bấm, 200 ms khi mở bảng.
- **Icon:** Material Symbols Rounded nét viền (FILL 0, wght 400, GRAD 0, opsz 24), cắt thành `XCitySymbols.ttf`.
- **Làm mờ:** chỉ bật ở đồ họa Cao và Rất cao (`_graphicsLevel >= 2`). Nếu iPhone 12 xuống dưới 30 FPS thì bỏ làm mờ.
- **Phạm vi:** không đụng bảng thông tin công trình và bảng chọn công trình (chờ Codex đợt 0+1).
- **Gộp:** chỉ gộp vào `main` khi Anh NiK nói "gộp".

## Trọng tâm khi xem lại
1. **Đổi mức đồ họa khi đang chơi.** Game đổi độ phân giải (0.6 / 0.8 / 1) bằng `Screen.SetResolution`, nhưng giao diện phải giữ đúng kích thước thật.
   - Task 1: test `LowRenderScaleKeepsTheSameLayout`.
   - Task 3: theo dõi kích thước màn hình mỗi khung hình.
2. **Xoay máy trái ↔ phải.** Tai thỏ đổi bên, lề an toàn phải đổi theo ngay.
   - Task 1: test `MirroredCutoutSwapsInsets`.
   - Task 3: theo dõi `Screen.safeArea`.
3. **Chạm quanh đảo kính.** Chạm vào bóng đổ hay khoảng trống quanh đảo phải tới được bản đồ; chạm lên đảo thì không.
   - Task 6: kiểm tra `Covers` ở 3 điểm.
4. **Đổi Cao ↔ Trung bình nhiều lần khi kính đang hiện.** Không được hiện ô đen, không rò RenderTexture.
   - Task 6: bật/tắt làm mờ 3 lần, số RenderTexture không tăng.
5. **Chữ tiếng Việt.** Đủ dấu ở cả 4 độ đậm, có ký hiệu ₫, mọi ký tự trong `UiText` đều có glyph.
   - Task 2: script kiểm tra bảng ký tự của font.
   - Task 6: chụp dòng chữ mẫu ở 4 độ đậm.

## Cấu trúc file
| File | Việc |
|---|---|
| `Assets/Scripts/Ui/UiScale.cs` | Hàm thuần: số px mỗi đơn vị, lề an toàn |
| `Assets/Scripts/Ui/RoundedRectMesh.cs` | Hàm thuần: điểm viền chữ nhật bo góc, chỉ số tam giác |
| `Assets/Scripts/Ui/XCityUiRoot.cs` | UIDocument, PanelSettings, co giãn, vùng an toàn, `Covers`; hook build giữ shader |
| `Assets/Scripts/Ui/XUi.cs` | Hàm dựng thành phần, `Segmented`, `Progress` |
| `Assets/Scripts/Ui/Glass.cs` | `Glass`, `GlassShadow`, `GlassFill` |
| `Assets/Scripts/Ui/UiBlur.cs` | CommandBuffer chụp và làm mờ khung cảnh |
| `Assets/Scripts/Ui/UiGallery.cs` | Trang mẫu (tạm, xóa ở PR 2) |
| `Assets/Scripts/XCityBootstrap.UiGalleryPreview.cs` | Chụp ảnh CI (`#if XCITY_CAPTURE_PREVIEW`) |
| `Assets/Resources/UI/XCityTheme.tss`, `XCityTokens.uss`, `XCityComponents.uss` | Theme |
| `Assets/Resources/UI/Fonts/` | Be Vietnam Pro (4 độ đậm) + `OFL.txt`; `XCitySymbols.ttf` + giấy phép Apache 2.0 |
| `Assets/Resources/XCityUiBlur.shader` | Shader làm mờ, 2 pass |
| `.github/scripts/build-ui-fonts.py` | Cắt font icon từ `UiIcon.cs`, kiểm tra glyph cho `UiText` |
| `.github/workflows/ui-toolkit-evidence.yml` | Chụp trang mẫu trên CI |

**File sửa:**
- `XCityBootstrap.cs`: `SetupHUD`, `IsPointerOverUI`;
- `XCityBootstrap.Settings.cs`: nút thử, `SetBlur`;
- `XCityBootstrap.Preview.cs`: cờ chụp;
- `UiIcon.cs`: thêm tên symbol;
- `UiText.cs`;
- csproj của test.

---

### Task 1: `UiScale`

**Files:**
- Create: `Assets/Scripts/Ui.meta`, `Assets/Scripts/Ui/UiScale.cs` (+ `.meta`)
- Test: `Tests/XCity.Simulation.Tests/UiScaleTests.cs`
- Modify: `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj` (thêm `<Compile Include="../../Assets/Scripts/Ui/UiScale.cs" Link="Ui/UiScale.cs" />`)

**Interfaces:**
- Produces (namespace `XCity`, không dùng UnityEngine):
```csharp
internal static class UiScale
{
    internal const float PointsPerInch = 460f / 3f; // iPhone 12: 1 đơn vị = 1pt
    internal const float DesignWidth = 844f, DesignHeight = 390f, MinWidth = 800f, MinHeight = 360f;
    internal static float PixelsPerUnit(int width, int height, int nativeLongSide, float dpi, bool handheld);
    internal static (float Left, float Top, float Right, float Bottom) SafeInsets(
        float x, float y, float w, float h, int width, int height, float pixelsPerUnit); // x,y gốc dưới trái như Screen.safeArea
}
```

**Quy tắc** (test không tự quyết được):
- `width` hoặc `height` ≤ 0 → trả 1.
- `fallback = min(width / 844, height / 390)`.
- Khi máy cầm tay, `90 ≤ dpi ≤ 800` và `nativeLongSide > 0`:
  - `ppu = dpi / PointsPerInch × max(width, height) / nativeLongSide`;
  - sau đó `ppu = min(ppu, width / 800, height / 360)`.
- Còn lại → `fallback`.
- Lề an toàn: mỗi cạnh = khoảng trống ÷ `ppu`, không âm.

- [ ] **Step 1: Viết test**
```csharp
[Fact] public void IPhone12IsOnePointPerUnit() =>
    Assert.Equal(3f, UiScale.PixelsPerUnit(2532, 1170, 2532, 460f, true), 3);
[Fact] public void LowRenderScaleKeepsTheSameLayout() =>
    Assert.InRange(1519 / UiScale.PixelsPerUnit(1519, 702, 2532, 460f, true), 843f, 845f);
[Fact] public void IPadUnitIsAsLargeAsOnIPhone() =>   // cùng số inch mỗi đơn vị
    Assert.Equal(3f / 460f, UiScale.PixelsPerUnit(2360, 1640, 2360, 264f, true) / 264f, 5);
[Fact] public void SmallPhoneKeepsTheLayoutWidth() =>
    Assert.Equal(1334f / 800f, UiScale.PixelsPerUnit(1334, 750, 1334, 326f, true), 4);
[Fact] public void CaptureAndDesktopFitTheDesignSize()
{
    Assert.Equal(923f / 390f, UiScale.PixelsPerUnit(2000, 923, 2000, 96f, false), 4);
    Assert.Equal(1120f / 844f, UiScale.PixelsPerUnit(1120, 840, 1120, 0f, false), 4);
}
[Fact] public void UnknownDpiFallsBackToTheDesignSize()
{
    Assert.Equal(1080f / 390f, UiScale.PixelsPerUnit(2400, 1080, 2400, 0f, true), 4);
    Assert.Equal(1080f / 390f, UiScale.PixelsPerUnit(2400, 1080, 2400, 2000f, true), 4);
}
[Fact] public void EmptyScreenStillHasAScale() => Assert.Equal(1f, UiScale.PixelsPerUnit(0, 0, 0, 460f, true));
[Fact] public void NotchInsetsBecomePoints() =>
    Assert.Equal((47f, 0f, 47f, 21f), UiScale.SafeInsets(141, 63, 2250, 1107, 2532, 1170, 3f));
[Fact] public void MirroredCutoutSwapsInsets()
{
    Assert.Equal((50f, 0f, 0f, 0f), UiScale.SafeInsets(100, 0, 2300, 1080, 2400, 1080, 2f));
    Assert.Equal((0f, 0f, 50f, 0f), UiScale.SafeInsets(0, 0, 2300, 1080, 2400, 1080, 2f));
}
```
- [ ] **Step 2:** `dotnet test Tests/XCity.Simulation.Tests --filter UiScaleTests` → FAIL (thiếu `UiScale`)
- [ ] **Step 3:** Viết `UiScale` theo quy tắc trên.
- [ ] **Step 4:** chạy lại → PASS; `dotnet test Tests/XCity.Simulation.Tests` → toàn bộ đạt.
- [ ] **Step 5:** Commit `feat(ui): UiScale keeps one unit per iPhone point`

### Task 2: Font chữ và font icon

**Files:**
- Create: `.github/scripts/build-ui-fonts.py`
- Create: `Assets/Resources/UI.meta`, `Assets/Resources/UI/Fonts.meta`
- Create: `Assets/Resources/UI/Fonts/BeVietnamPro-{Regular,Medium,SemiBold,Bold}.ttf`, `OFL.txt`
- Create: `Assets/Resources/UI/Fonts/XCitySymbols.ttf`, `XCitySymbols-LICENSE.txt` (mỗi file kèm `.meta`)
- Modify: `Assets/Scripts/UiIcon.cs`

**Interfaces:**
- Produces:
  - `UiIcon` giữ nguyên mọi codepoint cũ, nên font cũ vẫn chạy trong lúc chuyển;
  - `XCitySymbols.ttf` có đúng các codepoint đó, trỏ tới glyph Material Symbols cùng tên;
  - mỗi hằng `UiIcon` thêm chú thích tên symbol: `public const string Home = ""; // home`.

**Nguồn:** tải vào thư mục tạm, không chạy file tải về.
- `https://raw.githubusercontent.com/google/fonts/main/ofl/bevietnampro/` + tên file `.ttf` và `OFL.txt`;
- `https://raw.githubusercontent.com/google/material-design-icons/master/variablefont/MaterialSymbolsRounded%5BFILL%2CGRAD%2Copsz%2Cwght%5D.ttf` và `.codepoints`, cùng `LICENSE` của repo đó.

**Tên symbol:** 45 icon trùng codepoint với Material Icons. 9 icon trùng tên nhưng khác codepoint: `schedule`, `home`, `delete`, `lock`, `check_circle`, `warning`, `lightbulb`, `business`, `directions_boat`.

- [ ] **Step 1:** Thêm chú thích tên symbol cho cả 54 hằng `UiIcon`.
- [ ] **Step 2:** Viết `build-ui-fonts.py <MaterialSymbolsRounded.ttf> <.codepoints>`. Script làm 4 việc:
  1. đọc `UiIcon.cs` bằng regex `const string (\w+) = "\\u([0-9a-f]{4})"; // ([a-z0-9_]+)`;
  2. dùng `fontTools.varLib.instancer` chốt FILL 0 / GRAD 0 / opsz 24 / wght 400;
  3. ghi lại cmap thành {codepoint của `UiIcon` → glyph của tên symbol}, cắt chỉ giữ các glyph đó, bỏ layout features và hinting, lưu `XCitySymbols.ttf`;
  4. tự kiểm tra:
     - mở lại font: mọi codepoint `UiIcon` có glyph không rỗng;
     - mọi ký tự ngoài ASCII trong chuỗi của `UiText.cs` có trong cả 4 file Be Vietnam Pro;
     - sai thì thoát mã 1 và liệt kê chỗ thiếu.
- [ ] **Step 3:** Chạy script. Kết quả mong đợi: `symbols: 54 glyphs` và `text: all … characters covered in 4 weights`.
- [ ] **Step 4:** Tạo `.meta`:
  - font: chép định dạng của `Assets/Resources/NotoSans-Regular.ttf.meta`, GUID mới;
  - file txt và thư mục: `fileFormatVersion: 2` + GUID.
  - Chạy `python3 .github/scripts/verify-unity-meta.py` → không lỗi.
- [ ] **Step 5:** Commit `feat(ui): Be Vietnam Pro and Material Symbols subset`

### Task 3: `XCityUiRoot`, panel, vùng an toàn, chạm

**Files:**
- Create: `Assets/Scripts/Ui/XCityUiRoot.cs` (+ `.meta`)
- Modify: `Assets/Scripts/XCityBootstrap.cs` (thêm trường `_ui`, sửa `SetupHUD`, `IsPointerOverUI`)

**Interfaces:**
- Consumes: `UiScale.PixelsPerUnit`, `UiScale.SafeInsets`.
- Produces:
```csharp
internal sealed class XCityUiRoot : MonoBehaviour
{
    internal const string PanelAsset = "XCityUiPanel";   // bản PanelSettings tạo lúc build, nằm trong Resources
    internal const string ThemeAsset = "UI/XCityTheme";
    internal static XCityUiRoot Create(Camera camera, Transform parent);
    internal VisualElement Root { get; }   // cả màn, PickingMode.Ignore: hộp thoại, nền tối
    internal VisualElement Safe { get; }   // trong vùng an toàn, PickingMode.Ignore: HUD, bảng
    internal float PixelsPerUnit { get; }
    internal bool Covers(Vector2 screenPosition);   // gốc dưới trái như Input và uGUI
    internal void SetBlur(bool enabled);            // Task 5
}
```

**Đã chốt:**
- **Shader:** `PanelSettings` tạo bằng `CreateInstance` sẽ dùng `Shader.Find`. Bản build không giữ shader nếu không asset nào trỏ tới, nên:
  - **hook build** `XCityUiBuildResources` (cùng file, `#if UNITY_EDITOR`), làm giống `XCityPostProcessBuildResources`:
    - trước khi build: `CreateInstance<PanelSettings>()` (trong editor, OnEnable tự điền shader), gán theme `Assets/Resources/UI/XCityTheme.tss`, tạo `Assets/Resources/XCityUiPanel.asset`;
    - nếu `m_RuntimeShader` rỗng thì ném `BuildFailedException`;
    - xóa asset sau khi build.
  - **lúc chạy:**
    - trong editor: `CreateInstance`;
    - trong bản build: `Resources.Load<PanelSettings>(PanelAsset)`. Nếu null thì ghi lỗi và dùng `CreateInstance`, để game không sập.
- **PanelSettings:**
  - `themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemeAsset)`;
  - `scaleMode = ConstantPixelSize`;
  - `scale = PixelsPerUnit`;
  - `sortingOrder = -1`: canvas uGUI cũ ở 0 nằm trên trong lúc chuyển;
  - `clearColor = false`.
- **GameObject:** tạo ở trạng thái tắt, làm con của host bootstrap. Gán `UIDocument.panelSettings` rồi mới bật.
- **`Update`** (không cấp phát): khi `Screen.width/height`, `Screen.safeArea` hoặc `Screen.dpi` đổi, tính lại `scale` và lề của `Safe`.
  - Cạnh dài gốc: `max(Display.main.systemWidth, Display.main.systemHeight)`.
  - Máy cầm tay: `Application.isMobilePlatform`.
- **`Covers`:** `RuntimePanelUtils.ScreenToPanel(panel, (x, Screen.height − y))` rồi `panel.Pick(p) != null`.
- **Bootstrap:**
  - `SetupHUD` gọi `XCityUiRoot.Create(_cam, transform)` sau khi có EventSystem;
  - `IsPointerOverUI` trả `_hudHits.Count > 0 || _ui.Covers(position)`.

- [ ] **Step 1:** Viết `XCityUiRoot` và hook build theo các điểm trên.
- [ ] **Step 2:** Nối vào bootstrap.
- [ ] **Step 3:** `dotnet build Tests/XCity.CompileCheck` và `dotnet build Tests/XCity.CompileCheck -p:CapturePreview=true` → 0 lỗi. `dotnet test Tests/XCity.Simulation.Tests` → đạt.
- [ ] **Step 4:** Commit `feat(ui): UI Toolkit root with safe area and shared touch check`

### Task 4: Theme và bộ thành phần

**Files:**
- Create: `Assets/Resources/UI/XCityTheme.tss`, `XCityTokens.uss`, `XCityComponents.uss` (+ `.meta`)
- Create: `Assets/Scripts/Ui/XUi.cs`, `Glass.cs`, `RoundedRectMesh.cs` (+ `.meta`)
- Test: `Tests/XCity.Simulation.Tests/RoundedRectMeshTests.cs`
- Modify: csproj (thêm `RoundedRectMesh.cs`)

**Interfaces:**
- Consumes: `UiIcon` (glyph); `XCityUiRoot.Root` (chỗ gắn hộp thoại).
- Produces:
```csharp
internal enum ButtonKind { Primary, Secondary, Danger }
internal enum ChipKind { Neutral, Good, Warning, Danger }
internal static class XUi
{
    internal const string Body = "x-body", Caption = "x-label", Secondary = "x-secondary", Number = "x-number",
        Title = "x-title", DialogTitle = "x-dialog-title", ScreenTitle = "x-screen-title";
    internal static Label Text(string text, string style);
    internal static Label Icon(string glyph);
    internal static Button Button(string text, Action onClick, ButtonKind kind);
    internal static Button IconButton(string glyph, Action onClick);
    internal static Label Chip(string text, ChipKind kind);
    internal static Glass Island();
    internal static Glass Panel();
    internal static VisualElement Dialog(string title, string message, string confirm, Action onConfirm,
        string cancel, Action onCancel);   // trả nền tối cả màn; người gọi gắn vào Root và tự gỡ khi đóng
}
internal sealed class Segmented : VisualElement { internal Segmented(string[] glyphs, Action<int> onSelect); internal int Selected { get; set; } }
internal sealed class Progress : VisualElement { internal float Value { get; set; } }   // kẹp 0..1
internal sealed class Glass : VisualElement { public override VisualElement contentContainer { get; } }
internal static class RoundedRectMesh   // không dùng UnityEngine
{
    internal static int PerimeterCount(int segments);   // 4 × (segments + 1)
    internal static void Perimeter(float x, float y, float w, float h, float radius, int segments, float[] xs, float[] ys);
    internal static void Fan(int count, ushort[] indices);    // đỉnh 0 ở tâm, viền 1..count
    internal static void Ring(int count, ushort[] indices);   // viền trong 0..count-1, viền ngoài count..2count-1
}
```

**Đã chốt:**
- **Class của Unity:** hàm dựng gọi `ClearClassList()` rồi chỉ thêm class `x-…`, để style `.unity-button` của theme mặc định không lẫn vào.
- **`Glass`** có 3 con theo thứ tự:
  1. `GlassShadow`: absolute, phủ kín, không nhận chạm;
  2. `GlassFill`: absolute, phủ kín, không nhận chạm; viền 1px `var(--line)`, cạnh trên `var(--line-top)`, bo góc;
  3. nội dung.

  Bản thân `Glass` nhận chạm, nên chạm lên đảo không lọt xuống bản đồ.
- **Bóng đổ:**
  - viền trong trùng viền kính, 28% đen;
  - viền ngoài nở 24 và dịch xuống 8, trong suốt;
  - mỗi góc 6 đoạn;
  - không vẽ gì dưới kính.
- **Theo chiều kim đồng hồ** (y hướng xuống), các góc theo thứ tự trên trái, trên phải, dưới phải, dưới trái. Cung trên trái đi từ `(x, y+r)` tới `(x+r, y)`; `r` kẹp ở `min(w, h) / 2`.
- **Class USS:**
  - `.x-glass`, `--island` (bo 14, đệm 4/8), `--panel` (bo 16, đệm 14);
  - `.x-glass__fill` (nền `var(--glass)`, bảng dùng `var(--glass-strong)`), `--blur` (nền trong suốt);
  - `.x-button`, `--primary`, `--secondary`, `--danger`;
    - `:active` thu còn 0.97 trong 150 ms;
    - `:disabled` mờ 0.4;
  - `.x-icon-button` 40×38, `--on`;
  - `.x-icon`: font symbol, cỡ 20;
  - `.x-segmented`, `__item` 36×30, `--selected`;
  - `.x-chip`, `--good`, `--warning`, `--danger`;
  - `.x-progress`, `__fill`;
  - `.x-scrim`: `rgba(0,0,0,.45)`, hiện dần 200 ms;
  - `.x-dialog`: rộng 340.
- **Font theo class:** `:root` đặt font Regular, màu `var(--text)`, cỡ 13.
  - `.x-label`: Medium 11;
  - `.x-number`: SemiBold 14;
  - `.x-title`: Bold 15;
  - `.x-dialog-title`: Bold 18;
  - `.x-screen-title`: Bold 22.
- **Đường dẫn font:** dùng `-unity-font-definition: url("Fonts/…ttf")`.

- [ ] **Step 1: Viết test**
```csharp
[Fact] public void PerimeterStaysInsideTheRect()
{
    int n = RoundedRectMesh.PerimeterCount(6); var xs = new float[n]; var ys = new float[n];
    RoundedRectMesh.Perimeter(10, 20, 100, 40, 14, 6, xs, ys);
    Assert.Equal(28, n);
    Assert.All(xs, x => Assert.InRange(x, 10f, 110f)); Assert.All(ys, y => Assert.InRange(y, 20f, 60f));
    Assert.Equal((10f, 34f), (xs[0], ys[0])); Assert.Equal(24f, xs[6], 3); Assert.Equal(20f, ys[6], 3);
}
[Fact] public void RadiusIsClampedToHalfTheShortSide()
{
    var xs = new float[28]; var ys = new float[28];
    RoundedRectMesh.Perimeter(0, 0, 100, 20, 30, 6, xs, ys);
    Assert.Equal((0f, 10f), (xs[0], ys[0])); Assert.Equal(10f, xs[6], 3);
}
[Fact] public void FanAndRingIndicesStayInRange()
{
    var fan = new ushort[28 * 3]; RoundedRectMesh.Fan(28, fan);
    Assert.All(fan, i => Assert.InRange(i, 0, 28)); Assert.Equal(new ushort[] { 0, 28, 1 }, fan[^3..]);
    var ring = new ushort[28 * 6]; RoundedRectMesh.Ring(28, ring);
    Assert.All(ring, i => Assert.InRange(i, 0, 55));
}
```
- [ ] **Step 2:** chạy `--filter RoundedRectMeshTests` → FAIL.
- [ ] **Step 3:** Viết `RoundedRectMesh`.
- [ ] **Step 4:** chạy lại → PASS.
- [ ] **Step 5:** Viết theme (3 file USS/TSS), `Glass.cs` (chưa có làm mờ), `XUi.cs`.
- [ ] **Step 6:** chạy CompileCheck (2 chế độ), test, kiểm tra meta → đạt.
- [ ] **Step 7:** Commit `feat(ui): theme tokens, glass and core components`

### Task 5: Làm mờ nền kính

**Files:**
- Create: `Assets/Scripts/Ui/UiBlur.cs`, `Assets/Resources/XCityUiBlur.shader` (+ `.meta`)
- Modify: `Glass.cs`, `XCityUiRoot.cs` (`SetBlur`), `XCityBootstrap.Settings.cs`, `XCityBootstrap.cs`

**Interfaces:**
- Produces:
```csharp
[RequireComponent(typeof(Camera))]
internal sealed class UiBlur : MonoBehaviour      // gắn vào camera chính
{
    internal RenderTexture Texture { get; }       // 1/4 độ phân giải, đã làm mờ
    internal event Action Changed;                // Texture được thay (khung đầu, đổi độ phân giải)
}
internal sealed class GlassBackdrop : VisualElement   // con của Glass, nằm giữa bóng và lớp màu kính
{
    internal static Texture Source { get; set; }  // null = không làm mờ
    internal static bool AnyAttached { get; }
}
// XCityUiRoot: internal void SetBlur(bool allowed);
```

**Đã chốt** (lúc làm, đổi so với bản đầu: dùng `OnRenderImage` thay CommandBuffer, vì ảnh nguồn của `OnRenderImage` luôn đúng chiều trên mọi nền tảng; lớp màu kính giữ nguyên, ảnh mờ nằm dưới nó):
- **`UiBlur`:** `OnRenderImage` chép ảnh ra màn hình, rồi: nguồn → 1/2 → 1/4 → 1/8 bằng pass 0 (hạ mẫu dual filter, 5 mẫu), về 1/4 bằng pass 1 (nâng mẫu, 8 mẫu). RenderTexture giữ cố định (ARGB32, không depth), chỉ tạo lại khi đổi kích thước.
- **Shader:** `Hidden/XCity/UiBlur`, tải bằng `Resources.Load<Shader>("XCityUiBlur")`.
- **`GlassBackdrop`:** vẽ mesh chữ nhật bo góc có texture, thụt vào bằng độ dày viền, UV = `(worldX / panelWidth, 1 − worldY / panelHeight)`. Vẽ lại khi có `GeometryChangedEvent` hoặc `Source` đổi.
- **Bật/tắt:** `XCityUiRoot.Update` chỉ gắn `UiBlur` khi `SetBlur(true)` **và** đang có kính trên màn hình; gỡ ra và đặt `Source = null` khi không còn. Như vậy PR 1 không tốn GPU khi trang mẫu đóng.
  - `SetupHUD` gọi `SetBlur(_graphicsLevel >= 2)`;
  - `ApplyDisplaySettings` gọi lại khi `_ui != null`.

- [ ] **Step 1:** Viết shader và `UiBlur`.
- [ ] **Step 2:** Viết `GlassBackdrop`, nối vào `Glass`, `XCityUiRoot`, Settings.
- [ ] **Step 3:** chạy CompileCheck (2 chế độ), test, kiểm tra meta → đạt.
- [ ] **Step 4:** Commit `feat(ui): blurred glass backdrop at High graphics`

### Task 6: Trang mẫu, nút thử trên máy, chụp CI

**Files:**
- Create: `Assets/Scripts/Ui/UiGallery.cs`, `Assets/Scripts/XCityBootstrap.UiGalleryPreview.cs` (+ `.meta`), `.github/workflows/ui-toolkit-evidence.yml`
- Modify: `XCityBootstrap.Settings.cs`, `XCityBootstrap.Preview.cs`, `Assets/Scripts/Simulation/UiText.cs`

**Interfaces:**
- Consumes: mọi thứ ở Task 3–5.
- Produces:
  - `internal static VisualElement UiGallery.Build(XCityUiRoot ui, Action onClose)`;
  - cờ dòng lệnh `-xcityUiGallery`;
  - dòng log `XCITY_UI_GALLERY pass scale=… order=… blur=…`.

**Nội dung trang mẫu:** mọi chữ thêm vào `UiText`.
- **Đảo trên trái:** tiền "₫ 1.250.000", dân số "12.480".
- **Đảo trên phải:** 3 nút icon (`Undo`, `Layers` đang bật, `Settings`).
- **Bảng giữa** (rộng 560), có tiêu đề và nút đóng. Các hàng:
  - nút: Áp dụng (chính), Hủy, Phá bỏ (nguy hiểm), một nút chính bị khóa;
  - chọn tốc độ: `Pause` / `Play` / `FastForward`, đang chọn `Play`;
  - chip: Đủ điện (tốt), Thiếu nước (cảnh báo), Đang cháy (nguy hiểm), Cấp 2;
  - thanh tiến độ 0.62 kèm "Sức chứa 62%";
  - dòng chữ mẫu "Đường Lê Lợi · Hà Nội · ₫ 1.250.000" ở 4 độ đậm;
  - nút "Mở hộp thoại", mở `XUi.Dialog(UiText.UiKitConfirmTitle, UiText.UiKitConfirmMessage, …)`.

**Nút thử trên máy:**
- Vị trí: Cài đặt → Đồ họa, cùng hàng với nút FPS: "Xem thử giao diện mới".
- Khi bấm: đóng cài đặt, mở trang mẫu đè lên thành phố đang chạy.
- Chú thích trong code: `// shortcut: chỉ để thử PR 1 trên máy, xóa khi làm PR 2 (HUD)`.

**Chụp CI** (theo mẫu `XCityBootstrap.UiKitPreview.cs`; lỗi thì `Application.Quit(1)`):
1. **Kiểm tra lớp vẽ:**
   - một canvas uGUI tạm (sortingOrder 0) có ô đỏ, đè lên ô xanh ngọc của UI Toolkit;
   - đọc điểm ảnh ở tâm → phải đỏ (uGUI nằm trên), ghi `order=ugui-over`;
   - xóa cả hai ô.
2. **Ẩn canvas HUD cũ, mở trang mẫu, bật làm mờ**, chụp `gallery.png`. Kiểm tra:
   - `Root.layout.width` lệch `Screen.width / PixelsPerUnit` dưới 1;
   - nút icon có `layout` đúng 40×38 (chứng tỏ USS đã nạp);
   - nhãn thân dùng font tên bắt đầu `BeVietnamPro`, icon dùng `XCitySymbols`;
   - `Covers`:
     - đúng ở tâm nút Áp dụng;
     - sai ở chỗ trống giữa màn;
     - sai ở điểm cách đáy đảo trên trái 4 đơn vị (nằm trong bóng đổ).
3. **Tắt, bật, tắt làm mờ.** Số `RenderTexture` (`Resources.FindObjectsOfTypeAll<RenderTexture>().Length`) không tăng so với lúc tắt lần đầu. Chụp `gallery-flat.png`.
4. **Mở hộp thoại**, chụp `gallery-dialog.png`. `Covers` đúng ở góc màn (nền tối chặn chạm).

**Workflow:** chép `maps-rivers-evidence.yml`, đổi:
- tên: `XCity UI Toolkit evidence`;
- `paths`:
  - `Assets/Scripts/Ui/**`
  - `Assets/Scripts/XCityBootstrap.UiGalleryPreview.cs`
  - `Assets/Resources/UI/**`
  - `Assets/Resources/XCityUiBlur.shader`
  - chính file workflow;
- bỏ điều kiện `head_ref`, chỉ giữ điều kiện repo;
- khóa cache có `-ui-`;
- chạy 2 lần:
  - `2000×923` → `evidence/phone`;
  - `1120×840` → `evidence/tablet`;
  - cả hai dùng cờ `-xcityUiGallery`;
- cần thấy 2 dòng `XCITY_UI_GALLERY pass` và 6 file PNG;
- artifact: `XCity-ui-toolkit`.

- [ ] **Step 1:** Thêm chữ vào `UiText`, viết `UiGallery`, nút thử trong Settings.
- [ ] **Step 2:** Viết phần chụp và cờ.
- [ ] **Step 3:** Viết workflow.
- [ ] **Step 4:** chạy CompileCheck (2 chế độ), test, kiểm tra meta → đạt.
- [ ] **Step 5:** Commit `feat(ui): component gallery, device check entry and CI capture`

### Task 7: Kiểm tra và mở PR
- [ ] **Step 1:** Chạy lại toàn bộ: test, CompileCheck (2 chế độ), `verify-unity-meta.py`. Đổi trạng thái `docs/design-v2-ui-toolkit.md` thành "đã duyệt".
- [ ] **Step 2:** Push `claude/trusting-einstein-1p5whu`, mở PR vào `main`. Theo dõi CI:
  - test mô phỏng;
  - biên dịch Unity;
  - UI Toolkit evidence.
- [ ] **Step 3:** Tải artifact, xem đủ 6 ảnh:
  - chữ nét, đủ dấu, không có ô vuông thay icon;
  - kính mờ thấy thành phố đúng chiều (trời ở trên);
  - bóng mềm;
  - nội dung nằm trong vùng an toàn.

  Lỗi thì sửa và đẩy lại.
- [ ] **Step 4:** Báo Anh NiK cách thử trên iPhone:
  1. chạy workflow "Build XCity iOS (.ipa)" trên nhánh này;
  2. bật hiện FPS, chọn đồ họa Cao;
  3. mở "Xem thử giao diện mới", để khoảng 1 phút: từ 30 FPS trở lên thì giữ làm mờ, dưới thì bỏ;
  4. thử bấm nút, nhìn chữ.

  Báo rõ những gì chưa kiểm tra. Chờ Anh NiK nói "gộp".
