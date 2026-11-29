# Prompt cho Codex: công cụ sửa đường (XCity)

Dán phần dưới vào Codex (cloud). Nhánh: `codex/road-tools`, tạo từ `main` mới nhất.

---

Repo `nikvn2105/XCity` là game xây thành phố Unity 2022.3, toàn bộ bằng code. Phần mô phỏng là C# thuần (`Assets/Scripts/CitySimulation*.cs`) có test xUnit trong `Tests/XCity.Simulation.Tests`. `Tests/XCity.CompileCheck` biên dịch toàn bộ script theo DLL của Unity. Trước khi đẩy, chạy:

- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Việc cần làm: công cụ "Sửa đường"

Thêm một mục **Sửa đường** vào nhóm **Đường** trên thanh xây dựng, trong `XCityBootstrap*.cs` và `BuildTool`. Chạm vào một ô đường thì mở bảng nhỏ với các tùy chọn sau.

1. **Đèn giao thông** ở ngã ba và ngã tư (ô đường có từ 3 nhánh trở lên): bật hoặc tắt.
   - Mô phỏng: xe (`VehicleSystem`, `VehicleLaneRules`) dừng theo hai pha, Bắc-Nam rồi Đông-Tây, mỗi pha khoảng 6 giây game.
   - Giao thông (`CitySimulation.Traffic.cs`): ô có đèn giảm phạt kẹt ở góc (corner jam). Ước lượng: thêm khoảng 15% chi phí đi qua, nhưng sức chứa ngã tư tăng khoảng 25%. Ghi con số cuối cùng vào `docs/phase5-traffic.md`.
   - Hiển thị: một cột đèn ở mỗi góc, đèn đỏ, vàng, xanh đổi theo pha. Ban đêm đèn sáng, dùng `XCityGlow` giống đèn đường.
   - Giá lắp: 120.
2. **Vạch giữa đường** trên từng ô: chọn liền hoặc đứt.
   - Mặc định: vạch liền ở Đại lộ (`RoadType.Avenue`, hai ô song song, dùng `AvenueTwin` trong `CitySimulation.Avenues.cs` để tìm ô đôi). Vạch đứt ở đường 2 làn.
   - Vạch đứt trên đại lộ cho phép xe **quay đầu hoặc rẽ trái cắt ngang** sang ô đôi. Vạch liền thì cấm, xe phải đi tới ngã tư. Áp dụng cho cả tìm đường và luồng giao thông. Phải có test cho trường hợp này.
   - Hiển thị: vạch vàng đôi liền, hoặc vạch vàng đứt.
3. **Vạch qua đường cho người đi bộ** trên ô đường thẳng: bật hoặc tắt.
   - Người đi bộ (`CitizenSystem`) chỉ được sang đường ở vạch qua đường hoặc ở ngã tư.
   - Xe đi chậm lại khi qua vạch.
4. **Biển cấm rẽ** ở ngã tư: cấm rẽ trái hoặc cấm quay đầu, theo từng nhánh. Áp dụng cho cả tìm đường và luồng giao thông.
5. **Chỉnh thời gian đèn**: chọn tỷ lệ pha 50/50, 65/35 hoặc 35/65 giữa hai hướng.

## Ràng buộc
- **Lưu game**: tăng `CurrentSchemaVersion` từ 20 lên 21. Lưu thưa: chỉ lưu những ô đã chỉnh, dạng mảng các bản ghi `{index, flags}`. Save 20 trở xuống tải bình thường và dùng giá trị mặc định. Có test tải save cũ.
- **Hoàn tác** (undo) phải bao gồm các thao tác chỉnh đường.
- Khi phá hoặc xây lại ô đường thì xóa phần chỉnh của ô đó.
- **Không làm đổi** các golden test trong `UtilityPerfTests` khi thành phố không dùng tính năng này. Mặc định phải giữ hành vi y hệt hiện tại.
- Hiệu năng trên iPhone 11: không cấp phát bộ nhớ theo từng khung hình. Đèn chỉ cập nhật màu theo pha.
- Văn bản giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Thêm test cho mỗi luật: đèn, vạch đứt, cấm rẽ, lưu và tải lại.

## Đầu ra
- Đẩy lên nhánh `codex/road-tools`.
- Ghi tóm tắt vào `docs/road-tools.md`: mô tả luật, các con số, và cách dùng công cụ.
