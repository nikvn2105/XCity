# Nghiệm thu công trình bằng Unity Player

Sau khi simulation gate, Unity Runtime Build và EditMode đạt ở SHA đã duyệt,
mở **Actions → XCity Building Evidence → Run workflow** trên GitHub. Chọn
**main** và nhập `revision` bằng SHA đủ 40 ký tự. Workflow kiểm tra SHA thuộc
lịch sử main tại lúc dispatch, rồi xác minh lại checkout trước khi build Player
Linux bằng phiên bản Unity trong `ProjectSettings/ProjectVersion.txt`.

Tải **XCity-building-evidence** ở cuối run. Đối chiếu hai dòng `requested=`
và `actual=` trong `revision.txt`. Mở `case-results.tsv`, `player.log` và
các PNG theo từng nhóm. Nếu job lỗi, xem bước lỗi đầu tiên và tải phần artifact
đã sinh. Run đạt cần đủ bốn nhóm và một dòng `XCITY_BUILDING_EVIDENCE pass`
trong log. Người nghiệm thu đối chiếu biến thể và góc chụp với ma trận lộ
trình trước khi ký phần hình ảnh.

Player build với `XCITY_CAPTURE_PREVIEW` nhận
`-xcityPreview <thư-mục-kết-quả> -xcityBuildingEvidence`. Runner đặt đường
dẫn `player.log`. Fixture ghi TSV UTF-8 với các cột `id`, `status`,
`evidence`, `details` và một dòng cho mỗi nhóm P1-A, P1-M, P2A, P2B.
`evidence` là danh sách đường dẫn PNG tương đối phân cách bằng dấu phẩy.
`details` ghi thao tác, điều kiện và quan sát trên một dòng, không có tab.
Fixture chỉ ghi `pass` khi hoàn tất toàn bộ biến thể và ảnh bắt buộc của nhóm.
Khi nhóm `fail`, giữ ảnh đã chụp và ghi nguyên nhân. Player chỉ ghi marker
sau khi cả bốn nhóm đạt.

## Đối chiếu công trình tại base e8196dbc

Kích thước tính bằng mét. Giá là chi phí xây công trình theo catalog, trước
các khoản như đường nối riêng. Sức chứa thương mại là số việc làm cấp 1,
trước các hiệu ứng nâng cấp. Các hàng đối chiếu bản lưu giữ định danh, vị trí,
góc xoay, kích thước, parcel, đường tiếp cận và quan hệ cha/con theo dữ liệu
đã lưu.

| ID | Footprint cũ → mới | Điểm vào | Ô con trong ma trận | Giá đặt tay / tự mọc | Sức chứa áp dụng |
| --- | --- | --- | --- | --- | --- |
| Market (13) | Tự mọc 4 × 4 → 16 × 20, đặt tay 16 × 20 | Mặt phố, hai phía đường | Không có | 60 / 0 | 8 việc làm |
| NightMarket (38) | Tự mọc 4 × 4 → 16 × 20, đặt tay 16 × 20 | Mặt phố, hai phía đường | Không có | 60 / 0 | 8 việc làm |
| Office (11) | Tự mọc 4 × 4 → 24 × 28, đặt tay 24 × 28 | Mặt phố, fixture gọi đường đặt tay | Không có | 90 / 0 | 18 việc làm |
| LargePark (27) | 4 × 4 → 24 × 24 | Lối đi và lối nối lề nếu có tiếp cận | Không có | 1250 / — | 0 chỗ và việc làm theo catalog |
| BotanicalGarden (32) | 4 × 4 → 36 × 28 | Lối đi và lối nối lề nếu có tiếp cận | Không có | 2000 / — | 0 chỗ và việc làm theo catalog |
| CityTheatre (34) | 4 × 4 → 32 × 24 | Dải nối mặt tiền đến mép đường nếu có tiếp cận | Không có | 6000 / — | 0 chỗ và việc làm theo catalog |
| HistoryMuseum (35) | 4 × 4 → 28 × 24 | Dải nối mặt tiền đến mép đường nếu có tiếp cận | Không có | 5000 / — | 0 chỗ và việc làm theo catalog |
