# Bước 0a: thông số khuôn viên và ô mở rộng (bản đề xuất để Anh NiK duyệt)

**Trạng thái:** **Anh NiK đã duyệt (05/12)**: kích thước tạm ổn, bãi đáp đặt trên mái, bến xe buýt 2 cổng. Chưa code.

## Quy ước chung
- **Đơn vị: mét.** Kích thước là bội số của 4 m (bằng `ZoneUnit`) để khớp với dải phân khu và lô nhà.
  - Tham chiếu: đường phố 2 làn rộng 9 m (2×3 m lòng đường + 2×1,5 m vỉa hè); nhà 1 lô rộng 4 m.
- **Hướng:** **mặt tiền** (cạnh trước) quay ra đường, giống cách đặt công trình V2 hiện nay.
  - **Rộng** là kích thước dọc theo mặt tiền; **Sâu** là kích thước vuông góc với đường.
- **Cổng xe:** nằm trên mặt tiền và nối với `BuildingEntity.Access`. Xe ra vào ở đây; vào tới cổng thì "vào gara" (biến mất).
  - Vị trí ghi theo mặt tiền: **Trái**, **Giữa** hoặc **Phải**.
- **Ô mở rộng:**
  - **T** = sát cạnh trái, **P** = sát cạnh phải, **S** = phía sau;
  - mỗi ô có kích thước cố định và danh sách loại khối được đặt vào;
  - ô T/P có mặt tiền riêng (lối xe riêng ra đường), ô S dùng chung cổng của công trình mẹ.
- Khi đặt công trình mẹ, bản xem trước **hiện mờ các ô mở rộng** để người chơi chừa chỗ. Ô bị chiếm thì hiện đỏ kèm lý do.
- **Hạng 1** không có ô mở rộng. Nâng cấp 1 lần thì đổi sang **hình "đã nâng cấp"** cùng kích thước và thêm 1 xe.

## Bảng khuôn viên

| # | Công trình | Hiện tại (V1) | **Rộng × Sâu** | Cổng xe | Chỗ đỗ gốc | Ô mở rộng (Rộng × Sâu → khối được đặt) |
|---|---|---|---|---|---|---|
| 1 | Trạm cứu hỏa nhỏ (`FireStationSmall`) | 4×4 | **12 × 16** | Giữa | 1 | Không. Nâng cấp: thêm 1 cửa cuốn, 1 xe |
| 2 | Trạm cứu hỏa quận (`FireStation`) | 8×8 | **20 × 20** | Trái | 3 | T 8×12 → Gara · P 8×12 → Gara · **Mái:** bãi đáp |
| 3 | Trụ sở PCCC tỉnh (`ProvincialFireStation`) | 12×8 | **28 × 24** | Giữa | 6 | T 12×12 → Gara · P 12×12 → Gara · **Mái:** bãi đáp |
| 4 | Phòng khám (`Clinic`) | 4×4 | **12 × 12** | Phải | 1 | Không. Nâng cấp: thêm mái che xe, 1 xe |
| 5 | Bệnh viện quận (`Hospital`) | 8×8 | **24 × 20** | Phải | 3 | T 8×12 → Gara · P 8×12 → Gara · **Mái:** bãi đáp |
| 6 | Bệnh viện tỉnh (`ProvincialHospital`) | 12×8 | **32 × 28** | Phải | 6 | T 12×12 → Gara · P 12×12 → Gara · **Mái:** bãi đáp |
| 7 | Chốt công an (`PolicePost`) | 4×4 | **8 × 12** | Giữa | 2 | Không. Nâng cấp: thêm 1 chỗ đỗ, 1 xe |
| 8 | Đồn công an quận (`PoliceStation`) | 8×8 | **20 × 16** | Trái | 3 | T 8×12 → Gara · P 8×12 → Gara · **Mái:** bãi đáp |
| 9 | Trụ sở công an tỉnh (`ProvincialPolice`) | 12×8 | **28 × 24** | Giữa | 6 | T 12×12 → Gara · P 12×12 → Gara · **Mái:** bãi đáp |
| 10 | Bến xe buýt (`BusDepot`) | 8×8 | **24 × 24** | Trái (vào) + Phải (ra) | 6 | T 12×8 → Nhà để xe buýt · P 12×8 → Nhà để xe buýt |
| 11 | Ga tàu hàng (`RailFreightStation`) | theo ray | **giữ theo ray** + sân xe **16 × 12** ở mặt đường | Giữa sân xe | 2 | T 12×12 → Bãi container · P 12×12 → Bãi container · S 12×12 → Bãi container · thêm T2 8×12 và P2 8×12 → Gara đầu kéo |
| 12 | Cảng hàng hóa (`CargoPort`) | 16×12 | **giữ theo bờ** + sân xe **16 × 12** phía đất liền | Giữa sân xe | 2 | 3 ô 12×12 → Bãi container cảng · 2 ô 8×12 → Gara đầu kéo |
| 13 | Kho nông sản (`FarmWarehouse`) | 8×8 | **20 × 16** | Phải | 3 | T 8×8 → Gara xe nông sản · S 8×8 → Silo · P 8×8 → Gara / Silo |
| 14 | Nhà máy xay (`RiceMill`) | 8×8 | **16 × 16** | Trái | 2 | T 8×8 → Gara giao gạo · P 8×8 → Gara giao gạo |
| 15 | Bãi rác (`Landfill`) | 4×4 | **24 × 24** | Trái | 4 | T 8×12 → Gara xe rác · P 12×8 → Xưởng xử lý phụ |
| 16 | Lò đốt rác (`Incinerator`) | 4×4 | **16 × 16** | Phải | 4 | T 8×12 → Gara xe rác · P 12×8 → Xưởng xử lý phụ |
| 17 | Trung tâm tái chế (`RecyclingCentre`) | 4×4 | **16 × 16** | Trái | 4 | T 8×12 → Gara xe rác · P 12×8 → Xưởng xử lý phụ |

Ghi chú:
- **Ga hàng và cảng** giữ phần bám ray hoặc bờ như hiện nay. Chỉ thêm **sân xe đầu kéo** ở phía đường, và các ô mở rộng xếp quanh sân xe.
- **Bãi đáp trực thăng đặt trên mái** (Anh NiK chốt). Chỉ có ở hạng 2–3 của cứu hỏa, bệnh viện và công an, mỗi công trình tối đa 1. Nâng cấp bằng một nút trong Inspector, giống hạng 1: không chiếm ô, không đổi kích thước khuôn viên, chỉ đổi hình mái (sàn đáp chữ H, đèn viền, cột gió). Tòa nhà chính phải có mái phẳng đủ rộng (tối thiểu 10×10 m) để đặt sàn đáp.
- **Nhà máy, xưởng tự mọc** giữ kích thước lô phân khu hiện tại, không có ô mở rộng. Số xe tự tăng theo cấp nhà (1 → 3).

## Số xe (đã chốt ở bước trước, ghi lại cho đủ)
| Nhóm | Gốc → tối đa | Mỗi khối gara thêm |
|---|---|---|
| Hạng 1 (cứu hỏa, phòng khám) | 1 → 2 | Nâng cấp 1 lần +1 |
| Chốt công an | 2 → 3 | Nâng cấp 1 lần +1 |
| Hạng 2 | 3 → 7 | +2 |
| Hạng 3 | 6 → 12 | +3 |
| Bến xe buýt | 6 → 14 | +4 |
| Ga hàng, cảng | 2 → 8 | +3 |
| Kho nông sản | 3 → 7 | +2 |
| Nhà máy xay | 2 → 6 | +2 |
| Rác (3 loại) | 4 → 10 | +3 |

## Hình ảnh (dựng bằng `MeshBuilder`, phong cách hiện có)
- **Khuôn viên:** nền sân bê tông, vạch đỗ đúng số chỗ đỗ gốc, cổng xe có barie hoặc cửa cuốn, tòa nhà chính lùi vào trong sân.
- **Khối mở rộng:** mỗi **loại** khối có một mô hình gốc co giãn theo kích thước ô. Phần **nối** (tường chung, sân lát liền, cổng phụ) dựng riêng theo từng ô T, P hoặc S để liền khối với khuôn viên.
- **Hạng 1 "đã nâng cấp":** cùng kích thước, thêm đúng chi tiết ghi ở cột Ô mở rộng.

## Ảnh hưởng cần biết
- Công trình to hơn **2–6 lần diện tích**, nên khó chen vào khu đã xây dày. Thành phố mẫu sẽ phải dựng lại.
- **Bán kính phục vụ giữ nguyên** (tính bằng mét từ tâm công trình), nên vùng phủ gần như không đổi.
- Save tăng lên `FormatVersion = 3`. Save cũ bị báo không tương thích và cho xóa.

## Đã chốt
1. Kích thước khuôn viên: tạm ổn, chỉnh lại sau khi thử trên bản đồ thật.
2. Bãi đáp trực thăng: đặt trên mái cho mọi công trình hạng 2–3.
3. Bến xe buýt: 2 cổng (vào bên trái, ra bên phải), xe chạy một chiều trong sân.
