# Prompt cho Codex: làn đại lộ, xe buýt theo chiều, đèn giao thông và công cụ sửa đường (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Làm **lần lượt 4 bước**. Mỗi bước là một nhánh và một PR riêng, tạo từ `main` mới nhất sau khi bước trước đã được gộp.

---

Repo `nikvn2105/XCity` là game xây thành phố Unity 2022.3, viết hoàn toàn bằng code. Phần mô phỏng là C# thuần (`Assets/Scripts/CitySimulation*.cs`), test bằng xUnit trong `Tests/XCity.Simulation.Tests`. `Tests/XCity.CompileCheck` biên dịch toàn bộ script với DLL của Unity.

Trước mỗi lần đẩy code, chạy hai lệnh:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Hiện trạng (đã đối chiếu mã)
- **Đại lộ** (`RoadType.Avenue`) là hai hàng ô song song. `CitySimulation.AvenueTwin(x, z)` trong `CitySimulation.Avenues.cs` trả về phía có ô đôi, tức dải phân cách. Hàm đúng trên cả đất bằng và đường dốc.
- **Xe:** `VehicleSystem` và `VehicleLaneRules` chỉ dịch xe sang làn để nhìn cho đúng. Đồ thị tìm đường (`RoadGraph`) chưa chặn xe cắt ngang dải phân cách.
- **Xe buýt:** `CitySimulation.BusTraffic.cs` lấy ô đường kết nối đầu tiên cạnh trạm. Ở góc giao lộ, thứ tự duyệt ô quyết định xe đón khách ở phía nào.
- **Giao thông:** luồng xe tính trong `CitySimulation.Traffic.cs`, đã có phạt kẹt ở góc (corner jam). Save hiện ở schema 20.

## Luật chung cho mọi bước
- Giữ đồ thị theo ô như hiện tại. Luật làn và luật chuyển hướng chỉ thêm lên trên **luồng xe và tìm đường cho xe**. Điện, nước và lối vào công trình vẫn dùng kết nối ô như cũ.
- Thành phố **không dùng tính năng mới** thì kết quả phải giữ nguyên. Các golden test trong `UtilityPerfTests` không được đổi, trừ bước 1: nếu bước 1 làm đổi số thì ghi rõ lý do và số mới trong PR.
- Hiệu năng trên iPhone 11: không cấp phát bộ nhớ trong mỗi khung hình. Tính luồng nền vẫn chạy trên luồng phụ như 5a.
- Văn bản giao diện viết bằng tiếng Việt, đặt trong `UiText.cs`. Mọi luật mới đều phải có test.
- Mỗi bước ghi một mục ngắn vào `docs/road-tools.md`: luật, các con số, cách dùng.

## Bước 1: Đại lộ chạy đúng hai chiều (`codex/avenue-lanes`)
- Ở đoạn rộng hai ô, mỗi nửa phục vụ một chiều và có hai làn. Theo luật đi bên phải: chiều đi được của một nửa suy ra từ phía có `AvenueTwin`.
- Xe đi thẳng thì giữ làn. Xe sắp rẽ thì chọn làn từ ô trước giao lộ: rẽ phải dùng làn ngoài, rẽ trái dùng làn trong.
- Chỉ cho xe cắt qua dải phân cách ở **điểm cắt hợp lệ**. Mặc định đó là ngã ba, ngã tư và đầu đại lộ. Lưu tập điểm cắt dưới dạng một hàm hoặc cờ theo ô, để bước 4 bật hoặc tắt được bằng vạch đứt hoặc vạch liền.
- Chỗ đường nhỏ nhập vào, và chỗ nối giữa đoạn bằng với đoạn dốc: xe nhập vào đúng nửa theo chiều, không đổi bên đột ngột.
- Test cần có:
  - xe không cắt ngang giữa đoạn;
  - xe quay đầu được ở ngã tư;
  - đường nhỏ nhập vào đại lộ đúng chiều;
  - đoạn dốc vẫn giữ đúng chiều.

## Bước 2: Trạm xe buýt gắn với lề và chiều chạy (`codex/bus-stop-sides`)
- Trạm gắn với ô đường kề nó theo một **quy tắc cố định**: ưu tiên ô thẳng không phải giao lộ. Nếu trạm cạnh đại lộ thì xe chỉ đón ở nửa sát trạm, theo chiều của nửa đó.
- Khi vẽ tuyến, mỗi trạm có mũi tên chỉ hướng xe sẽ đến. Chiều về đón ở trạm phía đối diện, nếu người chơi đã đặt trạm đó.
- Nếu cần đổi chiều, tuyến tìm đường vòng qua điểm cắt hợp lệ. Nếu không có đường nối, bảng tuyến báo rõ cặp trạm nào bị gián đoạn.
- Save: lưu ô đón đã chọn của mỗi trạm, hoặc suy lại được khi tải save. Save cũ vẫn tải được.

## Bước 3: Đèn giao thông (`codex/traffic-lights`)
- **Đặt đèn:** ở ô đường có từ 3 nhánh trở lên, trong nhóm Đường thêm công cụ **Đèn giao thông**. Chạm vào ô để bật hoặc tắt. Giá 120, phá ô đường thì đèn mất theo.
- **Pha đèn:** hai pha, Bắc-Nam rồi Đông-Tây, mỗi pha khoảng 6 giây game. Giữa hai pha có 1 giây vàng và đỏ chung. Ngã tư trên đại lộ gồm 2–4 ô thì cả cụm dùng **chung một pha**. Các đèn lệch pha nhau theo vị trí ô, để không cùng đổi một lúc.
- **Xe thật trên màn hình:** xe dừng ở vạch dừng khi đèn đỏ. Xe rẽ phải được đi khi đường trống.
- **Mô phỏng luồng xe:** ô có đèn bỏ phạt kẹt góc và tăng sức chứa ngã tư khoảng 25%, nhưng chi phí đi qua tăng khoảng 15% do phải chờ. Ghi con số cuối cùng vào `docs/phase5-traffic.md` kèm bảng so sánh `EconomyReportTests`.
- **Người đi bộ:** sang đường ở ngã tư có đèn theo pha đèn.
- **Hình ảnh:** một cột đèn ở mỗi góc, ba bóng đỏ, vàng, xanh đổi theo pha. Ban đêm bóng đèn phát sáng, dùng `XCityGlow` như đèn đường.
- **Save:** tăng `CurrentSchemaVersion` từ 20 lên 21 và lưu thưa, chỉ những ô có đèn. Save 20 trở xuống tải được, coi như không có đèn. Hoàn tác (undo) được.

## Bước 4: Công cụ sửa đường (`codex/road-tools`)
Thêm công cụ **Sửa đường** vào nhóm Đường. Chạm vào một ô đường để mở bảng nhỏ. Bảng chỉ hiện các mục hợp lệ cho ô đó:
1. **Vạch giữa đường, liền hoặc đứt.** Dùng lại tập điểm cắt của bước 1, không viết luật tìm đường thứ hai. Trên đại lộ, vạch đứt thêm điểm cắt ở ô đó, nên xe quay đầu hoặc rẽ trái sang được ô đôi. Vạch liền bỏ điểm cắt. Đường hai làn mặc định là vạch đứt. Vẽ vạch vàng đôi liền hoặc vạch vàng đứt.
2. **Vạch qua đường cho người đi bộ**, chỉ ở ô thẳng. Người đi bộ chỉ sang đường ở vạch qua đường hoặc ở ngã tư. Xe đi chậm khi qua vạch, chi phí đi qua tăng nhẹ.
3. **Biển cấm rẽ ở ngã tư**: cấm rẽ trái, cấm quay đầu, chọn theo từng nhánh. Áp dụng cho cả tìm đường và luồng xe.
4. **Thời gian đèn**, chỉ ở ô có đèn: tỷ lệ pha 50/50, 65/35 hoặc 35/65.

- Save 22: lưu thưa từng ô, mỗi ô là `{index, flags}`. Save cũ tải được với giá trị mặc định.
- Hoàn tác được. Phá hoặc xây lại ô đường thì xóa các chỉnh sửa của ô đó.
- Test: vạch đứt và vạch liền, cấm rẽ, vạch qua đường, tỷ lệ pha, lưu rồi tải lại.

## Không làm trong đợt này
- Xe buýt tấp vào làn ngoài để đón khách, ô tô vượt xe buýt đang dừng.
- Ưu tiên đèn xanh cho xe buýt, làn buýt riêng.

Làm các việc này sau, khi bốn bước trên đã chạy ổn.
