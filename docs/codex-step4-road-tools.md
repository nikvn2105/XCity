# Prompt cho Codex: Bước 4, công cụ sửa đường (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/road-tools` từ `main` mới nhất. Main phải đã có bước 3 (đèn giao thông). Nếu PR bước 3 chưa được gộp, tạo nhánh từ `codex/traffic-lights`.

---

Repo `nikvn2105/XCity` là game xây thành phố trên Unity 2022.3, viết hoàn toàn bằng code. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Đã có
- **Bước 1:** làn đại lộ và các điểm mở dải phân cách (`RoadGraph.GetAvenueMedian`, `AvenueForward`, `IsAvenueCrossing`).
- **Bước 2:** trạm xe buýt đón đúng lề.
- **Bước 3:** đèn giao thông (`CitySimulation.TrafficLights.cs`, `TrafficLightRenderer.cs`, save schema 21).
- Luật và cách dùng các bước trên nằm trong `docs/road-tools.md`.

## Việc cần làm: công cụ **Sửa đường**
Trong nhóm Đường, thêm công cụ **Sửa đường**. Chạm một ô đường để mở bảng nhỏ. Bảng chỉ hiện những mục hợp lệ cho ô đó.

1. **Vạch giữa đường: liền hoặc đứt.**
   - Dùng lại tập điểm mở của bước 1. Không viết luật tìm đường thứ hai.
   - Trên đại lộ, vạch đứt thêm một điểm mở ở ô đó: xe được quay đầu hoặc rẽ trái sang ô đôi. Vạch liền bỏ điểm mở đó.
   - Mặc định giữ đúng hành vi hiện tại.
   - Áp dụng cho tìm đường, luồng xe 5a, xe trên màn hình và tuyến xe buýt.
   - Vẽ vạch vàng đôi liền, hoặc vạch vàng đứt.
2. **Vạch qua đường cho người đi bộ**, chỉ đặt trên ô thẳng.
   - Người đi bộ chỉ sang đường ở vạch qua đường hoặc ở ngã tư.
   - Xe đi chậm khi qua vạch. Chi phí qua ô tăng nhẹ, ghi con số vào tài liệu.
3. **Biển cấm rẽ ở ngã tư**: cấm rẽ trái, cấm quay đầu, chọn theo từng nhánh vào.
   - Áp dụng cho tìm đường, luồng xe, xe trên màn hình và tuyến xe buýt.
   - Nếu biển cấm làm một tuyến buýt bị đứt, báo như bước 2 đang báo.
4. **Tỷ lệ pha đèn**, chỉ hiện ở ô có đèn: 50/50, 65/35 hoặc 35/65, giữa Bắc–Nam và Đông–Tây. Tổng chu kỳ giữ 14 giây.

## Ràng buộc
- **Save schema 22:** lưu thưa từng ô đã chỉnh theo dạng `{index, flags}`, cộng tỷ lệ pha cho từng cụm đèn. Save 21 trở xuống vẫn tải được, dùng giá trị mặc định.
- Mọi thao tác chỉnh đều hoàn tác được. Phá hoặc xây lại ô đường thì xóa phần chỉnh của ô đó.
- Thành phố không chỉnh gì phải cho kết quả **y hệt** trước. Golden test `UtilityPerfTests` không đổi.
- Không cấp phát bộ nhớ trong mỗi khung hình. Chỉ dựng lại mesh của chunk có ô vừa chỉnh.
- Chữ trên giao diện viết tiếng Việt, đặt trong `UiText.cs`.
- Viết test cho từng luật:
  - vạch đứt cho quay đầu giữa đoạn, vạch liền thì cấm;
  - người đi bộ sang đường chỉ ở vạch hoặc ngã tư;
  - cấm rẽ trái, cấm quay đầu;
  - tỷ lệ pha đèn;
  - tuyến buýt bị đứt vì biển cấm;
  - lưu rồi tải lại, tải save 21;
  - hoàn tác;
  - thành phố không chỉnh gì cho kết quả không đổi.
- Thêm mục **Bước 4** vào `docs/road-tools.md`.

## Không làm trong bước này
- Xe buýt tấp vào làn ngoài.
- Làn buýt riêng.
- Ưu tiên đèn xanh cho xe buýt.
