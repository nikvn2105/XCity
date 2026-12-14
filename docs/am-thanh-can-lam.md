# XCity — Âm thanh và nhạc còn thiếu

> Ngày 2026-12-14 · Dựa trên `main` `c195b635` và kế hoạch `docs/superpowers/specs/2026-12-12-audio-upgrade-plan.md`
> Hiện có đủ 54 file mà code đang nạp. Bảng dưới chỉ liệt kê file **mới**.

## Quy cách chung

| | Nhạc | Âm nền (lặp) | Hiệu ứng ngắn |
|---|---|---|---|
| Định dạng | `.ogg` Vorbis 128–160 kbps, stereo | `.ogg` Vorbis ~112 kbps, stereo | `.ogg` Vorbis ~96 kbps, mono |
| Độ to | −16 LUFS | −20 LUFS | đỉnh −3 dBFS |
| Đầu/cuối | cắt lặng, nhỏ dần 1–2 s cuối | **nối lặp liền mạch**, không lặng | cắt lặng đầu |
| Thư mục | `Assets/Resources/Audio/music/` | `Assets/Resources/Audio/ambience/` | `Assets/Resources/Audio/sfx/` |

- Tên file viết **đúng từng chữ**, chữ thường; sai tên là game không nạp.
- Mỗi tâm trạng nhạc tối đa **12 bài**, đánh số liên tục từ `_1` (thiếu `_2` thì `_3` trở đi vẫn được nạp, nhưng nên đánh liền).
- File lưu bằng Git LFS như file cũ. Anh gửi file, em/Codex tạo `.meta` (nhạc để kiểu **Streaming**).

## 1. Nhạc (Suno, Instrumental trừ radio)

| Tâm trạng | Tên file | Số bài | Prompt gợi ý | Code đã hỗ trợ? |
|---|---|---|---|---|
| Chiều tối 17:30–19:30 | `music_evening_1.ogg` … `music_evening_4.ogg` | 3–4 | `warm sunset city-pop, saxophone, mellow synth pads, 85 bpm, instrumental` | Đang làm (Codex TK1) |
| Menu / tạm dừng | `music_menu_1.ogg`, `music_menu_2.ogg` | 1–2 | `cinematic hopeful city theme, Vietnamese flute, orchestral, building up, instrumental` | Đang làm (Codex TK1) |
| Mốc dân số, lên cấp (3–6 s) | `music_stinger_1.ogg` … `music_stinger_4.ogg` | 3–4 | `short triumphant fanfare, 4 seconds, bright brass and bells` | Đang làm (Codex TK1) |
| Radio trong xe (có lời) | `music_radio_1.ogg` … `music_radio_8.ogg` | 4–8 | `Vietnamese city pop, female vocal, 90s retro, radio-friendly` | **Chưa** (PR 5, tùy chọn) |

### Làm mới (tùy chọn, thay file cũ cùng tên)

| Tâm trạng | Hiện có | Có thể thêm tới | Prompt gợi ý |
|---|---|---|---|
| Sáng | `music_morning_1..3` | `music_morning_4..6` | `gentle Vietnamese morning, dan tranh and soft piano, light acoustic guitar, 80 bpm, calm, instrumental` |
| Ngày | `music_day_1..6` | — | `upbeat city-builder lo-fi, Rhodes piano, light percussion, warm bass, 95 bpm, instrumental` |
| Đêm | `music_night_1..4` | `music_night_5..6` | `chill night jazz, muted trumpet, brushed drums, vinyl crackle, 70 bpm, instrumental` |
| Mưa | `music_rain_1..3` | `music_rain_4` | `rainy ambient piano, sparse, melancholic, soft strings, 65 bpm, instrumental` |

Bài cùng tâm trạng nên cùng giọng, nhịp gần nhau; dài 2:30–3:30.

## 2. Âm nền lặp (không dùng Suno)

| Tên file | Dùng cho | Độ dài | Code đã hỗ trợ? |
|---|---|---|---|
| `amb_engine_car_idle.ogg` | Ô tô nổ máy đứng yên (trong xe) | 4–8 s lặp | Chưa (PR 4) |
| `amb_engine_car_drive.ogg` | Ô tô đang chạy, đổi cao độ theo tốc độ | 4–8 s lặp | Chưa (PR 4) |
| `amb_engine_bus.ogg` | Động cơ xe buýt | 4–8 s lặp | Chưa (PR 4) |
| `amb_cabin_rain_roof.ogg` | Mưa gõ mái xe | 10–20 s lặp | Chưa (PR 4) |
| `amb_footsteps_pavement.ogg` | Bước chân trên vỉa hè (đi bộ theo dân) | 4–8 s lặp, nhịp đều | Chưa (PR 4) |

Động cơ nên thu ở **một tốc độ vòng tua ổn định** (không tăng ga) để game tự đổi cao độ.

## 3. Hiệu ứng ngắn

| Tên file | Dùng cho | Độ dài | Code đã hỗ trợ? |
|---|---|---|---|
| `sfx_radio_static.ogg` | Tiếng rè khi đổi kênh radio | ~0,3–0,5 s | Có tiếng rè tạo bằng code; nạp file thay thế **chưa chắc** — cần kiểm tra sau khi Codex xong |
| `sfx_tyre_pass.ogg` | Xe lướt qua sát bên (Doppler) | 1–2 s | Chưa (PR 4) |
| `sfx_footstep_1.ogg` … `sfx_footstep_8.ogg` | **Từng bước chân rời** trên vỉa hè (giày thường, gạch/bê tông). Game tự phát theo nhịp đi, đổi bước ngẫu nhiên, lệch cao độ/âm lượng nhẹ → thật hơn vòng lặp | 0,15–0,35 s mỗi file, mono, cắt sát đầu bước, đuôi tự nhiên, −20 LUFS | Đang làm (Codex TK1); thay cho `amb_footsteps_pavement` |

Bước chân: thu thật (hoặc thư viện SFX) 6–8 bước **khác nhau** cùng một người, cùng mặt đường; có chút tiếng vang phố, không nhạc nền, không tiếng ồn khác. Tránh tiếng tạo bằng máy (click khô, đều tăm tắp).

## Thứ tự nên làm

1. `music_evening_*`, `music_menu_*`, `music_stinger_*` — code sắp có, thả file vào là chạy.
2. 5 âm nền + `sfx_tyre_pass` — cần PR 4 nối code.
3. `music_radio_*` — tùy chọn, sau cùng.

Lưu ý: kiểm tra gói Suno của anh có cho dùng nhạc trong game thương mại không.
