# Việc tiếp theo (29/11)

## Đã gộp hôm nay
- Bước 1–4 giao thông, quận (6a), chính sách quận (6b mô phỏng).
- Bờ sông mềm, sửa nước bẩn và đèn tín hiệu.
- Cần điều khiển camera: xoay tại chỗ, nghiêng tự do từ −60° đến 89°, chạm mép để xoay 45° hoặc nghiêng 20°.
- Sửa lỗi theo dõi xe nhảy sang xe khác.

## Anh NiK
1. **Tạo tag `v0.1.0-demo.20`** trỏ vào `main`, rồi thử trên iPhone:
   - cần điều khiển camera;
   - theo dõi xe;
   - đèn giao thông và công cụ Sửa đường;
   - tô quận;
   - FPS khi nhìn thấp về phía chân trời.
2. **Giao Codex** (lần lượt, mỗi việc một PR):
   - a. `docs/codex-pedestrian-street.md`: loại đường **Phố đi bộ**.
   - b. `docs/codex-6b-policy-ui.md`: **giao diện chính sách**. Làm sau a, hoặc song song vì hai việc sửa file khác nhau.
3. **Giao Antigravity**:
   - `docs/lod-crossfade.md`: chi tiết **tan dần** khi kéo camera ra xa.
   - Xong thì xem lại trong Unity: nước bẩn trong mờ, đèn đêm, bờ sông mới, camera.
4. **Chốt hai con số 6b** sau khi Claude đo bằng Metropolis: ưu đãi thuế −3 hay −2 điểm, phí rác 25 hay 15.

## Bạn của Anh NiK
Đọc `docs/roadmap-next.md` trước. Gợi ý theo người:
- **QQBlack113** (đã làm luồng xe 5a và xe buýt 5b):
  - Xe buýt tấp vào làn ngoài để đón khách, ô tô vượt được xe buýt đang dừng.
  - Sau đó làm **tàu điện ngầm (5d)**.
  - Tránh sửa `CitySimulation.Policies.cs` và phần Phố đi bộ đang có người làm.
- **Bạn mới**, chọn một trong hai việc ít đụng code người khác:
  - **Âm thanh**: tiếng xe theo mật độ giao thông, chim buổi sáng, mưa, có nút tắt. Làm trong `XCityAudioSystem`.
  - **Thời tiết**: mưa (vệt mưa, mặt đường ướt), sương sớm, tắt được ở mức đồ họa Thấp.

Mỗi bạn tạo nhánh dạng `<tên>/<việc>`, mở PR. Claude review rồi gộp khi Anh NiK đồng ý.

## Claude (em) làm tiếp
- Đo lại 6b bằng kịch bản Metropolis và đề xuất con số cuối cùng.
- Sửa lỗi theo dõi **tàu thuyền** bị nhảy, giống lỗi xe đã sửa.
- Thành phố mẫu thiếu bãi rác ở khu dân cư: thêm bãi rác, có thể thêm vài ngã tư có đèn và một đoạn phố đi bộ.
- Review và gộp các PR của Codex, Antigravity và các bạn.
- **6c**: thống kê và biểu đồ, viết prompt sau khi giao diện chính sách xong.
- **6d**: tuổi và học vấn, thiết kế trước khi giao.
