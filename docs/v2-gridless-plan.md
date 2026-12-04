# Kế hoạch Tái cấu trúc XCity v2 — Loại bỏ Hoàn toàn Lưới Ô Vuông (Gridless)

- **Nhánh gốc:** `v2/gridless` (tách từ `main` tại commit `84abb8a`)
- **Mục tiêu:** Loại bỏ hoàn toàn kiến trúc lưới ô vuông `512×512` (`_cells[x, z]`, `CellIndex = x * GridSize + z`, `RoadGraph` 4 hướng) cho **Đường, Nút giao, Phân lô, Công trình và Giao thông**; chuyển sang mô hình không gian liên tục kiểu *Cities: Skylines 2* (Cubic Bezier 3D + Junction Solver + Roadside Zone Strips + OBB Parcels + LaneGraph), trong khi vẫn giữ **60 FPS trên iPhone (Apple A13 Metal)** và bảo toàn toàn bộ tài sản đồ họa/âm thanh/kinh tế cốt lõi của XCity v1.
- **Cách sử dụng file này:** Mỗi bước (Bước 1 → Bước 14) tương ứng với 1 PR gộp vào `v2/gridless`. Hoàn thành mục nào thì đổi `- [ ]` thành `- [x]`.

---

## Bảng theo dõi tiến độ tổng thể

- [x] **Pha 0 — Nền tảng không lưới**
  - [x] Bước 1: Lõi định danh `EntityId` / `EntityPool<T>` & `SpatialHash2D` (`v2/p0-step1-entity-spatial`)
  - [x] Bước 2: Địa hình liên tục `ContinuousHeightmap` & `CutAndFill` (`v2/p0-step2-continuous-terrain`)
- [x] **Pha 1 — Đồ thị Đường 3D**
  - [x] Bước 3: `RoadNetworkV2`, `RoadNode`, `RoadEdge` (Cubic Bezier 3D) & `RoadProfile` (`v2/p1-step3-road-network`)
  - [x] Bước 4: `SplitEdge` tự cắt giao điểm & `SnapEngine` (`v2/p1-step4-split-and-snap`)
- [x] **Pha 2 — Nút giao & Render Đường liên tục**
  - [x] Bước 5: `JunctionSolver` (Trim / Fillet / Ear-clipping Polygon / Crosswalks) (`v2/p2-step5-junction-solver`)
  - [x] Bước 6: `RoadRibbonRenderer` liên tục (Cầu / Hầm / Đại lộ 1 dải / LOD Bayer dither) (`v2/p2-step6-road-ribbon-renderer`)
- [x] **Pha 3 — Phân lô bám đường & Công trình tự do**
  - [x] Bước 7: `ZoneStrips` dọc cạnh đường & giải chồng lấn OBB SAT (`v2/p3-step7-zone-strips`)
  - [x] Bước 8: `BuildingEntity`, gắn lại `BuildingMeshFactory` & `ConstructionSystem` (`v2/p3-step8-building-entities`)
- [x] **Pha 4 — Làn xe liên tục & Agents**
  - [x] Bước 9: `LaneGraph`, `JunctionConnector` (Cubic Bezier nối làn) & `SidewalkGraph` (`v2/p4-step9-lane-graph`)
  - [x] Bước 10: Hợp nhất `VehicleSystem` (`(LaneId, Distance)`) & `TrafficLightRenderer` đa hướng (`v2/p4-step10-vehicles-and-signals`)
  - [x] Bước 11: `CitizenSystem` trên `SidewalkGraph` & nối lại Tàu / Cảng / Nông trại (`v2/p4-step11-citizens-and-logistics`)
- [x] **Pha 5 — Tiện ích, Kinh tế & Quận**
  - [x] Bước 12: `UtilitiesV2` (kW / m³/h / 24h), `TrafficCalculation` trên đồ thị đường & Quận đa giác (`v2/p5-step12-utilities-economy-districts`)
- [ ] **Pha 6 — Save v2, UI & Chốt phát hành**
  - [x] Bước 13: `CitySnapshotV2` (`JsonUtility`), cập nhật `XCityBootstrap` & tái sinh `XCityDemoCity.json` (`v2/p6-step13-save-v2-and-ui`)
  - [ ] Bước 14: Gỡ bỏ hoàn toàn code lưới v1, cập nhật CI/Evidence & nghiệm thu APK/IPA (`v2/p6-step14-cleanup-and-release`)

---

## Nguyên tắc kiến trúc & Kỷ luật bắt buộc cho mọi PR trên `v2/gridless`

1. **Ranh giới bảo toàn 100% (KHÔNG viết lại):**
   - Toàn bộ 10 shader trong `Assets/Resources/*.shader` (`XCityVertexColor`, `XCityWater`, `XCitySky`, `XCityGlow`, `XCityOverlay`, `XCityWaterTint`, `XCityIndustrialPlume`, `XCityRainStreak`, `XCityVehicleInterior`, `XCityWorld`).
   - Toàn bộ các factory dựng hình cục bộ: `BuildingMeshFactory.*`, `BuildingStyleCatalog.Meshes.cs`, `IndustrialMeshFactory.cs`, `VehicleMeshFactory.cs`, `DriverCabinMeshFactory.cs`, `CitizenMeshFactory.cs`, `TreeMeshFactory.cs`, `RailStockMeshes.cs`, `ForkliftMeshFactory.cs`, `IntermodalContainerMesh.cs`.
   - Hệ thống môi trường & âm thanh: `DayNightSystem.cs`, `WeatherSystem.cs`, `WeatherSchedule.cs`, `IndustrialSmokeSystem.cs`, `XCityAudioSystem.cs`, `CityAmbienceMix.cs`, `UiAudio.cs`.
   - Công thức lõi kinh tế/xã hội: `GameClock.cs`, `Budget`, `GrowthDemand`, `AgeEducation`, `UtilityCatalog` (đơn vị `kW`/`MW`, `m³/h`, hệ số tải 24h, 4 tầng ưu tiên), `UiTheme.cs`, `UiKit`, `CameraTouch.cs`.
2. **Kỷ luật hiệu năng mobile (iOS Apple A13 Metal):**
   - **0 GC allocation** trong hot paths (`Update`, `LateUpdate`, `Tick`, `RefreshPower`, truy vấn `SpatialHash2D`, va chạm xe). Dùng mảng phẳng struct, free-list và `Span<T>` / `List<T>` tái sử dụng.
   - Không dùng `System.Linq` trong `Assets/Scripts/`.
3. **Kỷ luật CI & Build của XCity:**
   - Mọi file/thư mục mới trong `Assets/` **bắt buộc có `.meta` với GUID duy nhất** (kiểm tra bằng `python3 .github/scripts/verify-unity-meta.py`).
   - Mọi file `.cs` mới thêm vào `Assets/Scripts/Simulation/` **phải đăng ký tường minh** trong `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.
   - Không dùng API chỉ có từ Unity 2022.3 nếu làm vỡ `Tests/XCity.CompileCheck/XCity.CompileCheck.csproj` (reference Unity 2021.3.33).
   - Mọi code preview/evidence phải bọc trong `#if XCITY_CAPTURE_PREVIEW`.
   - Mọi struct lưu trong `CitySnapshotV2` phải vượt qua `UnityJsonSaveTests.LikeJsonUtility()` (xử lý an toàn mảng rỗng `[]` và chuỗi rỗng `""`).

---

## PHA 0 — NỀN TẢNG KHÔNG LƯỚI

### Bước 1: Lõi định danh `EntityId` / `EntityPool<T>` & `SpatialHash2D`
- **Nhánh gợi ý:** `v2/p0-step1-entity-spatial`
- **Phụ thuộc:** Không có (bước khởi đầu).
- **Mục tiêu:** Tách hoàn toàn định danh thực thể khỏi tọa độ ô lưới `CellIndex(x, z)` và xây bộ chỉ mục không gian truy vấn nhanh `O(1)` không cấp phát GC.

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo thư mục `Assets/Scripts/Simulation/V2/` (kèm `V2.meta`).
- [x] Tạo `Assets/Scripts/Simulation/V2/EntityId.cs` (+ `.meta`):
  - [x] Định nghĩa `readonly struct EntityId : IEquatable<EntityId>, IComparable<EntityId>` (đóng gói `int Index` + `ushort Generation` hoặc `int RawValue`, `Invalid = 0`) để chống lỗi dùng lại ID đã bị xóa (dangling reference) khi Undo/Redo.
  - [x] Định nghĩa `sealed class EntityPool<T>` (lưu `T[] _items`, `ushort[] _generations`, `bool[] _alive`, `int[] _freeStack`, `int Count`, `int Capacity`): `Allocate()`, `TryGet(EntityId, out T)`, `ref T GetRef(EntityId)`, `Release(EntityId)`, `RestoreAt(EntityId, in T)` (bắt buộc cho Undo/Load save giữ nguyên ID).
- [x] Tạo `Assets/Scripts/Simulation/V2/Geometry2D.cs` (+ `.meta`):
  - [x] Struct `Vec2` (`float X, Z`), `Vec3` (`float X, Y, Z`), `Bounds2D` (`MinX, MinZ, MaxX, MaxZ`, `Intersects`, `Expand`, `Contains`), `Obb2D` (`Center, HalfWidth, HalfDepth, Cos, Sin`).
  - [x] Tách và chuẩn hóa thuật toán **SAT OBB vs OBB**, **OBB vs Segment**, **OBB vs Polygon**, **Point-in-Polygon** (tái sử dụng toán học đã kiểm chứng từ `RoadsideStation` trong `CitySimulation.ManualPlacement.cs`).
- [x] Tạo `Assets/Scripts/Simulation/V2/SpatialHash2D.cs` (+ `.meta`):
  - [x] Lưới băm không gian cố định với `BucketSize = 16f` (m) phủ bản đồ `2048m × 2048m` (`128 × 128` bucket, 0 phụ thuộc `GridSize = 512`).
  - [x] Lưu danh sách liên kết phẳng (`int[] _bucketHead`, `Entry[] _entries` với `EntityId Id`, `Bounds2D Bounds`, `int Next`, `int FreeHead`) để `Insert`, `Remove`, `Update` đạt **0 GC allocation**.
  - [x] Các hàm truy vấn ghi vào `List<EntityId> results` (có chống trùng bằng `int[] _visitStamp` + `_stampCounter++`): `QueryBounds(Bounds2D, results)`, `QueryRadius(Vec2 center, float radius, results)`, `QueryObb(Obb2D, results)`.
- [x] Đăng ký các file mới vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2EntitySpatialTests.cs`:
  - [x] Test `EntityPool`: cấp phát, xóa, tái sử dụng slot tăng generation, `RestoreAt` giữ đúng `EntityId`.
  - [x] Test `SpatialHash2D`: thêm/xóa/di chuyển 50.000 thực thể, truy vấn bán kính & OBB khớp 100% kết quả brute-force, thời gian truy vấn `< 0.2 ms`, `GC.GetAllocatedBytesForCurrentThread() == 0` sau warmup.
  - [x] Test `Obb2D` SAT với các góc `0°..360°`, chạm biên, chồng lấn và tách rời.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 2: Địa hình liên tục `ContinuousHeightmap` & `CutAndFill`
- **Nhánh gợi ý:** `v2/p0-step2-continuous-terrain`
- **Phụ thuộc:** Bước 1.
- **Mục tiêu:** Xóa bỏ sự phụ thuộc vào static singleton `WorldTerrain` và bậc thang 4 cấp cứng (`tiers 0..3`); chuyển sang trường độ cao liên tục hỗ trợ đường cong đi mượt qua dốc và tự động san đất/đắp nền dưới mặt đường & móng nhà.

#### Thiết kế kỹ thuật & File cần tạo/sửa
- [x] Tạo `Assets/Scripts/Simulation/V2/ContinuousHeightmap.cs` (+ `.meta`):
  - [x] Instance class (không dùng static global state để test chạy song song an toàn và mở được nhiều map/preview).
  - [x] Độ phân giải đỉnh `513 × 513` (khoảng cách đỉnh `4.0m`, tổng bản đồ `2048m × 2048m`), lưu `float[] _baseHeights` (từ `MapGenerator`), `float[] _editedHeights` (từ Terraform & `CutAndFill`), `WaterKind[] _waterKinds`, `byte[] _sand`.
  - [x] `SampleHeight(float worldX, float worldZ)` nội suy song tuyến/bicubic mượt liên tục (`C1`), `SampleNormal(float worldX, float worldZ)`, `SampleSlope(float worldX, float worldZ)`, `IsLand(float worldX, float worldZ)`, `WaterDepth(float worldX, float worldZ)`.
  - [x] Cơ chế `TerrainPatchDiff` (lưu danh sách `(int vertexIndex, float oldHeight, float newHeight)`) phục vụ **Undo/Redo** và **Delta Save (`HeightDeltas[]`)**.
- [x] Tạo `Assets/Scripts/Simulation/V2/TerrainCutAndFill.cs` (+ `.meta`):
  - [x] `ApplyRoadGrading(ReadOnlySpan<Vec3> centerline, float halfWidth, float embankmentWidth, List<HeightEdit> outEdits)`: nâng/hạ các đỉnh trong dải mặt đường bằng cao độ spline, vuốt taluy mượt bằng `smoothstep` ra hai bên `embankmentWidth` (không làm biến dạng mặt nước).
  - [x] `ApplyParcelGrading(Obb2D parcel, float targetY, float blendMargin, List<HeightEdit> outEdits)`: san phẳng nền móng công trình ở góc xoay bất kỳ.
  - [x] `QuoteGradingCost(...)` tính khối lượng đào/đắp ($m^3$) ra chi phí san nền.
- [x] Viết adapter chuyển đổi kết quả sinh map từ `MapGenerator.cs` / `MapGenerator.Water.cs` / `MapGenerator.Terraces.cs` sang khởi tạo `ContinuousHeightmap` (giữ nguyên 6 `MapStyle`: `Classic`, `Continent`, `Islands`, `RiverDelta`, `CoastalBay`, `HighlandValley`, vẫn đảm bảo sông chảy ra biển, bãi biển rộng và cảng nước sâu).
- [x] Cập nhật `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2TerrainTests.cs`:
  - [x] Test tất cả 6 `MapStyle` sinh thành công trên `ContinuousHeightmap` với `SampleHeight` liên tục (không có bước nhảy đột ngột giữa 2 điểm cách nhau `0.1m`).
  - [x] Test `ApplyRoadGrading` và `ApplyParcelGrading`: mặt đất dưới đường/nhà phẳng đúng `targetY` (sai số `< 0.01m`), hoàn tác bằng `TerrainPatchDiff` khôi phục bit-for-bit như ban đầu.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

## PHA 1 — ĐỒ THỊ ĐƯỜNG 3D

### Bước 3: `RoadNetworkV2`, `RoadNode`, `RoadEdge` & `RoadProfile`
- **Nhánh gợi ý:** `v2/p1-step3-road-network`
- **Phụ thuộc:** Bước 1. Có thể triển khai song song với Bước 2.
- **Mục tiêu:** Thay thế đồng thời `RoadGraph` 4-bit, `RoadSegment`, `HighwayGeometry`, `ElevatedHighway`, `Overpass` và `Avenue` bằng **1 cấu trúc đồ thị duy nhất**.

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo `Assets/Scripts/Simulation/V2/CubicBezier3D.cs` (+ `.meta`):
  - [x] Struct `CubicBezier3D(Vec3 P0, Vec3 P1, Vec3 P2, Vec3 P3)` (đường thẳng là trường hợp đặc biệt `P1 = Lerp(P0,P3,1/3)`, `P2 = Lerp(P0,P3,2/3)`).
  - [x] Bảng tra độ dài cung (Arc-length LUT 32 hoặc 64 mẫu): `Length`, `SampleAtDistance(float s, out Vec3 pos, out Vec3 tangent)`, `ClosestPoint(Vec2 p, out float t, out float distSq)`, `Split(float t, out CubicBezier3D left, out CubicBezier3D right)` (thuật toán De Casteljau chính xác tuyệt đối), `MinHorizontalRadius()`, `MaxGrade()`.
- [x] Tạo `Assets/Scripts/Simulation/V2/RoadProfile.cs` (+ `.meta`):
  - [x] Định nghĩa thông số chuẩn cho mọi loại đường trong 1 bảng duy nhất:
    - `Street` (2 làn, vỉa hè 2 bên, cho phân khu)
    - `OneWay` (2 làn cùng chiều, vỉa hè 2 bên, cho phân khu)
    - `Boulevard` (2 làn + hàng cây rộng, cho phân khu)
    - `Avenue` (4 làn + dải phân cách giữa — **1 spline duy nhất**, bỏ hoàn toàn `AvenueTwin`!)
    - `Pedestrian` (phố đi bộ + xe dịch vụ, 1 spline duy nhất)
    - `Highway` (4 làn cao tốc + vai đường + dải phân cách cứng, cấm phân khu)
    - `HighwayRamp` (1–2 làn 1 chiều nhập/tách cao tốc, cấm phân khu)
  - [x] Mỗi `RoadProfile` khai báo: `HalfWidth`, `RoadwayHalfWidth`, `MedianHalfWidth`, `SidewalkWidth`, `MinTurnRadius`, `MaxGrade`, `AllowsZoning`, `CostPerMeter`, `UpkeepPerMeter`, và mảng `LaneSpec[]` (`Offset`, `Width`, `Forward`, `AllowedAgents`).
- [x] Tạo `Assets/Scripts/Simulation/V2/RoadNetworkV2.cs` (+ `.meta`):
  - [x] `RoadNode`: `EntityId Id`, `Vec3 Position`, `List<EntityId> ConnectedEdges`, `bool HasTrafficLight`, `bool IsMapGate`.
  - [x] `RoadEdge`: `EntityId Id`, `EntityId StartNode`, `EntityId EndNode`, `CubicBezier3D Curve`, `RoadType Type`, `ElevationMode` (`Ground`, `Elevated`, `Bridge`, `Tunnel`), `byte LaneFlags`, `RoadEditFlags` (vạch liền/đứt, cấm rẽ, vịnh xe buýt, đèn).
  - [x] Lưu bằng `EntityPool<RoadNode>`, `EntityPool<RoadEdge>` và lập chỉ mục trong `SpatialHash2D` (mỗi cạnh chia thành các AABB con theo đoạn 16m để truy vấn siêu nhanh).
  - [x] Hỗ trợ `Version` tăng mỗi khi topo đổi, event `NodeChanged` / `EdgeChanged`, và `RoadNetworkCommand` cho **Undo/Redo nguyên tử**.
- [x] Đăng ký vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2RoadNetworkTests.cs`:
  - [x] Test `CubicBezier3D.Split(t)`: 2 nửa ghép lại trùng khớp vị trí & tiếp tuyến với đường cong gốc (sai số `< 1e-4`), tổng `left.Length + right.Length == original.Length`.
  - [x] Test thêm/xóa node & edge, tự động dọn node bậc 0 khi xóa cạnh cuối, Undo/Redo khôi phục đúng `EntityId` và topology.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 4: `SplitEdge` tự cắt giao điểm & `SnapEngine`
- **Nhánh gợi ý:** `v2/p1-step4-split-and-snap`
- **Phụ thuộc:** Bước 3.
- **Mục tiêu:** Cho phép người chơi kéo đường góc bất kỳ, cắt ngang thân đường khác, nối chữ T/chữ Y, nâng hạ độ cao tạo cầu/hầm tự động với cảm giác hút (snap) chính xác trên màn hình cảm ứng.

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo `Assets/Scripts/Simulation/V2/RoadIntersectionMath.cs` (+ `.meta`):
  - [x] Tìm tất cả giao điểm giữa 2 `CubicBezier3D` trên mặt phẳng XZ (đệ quy subdivision AABB + hội tụ Newton-Raphson, độ chính xác `< 1e-4m`).
  - [x] Kiểm tra tĩnh không 3D theo trục Y: nếu 2 đường cắt nhau trên XZ nhưng chênh độ cao `|y1 - y2| >= RoadClearance + DeckThickness` (`>= 2.5m`) → **đi vượt/chui gầm** (không cắt node!); ngược lại nếu cùng cao độ → **tạo giao lộ (SplitEdge)** hoặc báo lỗi góc quá nhọn (`< 25°`).
- [x] Tạo `Assets/Scripts/Simulation/V2/RoadBuilderV2.cs` (+ `.meta`):
  - [x] `QuoteRoad(RoadBuildRequest req, out RoadBuildPlan plan)`:
    - Kiểm tra bán kính cong tối thiểu (`MinTurnRadius`), độ dốc tối đa (`MaxGrade`), biên bản đồ, va chạm công trình (`SpatialHash2D`), khoảng hở gầm cầu/trụ cầu, ngân sách.
    - Xác định tự động `ElevationMode`: đi qua mặt nước → `Bridge`, người chơi nâng độ cao `> +1.5m` → `Elevated`, hạ `< -2.0m` → `Tunnel`, còn lại → `Ground` (có `CutAndFill`).
    - Tính sẵn danh sách cạnh cần `SplitEdge` nếu cắt ngang đường cùng cao độ.
  - [x] `CommitRoad(RoadBuildPlan plan)` thực thi nguyên tử và trả về `UndoRecord` (gồm cả `TerrainPatchDiff` nếu có san đất).
  - [x] Hỗ trợ công cụ **Nâng cấp/Đổi loại đường tại chỗ (`TryUpgradeEdge`)** cho bất kỳ đoạn đường cong hay thẳng nào (khắc phục hoàn toàn hạn chế `SegmentAt == 0` của v1).
  - [x] Hỗ trợ **Đặt Nút giao hình thoi thông minh (`TryPlaceDiamondInterchange`)** trực tiếp bằng cách ghép các `RoadNode` + `RoadEdge` chuẩn (tự động là cầu vượt khi cao tốc mặt đất, đường chui gầm + 4 nhánh dốc khi cao tốc trên cao).
- [x] Tạo `Assets/Scripts/Simulation/V2/RoadSnapEngine.cs` (+ `.meta`):
  - [x] Truy vấn `SpatialHash2D` quanh điểm chạm, hỗ trợ hysteresis (bắt/nhả mượt cho cảm ứng):
    1. Snap vào `RoadNode` có sẵn (đầu mút/ngã tư).
    2. Snap vào thân `RoadEdge` gần nhất (tự đánh dấu `SplitEdge`).
    3. Snap góc `90°` vuông góc với tiếp tuyến nhánh gốc, snap thẳng hàng `0°`/`180°`, snap song song cách đều 1 khoảng lô đất (để dễ vẽ khu phố thẳng đẹp như CS2).
    4. Snap hướng dẫn (guideline) gióng thẳng hàng với các `RoadNode` lân cận.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2RoadBuilderTests.cs`:
  - [x] Test vẽ 2 đường thẳng/cong cắt chéo nhau ở cùng cao độ → tự tạo đúng 1 `RoadNode` bậc 4 và 4 `RoadEdge` con; Undo khôi phục đúng 2 cạnh ban đầu.
  - [x] Test vẽ đường trên cao cắt ngang đường mặt đất (chênh ≥ 3.4m) → **không** cắt node, giữ nguyên 2 cạnh độc lập đi qua nhau.
  - [x] Test từ chối góc giao `< 25°`, từ chối dốc vượt `MaxGrade`, từ chối bán kính nhỏ hơn `MinTurnRadius`.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

## PHA 2 — NÚT GIAO & RENDER ĐƯỜNG LIÊN TỤC

### Bước 5: `JunctionSolver` (Trim / Fillet / Ear-clipping Polygon / Crosswalks)
- **Nhánh gợi ý:** `v2/p2-step5-junction-solver`
- **Phụ thuộc:** Bước 4.
- **Mục tiêu:** Giải quyết triệt để mọi lỗi méo mó, tự cắt, hở vỉa hè tại ngã 3, ngã 4, ngã 5, ngã 6 góc bất kỳ và mọi tổ hợp loại đường (Street giao Avenue, Ramp nhập Highway...).

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo `Assets/Scripts/Simulation/V2/JunctionSolver.cs` (+ `.meta`):
  - [x] `JunctionGeometry Solve(RoadNetworkV2 net, EntityId nodeId)`:
    1. **Bậc 1 (Đầu cụt):** Sinh `CapPolygon` bo bán nguyệt mượt (12–16 đoạn) cho đường có vỉa hè, hoặc cắt phẳng cho cao tốc/cầu.
    2. **Bậc 2 (Chuyển tiếp 2 cạnh):** Nếu cùng `RoadProfile` và tiếp tuyến khớp → nối thẳng không cần nút; nếu khác bề rộng (ví dụ Street nối Avenue) → sinh đoạn chuyển tiếp thuôn mượt (`Taper` dài 6–8m).
    3. **Bậc ≥ 3 (Ngã giao thực sự):**
       - Sắp xếp tất cả nhánh nối vào `node` theo góc phương vị tăng dần ($\alpha_0 < \alpha_1 < \dots < \alpha_{k-1}$).
       - Với mỗi cặp nhánh kề $(i, i+1)$ tạo góc $\theta = \alpha_{i+1} - \alpha_i$: tìm giao điểm giữa biên ngoài bên phải của nhánh $i$ (cách tim $w_i$) và biên ngoài bên trái của nhánh $i+1$ (cách tim $w_{i+1}$):
         $$d_i = \frac{w_{i+1} + w_i \cos\theta}{\sin\theta}, \quad d_{i+1} = \frac{w_i + w_{i+1} \cos\theta}{\sin\theta}$$
       - Lấy `trim[i] = clamp(max(d_left, d_right) + filletMargin, minTrim, edge.Length * 0.42f)` để bảo đảm thân đường không bao giờ lấn vào nút giao.
       - Sinh cung bo vỉa hè (`FilletArc`, 6–8 bước Quadratic/Cubic Bezier) nối từ mép ngoài nhánh $i$ tại `trim[i]` sang mép ngoài nhánh $i+1$ tại `trim[i+1]`.
       - Gom chuỗi điểm chu vi lòng đường (đầu cắt `trim[i]` + các cung `FilletArc`) thành đa giác đơn không tự cắt, chia tam giác bằng **Ear-Clipping** (`TriangulatePolygon`).
       - Sinh vị trí **vạch dừng (StopLine)** và **vạch qua đường (Crosswalk)** vuông góc chính xác với tiếp tuyến từng nhánh tại `trim[i]`.
  - [x] Tính độ cao trung bình & mặt phẳng nghiêng mượt cho các đỉnh trong đa giác nút giao theo `ContinuousHeightmap` (hoặc cao độ cầu khi nút giao nằm trên cao).
- [x] Đăng ký vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2JunctionSolverTests.cs`:
  - [x] **Bài quét 720 góc (kế thừa chuẩn `RoadJoinSurveyTests`):** Quét góc từ `25°` đến `335°` (bước `0.5°`) cho các tổ hợp `Street+Street`, `Street+Avenue`, `Avenue+Avenue`, `Highway+HighwayRamp`, ngã 3 chữ Y, ngã 4 chéo, ngã 5.
  - [x] Khẳng định 100% trường hợp: không có cạnh đa giác tự cắt, diện tích mọi tam giác `> 0`, mọi điểm fillet khớp liên tục với mép thân đường (sai số `< 1e-3m`).
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 6: `RoadRibbonRenderer` liên tục (Cầu / Hầm / Đại lộ 1 dải / LOD)
- **Nhánh gợi ý:** `v2/p2-step6-road-ribbon-renderer`
- **Phụ thuộc:** Bước 5.
- **Mục tiêu:** Dựng mesh 3D mượt mà cho toàn bộ đường và nút giao từ `RoadNetworkV2` + `JunctionGeometry`, tận dụng 100% shader `XCityVertexColor` + `XCityGlow` và hệ thống `ChunkRenderScheduler` / `ChunkFadePool` (Bayer dither LOD) sẵn có.

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo `Assets/Scripts/V2/RoadRibbonRenderer.cs` (+ `.meta`):
  - [x] Chia không gian render theo chunk `32m × 32m` (giữ nguyên 4 mức LOD: `Full`, `Overview`, `Far`, `Hidden` và `FarBlock` gộp xa để giữ draw call thấp trên iOS).
  - [x] **Thân đường (`BuildEdgeRibbon`):** Lấy mẫu từ `s = trimStart` đến `s = edge.Length - trimEnd` với bước thích ứng (đoạn thẳng `4m`, đoạn cong `0.75m–1.5m` ở `Full`; thưa hơn ở `Overview`/`Far`).
    - Vẽ đồng bộ các lớp trên cùng lát cắt ngang từ `RoadProfile`: lòng đường nhựa (`WetSurface = true`), vạch tim/làn đường (`LanePaint`), dải phân cách giữa (`Median` + hàng cây/đèn cho `Avenue`/`Boulevard`/`Highway`), bó vỉa (`CurbFace`), vỉa hè (`Paving`).
    - Tự động rải đèn đường & cây ven đường dọc theo chiều dài cung thực (không còn phụ thuộc tọa độ ô).
  - [x] **Nút giao (`BuildJunctionMesh`):** Dựng từ `JunctionGeometry`: đa giác lòng đường, dải vỉa hè bo góc `FilletArc`, vạch qua đường vuông góc nhánh, vũng sáng đèn giao lộ `_glow`.
  - [x] **Cầu, Cao tốc trên cao & Hầm (`BuildStructure`):**
    - `Elevated` / `Bridge`: tự dựng dầm đáy bê tông (`DeckThickness`), tường bên, lan can, trụ cầu tự động rải cách đều `24m–32m` (tránh đặt trụ trên nước sâu thông thuyền hoặc trên đường/ray phía dưới), và tháp dây văng khi nhịp cầu nước dài `>= 40m`.
    - `Tunnel`: dựng cửa hầm (portal) tại 2 đầu chuyển tiếp mặt đất ↔ ngầm, ẩn mặt đường đoạn ngầm (chỉ hiện trong overlay giao thông/metro).
- [x] Tạo `Assets/Scripts/V2/TerrainChunkRendererV2.cs` (+ `.meta`):
  - [x] Dựng mesh địa hình từ `ContinuousHeightmap` theo chunk `32m × 32m` (giữ nguyên `_XCityTerrainField`, `_XCityShoreTex`, nước ngọt, bãi biển và cây cỏ tự nhiên từ `CityChunkRenderer.Terrain.cs`).

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Viết scene/preview harness `#if XCITY_CAPTURE_PREVIEW` chụp kiểm chứng: ngã 3/4/5 góc chéo, đại lộ cong nối phố nhỏ, cầu vượt cong qua sông, nút giao hình thoi trên cao & mặt đất.
- [x] Đo hiệu năng: 0 cảnh báo vượt 65.000 vertex/chunk, giữ draw call tương đương hoặc thấp hơn v1.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck` (cả 2 mode).

---

## PHA 3 — PHÂN LÔ BÁM ĐƯỜNG & CÔNG TRÌNH TỰ DO

### Bước 7: `ZoneStrips` dọc cạnh đường & giải chồng lấn OBB SAT
- **Nhánh gợi ý:** `v2/p3-step7-zone-strips`
- **Phụ thuộc:** Bước 5.
- **Mục tiêu:** Thay thế hoàn toàn lưới phân khu 512×512 (`DeepZoning`, `ZoneLots`, `ResidentialZoning`) bằng dải phân lô cục bộ xoay dọc theo hai bên đường cong/thẳng giống *Cities: Skylines 2*.

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo `Assets/Scripts/Simulation/V2/ZoneStripSystem.cs` (+ `.meta`):
  - [x] Hằng số chuẩn: kích thước ô phân khu cục bộ `ZoneUnit = 4.0f` (m), bằng một `CellSize` cũ để dùng lại kích thước của `BuildingMeshFactory`.
  - [x] Cho mỗi `RoadEdge` thỏa `Profile.AllowsZoning && ElevationMode == Ground`:
    - Dọc từ `s = trimStart + margin` đến `s = edge.Length - trimEnd - margin`, ở cả 2 phía `Side ∈ {-1, +1}`, chia thành lưới cục bộ `Columns × MaxDepth` (`MaxDepth = 4` hàng sâu, `ColumnWidth = 4.0f`).
    - Mỗi `ZoneSlot` lưu: `EntityId EdgeId`, `sbyte Side`, `ushort Col`, `byte Row`, `Obb2D Footprint`, `ZoneType` (`None/Residential/Commercial/Industrial`), `Density` (`Low/Medium/High`), `bool Blocked`, `EntityId OccupyingBuilding`.
  - [x] **Giải chồng lấn (`ResolveOverlaps`):** Truy vấn `SpatialHash2D` các `RoadEdge`, `JunctionGeometry`, `ZoneStrip` khác và `BuildingEntity` lân cận; dùng `Obb2D.Overlaps` (SAT) để đánh dấu `Blocked = true` với các ô bị đè ở góc trong nút giao hoặc lấn xuống nước/dốc quá giới hạn (`> 22°`).
  - [x] **Phân khu & Gộp lô (`TryAssignZone`, `TryAllocateParcel`):**
    - Hỗ trợ tô cọ hình tròn/chữ nhật hoặc tô nguyên dải bám đường (fill strip).
    - Khi phát triển nhà, tự động ghép các `ZoneSlot` liền kề cùng `ZoneType/Density` thành `Parcel` kích thước `1×1`, `1×2`, `2×2`, `3×3`, `4×4` (giữ nguyên toàn bộ tỉ lệ `ZoneLots` hiện tại để dùng thẳng `BuildingMeshFactory.ZoneLots.cs` và `BuildingMeshFactory.IndustrialLots.cs`).
- [x] Tạo `Assets/Scripts/V2/ZoneStripOverlayV2.cs` (+ `.meta`) vẽ lưới phân khu cục bộ bám đường xoay theo tiếp tuyến (thay `ZoneBuildOverlay.cs`).
- [x] Đăng ký vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2ZoneStripTests.cs`:
  - [x] Test đường thẳng sinh đủ số cột, đường cong tạo khe mở phía ngoài và tự cắt bỏ ô chồng lấn phía trong (0 cặp ô hoạt động nào overlap SAT).
  - [x] Test khi `SplitEdge` hoặc xóa đường → tự động cập nhật `ZoneStrip` cục bộ và giải phóng/di dời hợp lệ.
  - [x] Test gộp lô `2×2`, `3×3`, `4×4` trên đường cong giữ đúng hướng mặt tiền vuông góc tiếp tuyến.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 8: `BuildingEntity`, gắn lại `BuildingMeshFactory` & `ConstructionSystem`
- **Nhánh gợi ý:** `v2/p3-step8-building-entities`
- **Phụ thuộc:** Bước 2, Bước 7.
- **Mục tiêu:** Chuyển toàn bộ công trình từ ô lưới `_cells[x, z]` + `BuildingPart` sang `BuildingEntity` có vị trí/góc xoay liên tục, bỏ hoàn toàn các hack `FitRoadFacing` và `StretchHorizontal`.

#### Thiết kế kỹ thuật & File cần tạo/sửa
- [x] Tạo `Assets/Scripts/Simulation/V2/BuildingEntity.cs` (+ `.meta`):
  - [x] Struct `BuildingEntity`: `EntityId Id`, `CellType Type`, `BuildingModel Model`, `Vec3 Position`, `float YawRadians`, `float Width`, `float Depth`, `float Height`, `byte Level`, `byte Style`, `Density Density`, `RoadAccessPoint Access` (`EntityId EdgeId`, `float Distance`, `sbyte Side`), `Obb2D Footprint`, `EntityId OwnerParcel`, `byte UtilityOutput`, `bool HasUtilityModule`, `ushort ResidentCount`, `byte EducationLevel`, `byte HousingStress`.
  - [x] Hỗ trợ đặt tay tự do (`ManualPlacementV2`): dịch chuột/tay dọc theo đường → tự bám song song mép vỉa hè với khoảng lùi `setback` tùy chỉnh; hoặc đặt tự do góc bất kỳ (nông trại, tuabin gió, công viên, cảng bám bờ nước) kiểm tra va chạm bằng `Obb2D` trên `SpatialHash2D`.
  - [x] Hỗ trợ mở rộng cánh trường học (`SchoolWing`), ruộng nông trại (`FarmField` đa giác/lưới cục bộ gắn `OwnerBuildingId`), công viên tùy biến (`CustomPark` đa giác tự do thay cho tập ô liền cạnh).
- [x] Tạo `Assets/Scripts/V2/BuildingRendererV2.cs` (+ `.meta`):
  - [x] Tái sử dụng **100%** `BuildingMeshFactory.*`, `BuildingStyleCatalog.Meshes.cs`, `IndustrialMeshFactory.cs`: dựng mesh cục bộ quanh `(0, 0, 0)` rồi biến đổi trực tiếp bằng `RotateHorizontal(start, worldPos, yawRadians)` (không còn thu nhỏ nhà bằng `FitRoadFacing`!).
  - [x] Gắn `TerrainCutAndFill.ApplyParcelGrading` + váy móng bê tông bám dốc.
  - [x] Giữ nguyên phân chunk `32m × 32m`, `FarBlock` gộp xa và `CrossfadeTrack` dither LOD.
  - [x] Cập nhật `BuildingStyleCatalog.Pick()` thay kiểm tra chẵn lẻ lưới `((x ^ z) & 1)` bằng kiểm tra style các `BuildingEntity` lân cận qua `SpatialHash2D`.
- [x] Cập nhật `Assets/Scripts/ConstructionSystem.cs`:
  - [x] Neo theo `EntityId` thay vì `(int X, int Z)` và `_activeMap[512, 512]`.
  - [x] Đo `ConstructionEnvelope` trực tiếp từ mesh của `BuildingEntity` và xoay theo `YawRadians` liên tục.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2BuildingPlacementTests.cs`:
  - [x] Test đặt đủ 58 `BuildingModel` dọc đường cong, đường chéo `37°`, và trên sườn dốc: kiểm tra SAT không đè đường/công trình khác, có `RoadAccessPoint` hợp lệ, Undo hoàn trả đất & tiền 100%.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

## PHA 4 — LÀN XE LIÊN TỤC & AGENTS

### Bước 9: `LaneGraph`, `JunctionConnector` & `SidewalkGraph`
- **Nhánh gợi ý:** `v2/p4-step9-lane-graph`
- **Phụ thuộc:** Bước 5. Đồ thị làn và vỉa hè có thể dựng trước Bước 8.
- **Mục tiêu:** Xây đồ thị làn xe và làn đi bộ liên tục 100% (tổng quát hóa mô hình `HighwayLeg` sẵn có cho toàn bộ đường phố, đại lộ, cao tốc và nút giao).

#### Thiết kế kỹ thuật & File cần tạo
- [x] Tạo `Assets/Scripts/Simulation/V2/LaneGraph.cs` (+ `.meta`):
  - [x] `LaneId` (gồm `EdgeLane` trên thân `RoadEdge` và `ConnectorLane` bên trong `RoadNode`).
  - [x] **Làn trên thân đường (`EdgeLane`):** Offset sang trái/phải từ `RoadEdge.Curve` theo `RoadProfile.LaneSpec`, chạy từ `trimStart` đến `edge.Length - trimEnd`.
  - [x] **Làn nối qua nút giao (`JunctionConnector`):** Với mỗi cặp `(IncomingLane, OutgoingLane)` hợp lệ (tôn trọng cấm rẽ/cấm quay đầu trong `RoadEditFlags`), sinh đường cong **Cubic Bezier 3D** nối khớp vị trí + tiếp tuyến ở hai đầu (`G1` continuous). Lưu danh sách các `ConnectorLane` cắt nhau (`ConflictMask`) để kiểm soát nhường đường/chống đụng trong ngã tư!
  - [x] **Đồ thị đi bộ (`SidewalkGraph`):** Mỗi `RoadEdge` có vỉa hè sinh 2 cạnh đi bộ (trái/phải); mỗi nút giao nối liền 2 vỉa hè kề qua cung `FilletArc` và sinh cạnh sang đường (`CrosswalkEdge`) đi qua vạch ngựa vằn.
  - [x] **Tìm đường A\* trên `LaneGraph` / `RoadNode`:** Tốc độ nhanh hơn BFS lưới 512×512 gấp nhiều lần do số `RoadNode` ít hơn số ô đường gấp 10–20 lần; hỗ trợ chi phí theo chiều dài thực, tốc độ làn, độ tắc nghẽn và phân biệt đường 1 chiều/cấm rẽ.
- [x] Đăng ký vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2LaneGraphTests.cs`:
  - [x] Test mọi cặp làn nối trong ngã 3/4/5 có sai số vị trí `< 1e-3m`, sai số độ cao `< 1e-3m`, `Dot(tangentIn, tangentOut) > 0.995`.
  - [x] Test tìm đường A\* tôn trọng 1 chiều, dải phân cách đại lộ, cấm rẽ trái và tuyến cao tốc ↔ nhánh dẫn ↔ đường phố liền mạch (không còn tách đôi `HighwayDrive` vs `StreetActive`).
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 10: Hợp nhất `VehicleSystem` & `TrafficLightRenderer` đa hướng
- **Nhánh gợi ý:** `v2/p4-step10-vehicles-and-signals`
- **Phụ thuộc:** Bước 9.
- **Mục tiêu:** Viết lại lõi chuyển động xe cộ và đèn tín hiệu theo mô hình `(LaneId, Distance)` thống nhất cho cả xe nội đô, xe buýt, xe rác, xe hàng, xe cấp cứu/cứu hỏa và xe cao tốc.

#### Thiết kế kỹ thuật & File cần tạo/sửa
- [x] Triển khai các vai trò xe trên lõi chung trong `Simulation/V2/VehicleSimulationV2.cs`. V1 tiếp tục phục vụ bootstrap hiện hành đến Bước 13–14.
  - [x] Thay trạng thái `(Vector2Int Cell, InDir, OutDir, T)` bằng `(LaneId CurrentLane, float Distance, float Speed, List<LaneId> Route)`.
  - [x] Thay vòng lặp va chạm O(N²) theo `Cell`/`nextCell` bằng **bảng occupancy theo `LaneId`** (mỗi làn giữ danh sách xe đã sắp theo `Distance`, chỉ kiểm tra xe phía trước cùng làn + đầu làn tiếp theo + `ConflictMask` trong nút giao) → nhanh hơn, mượt hơn và **không còn bug teleport/giật khi chuyển ô**.
  - [x] V2 dùng một hàm `SampleVehiclePose` trên `LaneGraph.SampleLane` cho toàn bộ vai trò, CPU-skinning một dynamic mesh với `VehicleMeshFactory`. Việc gỡ `CurvedRoadMotion.cs` của v1 thuộc Bước 14.
  - [x] **Đỗ xe lề đường (`VehicleSystem.Parking.cs`):** Tạo các slot đỗ xe dọc theo đoạn thẳng/cong của `EdgeLane` (cách nút giao tối thiểu `6m`) thay vì 2 slot cố định/ô.
  - [x] **Xe buýt (`BusSchedule`):** Bến xe buýt neo bằng `(EdgeId, Distance, Side)`, tự động tạo đường cong tấp lề/vịnh đón khách theo tiếp tuyến đường.
- [x] Triển khai `TrafficLightRendererV2` và `TrafficSignalSystemV2` cho mạng đường v2:
  - [x] Bỏ giả định ngã tư vuông 2 trục `EastWest`/`NorthSouth`.
  - [x] Tại mỗi `RoadNode` có đèn, nhóm các nhánh vào không xung đột thành **N pha đèn (`Phase 0..N-1`)** (hỗ trợ ngã 3, ngã 4, ngã 5, pha rẽ trái riêng).
  - [x] Đặt cột đèn tự động tại góc vỉa hè bên phải của từng nhánh vào (`trim[i]`) quay mặt ngược chiều xe đến, và vẽ vạch dừng khớp `JunctionGeometry.StopLines`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo `Tests/XCity.Simulation.Tests/V2TrafficSignalTests.cs`:
  - [x] Test chia pha đèn cho ngã 3, ngã 4 chéo, ngã 5 không có 2 làn xung đột cùng xanh; giữ đúng pha vàng `0.5s` và toàn đỏ `1.0s`.
  - [x] Test xe bám đuôi giữ khoảng cách an toàn trên đường cong, dừng đúng vạch đèn đỏ, không va chạm xuyên nhau trong nút giao.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 11: `CitizenSystem` trên `SidewalkGraph` & nối lại Tàu / Cảng / Nông trại / Khẩn cấp / Âm thanh
- **Nhánh gợi ý:** `v2/p4-step11-citizens-and-logistics`
- **Phụ thuộc:** Bước 9, Bước 10.
- **Mục tiêu:** Hoàn tất chuyển đổi toàn bộ các agent còn lại sang không gian không lưới.

#### Thiết kế kỹ thuật & File cần sửa
- [x] Dùng `CitizenSimulationV2` và `CitizenRendererV2`:
  - [x] Người đi bộ chuyển từ `(Cell, InDir, OutDir, SideSign, T)` sang `(SidewalkEdgeId, Distance, Forward)` trên `SidewalkGraph`, đi qua `CrosswalkEdge` khi đèn đi bộ xanh.
  - [x] Giữ nguyên 18 archetype và CPU-skinning trong `CitizenMeshFactory.cs`.
  - [x] Khách công viên đi từ cổng công viên (nối vào `SidewalkGraph`) vào các waypoint trong đa giác công viên.
- [x] Nối lại các hệ thống đã chạy liên tục sẵn sang `EntityId` + `RoadAccessPoint`:
  - [x] **Đường sắt (`RailGraph`, `TrainSystem`, `RailCargoTrucks`, `RailYardForklifts`):** Đường ray chuyển sang `RailNode` + `RailEdge` (Cubic Bezier 3D giống `RoadNetworkV2`, giữ nguyên arc-length table & bogie sampling của `TrainSystem`!); `RailCargoTrucks` nhập chung vào `VehicleSystem` v2.
  - [x] **Cảng & Phà (`Harbors`, `PortYards`, `Ferries`, `WatercraftSystem`):** Bến cảng/phà đặt bám đường bờ liên tục (`ContinuousHeightmap`), đầu nối đường bộ dùng `RoadAccessPoint(EdgeId, t)`.
  - [x] **Nông trại (`Farms`, `FarmDeliveries`, `RiceTrucks`):** Chuyển `RiceTruckTrip` và `FarmShipment` sang tìm đường trên `LaneGraph` bằng `EntityId`.
  - [x] **Khẩn cấp (`EmergencyDispatch`, `HelicopterSystem`):** Điều động xe cứu hỏa/cứu thương/cảnh sát bằng `BuildingId` và A\* trên `LaneGraph`; trực thăng lấy trực tiếp `BuildingEntity.Position` & `Height`.
  - [x] **Âm thanh (`AudioSamplerV2` → `XCityAudioSystem`):** Lấy mẫu nguồn âm thanh quanh `_camTarget` bằng `SpatialHash2D.QueryRadius` thay vì duyệt ô lưới.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Test toàn bộ chuỗi logistics: Nông trại → Kho → Xay xát → Chợ; Nhà máy → Ga tàu/Cảng → Xuất khẩu; Cứu hỏa/Cấp cứu/Cảnh sát điều động & quay về gara.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

## PHA 5 — TIỆN ÍCH, KINH TẾ & QUẬN

### Bước 12: `UtilitiesV2`, `TrafficCalculation` trên đồ thị đường & Quận đa giác
- **Nhánh gợi ý:** `v2/p5-step12-utilities-economy-districts`
- **Phụ thuộc:** Bước 8, Bước 9.
- **Mục tiêu:** Chuyển toàn bộ simulation kinh tế, tiện ích, giao thông tổng thể và quận sang `EntityId` + đồ thị `RoadNode/RoadEdge` (tái sử dụng các quy chuẩn điện, nước và công thức dùng chung của V1).

#### Thiết kế kỹ thuật & File cần sửa
- [x] **Tiện ích (`UtilitiesV2`):**
  - [x] Mỗi `RoadEdge` (trừ cao tốc và nhánh cao tốc) đóng vai trò dẫn điện/nước/nước thải; thành phần liên thông (`NetworkId`) tính bằng Union-Find trực tiếp trên `RoadNode`.
  - [x] Giữ nguyên toàn bộ `UtilityCatalog`: đơn vị **`kW`/`MW`** và **`m³/h`**, phụ tải biến thiên theo khung giờ 24h (`HourlyPowerPercent`/`HourlyWaterPercent`), `WindPlant` ăn theo độ cao `ContinuousHeightmap.SampleHeight`, trạm bơm không tự ăn nước sạch, và **4 tầng ưu tiên cắt tải** (Hạ tầng nước → Dịch vụ → Dân cư → Thương mại/Công nghiệp).
  - [x] Bỏ hoàn toàn 4 mảng `bool[262144]` (`_powered`, `_watered`, `_sewered`, `_dirtyWater`) — lưu trực tiếp cờ trạng thái trên `BuildingEntity`.
- [x] **Mô phỏng giao thông tổng thể (`TrafficCalculation`):**
  - [x] Chạy Dijkstra 2 pass trực tiếp trên `RoadNode / RoadEdge` (gom điểm phát và đến trong cụm `32m × 32m` nếu > 2.000 node, vẫn hỗ trợ `Task.Run` bất đồng bộ + stale discard theo `RoadNetworkV2.Version`).
  - [x] Tải trọng lưu trực tiếp trên `RoadEdge.TrafficLoad` (dùng cho tốc độ xe và cung cấp dữ liệu cho lớp phủ).
- [x] **Phủ dịch vụ, Rác, Giá đất, Ô nhiễm & Quận:**
  - [x] Phủ dịch vụ (`Education`, `Health`, `Police`, `Fire`, `Park`) và `Garbage` tính theo khoảng cách thực trên `RoadNetworkV2` / `SpatialHash2D` tới từng `BuildingEntity`.
  - [x] **Quận (`Districts`):** Chuyển từ `_districtGrid[262144]` sang **đa giác tự do (`DistrictPolygon`)** với kiểm tra `PointInPolygon` (cache `DistrictId` trên `BuildingEntity`, chỉ cập nhật khi sửa ranh giới quận).
  - [x] **Trường vô hướng (Scalar Fields):** Giá đất, ô nhiễm không khí, tiếng ồn, ô nhiễm sông lưu trên lưới trường thưa `128×128` với nội suy song tuyến tại vị trí `BuildingEntity.Position`.
- [x] **Kinh tế, Ngân sách, Dân số & Học vấn:** Dùng `BudgetReport`, bảng thuế, phân nhóm độ tuổi và cờ chính sách của V1. Tính tăng trưởng, việc làm và học vấn từ dữ liệu V2 theo thứ tự `EntityId` để bảo toàn tính tất định của PRNG `_randomState`.

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Tạo/cập nhật kịch bản kinh tế 2.000–4.000 tick (`Starter`, `Growth`, `Metropolis`) trên kiến trúc v2:
  - [x] Không phá sản, `UnpoweredZones == 0`, kiểm toán tiền mặt khớp từng đồng (`startingCash + operatingResult - capex == Money`).
  - [x] Dân số `Metropolis` tăng trưởng ổn định, happiness `>= 60`, phụ tải 24h và phân tầng ưu tiên điện/nước hoạt động chuẩn.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

## PHA 6 — SAVE V2, UI & CHỐT PHÁT HÀNH

### Bước 13: `CitySnapshotV2`, cập nhật `XCityBootstrap` & tái sinh thành phố mẫu
- **Nhánh gợi ý:** `v2/p6-step13-save-v2-and-ui`
- **Phụ thuộc:** Bước 6, Bước 8, Bước 10, Bước 11, Bước 12.
- **Mục tiêu:** Hoàn thiện trải nghiệm chơi đầu–cuối trên UI mobile, định dạng lưu trữ v2 sạch và thành phố mẫu v2 không lưới.

#### Thiết kế kỹ thuật & File cần tạo/sửa
- [x] Tạo `Assets/Scripts/Simulation/V2/CitySnapshotV2.cs` (+ `.meta`):
  - [x] Đánh dấu `FormatVersion = 2` trong header `CitySaveSummary` (tách biệt rõ với save v1, báo rõ tương thích trong `MainMenu` thay vì load lỗi).
  - [x] Lưu: `MapSpec`, `HeightDeltas[]`, `SavedRoadNode[]`, `SavedRoadEdge[]`, `SavedZoneStrip[]`, `SavedBuildingEntity[]`, `SavedDistrictPolygon[]`, `SavedTransitRoute[]`, `SavedPolicy[]`, `Statistics`, `RandomState`, `TickCount`, `Money`.
  - [x] Kiểm tra tương thích tuyệt đối với `UnityEngine.JsonUtility` (chuẩn hóa mảng rỗng `[]` và chuỗi `""`).
- [x] Cập nhật `XCityBootstrap` (các file partial liên quan):
  - [x] Bỏ `TryGetCell` dựa trên lưới ô vuông; chuyển toàn bộ picking sang **raycast mặt phẳng địa hình `ContinuousHeightmap`** + truy vấn `SpatialHash2D` chọn trực tiếp `RoadEdge`, `RoadNode`, `BuildingEntity`, `ZoneSlot`.
  - [x] Nâng cấp `XCityBootstrap.RoadTaps.cs` & `BuildReview.cs`: kéo đường cong/thẳng/nâng-hạ độ cao (nút `PgUp/PgDn` hoặc slider cao độ trên mobile để vẽ cầu vượt/hầm bất kỳ ở đâu!), hiện hướng dẫn snap 90°/song song, preview ghost 3D thật từ `JunctionSolver` + `RoadRibbonRenderer`.
  - [x] Nâng cấp `XCityBootstrap.DeepZoning.cs`, `Districts.cs` (vẽ cọ đa giác quận), `Terraform.cs` (cọ nâng/hạ/san phẳng/làm mượt liên tục theo mét thay vì 4 bậc cứng), `InfoView.cs` (bấm chọn trực tiếp công trình/đoạn đường theo `EntityId`).
  - [x] Giữ nguyên toàn bộ `UiTheme`, `UiKit`, `BuildBar`, `TopBar`, `Settings`, `Budget`, `Statistics`, `CameraTouch`, `CameraJoystick`.
- [x] Tạo `XCityPreviewCityV2` và tái sinh `Assets/Resources/XCityDemoCity.json` theo định dạng v2 (10.000+ dân, đủ mọi `BuildingModel`, đường cong mượt, nút giao nhiều góc, cầu vượt, đường sắt, cảng, nông trại).

#### Kiểm chứng & Tiêu chí hoàn thành
- [x] Pass `UnityJsonSaveTests` v2 cho thành phố rỗng, thành phố phức tạp và `XCityDemoCity.json` (round-trip 0 sai lệch, khôi phục `.bak` khi file hỏng).
- [x] Kiểm tra thủ công/headless toàn bộ luồng UI trên cả tỷ lệ màn hình Phone và Tablet.
- [x] Chạy pass `verify-unity-meta.py`, `dotnet test`, `XCity.CompileCheck`.

---

### Bước 14: Gỡ bỏ hoàn toàn code lưới v1, cập nhật CI/Evidence & nghiệm thu APK/IPA
- **Nhánh gợi ý:** `v2/p6-step14-cleanup-and-release`
- **Phụ thuộc:** Bước 13.
- **Mục tiêu:** Dọn sạch toàn bộ nợ kỹ thuật lưới ô vuông cũ, chuẩn hóa bộ test & CI và xác nhận build phát hành trên cả iOS lẫn Android.

#### Các PR của Bước 14

- [x] **14.1** — Tích hợp V2 vào menu, benchmark và bảo toàn kiểu dữ liệu lưu với `link.xml`.
- [x] **14.2** — Tách quy tắc mô phỏng dùng chung và đổi dữ liệu đầu vào của V2.
- [ ] **14.3** — Tách mesh factory khỏi mô phỏng V1 và đối chiếu ảnh trước/sau.
- [ ] **14.4** — Chuyển công cụ và bảng trong bootstrap sang V2. Anh NiK duyệt danh sách công cụ V2 chưa hỗ trợ trước khi gộp.
- [ ] **14.5** — Xóa mô phỏng, renderer và test V1 theo bảng đối chiếu. Giữ nhận diện save V1.
- [ ] **14.6** — Kiểm chứng CI, APK/IPA và kiểm thử trên thiết bị thật.

#### Danh sách dọn dẹp & nghiệm thu
- [ ] **Xóa bỏ toàn bộ mã lưới v1 đã được thay thế** (kèm xóa sạch `.meta` tương ứng, không để orphan `.meta`):
  - [ ] `_cells[GridSize, GridSize]`, `CellIndex`, 10+ mảng `262.144` trong `CitySimulation.cs`.
  - [ ] `RoadGraph.cs` (4-bit), `CitySimulation.RoadSegments.cs` (`RasterizeSegment`), `RoadCurveGeometry.cs` (Hermite `Correction`), `StreetJunctionSurface.cs`, `StreetJunctionMotion.cs`, `CurvedRoadMotion.cs`, `CitySimulation.Avenues.cs`, `CitySimulation.Overpasses.cs`, `CitySimulation.Sidewalks.cs` (ô lưới).
  - [ ] `FitRoadFacing` & `StretchHorizontal` hack trong `MeshBuilder.cs` / `BuildingChunkRenderer.cs`.
  - [ ] Các file test v1 đã lỗi thời và thay thế bằng bộ test v2 tương ứng trong `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.
- [ ] **Kiểm tra hiệu năng & bộ nhớ (thay thế `UtilityPerfTests`):**
  - [ ] Benchmark thành phố v2 lớn (≥ 50.000 dân, hàng nghìn `RoadEdge` và `BuildingEntity`): đo thời gian `Tick()`, A\* `LaneGraph`, `RefreshPower()`, `SpatialHash2D`, kiểm soát GC allocation và khóa Golden Hash FNV-1a v2.
- [ ] **Cập nhật CI/CD & Visual Evidence:**
  - [ ] Kiểm tra `Assets/link.xml` bảo đảm IL2CPP không strip các kiểu cần thiết.
  - [ ] Cập nhật `simulation-tests.yml`, `unity-runtime-build.yml`, `free-street-evidence.yml`, `terrain-evidence.yml`, `build-card-art.yml`.
  - [ ] Chạy và xác nhận **XANH 100%** trên GitHub Actions:
    - [ ] `XCity Simulation Tests` (`verify-unity-meta.py` + `dotnet test` + `CompileCheck` thường & `CapturePreview=true`)
    - [ ] `Compile Editor, packages and runtime in Unity 2022.3` (không rò rỉ `CapturePreviewShots`)
    - [ ] `Build XCity Android (.apk)` (verify `arm64-v8a`, `apksigner`, không chứa `XCityOpeningFrames.zip`)
    - [ ] `Build XCity iOS (.ipa)` (verify `arm64`, `CFBundleIdentifier`, `CADisableMinimumFrameDurationOnPhone`, không chứa `XCityOpeningFrames.zip`)
- [ ] Sẵn sàng mở PR gộp `v2/gridless` → `main` (hoặc cắt tag phát hành `v2.0.0demo`).
