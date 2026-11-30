# Codex: xe khẩn cấp chạy theo nhiệm vụ (bước 1)

Nhánh: `codex/emergency-dispatch`. Đây là bước 1 trong lộ trình Anh NiK đã chốt:
1. xe khẩn cấp;
2. xe giao hàng chợ và xe container;
3. cao tốc;
4. di cư và hàng ngoài map;
5. cao tốc trên cao;
6. xe nâng ở ga hàng.

## Hiện trạng (main)
- **`CityEmergencySystem.cs`:**
  - chỉ có **cháy nhà**: mỗi 6 phút game thử một lần, chọn ô trong vùng camera đang nhìn;
  - nhà có vùng phủ cứu hỏa thì 90% không cháy;
  - lửa tắt nhanh hơn khi có xe cứu hỏa ở gần (`NotifyResponderNear`) hoặc trực thăng (`NotifyAirResponder`).
- **`VehicleSystem.cs`:**
  - xe có đèn ưu tiên đang được **sinh ngẫu nhiên** như xe thường (`TrySpawn(dispatchEmergency)` với `PickEmergency`), chạy lang thang;
  - xe cứu hỏa chỉ "rẽ về phía" đám cháy (`ChooseOutDir`), không có điểm xuất phát hay tuyến thật;
  - mỗi xe có `Id` cố định, dùng cho chế độ theo dõi (`TryGetVehicleFocus`, `VehicleIdAt`);
  - còi xe chọn theo màu đèn.
- **`HelicopterSystem.cs`:** điều trực thăng từ công trình có bãi đáp (`HasHelipad`, hạng ≥ 2) tới đám cháy.
- **Hạng công trình (`ServiceCatalog.CivicTier`):**

  | Hạng | Công an | Y tế | Cứu hỏa |
  |---|---|---|---|
  | 1 | `PolicePost` | `Clinic` | `FireStationSmall` |
  | 2 | `PoliceStation` | `Hospital` | `FireStation` |
  | 3 | `ProvincialPolice` | `ProvincialHospital` | `ProvincialFireStation` |

- **Tìm đường:** `RoadGraph.TryFindPath(startX, startZ, goalX, goalZ, route, ...)`.
- **Lối ra đường của công trình:** `CitySimulation.BuildingAccessRoad(x, z)`.

## Việc cần làm

### 1. Sự cố
Giữ cháy nhà như hiện nay. Thêm hai loại sự cố:
- **Cấp cứu:** chọn ngẫu nhiên một nhà dân hoặc nơi làm việc có lối ra đường. Sự cố kết thúc khi xe cứu thương tới, dừng khoảng 10 giây, rồi chở bệnh nhân về đúng **bệnh viện hoặc phòng khám** gần nhất có tuyến.
- **Báo công an:** chọn ngẫu nhiên một công trình thương mại hoặc công nghiệp có lối ra đường. Xe công an tới hiện trường, dừng khoảng 15 giây, rồi quay về đơn vị.

Tần suất mỗi loại sự cố tối đa **một lần mỗi 3–6 phút game**. Ô có vùng phủ của dịch vụ tương ứng thì ít bị hơn, giống luật cháy hiện có. Đây chỉ là lớp **hình ảnh**: không đổi dân số, tiền, hài lòng hay giá đất.

### 2. Đội xe theo công trình
Số xe tối đa của mỗi công trình:

| | Hạng 1 | Hạng 2 | Hạng 3 |
|---|---|---|---|
| Công an | 2 | 4 | 8 |
| Cứu thương | 1 | 3 | 6 |
| Cứu hỏa | 1 | 3 | 6 |

- Mỗi công trình có danh sách xe với 4 trạng thái: **ở bãi**, **đang đi**, **ở hiện trường**, **đang về**.
- Xe ở bãi thì không vẽ. Không giữ đối tượng cho xe không chạy; dùng pool.
- Phá công trình thì xe của nó chạy nốt nhiệm vụ đang làm, xong thì biến mất ở điểm dừng hợp lệ gần nhất.

### 3. Điều xe
- **Cháy và cấp cứu:** chỉ điều xe khi có sự cố. Chọn **xe rảnh có thời gian tới hiện trường ngắn nhất**, tính theo chiều dài tuyến `TryFindPath` từ lối ra của công trình, không tính theo đường chim bay.
- **Chi viện cháy:** đám cháy ở công trình công nghiệp hoặc nhà cao (`Height` ≥ 4) gọi **2 xe**, các đám cháy khác gọi 1 xe. Xe thứ hai lấy từ đơn vị có thời gian tới ngắn nhất, có thể khác đơn vị với xe đầu.
- **Công an:**
  - đơn vị nào đang có xe rảnh thì cho tối đa **một nửa số xe** (làm tròn lên) đi **tuần tra**: chạy vòng ngẫu nhiên trong bán kính phủ của đơn vị rồi về;
  - khi có sự cố, ưu tiên xe đang tuần tra gần nhất, sau đó mới tới xe ở bãi.
- **Không có xe rảnh hoặc không có tuyến** thì sự cố chờ. Có xe rảnh hoặc có tuyến thì điều ngay.
- Xe đang làm nhiệm vụ bật đèn và còi như hiện nay. Xe đang về hoặc đang tuần tra tắt còi, vẫn bật đèn chớp nhẹ.
- **Xe cứu hỏa thật sự dập lửa:** chỉ khi xe **tới đúng ô cạnh đám cháy** mới tính là đã tới (`NotifyResponderNear`), thay cho cách "chạy gần là được" hiện nay.

### 4. Khi đường bị đứt
- Chuyến **chưa xuất phát** thì chờ tới khi có tuyến hợp lệ.
- Xe **đang chạy** mà tuyến bị cắt thì tìm tuyến mới tới hiện trường. Nếu không còn tuyến tới hiện trường thì tìm đường về đơn vị. Nếu cả hai đều không được thì dừng ở ô đường hợp lệ gần nhất, chờ đường thông rồi tìm lại.
- **Xe đang được theo dõi** (chế độ theo dõi):
  - giữ nguyên `Id`;
  - hết nhiệm vụ thì chạy về bãi, camera theo tới khi xe vào bãi;
  - nếu xe không về được thì dừng ở ô đường hợp lệ;
  - **chỉ xe đang theo dõi được giữ lại**. Xe khác hết nhiệm vụ thì về bãi và trả vào pool như bình thường.

### 5. Bỏ xe khẩn cấp lang thang
Bỏ phần sinh ngẫu nhiên xe khẩn cấp trong `TrySpawn(dispatchEmergency)`. Từ giờ xe khẩn cấp **chỉ** xuất hiện theo nhiệm vụ.

## Ràng buộc
- **Golden `UtilityPerfTests` không đổi.** Không sửa luật mô phỏng; sự cố và điều xe chỉ là hình ảnh.
- **Bộ điều xe viết C# thuần, không dùng `UnityEngine`**, đặt trong file riêng (ví dụ `EmergencyDispatch.cs`). Thêm file vào `Tests/XCity.Simulation.Tests/XCity.Simulation.Tests.csproj` theo mẫu các dòng `Compile Include` sẵn có, để test được.
- **Không cấp phát bộ nhớ trong mỗi khung hình:** dùng pool cho xe và list tái sử dụng cho tuyến. Tìm đường chỉ chạy khi điều xe hoặc khi đường đổi, **không chạy mỗi khung hình**.
- **iPhone 11:** tổng số xe khẩn cấp đang hiện tối đa **12**. Quá mức đó thì chuyến mới chờ.
- **Save:** không lưu sự cố hay xe. Tải save thì mọi xe về bãi. Không đổi `CurrentSchemaVersion`.
- Chữ giao diện, nếu có (ví dụ trạng thái xe khi theo dõi: "Đang tới hiện trường", "Đang về đơn vị"), bằng tiếng Việt, đặt trong `UiText.cs`.

## Test bắt buộc (xUnit, cho bộ điều xe C# thuần)
- Số xe tối đa đúng theo bảng hạng 1/2/3 của từng loại.
- Có hai đơn vị: chọn xe có **tuyến ngắn hơn**, không chọn xe gần hơn theo đường chim bay. Ví dụ đơn vị bên kia sông, gần theo khoảng cách nhưng phải đi vòng.
- Không có xe rảnh thì sự cố chờ; có xe về bãi thì sự cố được điều ngay.
- Đám cháy công nghiệp gọi 2 xe từ hai đơn vị khi đơn vị gần nhất chỉ có 1 xe.
- Đứt đường lúc xe đang chạy: xe tìm tuyến mới. Không còn tuyến thì về đơn vị. Không về được thì dừng.
- Đứt đường trước khi xuất phát: chuyến chờ, nối đường lại thì xe đi.
- Công an: tối đa một nửa số xe đi tuần, có sự cố thì xe tuần gần nhất nhận.
- Xe được đánh dấu "đang theo dõi" không bị trả vào pool khi hết nhiệm vụ.
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```

## Mô tả PR cần có
- Ảnh từ workflow preview: một đám cháy có 2 xe cứu hỏa tới, và một xe cứu thương đang chở bệnh nhân về bệnh viện.
- Ghi rõ những gì **chưa kiểm tra**, ví dụ FPS trên máy thật.

## Không làm
- Không thêm xe giao hàng chợ hay xe container. Đó là bước 2.
- Không cho xe khẩn cấp đi vào làn khẩn cấp của cao tốc. Cao tốc chưa có.
- Không đổi trực thăng, trừ khi cần để không trùng việc với xe cứu hỏa.
- Không thêm hậu quả lên mô phỏng (mất dân, mất tiền khi không cứu kịp). Muốn làm phần này thì cần thiết kế và đo kinh tế riêng.
