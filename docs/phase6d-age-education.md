# Giai đoạn 6d: tuổi và học vấn (thiết kế + prompt Codex)

## Quyết định của Anh NiK (29/11)
- Học vấn tính **theo từng ô nhà**.
- Tác động lên ba thứ: **việc làm cần học vấn**, **người già cần y tế**, **trẻ em cần trường**.
- **Không** làm thuế nhà ở tăng theo học vấn.

**Lưu ý (29/11):** một ngày game giờ dài 20 phút thực, tức 800 lượt (trước là 400). Các xác suất đề xuất ở dưới vẫn tính theo ngày. Sau khi đo lại trên ngày 800 lượt, xác suất triển khai là 100% cho phổ thông và 75% cho đại học. Xem bảng đo trong [Triển khai 6d](phase6-districts.md#triển-khai-6d).

## Hiện trạng
- Lực lượng lao động là `Workers = Population × WorkforcePercent (60%) / 100`. Tỷ lệ này cố định cho cả thành phố.
- Số học sinh của mỗi nhà là `Residents × StudentPercent (25%) / 100`. Trường nhận học sinh từ những nhà gần nhất cho tới khi đủ chỗ (`Seats`). Nhà có chỗ học thì được cờ phủ `Education`.
- Có 4 cấp trường: Mầm non, Tiểu học, Trung học, Đại học (`ServiceTierTests`).

## Luật đề xuất (số **chưa đo**, Codex đo bằng Metropolis rồi chỉnh)

### Tuổi: mỗi ô nhà chia ba nhóm
| Loại nhà | Trẻ em | Đi làm | Người già |
|---|---:|---:|---:|
| Biệt thự, nhà phố | 30% | 55% | 15% |
| Chung cư | 18% | 67% | 15% |
| Nhà mặc định (zone) | 25% | 60% | 15% |

- Nếu nhà được **y tế** phủ (Clinic hoặc Hospital), người già +5 điểm và đi làm −5 điểm. Lý do: người ta sống lâu hơn.
- Tỷ lệ chia được tính ra từ loại nhà và vùng phủ, **không lưu** vào save.
- `Workers` = tổng nhóm "đi làm" của mọi ô nhà. Số này thay cho hằng số 60%.
- **Trẻ em cần trường:** số học sinh của mỗi nhà bằng nhóm trẻ em, thay cho hằng số 25%. Nhà có trẻ em mà không có chỗ học thì −6 hài lòng.
- **Người già cần y tế:** nhà có người già (≥ 15%) mà không có y tế phủ thì −6 hài lòng. Có y tế thì không bị phạt.

### Học vấn: mỗi ô nhà có một mức 0 (chưa qua trường), 1 (phổ thông), 2 (đại học)
- Lưu **1 byte cho mỗi ô nhà**, chỉ lưu những ô có mức > 0.
- Mỗi **ngày game**:
  - Nhà có chỗ ở Tiểu học hoặc Trung học và đang ở mức 0: lên mức 1 với xác suất 10%.
  - Nhà có chỗ ở Đại học và đang ở mức 1: lên mức 2 với xác suất 6%.
- Xác suất dùng `NextRandom` của mô phỏng để kết quả lặp lại đúng.
- Nhà mới xây, hoặc bị phá rồi xây lại, bắt đầu ở mức 0. Nâng cấp nhà không làm mất học vấn.
- Lớp phủ **Giáo dục** vẽ thêm màu theo mức học vấn của từng ô nhà.

### Việc làm cần học vấn
| Nơi làm việc | Yêu cầu |
|---|---|
| Công nghiệp (Factory, Warehouse, Workshop…) | Không cần |
| Thương mại (Market, HighStreet, ShoppingMall…) | Phổ thông (mức ≥ 1) |
| Văn phòng (Office, OfficeTower) | Đại học (mức 2) |
| Dịch vụ công | Theo kiểu hiện tại, không đổi |

- Mỗi lượt, đếm số người đi làm theo từng mức học vấn. Một người học cao được làm việc cần ít học vấn hơn.
- Ghép người với việc theo thứ tự: việc đòi Đại học trước, rồi Phổ thông, rồi Không cần.
- Tỷ lệ lấp việc của từng nhóm việc nhân vào `taxable` của các ô thuộc nhóm đó, cùng chỗ với `EmploymentAt` đang dùng.
- `CommercialDemand` và `IndustrialDemand` giữ công thức cũ. Thêm **nhu cầu văn phòng**: văn phòng chỉ phát triển khi số người học Đại học còn dư.

## Cân bằng và kiểm thử
- **Golden test `UtilityPerfTests` sẽ đổi.** Ghi số cũ và số mới vào bảng `docs/phase6-districts.md`, kèm lý do.
- Đo kịch bản Metropolis với bộ dựng `EconomyReportTests` (seed 1, 4.000 lượt). Mục tiêu sau 6d:
  - dân không giảm quá 10%;
  - hài lòng không giảm quá 8 điểm;
  - lãi mỗi lượt vẫn dương.
  Nếu vượt ngưỡng thì chỉnh các con số trên, **không** đổi luật.
- Thêm vào báo cáo 3 cột: % trẻ em, % người già, % học Đại học.

## Prompt cho Codex
Dán phần dưới vào Codex (cloud). Tạo nhánh `codex/age-education` từ `main`.

> Làm 6d theo `docs/phase6d-age-education.md` (đọc toàn bộ file).
> - Mô phỏng: chia tuổi theo loại nhà và vùng phủ y tế; học vấn mỗi ô nhà lên mức theo ngày; việc làm cần học vấn và ghép người với việc từ trên xuống; phạt hài lòng khi thiếu trường hoặc thiếu y tế.
> - Save: tăng `CurrentSchemaVersion` lên 1, lưu thưa học vấn theo `{index, level}`. Save cũ tải được với học vấn bằng 0.
> - Giao diện:
>   - bảng thông tin ô nhà có thêm dòng "Trẻ em / Đi làm / Người già" và "Học vấn";
>   - lớp phủ Giáo dục tô màu theo mức học vấn;
>   - tab Thống kê (6c) thêm % trẻ em, % người già, % Đại học vào lịch sử 30 ngày.
> - Đo Metropolis trước và sau khi làm, ghi bảng vào `docs/phase6-districts.md` mục **Triển khai 6d**. Chỉnh các con số theo mục tiêu cân bằng.
> - Test bắt buộc:
>   - tỷ lệ tuổi theo loại nhà;
>   - y tế làm tăng người già;
>   - học vấn lên mức khi có trường và không lên khi không có trường;
>   - văn phòng thiếu người khi thiếu người học Đại học;
>   - phạt hài lòng khi thiếu trường hoặc thiếu y tế;
>   - lưu rồi tải lại, tải save cũ.
>   Cập nhật golden test kèm ghi chú lý do.
> - Không cấp phát bộ nhớ mỗi lượt. Không làm thuế nhà ở theo học vấn.
> - Chạy `dotnet test Tests/XCity.Simulation.Tests` và `dotnet build Tests/XCity.CompileCheck`, rồi mở PR. Không đẩy lên `main`.
