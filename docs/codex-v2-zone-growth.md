# Codex: tô khu xong mà không mọc nhà (V2)

- **Nhánh:** `v2/zone-growth-fix` từ `v2/gridless` (`b41f02f`), gộp vào `v2/gridless`.
- **Anh NiK báo, kèm ảnh:** thành phố mới có một con đường. Chọn Nhà ở, mật độ "Tự động", kéo tô dọc đường (gợi ý "Kéo chọn vùng cạnh đường"). **Không thấy công trình nào mọc lên.** HUD: 0 dân, 41.394 tiền, ngày 1, 10:40, thanh nhu cầu R có giá trị.

## Nguyên nhân (Claude đọc `Simulation/V2/CityEconomyV2.cs` và `UtilitiesV2.cs`)
1. **Nhà mọc quá chậm.** `Grow()` chỉ chạy khi `(TickCount - 1) % 40 == 0`, tức mỗi 40 tick. Mỗi lần chạy thì **chỉ đặt tối đa 1 công trình** (`break` sau `TryPlaceOnParcel`). Ở tốc độ 1× (1,5 giây mỗi tick) là **khoảng 1 nhà mỗi phút** cho cả thành phố. V1 cho **mọi ô đã tô** cùng tung xác suất mọc ở mỗi tick, nên nhà mọc song song và rất nhanh.
2. **Một nhà thiếu điện là cả thành phố ngừng mọc.** Dòng đầu `Grow()`:
   `if (Money < ZoneCost || Utilities.UnpoweredZones != 0 || Utilities.UnwateredZones != 0) return;`
   Chỉ cần **một** công trình ở bất kỳ đâu thiếu điện hoặc nước thì không lô nào trên toàn bản đồ được mọc.
3. **Điều kiện tiện ích khắt khe hơn V1 và không có thông báo.** `HasDevelopmentHeadroom` bắt buộc mạng đường của lô phải đủ **điện, nước sạch và thoát nước thải**. V1 chỉ cần đường và điện để nhà mọc, nước dùng cho việc nâng cấp. Thành phố mới chưa có nhà máy thì không có gì mọc.
   - Thông báo thiếu điện và nước trên HUD đếm theo **công trình đã có** (`UnpoweredZones`). Khi chưa có nhà nào thì **không có cảnh báo**, nên người chơi không biết vì sao không mọc.
4. **Cần xác minh thêm:** thao tác tô có thật sự gán khu không. Trong ảnh, các ô cạnh đường vẫn màu xanh nhạt (màu của ô chưa tô?). Kiểm tra `PaintZoneV2` → `AssignZoneInBrush` trên điện thoại: vùng chạm, bán kính `ZoneBrushDepth * 4`, `FrontageZoneDensity` khi chọn "Tự động", và việc `CommitZoneStrokeV2` có chạy khi nhấc tay không.

## Việc cần làm
1. **Mọc nhà song song như V1:**
   - mỗi tick (hoặc mỗi vài tick), mọi lô hàng đầu đã tô, còn trống và đủ điều kiện đều tung xác suất mọc theo nhu cầu, giống công thức `DevelopmentChance` của V1 (đã tách sang `Simulation/Rules` ở 14.2);
   - giới hạn **số nhà mọc mỗi tick** bằng một hằng số, gợi ý 8–16, để không giật khung hình;
   - nhà mới mọc vẫn đi qua hoạt ảnh xây dựng như hiện nay.
2. **Bỏ khóa toàn thành phố:** xét điện, nước **theo từng mạng hoặc từng lô** (`HasDevelopmentHeadroom` đã làm theo mạng). Xóa điều kiện `UnpoweredZones != 0 || UnwateredZones != 0` ở đầu `Grow()`.
3. **Điều kiện mọc nhà:**
   - đồng bộ với V1: **chỉ cần đường + điện** để mọc;
   - nước sạch và thoát nước thải dùng cho việc **nâng cấp mức** và cho độ hài lòng;
   - nếu muốn giữ yêu cầu nước để mọc thì **phải ghi lý do trong PR, chờ Anh NiK chọn**.
4. **Thông báo rõ khi không mọc được:**
   - đếm **số lô đã tô mà đang chờ** vì thiếu điện, thiếu nước hoặc thiếu nhu cầu;
   - HUD hiện cảnh báo điện hoặc nước ngay cả khi chưa có nhà nào;
   - chạm vào lô đã tô thì bảng thông tin ghi lý do, ví dụ "Cần điện", "Cần nước", "Chưa có nhu cầu", "Chờ mọc nhà";
   - hướng dẫn cho thành phố đầu tiên nhắc xây nhà máy điện và trạm nước sau khi tô khu.
5. **Tô khu trên điện thoại:**
   - ô đã tô phải **đổi màu theo loại** ngay khi kéo (R xanh lá, C xanh dương, I vàng), khác với ô chưa tô;
   - kéo qua đầu và cuối đoạn đường, đường cong, hai bên đường đều gán đúng;
   - có hoàn tác.

## Test bắt buộc
- Đường + tô 20 lô R + nhà máy điện nối đường: sau 20 tick có **ít nhất 10 nhà**. Ghi con số thực tế vào PR.
- Không có điện thì không mọc nhà, và đếm được số lô chờ vì thiếu điện.
- Thêm một khu khác có nhà thiếu điện: các lô ở **mạng có điện vẫn mọc** (không bị khóa toàn thành phố).
- Giới hạn số nhà mọc mỗi tick được tôn trọng.
- `PaintZoneV2` với mật độ "Tự động" gán đúng loại và mật độ, hoàn tác được.

## Ràng buộc
- **Thành phố mẫu và hash benchmark sẽ đổi**, vì tốc độ mọc nhà đổi. Ghi số dân, tiền và hash mới, lý do, và so với trước (30.812 dân, 4.732.004 tiền, `82B15844C28663ED`). Hash chỉ dùng số nguyên, cùng kết quả trên x64 và ARM64.
- Không đổi định dạng save V2.
- Không cấp phát bộ nhớ trong mỗi khung hình. Chữ tiếng Việt đặt trong `UiText.cs`.
- Có ảnh Unity: tô khu → nhà mọc dần, và cảnh báo thiếu điện khi chưa có nhà.
