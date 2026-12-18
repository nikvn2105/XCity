# Nghiệm thu công trình trong XCity Player

Fixture trong `Assets/Tools` dùng base cục bộ `e8196dbce5a8bf70339bac3435ee135359f21247` cho P1-A, P1-M, P2A và P2B.

## Giá trị đối chiếu

Footprint theo ngang × sâu, tính bằng mét. Cột sức chứa ghi việc làm tại cấp 1 và chỗ dịch vụ trong catalog. Giá là tiền xây tay. Mọc qua zoning tiêu 0 tiền xây và giữ số việc làm theo mẫu.

| Mẫu (ID) | Lô compact cũ | Lô mới | Điểm vào | Ô con | Giá | Sức chứa |
| --- | --- | --- | --- | --- | ---: | --- |
| Market (13) | 4 × 4 | 16 × 20 | Giữa mặt tiền, tới mép đường cùng phía | 0 | 60 | 8 việc làm |
| NightMarket (38) | 4 × 4 | 16 × 20 | Giữa mặt tiền, tới mép đường cùng phía | 0 | 60 | 8 việc làm |
| Office (11) | 4 × 4 | 24 × 28 | Giữa mặt tiền, tới mép đường cùng phía | 0 | 90 | 18 việc làm |
| LargePark (27) | 4 × 4 | 24 × 24 | Lô tay độc lập, bản lưu có đường giữ kết nối ở mặt trước | 0 | 1.250 | 0 việc làm, 0 chỗ |
| BotanicalGarden (32) | 4 × 4 | 36 × 28 | Lô tay độc lập, bản lưu có đường giữ kết nối ở mặt trước | 0 | 2.000 | 0 việc làm, 0 chỗ |
| CityTheatre (34) | 4 × 4 | 32 × 24 | Lô tay độc lập, bản lưu và thành phố mẫu có dải nối ở mặt trước | 0 | 6.000 | 0 việc làm, 0 chỗ |
| HistoryMuseum (35) | 4 × 4 | 28 × 24 | Lô tay độc lập, bản lưu và thành phố mẫu có dải nối ở mặt trước | 0 | 5.000 | 0 việc làm, 0 chỗ |

P1-M dựng lô một ô thuộc parcel thật, dùng schema kích thước v1 từ trước khi tăng footprint. P2A/P2B dựng lô compact xoay theo đường xiên và nhà sát hông, dùng schema v0 rồi lưu và nạp lại v1. Fixture gán lối nối lề cho nhà bên cạnh qua cùng hàm mà mô phỏng dùng khi khôi phục lối vào. Phép đối chiếu kiểm vị trí, footprint và điểm nối đường theo giá trị sau lượng tử hóa của game. Fixture ghi JSON vào thư mục bằng chứng và dùng đất, ngân sách và hàng xóm tổng hợp.

## Chạy và đọc kết quả

Build Player từ SHA cần nghiệm thu với `XCITY_CAPTURE_PREVIEW`. Chạy bằng desktop có đồ họa hoặc màn hình ảo có đồ họa. Ví dụ từ PowerShell, dùng thư mục kết quả mới cho mỗi lần chạy.

```powershell
$capture = (New-Item -ItemType Directory -Path 'C:/Temp/xcity-building-evidence').FullName
& 'C:/build/XCity.exe' -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile (Join-Path $capture 'player.log') -xcityPreview $capture -xcityBuildingEvidence
```

| Nhóm | Biến thể | PNG | Ca và ảnh |
| --- | ---: | ---: | --- |
| P1-A | 12 | 16 | Mỗi mẫu qua lượt tăng trưởng tự động với đủ chỗ, thiếu một cột, thiếu hàng cuối và có vật cản. Ảnh lô từ chối, góc gần/xa cho lô hoàn tất và góc đêm cho NightMarket. |
| P1-M | 6 | 25 | Thẻ Market/NightMarket qua menu thủ công, Office vào cùng luồng đặt qua fixture chuyên dụng. Ảnh menu của hai chợ, preview, hủy, vị trí bị chặn và lô xây xong ở hai mức chi tiết. Chạy undo/redo và tải lại cả ba lô compact. NightMarket có ảnh đêm. |
| P2A | 6 | 18 | Mỗi công viên được xây qua menu ở vị trí độc lập, đặt xoay theo đường xiên qua cùng trình đặt của mô phỏng và nạp lô compact cạnh nhà. Ảnh cận/xa, kèm ảnh preview/hủy/chặn cho lần đặt qua menu. |
| P2B | 8 | 30 | Mỗi nhà hát/bảo tàng được đặt từ menu và thử thêm lô xoay, lô compact nối Avenue xiên, và công trình do trình sinh thành phố mẫu đặt. Trong thành phố mẫu, HistoryMuseum nối Boulevard 14,9 m và CityTheatre nối Street 13,4 m. Ảnh ngày cận/xa và đêm cận. Mái mới cao 12 m và 10 m, mái compact cao 2,88 m và 3,14 m tương ứng. |

Các cảnh tổng hợp dùng seed Classic 0, Street mặc định (13,4 m đến hai mép ngoài, gồm dải đỗ và vỉa hè) hoặc Avenue xiên, trời nắng và đồ họa High. Ảnh cận/xa cuối dùng lần lượt Full và Overview do renderer chọn theo camera. Renderer bỏ hiệu ứng hòa trộn mesh khi chụp mục tiêu để ảnh thể hiện mức chi tiết đã chọn. Fixture đo thân và dải nối lề trên mesh renderer đã gửi để vẽ ở từng mức. Sau khi xây, fixture nạp lại các lô mới qua `CitySnapshotV2` để chụp công trình đã hoàn tất ở cả hai mức chi tiết.

P1-A dùng seed tăng trưởng 1337, cấp điện/nước/thoát nước qua cổng của mạng đường và đặt nhu cầu bán lẻ hoặc văn phòng ở mức 100. Market chạy với dân số đỉnh 100, NightMarket với 3.000 và Office với 500. Ca Office đặt chỉ số cư dân có bằng đại học ở mức 1 và dùng một công viên để tăng giá đất. Fixture gọi `CityEconomyV2.Grow` và ghi model, cột mặt đường và kết quả của mỗi lần thử. Ca đủ lô kiểm lại parcel và từng ô sau khi nạp. Cả lô mới và lô thương mại compact đối chiếu chiều cao danh nghĩa khai báo trong fixture (2,3 m cho hai chợ và 4,2 m cho Office), áp dụng hệ số chiều cao của loại thương mại.

`case-results.tsv` có bốn dòng với cột `id`, `status`, `evidence` và `details`. `evidence` liệt kê các PNG đã xuất theo đường dẫn tương đối, phân cách bằng dấu phẩy. Tên ảnh bắt buộc theo dạng `<nhóm>-<BuildingModel>-<biến thể>-<góc>.png` trong [ma trận nghiệm thu](../docs/building-player-evidence.md). Nhóm thiếu biến thể, thiếu ảnh bắt buộc hoặc gặp lỗi Unity hay coroutine ghi `fail` và giữ ảnh đã xuất. Player ghi đúng một marker `XCITY_BUILDING_EVIDENCE pass` khi cả bốn nhóm đạt. Runner ghi `player.log` và xác minh requested/actual SHA độc lập trong `revision.txt`. Việc ký hình ảnh dùng PNG của đúng SHA.
