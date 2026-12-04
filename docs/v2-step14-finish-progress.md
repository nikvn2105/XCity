# Bước 14 · Hoàn tất V2: bảng tiến độ

Nhánh `v2/p6-step14-finish` mở từ `v2/gridless` @ `93d77fb` (#202). PR gộp vào `v2/gridless`.
Mỗi phần commit và push riêng khi CI `simulation-tests.yml` (x64 + ARM64, gồm CompileCheck thường và `CapturePreview`,
`verify-unity-meta.py`) xanh. Lượt sau chỉ cần đọc bảng này và làm tiếp.

| Phần | Nội dung | Trạng thái |
|---|---|---|
| A | Giao thông đường bộ V2 (nhánh, kim cương, trên cao, vỉa hè, sửa đường, kết nối ngoài map) | ⏳ đang làm — A1 (mô phỏng: sửa đoạn có hoàn tác, phí kim cương 8.600, nhận diện điểm neo cao tốc và cổng ngoài map) xong ở ef1a6b6, CI x64+ARM64 xanh; còn giao diện và gỡ `_city` |
| B | Giao thông công cộng V2 (buýt, metro, phà, tàu khách, tàu hàng, ga hàng, bãi container) | ⬜ |
| C | Công trình và quy hoạch V2 (quảng trường, văn phòng, trường, nông trại, ghost) | ⬜ |
| D | Quản lý thành phố V2 (vay vốn, tài trợ, chính sách, logistics, bản đồ vùng, lớp phủ) | ⬜ |
| E | Xóa `_city` và mã V1 | ⬜ |
| F | Kịch bản V2 toàn bộ + ảnh chụp + đối chiếu thanh công cụ | ⬜ |
| G | Nghiệm thu phát hành 14.6 | ⬜ |

## Hiện trạng đo lại tại `93d77fb`

`git grep -c "\b_city\b" -- 'Assets/Scripts/XCityBootstrap*.cs'` → **382 dòng trong 33 file**
(số đề bài ghi 285; khác biệt do cách đếm, bảng này dùng số grep thực tế).

Công cụ đang ẩn trong V2 (`AvailableInWorldV2`): `UnifiedRamp`, `Sidewalk`, `RoadEdit`, `BusRoute`, `MetroRoute`,
`FerryRoute`, `RailPassengerRoute`, `RailFreightRoute`, `RailYard`, `PortYard`, `RailFreightStation`, `CustomPlaza`,
`Diamond`, bản đồ vùng, các lớp phủ `CityInfoOverlayV2.Supports == false`.

Ghi chú: `docs/codex-v2-step14-remaining.md` mà đề bài nhắc tới **không có** trong `v2/gridless`; danh sách 14.5 lấy theo đề bài.

## Còn lại

(cập nhật theo từng phần)
