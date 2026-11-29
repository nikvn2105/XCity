# Prompt cho Codex: Bước 6b, giao diện chính sách (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/policy-ui` từ `main` mới nhất.

---

Repo `nikvn2105/XCity` là game Unity 2022.3, toàn bộ viết bằng code. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Đã có (Claude làm, PR #43)
Phần mô phỏng nằm trong `CitySimulation.Policies.cs`. Đọc thêm mục "Triển khai 6b" trong `docs/phase6-districts.md`.
- `CityPolicy` có hai giá trị:
  - `TaxIncentive`: giảm 3 điểm thuế C/I, không thu phí;
  - `Recycling`: rác còn 80%, phí 25 cho mỗi 100 đơn vị rác.
- `SetPolicy(scope, policy, bool)` và `HasPolicy(scope, policy)`. Trong đó `scope` 0 là toàn thành phố, 1..16 là id quận.
- `BudgetReport.Policies` là phí phân loại rác. `BudgetReport.TaxIncentiveLoss` là số thuế bị mất do ưu đãi.

## Việc cần làm: chỉ phần giao diện, không sửa luật mô phỏng
1. **Bảng chính sách**: mở từ nút ngân sách (biểu tượng tòa nhà) ở thanh trên, thêm một tab **Chính sách**.
   - Phần **Toàn thành phố**: mỗi chính sách có một công tắc, tên, mô tả một dòng và chi phí mỗi lượt.
   - Phần **Quận**: chọn quận từ danh sách quận (dùng lại danh sách của công cụ Quận), rồi hiện công tắc cho quận đó.
   - Nếu chính sách đã bật cho toàn thành phố, công tắc ở quận bị làm mờ và ghi "Đã bật toàn thành phố".
2. **Bảng quận** của công cụ Quận (6a): mỗi quận thêm biểu tượng nhỏ cho những chính sách đang bật, và nút mở thẳng tab Chính sách của quận đó.
3. **Bảng ngân sách**:
   - Thêm dòng chi **Chính sách** (`Policies`).
   - Dưới thuế thương mại và công nghiệp, thêm dòng phụ **Ưu đãi thuế −X** (`TaxIncentiveLoss`), chỉ để hiển thị, không cộng vào tổng chi.
4. **Bảng thông tin ô**: thêm dòng liệt kê các chính sách đang áp dụng ở ô đó, dùng `PolicyAt`. Nếu cần gọi từ giao diện thì đổi `PolicyAt` sang `public`.
5. Mô tả chính sách bằng tiếng Việt, đặt trong `UiText.cs`:
   - Ưu đãi thuế: "Giảm 3 điểm thuế thương mại và công nghiệp. Khu được áp dụng phát triển nhanh hơn nhưng thu ít thuế hơn."
   - Phân loại rác: "Giảm 20% rác. Tốn 25 cho mỗi 100 đơn vị rác mỗi lượt."

## Ràng buộc
- Không đổi luật mô phỏng hay các con số. Golden test `UtilityPerfTests` không được đổi.
- Không cấp phát bộ nhớ mỗi khung hình. Chỉ cập nhật bảng khi `PolicyVersion` hoặc `DistrictVersion` thay đổi.
- Vùng chạm tối thiểu `UiTheme.MinTouch`. Dùng màu của `UiTheme`.
- Test (nếu có phần logic): bật hoặc tắt chính sách qua giao diện gọi đúng `SetPolicy`.

Mở PR. Không đẩy lên `main`.
