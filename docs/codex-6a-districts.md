# Prompt cho Codex: Bước 6a, quận (XCity)

Dán toàn bộ phần dưới vào Codex (cloud). Tạo nhánh `codex/districts` từ `main` mới nhất.

---

Repo `nikvn2105/XCity` là game xây thành phố trên Unity 2022.3, viết hoàn toàn bằng code. Phần mô phỏng là C# thuần trong `Assets/Scripts/CitySimulation*.cs`, có test xUnit trong `Tests/XCity.Simulation.Tests`.

Trước khi đẩy code, chạy:
- `dotnet test Tests/XCity.Simulation.Tests`
- `dotnet build Tests/XCity.CompileCheck`

Đọc `docs/phase6-districts.md` trước khi làm, nhất là phần **Quyết định của Anh NiK**.

## Việc cần làm: dữ liệu quận và công cụ tô quận

### Dữ liệu
- Mỗi ô trên lưới thuộc **tối đa 1 quận**. Ô chưa thuộc quận nào có giá trị 0.
- Tối đa 16 quận. Mỗi quận có: id, tên, màu.
- Tên mặc định lấy ngẫu nhiên có seed từ danh sách tên quận và phường tiếng Việt (tham khảo file tên thành phố Gemini đã làm, nếu có).
- Màu quận lấy từ một bảng 16 màu dễ phân biệt.

### Công cụ **Quận** trên thanh xây dựng
Làm theo cách công cụ **Địa hình** đang làm (`TerrainTool`, `TryTerraform`).

**Bảng quận:**
- Hiện danh sách quận: ô màu, tên, số ô.
- Có các nút: **Quận mới**, **Đổi tên**, **Đổi màu**, **Xóa quận**. Xóa quận có hỏi xác nhận, và các ô của quận đó trở thành ô không thuộc quận nào.

**Cọ tô (quan trọng):**
- **Tô được nhiều lần.** Mỗi lần kéo ngón tay là một nét, nét đó cộng thêm ô vào quận đang chọn. Kéo nhiều nét để tô dần, không phải tô một lần là xong.
- Ô đang thuộc quận khác thì chuyển sang quận đang chọn.
- Có **cục tẩy** để bỏ ô khỏi quận.
- Có 3 cỡ cọ: 1, 3 và 5 ô.
- Mỗi nét là **một bước hoàn tác**.
- Tô quận miễn phí.
- Tô được mọi ô, kể cả nước. Ô nước không tính vào số liệu.

### Lớp phủ **Quận**
- Thêm vào `CityOverlaySystem`. Mỗi ô được tô màu quận, hơi trong suốt.
- Có viền ở ranh giới giữa các quận.
- Giữa mỗi quận hiện **nhãn tên**. Vị trí nhãn là trọng tâm các ô của quận, làm tròn vào một ô thuộc quận. Nhãn ẩn khi thu nhỏ quá xa.
- Đang dùng công cụ Quận thì tự bật lớp phủ này.

### Thông tin ô
- Bảng thông tin khi chạm vào ô có thêm dòng **Quận: <tên>**.

### Save
- Tăng `CurrentSchemaVersion` lên 1 so với giá trị hiện tại.
- Lưu danh sách quận (id, tên, màu).
- Lưu ô theo cách thưa: chỉ lưu ô có quận, dạng mảng `{index, districtId}` hoặc mã hóa theo đoạn.
- Save cũ vẫn tải được, coi như không có quận nào.

### Ràng buộc
- **Bước này chưa có chính sách**, nên quận không được ảnh hưởng mô phỏng. Golden test `UtilityPerfTests` không được đổi.
- Tô quận chỉ dựng lại mesh lớp phủ của những chunk có ô vừa đổi.
- Không cấp phát bộ nhớ trong mỗi khung hình.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Test cần có:
  - tô cộng dồn qua nhiều nét;
  - tẩy;
  - tô đè làm ô chuyển sang quận khác;
  - không tạo được quận thứ 17;
  - xóa quận làm các ô của nó thành ô không thuộc quận nào;
  - hoàn tác một nét;
  - lưu rồi tải lại;
  - tải save cũ;
  - mô phỏng không đổi khi có quận.
- Ghi cách dùng vào `docs/phase6-districts.md`, mục **Triển khai 6a**.

### Không làm trong bước này
Chính sách (6b), thống kê và biểu đồ (6c), tuổi và học vấn (6d).
