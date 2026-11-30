# Codex: xe giao hàng cho chợ và xe container chạy theo nhiệm vụ (bước 2)

Nhánh: `codex/freight-missions`. **Làm song song với bước 1** (`codex/emergency-dispatch`, prompt `docs/codex-emergency-dispatch.md`), nên phải giữ hai bên tách nhau: xem mục "Làm song song" ở cuối.

## Hiện trạng (main)
- **Mô phỏng hàng hóa** (`CitySimulation.Cargo.cs`):
  - luồng xe tính hàng đi từ khu công nghiệp tới thương mại theo đường bộ (`AddCargoFlow`, `MaxCommuteCost`);
  - cửa hàng thiếu hàng thì `NeedsCargoDelivery(x, z)` trả về true;
  - nhà máy không xuất được hàng thì `CannotShipCargo`.
- **Xe tải hàng trên màn hình hiện là xe ngẫu nhiên:** trong `VehicleSystem.TrySpawn`, khoảng dòng 1244, `GetCargoExits(cell, out truckShare)` quyết định một tỉ lệ xe thường thành xe tải (`CarriesCargo`). Xe đi tới `CargoMaxRoadTiles` rồi hết chuyến, **không có điểm đến thật**.
- **Đã chạy theo nhiệm vụ (giữ nguyên, dùng làm mẫu):**
  - `VehicleSystem.FarmDeliveries.cs`: xe nông sản đi trang trại → kho → chợ (#78), giới hạn `_farmTruckLimit`;
  - `RailCargoTrucks.cs`: chặng xe tải ở hai đầu tuyến tàu hàng, `MaxTrucks = 20`;
  - `VehicleSystem.Garbage.cs`: xe rác.
- **Cảng và bãi container** (`CitySimulation.PortYards.cs`, `CitySimulation.Harbors.cs`):
  - `HasPortYards(lot)`, `PortYardInventory(lot)` trả về (nhập, xuất, sức chứa);
  - cần trục bốc dỡ dùng `PortCargoTransfer.cs`.
- **Tìm đường:** `RoadGraph.TryFindPath`. Lối ra đường của công trình: `BuildingAccessRoad`.

## Việc cần làm

### 1. Xe giao hàng cho chợ và cửa hàng
- Chỉ chạy khi **cửa hàng hoặc chợ thật sự cần nhập hàng**: `NeedsCargoDelivery` là true, hoặc lô hàng mà mô phỏng đã gán cho cửa hàng đó trong lượt.
- **Điểm xuất phát**, theo thứ tự ưu tiên:
  1. kho nông sản (`FarmWarehouse`), chỉ khi cửa hàng là chợ;
  2. nhà máy hoặc xưởng công nghiệp mà mô phỏng đã gán lô hàng;
  3. bãi container của cảng, nếu kho nhập còn hàng.
- Xe chạy theo tuyến `TryFindPath` thật **tới đúng lối vào cửa hàng**, dừng khoảng 5 giây để dỡ hàng, rồi về điểm xuất phát.
- **Nguồn hàng ngoài map:** chưa làm ở bước này. Để một chỗ chờ rõ ràng (ví dụ `enum FreightSource { Warehouse, Industry, PortYard, OffMap }`); bước 4 sẽ bật `OffMap` khi có cao tốc.

### 2. Xe container
- Chạy khi có **lô hàng cần chở** giữa bãi container cảng và khu công nghiệp hoặc thương mại.
  - Hàng nhập: bãi cảng → nơi nhận.
  - Hàng xuất: nhà máy → bãi cảng.
- Số chuyến bám theo thay đổi thật của `PortYardInventory`: kho nhập giảm thì có xe chở đi, kho xuất tăng thì có xe chở tới.
- Xe container có mẫu riêng: đầu kéo cộng một container 40 feet. Nếu đã có mẫu xe tải hàng thì dùng lại và thêm thùng container.
- **Ga hàng đường sắt:** chưa có bãi container nên **không làm** ở bước này. Phần đó ở R2 trong `docs/codex-rail-upgrade.md`.

### 3. Bỏ xe tải ngẫu nhiên
Trong `TrySpawn`, bỏ việc biến xe thường thành xe tải theo `truckShare`. Từ giờ xe tải hàng chỉ xuất hiện theo nhiệm vụ của mục 1 và 2. Xe nông sản, xe rác, xe hàng đường sắt **giữ nguyên**.

### 4. Khi đường bị đứt
Giống bước 1:
- chuyến chưa xuất phát thì chờ tới khi có tuyến;
- xe đang chạy thì tìm tuyến mới; không được thì về điểm xuất phát; vẫn không được thì dừng ở ô đường hợp lệ và chờ.

**Xe đang được theo dõi** giữ nguyên `Id`. Hết nhiệm vụ thì chạy về điểm xuất phát, camera theo tới khi xe tới nơi. Chỉ xe đang theo dõi được giữ lại; các xe khác trả về pool.

## Giới hạn số xe (chung với bước 1, cho iPhone 11)
| Loại | Tối đa đang hiện |
|---|---|
| Xe khẩn cấp (bước 1) | 12 |
| **Xe giao hàng + xe container (bước 2)** | **16** |
| Xe nông sản | giữ `_farmTruckLimit` như hiện nay |
| Xe hàng đường sắt | giữ `MaxTrucks = 20` như hiện nay |

Quá giới hạn thì chuyến mới chờ. Chuyến chờ lâu nhất được đi trước.

## Ràng buộc
- **Golden `UtilityPerfTests` không đổi.** Không sửa luật mô phỏng hàng hóa; xe chỉ hiển thị cái mô phỏng đã tính.
- Phần chọn chuyến và hàng đợi **viết C# thuần, không dùng `UnityEngine`**, đặt trong file riêng (ví dụ `FreightMissionQueue.cs`). Thêm file vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj`.
- **Không cấp phát bộ nhớ trong mỗi khung hình.** Tìm đường chỉ chạy khi tạo chuyến hoặc khi đường đổi. Dùng pool cho xe.
- **Save:** không lưu xe hay chuyến. Không đổi `CurrentSchemaVersion`.
- Chữ giao diện (trạng thái xe khi theo dõi, ví dụ "Chở hàng tới chợ", "Chở container về cảng") bằng tiếng Việt, đặt trong `UiText.cs`.

## Test bắt buộc (cho phần C# thuần)
- Cửa hàng không thiếu hàng thì không có chuyến. Cửa hàng thiếu hàng thì có đúng một chuyến tới đúng cửa hàng đó.
- Chợ ưu tiên lấy hàng từ kho nông sản. Không có kho thì lấy từ khu công nghiệp.
- Kho nhập của cảng giảm 2 container thì có 2 chuyến xe container rời cảng.
- Quá 16 xe thì chuyến mới vào hàng chờ, và chuyến chờ lâu nhất đi trước.
- Đứt đường trước khi xuất phát: chuyến chờ, nối đường lại thì xe đi. Đứt khi đang chạy: tìm tuyến khác, không được thì về, vẫn không được thì dừng.
- Xe được đánh dấu "đang theo dõi" không bị trả vào pool khi hết nhiệm vụ.
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```

## Làm song song với bước 1
- Code của bước này đặt trong **file riêng**: `VehicleSystem.Deliveries.cs` và `FreightMissionQueue.cs`. **Không sửa** `CityEmergencySystem.cs` hay các file `*Emergency*`.
- Trong `VehicleSystem.cs` chỉ sửa hai chỗ:
  - thêm **một dòng** gọi `UpdateFreightMissions(dt)` trong `Update`, cạnh `UpdateFarmTrucks(dt)`;
  - bỏ nhánh `truckShare` trong `TrySpawn`.
- PR nào gộp sau thì ghép `main` vào rồi chạy lại test. Không ghi đè phần của bước kia.

## Mô tả PR cần có
- Ảnh từ workflow preview: một xe giao hàng dừng trước chợ, và một xe container rời bãi cảng.
- Ghi rõ những gì **chưa kiểm tra**, ví dụ FPS trên máy thật.

## Không làm
- Không làm nguồn hàng ngoài map. Đó là bước 4.
- Không làm xe container ở ga tàu. Cần R2 của đường sắt trước.
- Không sửa xe nông sản, xe rác hay xe hàng đường sắt.
- Không đổi luật mô phỏng hàng hóa.
