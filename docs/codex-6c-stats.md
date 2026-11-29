# Prompt cho Codex: Bước 6c, thống kê và biểu đồ (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/stats` từ `main` mới nhất.

---

Repo `nikvn2105/XCity`, Unity 2022.3, viết hoàn toàn bằng code. Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

## Đã có
- **Quận (6a):** `CitySimulation.Districts.cs`, gồm `DistrictAt`, `DistrictCells`, `GetDistrict`.
- **Chính sách (6b):** `CitySimulation.Policies.cs`, `BudgetReport.Policies`, `TaxIncentiveLoss`.
- **Số liệu mỗi lượt:** `LastBudget`, `Population`, `AverageHappiness`, `LastNetIncome`, `Money`, `GarbageProduced` và `GarbageCollected`, tải giao thông theo ô (`GetTrafficLoad`), cùng tàu điện ngầm và xe buýt (5d).

## Việc cần làm

### 1. Lịch sử 30 ngày (mô phỏng)
- Mỗi **ngày game** ghi một mẫu vào vòng đệm 30 phần tử. Một ngày dài bao nhiêu lượt thì xem đồng hồ ngày ở thanh trên.
- Mỗi mẫu gồm:
  - dân số;
  - tiền;
  - ròng mỗi lượt (trung bình trong ngày);
  - hài lòng;
  - việc làm có người làm và việc làm trống;
  - tỷ lệ ô đường kẹt (tải > 100%);
  - rác thu được / rác sinh ra;
  - số khách xe buýt và metro.
- Mỗi quận có một mẫu riêng gồm: dân, việc làm, hài lòng trung bình, thu thuế, chi dịch vụ ước tính (chia theo số ô dịch vụ trong quận), số ô đường kẹt.
- **Save:** tăng `CurrentSchemaVersion` lên 1. Lưu vòng đệm (tối đa 30 mẫu cho cả thành phố và 30 mẫu cho mỗi quận đang tồn tại). Save cũ tải được với lịch sử trống.
- **Golden test `UtilityPerfTests` không được đổi.** Việc ghi mẫu chỉ đọc số liệu, không được ảnh hưởng mô phỏng.

### 2. Bảng **Thống kê** (giao diện)
- Mở từ nút ngân sách ở thanh trên, đặt thành một tab mới cạnh tab Chính sách.
- **Tổng quan:** 4 ô số lớn (dân, tiền, ròng/lượt, hài lòng), mỗi ô có mũi tên tăng hoặc giảm so với 7 ngày trước.
- **Biểu đồ đường 30 ngày:** có nút chọn chỉ số (dân, tiền, hài lòng, kẹt xe, rác, khách công cộng). Vẽ bằng `UI.Image` hoặc mesh UI đơn giản, không dùng thư viện ngoài. Có trục và nhãn ngày, chạm vào một điểm để xem giá trị.
- **Bảng theo quận:** mỗi hàng là một quận (màu, tên, dân, hài lòng, ròng, % đường kẹt). Chạm vào cột để sắp xếp. Chạm vào hàng thì camera bay tới tâm quận (`DistrictCenter`).
- Chỉ dựng lại bảng khi có mẫu mới hoặc khi người dùng đổi tab. Không cấp phát bộ nhớ mỗi khung hình.

## Ràng buộc
- Chữ tiếng Việt, đặt trong `UiText.cs`. Vùng chạm tối thiểu `UiTheme.MinTouch`, màu lấy từ `UiTheme`.
- Test:
  - vòng đệm giữ đúng 30 mẫu mới nhất;
  - mẫu quận cộng lại khớp với tổng thành phố cho những ô nằm trong quận;
  - lưu rồi tải lại giữ nguyên lịch sử;
  - tải được save cũ;
  - mô phỏng không đổi.
- Ghi tài liệu vào `docs/phase6-districts.md`, mục **Triển khai 6c**.

Mở PR. Không đẩy lên `main`.
