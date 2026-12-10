# Bước 1 · Thử mảnh địa hình thật

Mỗi ảnh là một mảnh vuông 8 × 8 km theo hướng bắc của lưới UTM. Vùng chơi giả định là 5,12 × 5,12 km ở giữa. Ảnh tô màu lớp phủ WorldCover và đổ bóng từ độ cao sau xử lý. Mã Unity và tài nguyên trong `Assets/` nằm ngoài bước thử này.

![Bảng tám mảnh địa hình nhìn từ trên](previews/contact-sheet.png)

Xem [ảnh từng mảnh](previews/), [tọa độ và tệp nguồn cụ thể](previews/metrics.json) và [ghi công dữ liệu](ATTRIBUTION.md).

## Tạo lại ảnh

Cần Python 3, GDAL có mô-đun Python `osgeo`, NumPy, SciPy, Pillow và font DejaVu Sans. Dùng môi trường trong đó các thư viện đã cài cùng trình thông dịch. GDAL đọc trực tiếp cửa sổ GeoTIFF từ AWS bằng HTTP Range. Công cụ dừng nếu không đọc được tệp hoặc gặp ô đất thiếu dữ liệu.

```bash
python3 Tools/MapData/preview_terrain.py --output /tmp/xcity-terrain-preview
```

Thêm `--site lang-co` để chạy riêng một mảnh, hoặc lặp `--site` để chọn một nhóm.

## Cách xử lý và đo

- Chiếu dữ liệu Copernicus DEM GLO-30 và ESA WorldCover 10 m 2021 v200 vào ô UTM đúng 8.000 m mỗi cạnh, lấy 267 × 267 mẫu với bước xấp xỉ 29,96 m. Lấy mẫu song tuyến tính cho độ cao và điểm gần nhất cho lớp phủ. Mặt nạ lấy lớp nước thường xuyên 80, bổ sung vùng thiếu lớp phủ chỉ tại nơi DEM xác nhận cao độ gần 0.
- Đo cao độ đất so với mặt nước gần nhất. Ước lượng cao độ mặt nước gốc bằng mẫu bên trong từng vùng nước liên thông để tránh trộn địa hình bờ vào mốc. Gần bờ vẫn giữ đất dương. Với mảnh thiếu nước, dùng đáy dải độ cao trong mảnh làm mốc.
- Với khoảng cách `d` từ điểm nước đến đất, độ sâu tính bằng `min(18, 0.35 + 0.05 × max(0, d − 14.98))` m. Mặt nước phẳng ở 0 m, đáy mang dấu âm. Vùng cách bờ khoảng 60 m đạt trên 2,5 m. Bờ nông và nhánh hẹp có thể không đạt ngưỡng đó. Vùng nước sâu được thống kê riêng, khả năng chạy tàu liên tục chưa được kiểm chứng.
- Với độ cao đất tương đối `h`, giữ nguyên khi `h ≤ 20 m`. Phần trên nén theo `20 + 72 × ln(1 + (h − 20) / 72)`. Đo độ dốc sau lượng tử hóa, theo chênh lệch cao độ hai trục trên lưới. P95 là độ dốc mà 95% điểm đất không vượt quá, tính trước và sau nén. Độ dốc của ảnh được nhấn bằng ánh sáng và không dùng cho số liệu.
- “Đất xây được” là tỷ lệ diện tích có cao độ dương, không thuộc lớp tuyết/băng và độ dốc lưới không quá 22° (`ZoneStripSystem.MaxSlope = tan(22°) ≈ 0,404`). Đây là ước lượng trên dữ liệu khoảng 30 m. Va chạm, đường vào, ô xuất phát 160 m và địa hình nội suy ở độ phân giải game thuộc các bước sau.
- Dung lượng là kích thước gzip của ba mặt phẳng theo hàng, gồm độ cao `int16` little endian theo 0,1 m, mặt nạ nước 1 byte và mã WorldCover 1 byte. Đây là phép đo thử, chưa chốt định dạng của bộ mảnh phát hành.

## Số liệu tám mảnh

| Khu vực | Xây được, cả mảnh | Xây được, vùng giữa | Nước sâu > 2,5 m trên phần nước | Dốc đất P95 trước → sau nén | Nén gzip |
|---|---:|---:|---:|---:|---:|
| [Sông Tiền, Sa Đéc, Việt Nam](previews/mekong.png) | 81.8% | 74.4% | 72.5% | 3.8° → 3.8° | 63.7 KiB |
| [Lăng Cô, Việt Nam](previews/lang-co.png) | 34.1% | 20.6% | 96.6% | 30.2° → 17.7° | 45.5 KiB |
| [Mai Châu, Việt Nam](previews/mai-chau.png) | 96.1% | 92.0% | < 0,1% diện tích là nước | 44.5° → 20.3° | 100.5 KiB |
| [Lofoten, Na Uy](previews/lofoten.png) | 45.4% | 29.0% | 88.8% | 53.8° → 40.3° | 61.5 KiB |
| [Aurlandsfjord, Na Uy](previews/aurlandsfjord.png) | 56.1% | 54.6% | 92.4% | 70.4° → 52.4° | 78.8 KiB |
| [Sandwich Harbour, Namibia](previews/namibia.png) | 43.2% | 29.0% | 96.3% | 15.5° → 10.5° | 44.7 KiB |
| [Amazon · sông Purus, Brazil](previews/amazon.png) | 88.7% | 88.8% | 75.6% | 9.4° → 9.3° | 83.6 KiB |
| [Hồ Bohinj, Slovenia](previews/bohinj.png) | 90.9% | 83.8% | 86.5% | 48.8° → 20.5° | 93.5 KiB |

Tổng dung lượng nén thử là 585,421 byte. Các GeoTIFF gốc không nằm trong repo.
