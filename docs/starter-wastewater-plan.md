# Trạm xử lý nước thải đầu game và mô-đun bơm

Nền e170 tại bebe18a285c6f98f7cd9df280676648c7ef7498d. Hồ sơ kiểm thử và ảnh chụp được lưu riêng ngoài kho mã.

## 1. Trạm 16 × 12 m

Giữ BuildingModel.SewagePlant. Thêm một thẻ “Trạm xử lý nước thải” trong WaterAndSewage, mặc định 16 × 12 m, chọn 24 × 16 m trên thanh lựa chọn sau khi bấm thẻ. Trước thay đổi, BuildBar chỉ có hai bơm, nhà máy và ống. Dùng cùng mức mở khóa 0 dân, giá 1.000, duy trì 15, điện 25 kW và xử lý 900 m³/h ở 100% cho hai cỡ trạm. Đây là thông số có sẵn của SewagePlant trong BuildingCatalog và UtilityCatalog. Cỡ nhỏ tiết kiệm đất với cùng công suất nên cần ghi nhận khi cân bằng sau này. Nhà máy giữ 2.400 tiền, 40 duy trì, 2.400 m³/h và mở ở 0 dân. Bơm lớn vẫn cần 2.000 dân.

1. Dùng lựa chọn kích thước tạm của công cụ. Định nghĩa nhận dạng dùng chung cho thực thể gốc SewagePlant đúng 16 × 12, loại trừ BuildingPart. Khi dựng đặt Width/Depth = 16/12, RuleLotWidth/Depth = 4/3 trước khi tính OBB, bờ, giá và ô nhiễm. Giữ Footprint mặc định 6 × 4 ô, ManualDimensions 24 × 16 và lệnh đặt cũ của thành phố mẫu. Không thêm enum, không mượn style nhà hoặc cờ nâng cấp.
2. So khớp cả cỡ khi chọn lại thẻ (BuildBar.cs:952,1030), đổi tool, hủy, hút mẫu (Gridless.cs:1316), đặt liên tiếp và đổi 16→24→16. Thẻ chi tiết, nhãn inspector, hình xem trước và khóa cache cần chứa cỡ. Thẻ chung dùng hình đại diện theo model trong atlas cũ. Hai nút chọn cỡ điều khiển trực tiếp mesh xem trước trên bản đồ. Đo nhãn tiếng Việt trên màn hẹp. Tutorial.cs:302–303 nhận theo model, kiểm trạm tính là xử lý, không hoàn thành bước bơm nước sạch.
3. Truyền cỡ xuyên PreviewBuildingV2 → TryQuoteManualPlacement → TryQuoteManualSite → Create và CityWorldV2.PlaceBuilding → TryPlaceManual. e170 đã bỏ đường tự tạo khỏi Gridless.cs:1109,1222. Giữ nguyên NeedsRoad tại BuildingEntity.cs:500 và kiểm V2RequiredRoadTests trên toàn enum. Chỉ WindPlant và bốn model nước được miễn, cả bốn phải có bờ. Đặt sai bờ không thay tiền, lịch sử, cạnh đường. Kiểm báo giá, ghost và lô đã đặt giống nhau. Với Duplicate, BuildingManagerV2.Transfer.cs:58 tạo mới theo model, phải truyền cỡ từ nguồn. Move và TransferPart giữ hình học thực và tâm con theo trục cha.
4. CitySnapshotV2.cs:167–282 đã lưu cỡ, lô quy tắc, OBB, cha, slot và cờ. Không đổi format 5, không tính lại cỡ khi nạp. Kiểm riêng BuildingScaleVersion=0 vì MigrateBuildingScale có thể thử mở rộng nếu đủ chỗ. Giữ cả mẫu cũ 8 × 8, tránh áp cỡ mới lên mọi lô nhỏ. Kiểm 2 lần Capture/Restore và 2 lần JSON ExportToJson/ValidateAndImport trong bộ nhớ, bao gồm id, yaw, vị trí, sản lượng, phí và dữ liệu con.

### Mặt bằng dự kiến

Gốc tại tâm sân. X theo Axis, +Z theo PerpLeft hướng cổng, −Z theo PerpRight hướng nước. Phạm vi nền x ∈ [−8,8], z ∈ [−6,6]. Cao độ tính từ sân đã san, nền dày 0,12 m. Kích thước dưới đây tính bằng mét.

| Bộ phận | Tọa độ và kích thước | Chi tiết |
|---|---|---|
| Bể lắng | tâm (−4,65, −1,10), R 2,65 | Thành bê tông, mặt nước, trục giữa, gạt tại y 1,71. Lan can ngoài R 2,90, cầu bảo trì từ +Z, không cắt quỹ đạo gạt. |
| Nhà kỹ thuật | x 3,1…7,3, z 0,45…4,25 | Cao 3,45, mái gờ có quạt và thoát nước dưới 5 m. Cửa và bảng tên phía cổng, chớp gió phía bơm, tủ điện phía trong, ống đứng dọc hông ngoài. |
| Bơm và van | x 3,3…7,2, z −4,8…−0,65 | Hai bệ, động cơ, cổ bích, van đỏ, ống góp về hai miệng. Chừa lối nối ở đầu bờ. |
| Ống xả | x −1,10 và 2,00, z −2,8 đến −11 | Dùng UtilityOutfalls, bán kính 0,36, chân đỡ, cút xuống y −0,55. Chỉ ống vượt bờ. Kiểm cả hai điểm cuối theo HasUtilityWaterAccess, không đảo trục khi xoay. |
| Lối vào | x −2,4…2,4, z 1,25…5,75 | Cổng giữa rộng 4,5, đèn tại x ±3, z 4,75. Lối phía trước nối cầu bể, lối giữa hai ống rộng trên 1 m. Kẻ vạch, bó vỉa, nắp hố ga, tấm chống trượt và lan can có khe cho ống. |

BuildingRendererV2.UsesMetricUtilityMesh trước đây loại cỡ 16 × 12 theo catalog. Cho phép đúng biến thể mới, giữ nhánh legacy. Tách bố cục riêng trong BuildMetricUtility. Truyền cỡ vào TryUtilityScraper ở cả đăng ký, vòng vẽ và mesh tĩnh. Chỉ một gạt ở trạm nhỏ, giữ 2 và 4 cho hai cỡ lớn. Dùng mesh gạt có sẵn, không tạo object mỗi khung. Giữ bể, nhà, ống, bóng chính ở LOD xa, giảm số cạnh và chi tiết nhỏ. Đo GC Alloc khi rê ghost và xoay gạt, không tạo mảng, LINQ hay chuỗi trong vòng lặp. Kiểm camera bao trọn đầu ống, mái và con sau lắp.

## 2. PumpModule tùy chọn, commit riêng

CampusCatalog.WaterWorks (dòng 290) trước đây tạo slot P 4 × 4. Tạo layout tĩnh theo kích thước cha, thêm nhánh SewagePlant 16 × 12 trong TryLayout(entity). Với cha rộng W sâu D, dùng Side P 8 × 8 tâm (W/2 + 4, D/2 − 4), trạm nhỏ là (12,2), chạm cạnh x=8, không chiếm đất trước mua. Sân con x,z ±4, bệ x ±3,45 z ±3,45, hai bơm x ±1,55 z −0,6, ống góp sau z −2,6, tủ và van phía cha, hành lang trước z 1,8…3,4, đèn và lan can dưới 4 m. Tách khỏi nhánh Silo hình trụ ở BuildingMeshFactory.Campuses.cs:185, giữ hình cũ nếu con 4 × 4.

| Cha | Giá phụ | Công suất cộng m³/h |
|---|---:|---:|
| WaterPump | 700 | 450 |
| LargeWaterPump | 1.600 | 800 |
| SewagePlant cả hai cỡ | 600 | 450 |
| WastewaterWorks | 1.150 | 800 |

Duy trì phụ 25 tính trên cha. Chặn trùng bằng cờ và slot tại TryQuoteExtension trước Fits, kể cả cờ cũ không có con. Đối chiếu SlotIssue, IsSlotOccupied, InstallUtilityModule, inspector và RefreshModule. Không thay con 4 × 4, không dựng đè dấu slot 8 × 8. Tháo rồi lắp mới cần đủ 8 × 8. Không gắn lên con. Kiểm hủy, thiếu tiền, tháo cha, tháo con, undo/redo, nạp hai lần rồi di chuyển. Kiểm tiền chỉ trừ một lần, BuildingPart không cấp công suất lần hai.

## 3. Kịch bản kiểm chứng

- Trước sửa, lưu SHA và diff test. Chạy riêng V2StarterWastewaterTests, V2PumpModuleTests và StarterWastewaterEditModeTests, giữ log đỏ theo từng nguyên nhân. Sửa lỗi fixture trước nếu có. Sau sửa chạy lại cùng bộ. Thêm test đặt trực tiếp cả hai cỡ qua API mới và menu thực, không chỉ dùng RestoreBuilding.
- Bờ thẳng, xiên, hai hướng ngược, góc 0/90/180/270/37°, chỉ một miệng chạm nước, bờ quá xa, vật cản nửa ngoài, đường cắt cạnh, nước, thiếu tiền. Đo các đỉnh so với OBB ở hai LOD, tách ống và apron có đường. So hai thời điểm gạt, không tính ảnh tĩnh là chứng cứ chuyển động.
- Dùng mạng tách biệt theo V2UtilityLineTests.RemotePumpNeedsPowerAndPipeEndsOnlyAcceptTheirOwnKind nhưng không dùng BypassPollutionSeparation. Neo từng đường dây và ống vào trạm không đường và mạng có hộ dùng nước. Cô lập cổng nhập/xuất, ngân sách và sản lượng 100%. UtilitiesV2.cs:337,394,405 yêu cầu cấp điện và mạng nước trước khi cộng công suất. Theo dõi Powered, Sewered, ServedSewageM3h, SewageCapacityM3h, ExportedSewageM3h, DirtyWater. Ngắt/khôi phục điện và ống riêng biệt. Kiểm ô nhiễm gần/xa, vùng cách ly nguồn nước và nhà ở, trước/sau tháo. ScalarFieldsV2.cs:750 dùng mức 52 trong 72 m khi mất điện, 10 trong 48 m khi có điện. Dùng số đo tương đối do nội suy trường.
- Trên SHA cuối, chạy tuần tự khối dưới hai vòng, lưu log và mã thoát riêng. Sau đó Unity 6000.3.29f1 EditMode XML, Win64 capture build và Player D3D11. Không chạy song song. Dùng hồ sơ QA độc lập, không dùng save cá nhân.

```text
python3 .github/scripts/verify-unity-meta.py
dotnet build Tests/XCity.CompileCheck --no-incremental
dotnet build Tests/XCity.CompileCheck --no-incremental -p:CapturePreview=true
dotnet test Tests/XCity.Simulation.Tests
```

### Chụp sau triển khai

Trong XCITY_CAPTURE_PREVIEW dùng nhánh -xcityWaterEvidence sau đối số -xcityPreview với thư mục tuyệt đối. Dùng Player ẩn -force-d3d11, kiểm log thiết bị thật, không dùng -nographics cho PNG. Chụp UI bằng CapturePanelEvidence sau layout, cảnh bằng StarterPreviewCapture.Write và giải phóng tài nguyên. Giữ cùng góc và khoảng cách trước/sau, xoay theo trục lô. Đặt qua tool thật, ghi vị trí, yaw, cỡ, giờ, trạng thái điện, LOD và id. Lưu PNG nguyên bản và log ngoài repo dưới XCity-QA-scale-4m/water/<SHA>. Đối chiếu shot-plan.csv, thêm hash từng ảnh và gửi duyệt.
