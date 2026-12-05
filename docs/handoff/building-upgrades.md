# Bàn giao: nâng cấp công trình và đội xe

Cập nhật 2026-12-05 05:20 UTC. Tài liệu:
- `docs/design-v2-campuses.md`: khuôn viên, ô mở rộng, bãi đáp trên mái.
- `docs/codex-v2-campus-extensions.md`: đợt 0+1.
- `docs/codex-v2-fleets.md`: đợt 2, đội xe, mục A–G.

## Tổng quan

| Phần | Nội dung | Tình trạng |
|---|---|---|
| Khuôn viên + ô mở rộng (đợt 0+1) | Công trình theo kích thước thật, ô mở rộng cố định, gara, nâng mái +1, thanh công suất | ✅ Đã gộp (#216) |
| Xe khẩn cấp khép kín (đợt 2, mục B) | Nhiều xe mỗi trạm, xe tấp lề tại hiện trường, cứu thương ghé bệnh viện, chi viện cháy 2 xe | ✅ Đã gộp (#217) |
| Đường bị cắt (mục D) | Chờ, thử lại mỗi 2 giây, tối đa 20 giây, rồi về trạm; không có đường về thì kẹt; Inspector ghi lý do | ✅ Đã gộp (#217) |
| Số xe theo sức chứa trạm (mục A) | Điều xe theo `MaxVehicles` (gara, mái +1, thanh công suất) | ✅ Đã gộp (#220) |
| Sửa hoàn tác | Lô đất tự mọc không còn làm hỏng hoàn tác/làm lại | ✅ Đã gộp (#220) |
| Phá trạm (mục E) | Xe chỉ dồn sang trạm còn chỗ; nếu không có thì lái ra cổng bản đồ; hoàn tác thì xe quay về | ✅ Đã gộp (#220) |
| Cảnh sát tuần tra (mục B) | Mỗi 15 giây, tối đa nửa đội; sự cố ưu tiên xe tuần tra gần nhất | ✅ Đã gộp (#220) |
| Còi | Chỉ kêu khi đang chạy tới sự cố | ✅ Đã gộp (#220) |
| Lưu đội xe (mục G) | Xe đang ra ngoài được lưu và tải lại đúng chỗ | ✅ Đã gộp (#220) |
| Xe buýt theo bến (mục C) | Xe xuất phát từ bến, giữ một xe suốt tuyến, xoá tuyến thì về bến; cảnh báo "Tuyến chưa có bến xe" | ✅ Đã gộp (#220), còn thiếu một phần (xem dưới) |
| Giới hạn xe theo mức đồ họa (mục F) | Tổng 400/700/1.000/1.400; bớt xe nền trước; xe khẩn cấp không bao giờ bị bớt | ✅ Đã gộp (#223), còn thiếu một phần (xem dưới) |
| Trực thăng | Bay từ bãi đáp trên mái (hạng 2–3) | ❌ Chưa làm |
| Hoạt ảnh hiện trường | Phun nước, khiêng cáng, dẫn người lên xe; chỉ chạy khi gần camera | ❌ Chưa làm |
| Xe rác | Đi gom theo tuyến, đầy thì về bãi | ❌ Chưa làm |
| Chuỗi hàng | Ga hàng, cảng, kho nông sản, nhà máy xay, xe nhà máy quay về, xe nâng | ❌ Chưa làm |
| Cân bằng | Giá nâng cấp, phí bảo trì, thanh công suất | ❌ Chưa làm, cần Anh NiK duyệt số |
| Kiểm chứng Unity | Ảnh chụp, đo FPS trên iPhone 12 ở 4 mức đồ họa | ❌ Chưa làm |
| Tag phát hành | v2.0.x sau mỗi mốc lớn | ⏳ Anh NiK tạo |

## Còn thiếu trong các phần đã làm
- **Xe buýt (mục C):**
  - Bến mới có **một cổng** cho cả xe ra và xe vào. Chưa tách cổng ra và cổng vào chạy một chiều trong sân.
  - Chưa có giờ về bến ban đêm (22:30).
  - Cảnh báo "Tuyến chưa có bến xe" chỉ hiện lúc tạo tuyến. Bảng tuyến chưa ghi dòng này.
  - Bến hết chỗ thì tuyến mới chạy không cần bến, xe đi từ điểm dừng. Chưa có trạng thái "tuyến chờ bến".
- **Giới hạn xe (mục F):**
  - Xe nền vẫn bị chặn ở 96 chiếc (`AmbientTrafficV2`), nên giới hạn mới chỉ có tác dụng ở thành phố rất lớn.
  - Chưa làm: cập nhật thưa cho xe ở xa camera (ngoài 250 m), vẽ khối đơn giản theo mức đồ họa, bóng đổ theo mức.
  - Chưa làm: renderer instancing.
  - Chưa làm: bảng debug ghi số xe, draw call, thời gian `Tick`.
  - Những việc này chờ đo FPS trong Unity.
- **Code yard cũ** (`TapYardV2`) chưa xoá, vì còn gắn với save và thanh xây dựng. Xoá sau PR 4 giao diện.
- **Xe nền và xe tải** vẫn biến mất và tạo lại khi sửa đường. Tài liệu cho phép giữ nguyên ở đợt này.

## Chưa làm, theo thứ tự đề xuất
1. **Trực thăng:**
   - Trạm hạng 2–3 có bãi đáp trên mái (`ServiceCatalog.HasHelipad`; `BuildingMeshFactory` đã vẽ bãi đáp).
   - Sự cố ở xa hoặc đường bị cắt thì điều trực thăng. Không có bãi đáp thì không điều.
   - Bản V1 có `CityEmergencySystem.TryGetHelicopterTarget`, có thể tham khảo.
2. **Hoạt ảnh hiện trường:**
   - Phun nước, khiêng cáng, dẫn người lên xe.
   - Chỉ chạy khi gần camera, không cấp phát bộ nhớ mỗi khung hình.
3. **Xe rác:**
   - Đi gom theo tuyến trong bán kính bãi rác, đầy thì về bãi.
   - Dùng lại `AccessTrips` và cơ chế đội xe theo `MaxVehicles` như xe khẩn cấp.
4. **Chuỗi hàng:** ga hàng, cảng, kho nông sản, nhà máy xay, xe nhà máy quay về, xe nâng bốc dỡ.
5. **Cân bằng:**
   - Đưa giá nâng mái vào catalog.
   - Thêm bài thử báo cáo kinh tế V2 (`EconomyReportTests`).
   - Anh NiK duyệt số.
6. **Kiểm chứng Unity:**
   - Ảnh chụp ở 2 cỡ màn hình:
     - xe cứu hỏa tấp lề trước đám cháy;
     - 2 xe từ 2 trạm cùng tới;
     - xe chờ chỗ đường đứt;
     - Inspector báo lý do;
     - xe buýt ra và vào bến.
   - Đo FPS ở 4 mức đồ họa. Sau đó nâng mật độ xe nền và làm cập nhật thưa, renderer instancing.

## Ghi chú kỹ thuật
- **Lane graph không có chỗ quay đầu ở nút cụt.** Bài thử xe chạy vòng phải dùng khối đường khép kín.
  - Ở cổng bến, xe thử làn bên mình trước, không đi được thì thử làn bên kia (`DepotLane` trong `TransitOperationsV2`).
- **Đội xe khẩn cấp:** `EmergencyDispatchV2` trong `LogisticsAndEmergencyV2.cs`.
  - Mỗi chuyến xe là một `Response`, với `Leaving` (ra cổng bản đồ) và `Patrolling`.
  - Lưu qua `SavedEmergencyUnit` trong `CitySnapshotV2`. Đây là trường mới thêm: save cũ vẫn tải được, mọi xe về trạm.
- **Giới hạn xe:**
  - `VehicleSimulationV2.Budget` và `HasRoomFor(role)`.
  - `CityWorldV2.VehicleBudget` được đặt khi tải thành phố và khi đổi mức đồ họa (`ApplyDisplaySettings`).
- **Bài thử chính:**
  - `V2CitizensAndLogisticsTests` (đội xe khẩn cấp);
  - `V2TransitSystemTests` (xe buýt theo bến, giới hạn xe);
  - `V2SnapshotAndDemoCityTests` (lưu đội xe).
- Main hiện có 458 bài thử đạt.

## Chưa kiểm tra
- Chưa chạy trong Unity: xe tấp lề, tuần tra, xe ra cổng bản đồ, xe buýt về bến. Mới qua bài thử C# và bản build CI.
- Chưa đo FPS trên máy thật.

## Đợt hoàn thiện đội xe, PR #228

Bảng trên ghi trạng thái trước đợt này. Các thay đổi mới dùng bản lưu
`FormatVersion = 3` hiện có và giữ nguyên tài sản thành phố mẫu (30.818 dân,
4.755.309 tiền).

| Hạng mục | Kết quả trong nhánh |
|---|---|
| Xe buýt | Cổng vào và cổng ra chiếu từ vị trí barie lên mặt đường. Xe chạy qua sân đúng chiều, về bến từ 22:30 và xuất bến lại từ 05:00. Bảng tuyến phân biệt chưa có bến kết nối và đang chờ bến còn chỗ. |
| Điều động | Trực thăng cứu hỏa, cấp cứu và cảnh sát cất cánh từ mái nâng cấp của trạm đúng loại. Điều khi tuyến mặt đất trên 240 m hoặc xe mặt đất không tới được. Cứu hỏa phun nước từ vị trí xe thực, cấp cứu khiêng cáng và cảnh sát áp giải ở tầm nhìn gần. |
| Thu gom | Xe rác sử dụng hạn mức đội của bãi. Xe ghé các công trình trong bán kính có đường về, rồi về bãi khi đủ bốn điểm gom hoặc hết điểm hợp lệ. Hệ thống tính độ phủ rác vẫn dùng các số đã duyệt. |
| Chuỗi hàng | Xe giữ định danh qua kho, xay xát và chợ rồi về nông trại. Xe của nhà máy trở về sau khi dỡ hàng ở cảng hoặc ga. Ga hàng có ray tới biên được chọn tự động. Xe nâng hoạt động trong thời gian chuyển hàng khi camera tới gần. |
| Kinh tế | Catalog giữ giá hiện hành $300 và $1.200 cho hai loại nâng mái. Test kiểm tra chi phí nâng mái, hoàn tác, bảo trì gara, thanh công suất và số dư sau tick. Giá và cân bằng mới chờ anh NiK duyệt. |
| Hiệu năng | FPS overlay hiện số xe, draw call và thời gian tick. Workflow Fleet Evidence đo cùng thành phố mẫu trên Unity Linux ở bốn mức. Mật độ xe nền, cập nhật thưa, khối đơn giản, bóng và instancing chờ mốc so sánh trên iPhone 12 theo kế hoạch. |
| Bãi hàng cũ | Luồng đặt bãi cũ đã được gỡ ở #226. Dữ liệu đọc bản lưu cũ vẫn do hệ thống lưu hiện tại xử lý. |

### Chạy lại

Chạy `dotnet test Tests/XCity.Simulation.Tests --filter
"V2TransitSystemTests|V2CitizensAndLogisticsTests|V2CampusTests"`. Với Unity,
build Linux Player có `XCITY_CAPTURE_PREVIEW` và dùng
`-xcityPreview /duong-dan/anh -xcityFleetEvidence`. Workflow **XCity Fleet Evidence**
xuất `XCity-fleet-evidence` chứa ảnh 2000×923, 1120×840 và `player.log`.
Dùng dòng `XCITY_FLEET_METRIC` để đối chiếu chất lượng đồ họa. FPS của runner
phần mềm chỉ dùng làm mốc CI. Tag phát hành do anh NiK tạo.
