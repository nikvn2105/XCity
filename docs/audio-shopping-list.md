# Danh sách âm thanh cần tìm (XCity)

## Yêu cầu chung
- **Giấy phép: CHỈ CC0** (quyết định của Anh NiK, 29/11). Repo đang công khai, nên **không** dùng Mixkit, Pixabay, Zapsplat hay âm thanh mua, vì giấy phép của chúng cấm phát tán file lẻ. Ghi nguồn vào `docs/audio-credits.md`.
- **Định dạng:** `.ogg` (Vorbis) hoặc `.wav`, 44,1 kHz. Âm nền dùng **mono**, trừ khi ghi khác.
- **Âm vòng lặp** (loop): dài 20–60 giây, **nối đầu và cuối liền mạch** để lặp không bị khựng. Nên cắt ở điểm sóng âm đi qua 0.
- **Âm ngắn** (hiệu ứng): dài dưới 1,5 giây, không có khoảng lặng ở đầu.
- **Âm lượng:** chuẩn hóa về khoảng −16 LUFS. Âm nền nên nhỏ hơn khoảng −20 LUFS.
- **Tổng dung lượng:** cố gắng dưới **8 MB** sau khi nén.
- **Nguồn CC0:** freesound.org (ở bộ lọc License chọn **Creative Commons 0**), Kenney.nl/assets (tất cả gói đều CC0), OpenGameArt.org (lọc theo CC0). **Không** dùng Sonniss GDC: miễn phí nhưng không phải CC0.

## A. Âm nền theo môi trường (vòng lặp)
| # | Tên file đề xuất | Mô tả | Ghi chú |
|---|---|---|---|
| 1 | `amb_traffic_light.ogg` | Xe cộ thưa, nghe từ xa | Dùng ban đêm, khu ngoại ô |
| 2 | `amb_traffic_busy.ogg` | Phố đông, tiếng xe ồn liên tục | Giờ cao điểm, trung tâm |
| 3 | `amb_city_day.ogg` | Thành phố ban ngày: người nói xa, tiếng xa lẫn lộn | Có thể bỏ nếu số 2 đã đủ |
| 4 | `amb_birds_morning.ogg` | Chim hót buổi sáng | 5h–9h, khu nhiều cây hoặc công viên |
| 5 | `amb_crickets_night.ogg` | Dế và côn trùng đêm | Sau 20h, khu nhà thấp tầng |
| 6 | `amb_wind_high.ogg` | Gió trên cao | Khi camera ở rất cao |
| 7 | `amb_river.ogg` | Nước sông chảy nhẹ | Gần sông. Đoạn ghềnh cần bản to hơn |
| 8 | `amb_sea_waves.ogg` | Sóng biển vỗ bờ | Gần biển. Thay tiếng sóng hiện đang tạo bằng code |
| 9 | `amb_rain_light.ogg` | Mưa nhỏ | Khi trời mưa |
| 10 | `amb_rain_heavy.ogg` | Mưa to, có tiếng mưa rơi trên mái | Có thể dùng một bản mưa cho cả hai mức |
| 11 | `amb_construction.ogg` | Công trường: búa, máy khoan xa | Quanh nhà đang xây, có thể bỏ |

## B. Tiếng lẻ ngẫu nhiên (ngắn, phát thỉnh thoảng)
| # | Tên file | Mô tả |
|---|---|---|
| 12 | `sfx_horn_1..3.ogg` | 2–3 tiếng còi xe khác nhau, nghe xa |
| 13 | `sfx_bus_brake.ogg` | Tiếng xả hơi phanh xe buýt khi vào trạm |
| 14 | `sfx_bus_door.ogg` | Tiếng cửa xe buýt mở, đóng |
| 15 | `sfx_metro_pass.ogg` | Tiếng tàu metro chạy rầm rì dưới đất, phát gần ga |
| 16 | `sfx_siren_ambulance.ogg` | Còi xe cứu thương, vòng lặp ngắn |
| 17 | `sfx_siren_fire.ogg` | Còi xe cứu hỏa |
| 18 | `sfx_siren_police.ogg` | Còi xe cảnh sát |
| 19 | `sfx_thunder_1..2.ogg` | Sấm xa khi mưa to |
| 20 | `sfx_dog_bark.ogg` | Chó sủa xa, khu dân cư, phát rất hiếm |

## C. Tiếng giao diện và thao tác (ngắn, rõ, không ồn)
| # | Tên file | Mô tả |
|---|---|---|
| 21 | `ui_click.ogg` | Bấm nút |
| 22 | `ui_open.ogg` / `ui_close.ogg` | Mở, đóng bảng |
| 23 | `ui_build.ogg` | Đặt công trình, nghe "bụp" có độ nặng |
| 24 | `ui_road.ogg` | Xây đường, tiếng nhựa đường hoặc đá rải |
| 25 | `ui_bulldoze.ogg` | Phá dỡ, tiếng đổ vỡ ngắn |
| 26 | `ui_undo.ogg` | Hoàn tác, tiếng tua ngược nhẹ |
| 27 | `ui_terrain.ogg` | Nâng, hạ đất, tiếng đất lở nhẹ |
| 28 | `ui_money.ogg` | Thu tiền hoặc ngân sách dương, tiếng xu |
| 29 | `ui_alert.ogg` | Cảnh báo: cháy, thiếu điện… |
| 30 | `ui_milestone.ogg` | Mở khóa công trình hoặc đạt mốc dân số, nghe vui |

## D. Nhạc nền (không bắt buộc)
| # | Tên file | Mô tả |
|---|---|---|
| 31 | `music_day_1..3.ogg` | Nhạc nhẹ, thư thái, 2–4 phút, stereo |
| 32 | `music_night_1..2.ogg` | Nhạc đêm, chậm hơn |

## Mức tối thiểu để làm việc âm thanh
Nếu muốn ít file, chỉ cần các số: **1, 2, 4, 5, 7, 8, 9, 12, 16, 21, 23, 25, 29**. Đó là 13 file.

## Khi có file
Chép file vào `Assets/Resources/Audio/` rồi báo Claude. Claude viết prompt nối âm thanh vào game: trộn âm lượng theo giờ và vị trí camera, và thêm 3 thanh âm lượng trong Cài đặt.
