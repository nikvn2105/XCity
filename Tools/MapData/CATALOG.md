# Bước 2 · Bộ mảnh địa hình thật

Bộ dữ liệu này dùng hai nguồn AWS và phương pháp chuẩn hóa ở [Bước 1](README.md). Xem [ghi công và giấy phép](ATTRIBUTION.md), [bảng ảnh](catalog-review/contact-sheet.webp) và [kết quả lọc từng vị trí](catalog-review/audit.json). Trên bảng ảnh, khung sáng là vùng giữa 5,12 km và chấm vàng là vị trí xuất phát tìm được.

## Điều kiện chọn

- Mảnh vuông 8.000 m, với 267 × 267 mẫu theo tọa độ UTM. Vùng 5.120 m ở giữa phải có ít nhất **18%** đất dương, không phủ băng tuyết và không quá 22°. Ngưỡng thử giữ được một số bờ vịnh và quần đảo trong khi vẫn dành khoảng 4,7 km² đất đủ dốc trong vùng giữa.
- Trong vùng giữa phải có một cửa sổ đất 7 × 7 mẫu sạch nước và không quá 22°. Bảy tâm mẫu trải gần 180 m mỗi chiều, bảo đảm chứa ô 160 × 160 m trên lưới nguồn. Chênh cao trong cửa sổ không vượt 38 m. Tâm cửa sổ cách mẫu nước gần nhất tối đa 300 m. Bộ lọc chọn tâm hợp lệ gần tâm bản đồ nhất.
- RiverDelta cần có sông, CoastalBay và Islands cần có biển. Islands còn phải có ít nhất hai thành phần đất liên thông đủ 60 mẫu trên cả mảnh. Các nhóm và vùng khí hậu được ghi theo địa điểm đã chọn trong [danh sách nguồn](catalog_sites.csv).
- ESA WorldCover chỉ cung cấp lớp nước thường xuyên. Nhãn biển dùng thành phần nước chạm rìa, với DEM trung vị cách mực biển không quá 1 m tại vị trí được xác định có biển. Với các mảnh sông, vùng nước chạm rìa được gắn nhãn sông. Các vùng còn lại là hồ. Đây là nhãn gần đúng theo mảnh, nhất là vùng cửa sông và hồ bị cắt qua rìa.
- Danh mục giữ tối đa 12 mảnh mỗi nhóm theo thứ tự ứng viên đạt tiêu chí, với ngân sách 15.000.000 byte kể cả chỉ mục. Tệp không tải được được ghi vào báo cáo lọc.

## Định dạng dữ liệu v1

`Assets/Resources/Terrain/catalog.json` lưu mảng có thứ tự `tiles`, với mã, nhóm đúng tên `MapStyle`, tọa độ tâm địa lý, EPSG, biên UTM theo thứ tự trái, dưới, phải, trên, vùng khí hậu, tọa độ mẫu xuất phát `[cột, hàng]`, độ dài byte và SHA-256. Mỗi mã ứng với một tệp `<id>.bytes`. Hàng 0 ở phía bắc, cột 0 ở phía tây, tọa độ mẫu ở tâm phần tử. Khi bộ này phát hành, giữ nguyên từng tệp và vị trí của mục trong mảng. Bộ bổ sung dùng chỉ mục phiên bản/bộ riêng.

Sau khi giải nén gzip, mọi số nguyên dùng little endian. Các mặt phẳng lưu theo hàng, từ tây sang đông rồi bắc xuống nam.

| Offset | Kiểu | Nội dung |
|---:|---|---|
| 0 | 4 byte | Magic ASCII `XCTM` |
| 4 | uint16 | Phiên bản định dạng, bằng 1 |
| 6 | uint16 | Số mẫu một cạnh, bằng 267 |
| 8 | uint16 | Chiều dài cạnh theo mét, bằng 8.000 |
| 10 | int16 × số mẫu² | Độ cao tính theo 0,1 m |
| 142.588 | uint8 × số mẫu² | Nước theo enum game, 0 đất, 1 biển, 2 sông, 3 hồ |
| 213.877 | uint8 × số mẫu² | Mã lớp phủ ESA WorldCover |

## Chạy lại và xác thực

Dùng các thư viện Python đã ghi ở [Bước 1](README.md).

```bash
python3 Tools/MapData/pack_catalog.py --assets /tmp/xcity-catalog/Terrain --report /tmp/xcity-catalog/review
python3 Tools/MapData/pack_catalog.py --verify-only --assets Assets/Resources/Terrain
```

Lệnh xác thực kiểm tất cả kích thước và checksum, đọc lại từng mặt phẳng, đối chiếu dấu cao độ với mặt nạ nước, tính lại điểm xuất phát và kiểm ngân sách. Ô xuất phát mới kiểm ở độ phân giải nguồn và ở vị trí cắt giữa. Việc đọc trong Unity và chọn ô hợp lệ khi cắt theo seed thuộc bước sau.

## Kết quả đợt thử

| Nhóm | Số mảnh |
|---|---:|
| RiverDelta | 12 |
| CoastalBay | 12 |
| HighlandValley | 12 |
| Continent | 11 |
| Islands | 11 |

Tổng 58 mảnh và chỉ mục dùng 3.870.309 byte. Vùng giữa có từ 20,6% đến 99,9% đất đạt tiêu chí, tính theo từng mảnh. Bảy ứng viên dự phòng trả HTTP 503 trong lần chạy bổ sung. Các mã không đạt hoặc không đọc được nguồn có lý do trong bảng kiểm.
