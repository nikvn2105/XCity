# Nghiệm thu công trình bằng Unity Player

Sau khi simulation gate, Unity Runtime Build và EditMode đạt ở SHA đã duyệt,
mở **Actions → XCity Building Evidence → Run workflow** trên GitHub. Chọn
**main** và nhập `revision` bằng SHA đủ 40 ký tự. Workflow kiểm tra SHA thuộc
lịch sử main tại lúc dispatch, rồi xác minh lại checkout trước khi build Player
Linux bằng phiên bản Unity trong `ProjectSettings/ProjectVersion.txt`.

Tải **XCity-building-evidence** ở cuối run. Đối chiếu `requested=`
và `actual=` trong `revision.txt` với SHA Player đã duyệt. Đối chiếu dòng
`workflow=` với SHA chứa bản YAML đã duyệt và dùng cho lượt dispatch đó.
Trong thư mục `player/` của artifact, mở `case-results.tsv`, `player.log`
và các PNG theo từng nhóm. Nếu job lỗi, xem bước lỗi đầu tiên và tải phần artifact
đã sinh. Các snapshot JSON do fixture sinh phục vụ tái hiện ca lưu/nạp.
Run đạt cần đủ bốn nhóm, đủ 89 ảnh bắt buộc theo bảng, tất cả PNG được
liệt kê giải mã được và đúng một dòng `XCITY_BUILDING_EVIDENCE pass`
trong log. Workflow chấp nhận ảnh chẩn đoán bổ sung và các ảnh có cùng
pixel, chẳng hạn khi hai ca từ chối giữ nguyên cảnh. Người nghiệm thu mở
ảnh để duyệt hình công trình, lô, góc nhìn, ngày/đêm và dải nối lề.

Player build với `XCITY_CAPTURE_PREVIEW` nhận
`-xcityPreview <thư-mục-kết-quả> -xcityBuildingEvidence`. Runner đặt đường
dẫn `player.log`. Fixture ghi TSV UTF-8 với các cột `id`, `status`,
`evidence`, `details` và một dòng cho mỗi nhóm P1-A, P1-M, P2A, P2B.
`evidence` là danh sách đường dẫn PNG tương đối từ thư mục kết quả,
dùng `/` cho thư mục con và phân cách các đường dẫn bằng dấu phẩy.
Workflow nhận diện từng ảnh bắt buộc bằng tên file phân biệt hoa thường
theo fixture `<nhóm>-<BuildingModel>-<biến thể>-<góc>.png`. Ảnh có thể nằm
ở gốc hoặc trong thư mục con. Ảnh chẩn đoán có thể được liệt kê cùng ảnh
bắt buộc hoặc chỉ xuất hiện trong artifact.
`details` ghi thao tác, điều kiện và quan sát trên một dòng, không có tab.
Fixture chỉ ghi `pass` khi hoàn tất toàn bộ biến thể và ảnh bắt buộc của nhóm.
Unity `Error`, `Exception`, `Assert` từ mọi luồng và lỗi khi chạy hoặc dọn coroutine làm
biến thể thất bại. Fixture ghi nguyên nhân và giữ ảnh đã chụp, rồi tiếp tục
các biến thể còn lại. Player trả mã 1 nếu có nhóm thất bại. Hai bước thu
thập và upload vẫn chạy để giữ TSV, log và ảnh đã xuất. Player chỉ ghi
marker sau khi cả bốn nhóm đạt.

| Nhóm | Mẫu và biến thể có ảnh bắt buộc | Ảnh |
| --- | --- | ---: |
| P1-A | Market, NightMarket, Office. `full` có `near-day` và `far-day`. Mỗi biến thể `missing-column`, `missing-row`, `blocked` có `rejected`. NightMarket `full` thêm `near-night`. | 16 |
| P1-M | Market, NightMarket, Office. Cả ba mẫu có `manual` và `compact`. Mỗi biến thể có `near-day` và `far-day`, riêng NightMarket thêm `near-night`. `manual` có `preview`, `cancel`, `blocked`. Hai mẫu chợ có thêm `menu`. | 25 |
| P2A | LargePark và BotanicalGarden. `new` có `preview`, `cancel`, `blocked`, `near-day`, `far-day`. `compact` và `rotated` có `near-day` và `far-day`. | 18 |
| P2B | CityTheatre và HistoryMuseum. Cả `new`, `compact`, `rotated`, `sample` có `near-day`, `far-day`, `near-night`. `new` có thêm `preview`, `cancel`, `blocked`. | 30 |

## Trình duyệt mốc nguồn

Đề xuất trình Anh NiK duyệt base cục bộ
`e8196dbce5a8bf70339bac3435ee135359f21247`. Lệnh đọc
`git ls-remote origin refs/heads/main` trả về
`62e4989e16a9cd72c1752ea197ef4640354382bc`, khớp ref theo dõi cục bộ.
Base đi trước mốc này 154 commit. Lead soát toàn bộ phạm vi chênh lệch
và trình review độc lập cùng SHA tích hợp. Người có
quyền đưa mốc đã duyệt lên GitHub theo quy trình của kho. Chỉ dispatch sau
khi workflow đã có trên `main`, SHA tích hợp đã duyệt xuất hiện trong
lịch sử `main` GitHub và các gate trên đã đạt ở đúng SHA đó.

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
