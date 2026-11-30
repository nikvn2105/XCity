# Codex: lộ trình bước 3 → 6 (cao tốc, ngoài map, cao tốc trên cao, xe nâng ga hàng)

Anh NiK đã chốt thứ tự. **Làm tuần tự**, mỗi bước là một hoặc vài PR riêng, mở từ `main` mới nhất. Bước 1 (`docs/codex-emergency-dispatch.md`) và bước 2 (`docs/codex-freight-missions.md`) đã có prompt riêng.

## Ràng buộc chung (mọi PR)
- Hai lệnh sau phải đạt:
  ```bash
  dotnet test Tests/XCity.Simulation.Tests
  ```
  ```bash
  dotnet build Tests/XCity.CompileCheck
  ```
  CI GitHub cũng phải xanh.
- **Golden `UtilityPerfTests` không đổi.** Thành phố không dùng tính năng mới phải chạy y hệt. Nếu buộc phải đổi, ghi lý do và số mới trong PR.
- **Save:**
  - tăng `CurrentSchemaVersion` lên số kế tiếp **tại thời điểm làm** (hiện là 42, nhưng có PR khác đang mở);
  - chỉ lưu thưa;
  - **save cũ phải tải được**, và phải có test cho việc này.
  - **Lưu ý:** trên máy thật, `JsonUtility` đọc mảng null thành mảng rỗng. `TryRestore` đã chuyển mảng rỗng về null. Mảng mới phải coi null và rỗng như nhau. Test bằng `UnityJsonSaveTests.LikeJsonUtility`.
- **Hiệu năng (iPhone 11):**
  - mức Thấp và Trung bình ≥ 30 FPS;
  - không cấp phát bộ nhớ trong mỗi khung hình; dùng pool;
  - tìm đường chỉ chạy khi có sự kiện, không chạy mỗi khung hình;
  - tính toán nặng chạy trên luồng nền như luồng xe 5a.
- Logic mới viết C# thuần trong `CitySimulation*.cs` hoặc file riêng, thêm vào csproj của test. Có test xUnit.
- Chữ giao diện bằng tiếng Việt, đặt trong `UiText.cs`.
- Mô tả PR có ảnh từ workflow preview, và ghi rõ **những gì chưa kiểm tra**.
- Test đổi bản đồ chung phải nằm trong `[Collection("WorldMap")]`.

---

## Bước 3: cao tốc mặt đất, cao tốc trên cao, lối vào từ ngoài map, nút giao hình thoi
Chia làm 4 PR, làm theo thứ tự **3a → 3a2 → 3b → 3c**. Cao tốc trên cao (3a2) phải xong trước 3b, để tuyến cao tốc từ cổng **đi qua được cả sông, hồ, biển**.

### 3a. Loại đường Cao tốc (`codex/highway-road`)
- Thêm `RoadType.Highway` vào `RoadCatalog.cs`, cạnh `Street, Avenue, OneWay, Boulevard, Pedestrian`.
- **Mặt cắt Anh NiK đã chốt:**
  - mỗi chiều có 2 làn chính và 1 **làn khẩn cấp ở mép ngoài**; tổng 6 làn, rộng **3 ô**;
  - hai chiều tách nhau bằng dải phân cách giữa;
  - làn khẩn cấp cũng là **làn tăng tốc và giảm tốc** ở đoạn gần lối ra vào;
  - xe thường không chạy trên làn khẩn cấp, trừ đoạn nhập và tách làn.
- Dùng lại cách đại lộ 2 ô ghép cặp (`RoadCatalog.IsPaired`, `TryBuildWideRoad`), mở rộng cho 3 ô. Đọc `CitySimulation.Avenues.cs` trước khi làm.
- **Cao tốc phải cong được** (Anh NiK yêu cầu):
  - dùng công cụ đường cong 3 chạm có sẵn (`RoadSegment`, `CitySimulation.RoadSegments.cs`, `CurvedRoadMotion.cs`);
  - **lưu ý:** công cụ cong hiện chỉ hỗ trợ đường **1 ô** ("Paired road types use a single tile width in the curve tool"), nên phải mở rộng cho dải 3 ô;
  - **bán kính cong tối thiểu** (gợi ý ≥ 8 ô tính ở tim đường) đặt thành hằng số; cong gắt hơn thì xem trước báo đỏ;
  - các ô lưới mà dải cong đi qua đều thành ô cao tốc;
  - mặt đường, vạch làn, hàng rào giữa và làn khẩn cấp vẽ theo spline liền, không gãy theo ô;
  - xe bám theo đường cong đúng làn (`CurvedRoadMotion`);
  - **cao tốc trên cao (3a2) cũng phải cong được**, kể cả đoạn dốc, giống cầu vượt cong ở #83 và #86.
  - **Test bắt buộc:** cung cong đúng bán kính thì đặt được, cong gắt hơn thì bị từ chối; xe đi hết đoạn cong không rời làn; lưu và tải lại giữ nguyên đường cong.
- **Cao tốc không có lối vào nhà:**
  - `BuildingAccessRoad` và `GetAccess` không tính ô cao tốc;
  - không có vỉa hè, người đi bộ, trạm buýt hay đỗ xe ven đường;
  - không giao cùng mức với đường thường; chỉ nối được qua nhánh của nút giao (3c) hoặc qua cầu vượt.
- **Luồng xe 5a:** sức chứa cao hơn đại lộ (gợi ý 2 lần), tốc độ nhanh hơn. Chốt con số bằng `EconomyReportTests` hoặc test luồng xe.
- Giá, phí bảo trì và mức mở khóa theo dân số: đề xuất trong PR.
- Hình ảnh: mặt đường, vạch làn, vạch làn khẩn cấp, dải giữa có hàng rào tôn sóng, đèn cao áp. Có bản xem từ xa (LOD).
- **Test bắt buộc:**
  - xây và phá cao tốc;
  - nhà sát cao tốc không có lối vào;
  - không nối cùng mức với đường thường;
  - lưu và tải lại; tải save cũ;
  - golden không đổi.

### 3a2. Cao tốc trên cao (`codex/elevated-highway`)
Nội dung giống mục **5a** ở dưới, nhưng làm ngay sau 3a. Tóm tắt:
- 3 mức cao độ cố định;
- dốc tính theo mức và bo mượt;
- vượt được đường bộ, ray, **mặt nước** và đất trống;
- **cong được** như cao tốc mặt đất (xem 3a);
- trụ cầu tránh lòng đường và ray; **trên mặt nước, trụ đặt trong nước** với khoảng cách giữa hai trụ tối đa là hằng số;
- bên dưới cầu vẫn xây đường và ray được.

### 3b. Lối vào từ ngoài map (`codex/map-connections`)
- **Kết nối ngoài map** là ô đường nằm ở mép bản đồ, được đánh dấu là cổng. Hiện game **chưa có khái niệm này**.
- **Map mới:** khi tạo map, sinh sẵn **một tuyến cao tốc** chạy từ mép này sang mép kia.
  - Đi trên mặt đất khi có thể.
  - Gặp **nước** (sông, hồ, biển) hoặc dốc gắt thì chuyển sang **đoạn trên cao** (3a2), có dốc lên và dốc xuống ở hai đầu.
  - Ưu tiên tuyến ít đoạn trên cao nhất.
  - Tuyến dùng **đoạn cong** (bán kính ≥ mức tối thiểu) để vòng tránh địa hình, không chỉ đi thẳng hoặc gãy góc vuông.
  - Tất định theo seed.
  - Hai đầu tuyến là cổng.
  - Người chơi không phá được ô cổng, nhưng phá được phần giữa (cảnh báo trước).
- **Save cũ:** không tự sinh cao tốc. Cho người chơi tự kéo cao tốc tới mép map để tạo cổng.
- Luồng xe coi cổng là điểm đi và điểm đến hợp lệ. **Chưa tính** hàng hóa hay dân từ ngoài map; phần đó ở bước 4.
- **Test bắt buộc:**
  - map mới cùng seed sinh cùng tuyến;
  - đoạn qua nước luôn là đoạn trên cao, không có ô cao tốc mặt đất nằm trên nước;
  - map có sông chắn ngang (Continent) vẫn sinh được tuyến hoàn chỉnh từ cổng này sang cổng kia;
  - cổng không phá được;
  - save cũ không bị thêm cao tốc;
  - golden không đổi (golden dùng save hoặc map cũ).

### 3c. Nút giao hình thoi đặt sẵn (`codex/diamond-interchange`)
- Công cụ **đặt nút giao hình thoi lên cao tốc có sẵn**:
  - một cầu đường địa phương vượt qua cao tốc (dùng lại cầu vượt ở `CitySimulation.Overpasses.cs`, #83 và #86);
  - **4 nhánh một chiều**;
  - trên mỗi chiều cao tốc, **lối ra nằm trước lối vào**.
- Mỗi nhánh nối với làn khẩn cấp ở đoạn tăng tốc hoặc giảm tốc, dài khoảng 3–4 ô.
- Bản xem trước có màu xanh (đặt được) hoặc đỏ (không đặt được), kèm lý do: vướng nhà, dốc gắt, nước, hoặc quá gần nút khác.
- **Test bắt buộc:**
  - xe đi được từ đường địa phương lên cao tốc và ngược lại, đúng chiều;
  - không đi ngược nhánh một chiều;
  - phá nút giao thì trả lại cao tốc liền;
  - lưu và tải lại.

---

## Bước 4: hộ dân di cư và nguồn hàng ngoài map (`codex/off-map-traffic`)
Làm sau 3b. Nếu muốn xe đi đúng nhánh thì làm sau 3c.

- **Hộ dân di cư:**
  - khi người chơi **đặt móng căn nhà đầu tiên** (và các nhà sau, theo tốc độ tăng dân), tạo chuyến xe chở đồ từ cổng ngoài map tới đúng căn nhà, theo tuyến `TryFindPath`: cao tốc → nhánh ra → đường địa phương;
  - **chưa có tuyến** thì chuyến chờ, có tuyến thì xe đi;
  - đây là hình ảnh, không đổi luật tăng dân.
- **Nguồn hàng ngoài map:** bật `FreightSource.OffMap` mà bước 2 đã để sẵn.
  - Cửa hàng thiếu hàng, trong map không có nguồn thì xe giao hàng đi từ cổng tới.
  - Hàng xuất của khu công nghiệp có thể đi ra cổng.
  - **Chỉ là xe hiển thị.** Chỉ đổi luật kinh tế (ví dụ hàng ngoài map đắt hơn) khi Anh NiK đồng ý và đã đo bằng `EconomyReportTests`.
- Giới hạn xe: dùng chung giới hạn 16 xe hàng của bước 2. Xe di cư thêm tối đa 6.
- **Test bắt buộc:**
  - nhà đầu tiên có một chuyến di cư;
  - chưa có tuyến thì chuyến chờ, nối đường thì xe đi;
  - nguồn ngoài map chỉ được chọn khi trong map không có nguồn;
  - golden không đổi.

---

## Bước 5: cao tốc trên cao và công cụ vẽ nhánh tự do
Đây là bước **rủi ro nhất**. Còn 2 PR: **5b → 5c** (5a đã làm ở bước 3a2). Dùng lại tối đa code cầu vượt (#83, #86: `CitySimulation.Overpasses.cs`, dốc cong liên tục, pháp tuyến mượt).

### 5a. Cao tốc trên cao (`codex/elevated-highway`): **đã chuyển lên làm ở bước 3a2**, đây là đặc tả đầy đủ
- Cao tốc có **3 mức cao độ cố định**, ví dụ 1, 2, 3 tầng cầu vượt.
- Game tự tính chiều dài dốc theo mức đã chọn, và bo mượt ở đầu dốc, chân dốc giống cầu vượt hiện tại.
- Vượt được đường bộ, đường sắt, mặt nước và đất trống.
- **Trụ cầu đặt tránh lòng đường và ray.** Nếu không đặt trụ được thì kéo dài nhịp; quá dài thì báo đỏ.
- Bên dưới cầu vẫn xây đường và ray được. Nhà thì không xây dưới cầu thấp.
- **Test bắt buộc:**
  - chiều dài dốc đúng theo mức;
  - trụ không nằm trên đường hay ray;
  - đường bên dưới vẫn chạy;
  - lưu và tải lại.

### 5b. Nhánh ra vào bo mượt (`codex/highway-ramps`)
- **Lối ra trên mặt đất:** tách nhẹ từ làn giảm tốc, rồi uốn cong thoải.
- **Lối ra trên cao:** giữ ngang lúc tách, sau đó hạ dần, và về ngang cao độ đường đích **trước khi nhập**.
- Hình nhánh là đường cong liên tục (spline), không gãy theo ô. Xe bám theo đường cong.

### 5c. Công cụ vẽ nhánh tự do (`codex/ramp-tool`)
Anh NiK chọn làm luôn công cụ này.
- **Thao tác:** chạm **điểm tách** trên cao tốc → chọn **hướng cong** → chạm **điểm nối** trên đường đích.
- Game hiện trước hình dạng nhánh và **độ dốc từng đoạn** để người chơi kiểm tra trước khi đặt.
- **Đường gom chạy song song:** nhánh uốn **chữ S thoải**, khớp hướng làn ở cả hai đầu, và nhập **xuôi chiều** vào làn gần nhất.
- **Báo lỗi trong bản xem trước:**
  - thiếu chiều dài để uốn hoặc xuống dốc: tô đỏ đoạn cần kéo dài;
  - đường đích một chiều chạy ngược hướng: báo để người chơi chọn điểm nối khác.
- Ràng buộc kỹ thuật:
  - bán kính cong tối thiểu và độ dốc tối đa đặt thành hằng số;
  - nhánh là đường một chiều;
  - nhánh không cắt cùng mức với đường khác.
- **Test bắt buộc:**
  - nhánh chữ S nối đúng chiều;
  - từ chối khi quá dốc hoặc quá cong;
  - từ chối nối vào đường một chiều ngược hướng;
  - xe chạy được qua nhánh;
  - lưu và tải lại.

---

## Bước 6: xe nâng ở ga hàng (`codex/rail-yard-forklifts`)
Chỉ làm **sau R1 và R2** trong `docs/codex-rail-upgrade.md` (ga xuyên ray và bãi container của ga).

- Khi tàu dừng ở ga hàng và có hàng cần dỡ, **xe nâng** chạy tới toa, nhấc container, chở về ô trống trong bãi rồi đặt xuống. Xếp hàng lên tàu thì làm ngược lại.
- Hoạt ảnh **bám theo lượt dỡ hàng thật** của ga: mỗi container dỡ là một lượt xe nâng. Không dỡ quá số hàng thật.
- Ga trống hoặc tàu chỉ chạy qua thì xe nâng đứng chờ.
- Viết máy trạng thái C# thuần, theo mẫu `PortCargoTransfer.cs` của cảng:
  - mỗi lúc chỉ một nơi giữ container;
  - hủy giữa chừng thì không mất hàng.
- Mỗi ga 1–2 xe nâng, dùng pool.
- **Test bắt buộc:**
  - số lượt xe nâng bằng số container dỡ thật;
  - hủy giữa chừng không mất hoặc nhân đôi container.

---

## Thứ tự gộp gợi ý
1. Bước 1 và 2 (song song).
2. 3a → 3a2 (cao tốc trên cao) → 3b → 3c.
3. Bước 4.
4. 5b → 5c.
5. R1 → R2 của đường sắt.
6. Bước 6.

Mỗi PR mở từ `main` mới nhất. PR nào gộp sau thì ghép `main` vào rồi chạy lại test. **Chỉ gộp vào `main` khi Anh NiK đồng ý.**
