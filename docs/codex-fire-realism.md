# Làm lại hoạt ảnh cháy và chữa cháy cho thật

Mục tiêu: đám cháy công trình, xe cứu hoả và máy bay chữa cháy trông và chuyển động như thật, mà vẫn chạy mượt trên iOS/Android tầm trung.

Hiện tại `CityEmergencySystem.BuildFireMesh` vẽ lửa bằng 7 hình nón và khói bằng 4 khối hộp. Tia nước của xe và trực thăng là 9 khối hộp chạy theo đường cong. Không có hơi nước, không có muội đen, cường độ lửa không phản ứng với nước.

## Quy tắc chung (cả 3 việc)

- **Chỉ đổi phần hiển thị.** Không sửa `Assets/Scripts/Simulation/**`: thời gian cháy, điều xe, điều trực thăng giữ nguyên để mô phỏng vẫn deterministic và save V2 không đổi.
- **Built-in Render Pipeline, mọi thứ dựng từ code.** Dùng `ParticleSystem` + texture sinh bằng code (`Texture2D` tạo lúc chạy, cache tĩnh). Shader mới đặt trong `Assets/Resources/` và nạp bằng `Resources.Load<Shader>` như `WeatherSystem` nạp `XCityRainStreak`. Không dùng `Shader.Find` (bị lược khỏi bản build).
- **Ngân sách mobile:** mỗi đám cháy gần camera tối đa ~250 hạt tổng (lửa + khói + tàn lửa + hơi nước), ở xa chỉ còn cột khói rẻ tiền; quá 1200 m không vẽ. Không đổ bóng từ hạt. `Update`/`Draw` mỗi khung hình 0-alloc (không `new`, không LINQ); tạo `GameObject`/`ParticleSystem` theo pool, không tạo/hủy mỗi đám cháy.
- **Không ngẫu nhiên trôi nổi:** biến thiên dùng hàm băm theo `EntityId` + thời gian, không dùng `UnityEngine.Random`.
- File có cả `using UnityEngine;` và `using XCity.V2;` phải có `using EntityId = XCity.V2.EntityId;`.
- Mỗi file mới trong `Assets/` cần `.meta` với GUID mới, duy nhất.
- Không commit, không push. Để thay đổi trong cây làm việc; người điều phối sẽ xem rồi commit.

## Hợp đồng chung (đã có sẵn trên nhánh gốc)

`CityEmergencySystem` có hàm:

```csharp
internal void ApplyWater(EntityId site, Vector3 worldHit, float strength)
```

- Xe cứu hoả và trực thăng gọi hàm này **mỗi khung hình** khi tia nước đang chạm công trình đang cháy. `worldHit` là điểm nước rơi (toạ độ thế giới), `strength` từ 0 đến 1 (1 = vòi rồng xe thang hoặc một lần thả nước của trực thăng).
- Việc A cài đặt phần thân hàm: sinh hơi nước trắng ở `worldHit`, làm lửa quanh đó tạm lụi đi. Chỉ là hiển thị, không đổi thời gian cháy trong mô phỏng.
- Việc B và C chỉ gọi hàm, không sửa `CityEmergencySystem.cs`.

## Phân chia file (để 3 việc không đụng nhau)

| Việc | Sở hữu | Được sửa thêm |
|---|---|---|
| A. Lửa, khói, hơi nước | `CityEmergencySystem.cs`, file mới `FireVfx*.cs`, shader/texture lửa | — |
| B. Xe cứu hoả | file mới `FireEngineOperations*.cs` | `CityWorldV2.cs`: chỉ thêm dòng tạo, `Update`, `Draw`, `Dispose` cho hệ thống mới |
| C. Máy bay chữa cháy | `HelicopterSystem.cs`, file mới `AirTanker*.cs` | `CityWorldV2.cs`: chỉ thêm dòng tạo, `Update`, `Draw`, `Dispose` cho hệ thống mới |

Việc A xoá luôn phần vẽ tia nước cũ (hai vòng lặp 9 khối hộp trong `BuildFireMesh`) vì B và C thay thế chúng.

## Việc A: lửa, khói, hơi nước

1. **Các giai đoạn cháy** theo tiến độ đã có (`_remaining / BaseFireDuration`, `FireWorkRemaining`): bén lửa (khói xám mỏng từ một cửa sổ) → cháy lan (lửa trào ra nhiều cửa sổ tầng trên, khói đen dày) → cháy lớn (lửa phủ mái, cột khói cao) → đang dập (lửa thấp dần, khói chuyển xám rồi trắng do hơi nước) → âm ỉ (vài sợi khói trắng, không còn lửa).
2. **Lửa:** hạt billboard dùng texture lửa sinh bằng code (sprite sheet 4×4 khung nhiễu), blend cộng màu, màu đi từ vàng trắng ở gốc → cam → đỏ sẫm, bay lên và thu nhỏ. Lửa trào ra từ cửa sổ theo các mặt của khối công trình (dùng chiều cao và footprint công trình), không chỉ trên mái.
3. **Khói:** hạt lớn alpha blend, nở to và chậm dần khi lên cao, bị gió đẩy lệch (lấy hướng gió từ `WeatherSystem` nếu có, không có thì hằng số), màu đen khi cháy mạnh, xám/trắng khi đang dập.
4. **Tàn lửa:** vài chục đốm sáng nhỏ bay lên xoáy, chỉ khi ở gần.
5. **Ánh sáng:** một `Light` point màu cam nhấp nháy cho đám cháy gần nhất (pool 1–2 đèn), cửa sổ cháy phát sáng.
6. **Muội đen:** mặt công trình quanh cửa sổ cháy tối dần theo thời gian cháy (lớp phủ mesh mỏng hoặc tint), giữ lại vài phút sau khi tắt.
7. **`ApplyWater`:** hơi nước trắng bốc lên dày ở điểm nước chạm, lửa trong bán kính ~6 m lụi xuống trong lúc có nước.
8. LOD theo khoảng cách: gần đủ hiệu ứng; xa (> `detailDistance`) chỉ cột khói + chút lửa.

## Việc B: xe cứu hoả

1. **Khi xe đến hiện trường** (`Response.OnScene`, `Service == Fire`): xe đỗ, chân chống thuỷ lực bung ra hai bên (~2 giây), đèn ưu tiên đỏ xanh nhấp nháy.
2. **Thang/cần vươn** cho công trình cao (> ~12 m): cần thang nâng lên, xoay về phía đám cháy, duỗi dài tới gần tầng cháy, đầu thang có lăng giá phun nước. Công trình thấp: lính cứu hoả kéo vòi từ xe tới cửa và phun lăng cầm tay.
3. **Tia nước:** hạt kéo dài (stretch) bay theo quỹ đạo đạn đạo thật (có trọng lực), tia chụm ở đầu lăng rồi tơi dần thành bụi nước, có rung nhẹ theo thời gian. Mỗi khung hình tính điểm rơi trên mặt công trình và gọi `ApplyWater(site, hit, strength)`.
4. **Lính cứu hoả:** 2–4 người đứng tại vị trí (vận hành bơm, cầm lăng), không đi qua lại liên tục như hiện nay.
5. **Khi xong:** tắt nước, thu thang, thu chân chống, rồi mới cho xe chạy (nếu mô phỏng cho xe đi ngay thì thu nhanh trong 1–2 giây cuối của `Response.Timer`).
6. Lấy vị trí và hướng xe đúng như `VehicleRendererV2` vẽ để thang gắn khớp vào thân xe.

## Việc C: máy bay chữa cháy

1. **Trực thăng** (`HelicopterSystem`, vai `HeliRole.FireRescue`): thay bình nước dưới bụng bằng **gầu treo** (gầu vải đỏ trên dây cáp ~15 m, đung đưa theo quán tính).
2. **Lấy nước:** trước khi tới đám cháy, nếu có mặt nước trong bán kính hợp lý (sông, hồ, nguồn nước đã đặt) thì bay tới, hạ thấp, nhúng gầu (bọt nước bắn, vệt sóng tròn), bay lên với gầu nặng và nước nhỏ giọt. Không có nước gần thì dùng bể nước ở trạm.
3. **Thả nước:** bay chậm ngang qua đám cháy ở độ cao thấp, mở gầu: một màn nước rơi xuống tơi dần thành mưa, gọi `ApplyWater` khi màn nước chạm công trình, rồi vòng lại lấy nước tiếp. Rotor tạo bụi nước/khói bị thổi bạt khi bay thấp.
4. **Máy bay cánh cố định thả nước** (chỉ cho cháy thảm hoạ do `TriggerDisasterFire`): một máy bay chữa cháy hai động cơ cánh cao bay vào thấp, thả một vệt nước dài theo đường bay qua đám cháy, rồi bay đi khỏi bản đồ. Chỉ là hiển thị, không cần mô phỏng sân bay; quỹ đạo tính từ vị trí đám cháy và một hướng tiếp cận cố định theo `EntityId`.
5. Mesh mới dựng bằng code theo kiểu `AircraftSystem` (một draw call, màu theo đỉnh).

## Kiểm tra trước khi giao lại

Chạy từ thư mục gốc của worktree:

```bash
python .github/scripts/verify-unity-meta.py
dotnet build Tests/XCity.CompileCheck --no-incremental
dotnet build Tests/XCity.CompileCheck --no-incremental -p:CapturePreview=true
dotnet test Tests/XCity.Simulation.Tests
```

Cuối cùng in ra: danh sách file đã sửa/thêm, kết quả 4 lệnh trên, và những gì chưa kiểm tra được (vd chưa xem trên máy thật).
