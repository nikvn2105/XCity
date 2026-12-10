# Bảng phủ Thành phố mẫu V2

**Bước 1, chờ duyệt.** Khảo sát `main` tại `4729c403`, sau PR #366. Project hiện dùng Unity `6000.3.29f1`. Các kết quả trong cột nghiệm thu là điều kiện cần đo ở Bước 2–4.

Nút **Thành phố mẫu** chạy `OpenSampleCity` / `LoadSampleCity` trong [MainMenu](../Assets/Scripts/XCityBootstrap.MainMenu.cs), đọc [save V2](../Assets/Resources/XCityDemoCityV2.json) qua `CitySnapshotV2.Restore`. Asset hiện tại có **679 công trình thuộc 71/97 giá trị enum**, **21.575 dân**, **$4.702.288**, **52 đoạn đường**, **1 tuyến buýt** và **768.379 byte JSON**. Số liệu này lấy trực tiếp từ asset. [Bộ sinh hiện tại](../Assets/Scripts/Simulation/V2/XCityPreviewCityV2.cs) bật `BypassPollutionSeparation` để xếp các mẫu gần nhau.

## Bố cục đề xuất

- Trung tâm cũ có chợ, phố đi bộ và công trình văn hóa. Dọc hai bờ bố trí khu phố thấp tầng, nhà ở xã hội, các cụm căn hộ, công viên và tuyến phà. Khu cao tầng nằm gần đầu mối metro/ga khách.
- Khu nông nghiệp ở đồng bằng ven sông, có đường riêng nối kho và xưởng xay. Khu công nghiệp, năng lượng, rác và cảng ở xa khu dân cư theo `PollutionSeparationRules`; nguồn lấy nước ở thượng lưu. Dành hành lang riêng cho sân bay, cao tốc và ray hàng.
- Đặt công trình bằng `BuildingManagerV2.TryPlaceManual` hoặc `TryPlaceOnParcel` nếu phù hợp với loại lô. Dùng công cụ đa giác cho công viên, quảng trường và cánh đồng. Mỗi trường hợp đặt phải xác nhận thành công bằng ID trả về. Dân cư phải tự lấp đầy qua mô phỏng.
- Soi lại tất cả công trình sau tải. Với hạng mục có nhu cầu tương ứng, kiểm tra `Powered`, `Watered`, `Sewered`, `DirtyWater`, `Access.IsValid`, tuyến trên `LaneGraph` và/hoặc `SidewalkGraph`, vùng phủ và trạng thái bỏ hoang. Hạn chế về dữ liệu nhân công theo từng công trình được ghi ở cuối tài liệu.

## Công trình

Đối chiếu từng ID từ [BuildingModel](../Assets/Scripts/Simulation/Rules/BuildingModel.cs) với [BuildingCatalog](../Assets/Scripts/Simulation/Rules/BuildingCatalog.cs), `SchoolCatalog`, `ParkCatalog`, `GarbageCatalog` và [UiText](../Assets/Scripts/Simulation/UiText.cs). Cột **Asset cũ** là số thực thể lưu theo ID, không tính mức hoạt động. Bảng có **97 dòng**.


### Nhà ở

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Nhà ở mặc định (không có nhãn thẻ riêng) | `Default` | 1 | Hẻm dân cư, thử API đặt nhà kiểu mặc định | Có thực thể dân cư với `Model == Default` và `ResidentCount > 0`. Kiểu mặc định đã có trong asset nhưng thanh xây không có thẻ riêng. |
| Nhà phố | `RowHouse` | 1 | Phố ở hỗn hợp, lô mặt phố hẹp | Có hộ cư trú sau nạp; đường đi bộ tới trạm hoặc điểm đến hợp lệ. |
| Biệt thự | `Villa` | 1 | Dãy mặt phố mật độ thấp cạnh công viên | Có hộ cư trú; móng và lối vào hợp lệ. |
| Chung cư | `Apartment` | 513 | Cụm nhà vừa và cao tầng gần trường và trạm buýt | Có hộ cư trú và vùng phủ giáo dục, y tế. |
| Nhà ống | `TubeHouse` | 1 | Phố ở hỗn hợp, lô mặt phố hẹp | Có hộ cư trú sau nạp; đường đi bộ tới trạm hoặc điểm đến hợp lệ. |
| Nhà vườn nông thôn | `VnRuralHome` | 0 | Xóm ven ruộng cách cơ sở gây ô nhiễm | Có hộ cư trú, có tuyến tới khu dịch vụ. |
| Dãy Nhà phố liền kề | `VnTownhouseRow` | 0 | Phố ở hỗn hợp, lô mặt phố hẹp | Có hộ cư trú sau nạp; đường đi bộ tới trạm hoặc điểm đến hợp lệ. |
| Chung cư mini / Nhà trọ KCN | `VnMiniApartment` | 0 | Cụm nhà vừa và cao tầng gần trường và trạm buýt | Có hộ cư trú và vùng phủ giáo dục, y tế. |
| Khu Nhà ở xã hội | `VnSocialHousing` | 0 | Cụm nhà vừa và cao tầng gần trường và trạm buýt | Có hộ cư trú và vùng phủ giáo dục, y tế. |
| Khu Biệt thự sân vườn | `VnVillaCompound` | 0 | Dãy mặt phố mật độ thấp cạnh công viên | Có hộ cư trú; móng và lối vào hợp lệ. |
| Chung cư thương mại | `VnMidriseCondo` | 0 | Quanh trạm metro, chừa lô lớn và đường gom | Có hộ cư trú, kết nối metro qua vỉa hè. |
| Tổ hợp Chung cư cao cấp | `VnLuxuryCondo` | 0 | Quanh trạm metro, chừa lô lớn và đường gom | Có hộ cư trú, kết nối metro qua vỉa hè. |
| Đại đô thị Vinhomes | `VnMegaUrban` | 0 | Quanh trạm metro, chừa lô lớn và đường gom | Có hộ cư trú, kết nối metro qua vỉa hè. |

### Thương mại và văn phòng

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Văn phòng | `Office` | 1 | Trục văn phòng cạnh ga, bố trí nguồn lao động có học | `OfficeJobs > 0`; kiểm tra nhu cầu và lao động được phân bổ ở mức mô phỏng hỗ trợ. |
| Tháp văn phòng | `OfficeTower` | 1 | Trục văn phòng cạnh ga, bố trí nguồn lao động có học | `OfficeJobs > 0`; kiểm tra nhu cầu và lao động được phân bổ ở mức mô phỏng hỗ trợ. |
| Chợ khu phố | `Market` | 81 | Chợ quận, chợ ven sông và đầu mối đường gom | Có hoạt động thương mại; ít nhất một ca chợ nhận hàng từ nông trại. |
| Trung tâm thương mại | `ShoppingMall` | 1 | Trung tâm thương mại trên đường gom, đủ chỗ cho lối giao hàng | Có việc làm thương mại và xe giao hàng tới được. |
| Phố cửa hàng | `HighStreet` | 1 | Phố cửa hàng nối phố đi bộ | Có việc làm thương mại và có tuyến khách đi bộ. |
| Chợ đêm | `NightMarket` | 1 | Chợ quận, chợ ven sông và đầu mối đường gom | Có hoạt động thương mại; ít nhất một ca chợ nhận hàng từ nông trại. |
| Chợ trung tâm / Chợ đầu mối | `VnWholesaleMarket` | 0 | Chợ quận, chợ ven sông và đầu mối đường gom | Có hoạt động thương mại; ít nhất một ca chợ nhận hàng từ nông trại. |
| Siêu thị & Điện máy | `VnSupermarket` | 0 | Trung tâm thương mại trên đường gom, đủ chỗ cho lối giao hàng | Có việc làm thương mại và xe giao hàng tới được. |
| Khu Shophouse thương mại | `VnShophouseRow` | 0 | Phố cửa hàng nối phố đi bộ | Có việc làm thương mại và có tuyến khách đi bộ. |
| Trung tâm Thương mại (Vincom/Lotte) | `VnShoppingPlaza` | 0 | Trung tâm thương mại trên đường gom, đủ chỗ cho lối giao hàng | Có việc làm thương mại và xe giao hàng tới được. |
| Đại siêu thị (Aeon Mall / GO!) | `VnMegaMall` | 0 | Trung tâm thương mại trên đường gom, đủ chỗ cho lối giao hàng | Có việc làm thương mại và xe giao hàng tới được. |
| Tháp Văn phòng hạng A / Tổ hợp KS | `VnGradeATower` | 0 | Trục văn phòng cạnh ga, bố trí nguồn lao động có học | `OfficeJobs > 0`; kiểm tra nhu cầu và lao động được phân bổ ở mức mô phỏng hỗ trợ. |

### Công nghiệp và nông nghiệp

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Xưởng sản xuất | `Workshop` | 1 | Đường dịch vụ khu công nghiệp, kiểm tra khoảng cách ô nhiễm | Có tuyến xe tải hợp lệ; có sản xuất hoặc giao nhận theo vai trò thực tế của mẫu. |
| Kho vận | `Warehouse` | 1 | Đường dịch vụ khu công nghiệp, kiểm tra khoảng cách ô nhiễm | Có tuyến xe tải hợp lệ; có sản xuất hoặc giao nhận theo vai trò thực tế của mẫu. |
| Nhà máy | `Factory` | 1 | Đường dịch vụ khu công nghiệp, kiểm tra khoảng cách ô nhiễm | Có tuyến xe tải hợp lệ; có sản xuất hoặc giao nhận theo vai trò thực tế của mẫu. |
| Nhà máy Cơ khí & Thép nhẹ | `VnMechanicalPlant` | 0 | Khu nhà máy nối ray hàng và đường gom xe tải | Ngành cơ khí/điện tử có sản lượng; xe tải lấy hoặc giao hàng tại lô. |
| Nhà máy May mặc & Dệt | `VnGarmentFactory` | 0 | Cụm may mặc gần ga hàng | Ngành dệt may có sản lượng; xe tải rời cổng tới điểm nhận. |
| Trung tâm Kho vận Logistics | `VnLogisticsCenter` | 0 | Lô kho vận gần cảng và ga hàng | Có đường xe tải từ cổng tới cả hai đầu mối; theo dõi giao nhận. |
| Nhà máy Thực phẩm & Đồ uống | `VnFoodFactory` | 0 | Cụm thực phẩm cách khu ở, gần vùng nông nghiệp | Ngành nông sản/thực phẩm có sản lượng; kiểm tra một giao nhận. |
| Nhà máy Điện tử Công nghệ cao | `VnElectronicsPlant` | 0 | Khu nhà máy nối ray hàng và đường gom xe tải | Ngành cơ khí/điện tử có sản lượng; xe tải lấy hoặc giao hàng tại lô. |
| Tổ hợp Đại nhà máy KCN | `VnIndustrialComplex` | 0 | Khu nhà máy nối ray hàng và đường gom xe tải | Ngành cơ khí/điện tử có sản lượng; xe tải lấy hoặc giao hàng tại lô. |
| Trang trại lúa | `RiceFarm` | 1 | Ruộng phù hợp chỉ số đất nông nghiệp, bổ sung đường vào và lô ruộng | Có sản lượng và chuyến chở nông sản rời nông trại. |
| Trang trại rau | `VegetableFarm` | 1 | Ruộng phù hợp chỉ số đất nông nghiệp, bổ sung đường vào và lô ruộng | Có sản lượng và chuyến chở nông sản rời nông trại. |
| Kho nông sản | `FarmWarehouse` | 1 | Kho giữa nông trại và xưởng xay | Chuyến nông sản đến kho rồi đi tiếp. |
| Xưởng xay lúa | `RiceMill` | 1 | Xưởng gần kho và chợ đầu mối | Chuyến nông sản qua xưởng, giao được tại chợ. |

### Giáo dục

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Trường mầm non phổ thông | `Preschool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường mầm non đô thị | `UrbanPreschool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường mầm non hiện đại | `ModernPreschool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường tiểu học phổ thông | `PrimarySchool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường tiểu học đô thị | `UrbanPrimarySchool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường tiểu học hiện đại | `ModernPrimarySchool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường trung học phổ thông | `HighSchool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường trung học đô thị | `UrbanHighSchool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Trường trung học hiện đại | `ModernHighSchool` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Đại học công lập | `University` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Đại học đô thị | `UrbanUniversity` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |
| Đại học hiện đại | `ModernUniversity` | 1 | Bố trí theo khu dân cư, đúng cấp học; bố trí cổng và lối bộ hành | `SchoolCatalog.TryGet` trả về cấp và chỗ học đúng; nhà ở tương ứng có bit cấp học trong `EducationTierMask`. Kiểm tra sức chứa và nhu cầu cấp học. |

### Y tế, công an, cứu hỏa và tang lễ

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Phòng khám khu phố | `Clinic` | 1 | Trạm gần khu ở, bệnh viện cạnh trục chính | Có vùng phủ `Health`, có xe cứu thương tới một điểm sự cố trong phạm vi. |
| Bệnh viện đa khoa quận | `Hospital` | 1 | Trạm gần khu ở, bệnh viện cạnh trục chính | Có vùng phủ `Health`, có xe cứu thương tới một điểm sự cố trong phạm vi. |
| Bệnh viện đa khoa tỉnh | `ProvincialHospital` | 1 | Trạm gần khu ở, bệnh viện cạnh trục chính | Có vùng phủ `Health`, có xe cứu thương tới một điểm sự cố trong phạm vi. |
| Chốt công an khu phố | `PolicePost` | 1 | Trạm theo quận, có đường qua các phía của sông | Có vùng phủ `Police`; xe cảnh sát đến điểm xử lý rồi về trạm. |
| Đồn công an quận | `PoliceStation` | 1 | Trạm theo quận, có đường qua các phía của sông | Có vùng phủ `Police`; xe cảnh sát đến điểm xử lý rồi về trạm. |
| Trụ sở công an tỉnh | `ProvincialPolice` | 1 | Trạm theo quận, có đường qua các phía của sông | Có vùng phủ `Police`; xe cảnh sát đến điểm xử lý rồi về trạm. |
| Trạm cứu hỏa khu phố | `FireStationSmall` | 1 | Trạm tại khu ở, khu công nghiệp và trục chính | Có vùng phủ `Fire`; xe đến điểm cháy, xử lý rồi quay về. |
| Trạm cứu hỏa quận | `FireStation` | 1 | Trạm tại khu ở, khu công nghiệp và trục chính | Có vùng phủ `Fire`; xe đến điểm cháy, xử lý rồi quay về. |
| Trụ sở cảnh sát PCCC tỉnh | `ProvincialFireStation` | 1 | Trạm tại khu ở, khu công nghiệp và trục chính | Có vùng phủ `Fire`; xe đến điểm cháy, xử lý rồi quay về. |
| Hầm trú ẩn | `EmergencyShelter` | 0 | Nơi trú ẩn trên nền cao cạnh khu dân cư | Nhà ở trong phạm vi nhận hiệu ứng giảm thiệt hại khi chạy ca thiên tai riêng. |
| Công viên nghĩa trang | `Cemetery` | 1 | Khu tang lễ có đường cho xe và khoảng cách theo luật đặt | `CompletedPickups` tăng; nghĩa trang tiếp nhận hoặc lò hỏa táng xử lý ca. |
| Nhà tang lễ & Đài hóa thân | `Crematorium` | 1 | Khu tang lễ có đường cho xe và khoảng cách theo luật đặt | `CompletedPickups` tăng; nghĩa trang tiếp nhận hoặc lò hỏa táng xử lý ca. |

### Điện, nước, thoát nước và rác

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Nhà máy điện diesel | `DieselPlant` | 1 | Khu năng lượng xa khu dân cư, nối đường hàng | Công suất khả dụng theo mẫu; có nguồn cấp vào mạng. Kiểm tra chuyến nhiên liệu nếu cấu hình yêu cầu. |
| Tuabin gió | `WindPlant` | 1 | Vùng gió trên đất cao, nối lưới và đường dịch vụ | Công suất gió thực dương và nối được hộ tiêu thụ. |
| Nhà máy điện khí | `GasPlant` | 1 | Khu năng lượng xa khu dân cư, nối đường hàng | Công suất khả dụng theo mẫu; có nguồn cấp vào mạng. Kiểm tra chuyến nhiên liệu nếu cấu hình yêu cầu. |
| Nhà máy điện than | `CoalPlant` | 1 | Khu năng lượng xa khu dân cư, nối đường hàng | Công suất khả dụng theo mẫu; có nguồn cấp vào mạng. Kiểm tra chuyến nhiên liệu nếu cấu hình yêu cầu. |
| Nhà máy điện nhiệt hạch | `FusionPlant` | 4 | Cơ sở năng lượng có đủ diện tích và kết nối lưới | Công suất điện dương; kiểm tra dự phòng khi phụ tải tăng. |
| Máy bơm nước nhỏ | `WaterPump` | 1 | Bờ lấy nước sạch phía trên điểm xả, có đường bảo trì | Công suất nước dương; các hộ mục tiêu có `Watered` và không bị `DirtyWater`. |
| Máy bơm nước lớn | `LargeWaterPump` | 7 | Bờ lấy nước sạch phía trên điểm xả, có đường bảo trì | Công suất nước dương; các hộ mục tiêu có `Watered` và không bị `DirtyWater`. |
| Xử lý nước thải | `SewagePlant` | 1 | Bờ hạ lưu cách trạm bơm, có lối bảo trì | Có công suất xử lý và tải cống; hộ mục tiêu có `Sewered`. |
| Nhà máy xử lý nước thải | `WastewaterWorks` | 8 | Bờ hạ lưu cách trạm bơm, có lối bảo trì | Có công suất xử lý và tải cống; hộ mục tiêu có `Sewered`. |
| Bãi rác | `Landfill` | 1 | Cụm rác cách khu ở, đủ chỗ xe quay đầu; cấp điện nơi cần | Có xe lấy rác và lượng thu gom tăng; kiểm tra nhà máy đốt và tái chế được cấp điện. |
| Lò đốt rác | `Incinerator` | 1 | Cụm rác cách khu ở, đủ chỗ xe quay đầu; cấp điện nơi cần | Có xe lấy rác và lượng thu gom tăng; kiểm tra nhà máy đốt và tái chế được cấp điện. |
| Trạm tái chế | `RecyclingCentre` | 1 | Cụm rác cách khu ở, đủ chỗ xe quay đầu; cấp điện nơi cần | Có xe lấy rác và lượng thu gom tăng; kiểm tra nhà máy đốt và tái chế được cấp điện. |

### Công viên và công trình độc nhất

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Công viên nhỏ | `SmallPark` | 1 | Công viên và quảng trường cạnh phố đi bộ, đặt mẫu chuẩn | Có vùng phủ `Park`; lối đi bộ nối được công viên. |
| Quảng trường | `Plaza` | 1 | Công viên và quảng trường cạnh phố đi bộ, đặt mẫu chuẩn | Có vùng phủ `Park`; lối đi bộ nối được công viên. |
| Công viên lớn | `LargePark` | 1 | Công viên lớn bên sông hoặc khu dân cư, có nhiều lối tiếp cận | Có vùng phủ công viên và khách có tuyến đi bộ hợp lệ. |
| Vườn cây cảnh | `BotanicalGarden` | 1 | Công viên lớn bên sông hoặc khu dân cư, có nhiều lối tiếp cận | Có vùng phủ công viên và khách có tuyến đi bộ hợp lệ. |
| Tháp đồng hồ | `ClockTower` | 1 | Các điểm mốc quanh trung tâm cũ | Có vùng phủ công viên theo catalog và đường tiếp cận hợp lệ. |
| Nhà hát thành phố | `CityTheatre` | 1 | Các điểm mốc quanh trung tâm cũ | Có vùng phủ công viên theo catalog và đường tiếp cận hợp lệ. |
| Bảo tàng lịch sử | `HistoryMuseum` | 1 | Các điểm mốc quanh trung tâm cũ | Có vùng phủ công viên theo catalog và đường tiếp cận hợp lệ. |
| Quảng trường Di sản | `HeritageSquare` | 0 | Quảng trường di sản và trục văn hóa, mỗi mẫu một công trình | Có đúng một thực thể mỗi mẫu; địa danh hoạt động và đóng góp điểm thu hút du khách. |
| Bảo tàng Thành phố | `CityMuseum` | 0 | Quảng trường di sản và trục văn hóa, mỗi mẫu một công trình | Có đúng một thực thể mỗi mẫu; địa danh hoạt động và đóng góp điểm thu hút du khách. |
| Nhà hát Lớn | `GrandOperaHouse` | 0 | Quảng trường di sản và trục văn hóa, mỗi mẫu một công trình | Có đúng một thực thể mỗi mẫu; địa danh hoạt động và đóng góp điểm thu hút du khách. |
| Tháp Quan sát | `ObservationTower` | 0 | Quảng trường di sản và trục văn hóa, mỗi mẫu một công trình | Có đúng một thực thể mỗi mẫu; địa danh hoạt động và đóng góp điểm thu hút du khách. |

### Giao thông và bãi đỗ

| Tên tiếng Việt | Mã `BuildingModel` | Asset cũ | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---:|---|---|
| Trạm xe buýt | `BusStop` | 1 | Điểm dừng trên hai phía đường dân cư hoặc cạnh ga | Có điểm dừng đúng cạnh và đúng chiều; xe buýt tới được và tiếp nhận khách. |
| Depot xe buýt | `BusDepot` | 1 | Đề-pô trên đường gom kết nối tuyến buýt | Tuyến buýt có xe đang hoạt động và tới được điểm dừng. |
| Ga metro | `MetroStation` | 1 | Ga gần trung tâm và khu ở, nối ray ngầm | Có tuyến metro qua ga, có khách lên hoặc xuống. |
| Ga nhỏ | `RailStation` | 1 | Ít nhất một ga nhỏ chở khách và một ga hàng (`freightStation: true`) | Tuyến có điểm dừng khớp ga; kiểm tra dừng chở khách và xếp hàng đúng biến thể. |
| Ga lớn | `LargeRailStation` | 1 | Ga lớn nội đô nối bằng ray mặt đất | Có dịch vụ tàu khách tới ga, ke đủ dài cho đoàn tàu đã chọn. |
| Cảng tàu thuyền | `Harbor` | 1 | Bến nhỏ ven sông, thử đặt từ API bờ nước | Bến hợp lệ có đường vào và tọa độ cập bến; kiểm tra thao tác mà V2 hiện hỗ trợ cho mẫu bến cũ, không dùng nó thay ga phà. |
| Cảng hàng hóa | `CargoPort` | 1 | Cảng ở luồng sâu nối ray hoặc đường hàng | Có chuyến bốc hàng và `ExportedUnits` tăng theo đường thủy. |
| Bến phà | `FerryTerminal` | 1 | Hai bến ở hai bờ, có đường bộ/vỉa hè và thông luồng | Phà cập cả hai bến; ít nhất một hành trình có khách. |
| Bến du thuyền | `Marina` | 1 | Bến du thuyền ở vịnh yên, tránh luồng hàng | Bến hợp lệ, có đường bộ và vùng nước tới luồng; kiểm tra hoạt động thuyền nếu hệ mô phỏng có điều độ loại này. |
| Sân bay khu vực | `RegionalAirport` | 0 | Sân bay ngoại ô, vật cản thấp và có tuyến buýt tới nhà ga | `ActiveAirports > 0`, `CompletedFlights` tăng, lưu lượng `AirportPassengers > 0`; minh chứng hành khách ở mức mô phỏng hỗ trợ. |
| Bãi đỗ xe | `ParkingLot` | 1 | Bãi ngoài trời và nhà xe cạnh chợ, ga hoặc phố đi bộ | Có chỗ đỗ hợp lệ và ít nhất một lượt vào, đỗ và rời; kiểm tra phí khi áp dụng. |
| Nhà để xe nhiều tầng | `ParkingGarage` | 1 | Bãi ngoài trời và nhà xe cạnh chợ, ga hoặc phố đi bộ | Có chỗ đỗ hợp lệ và ít nhất một lượt vào, đỗ và rời; kiểm tra phí khi áp dụng. |

## Đường và nút giao

Vẽ bằng `RoadBuilderV2.QuoteRoad` rồi xác nhận qua `CityEconomyV2.TryBuildRoad`. Kiểm tra biên đường bằng `JunctionSolver.SolveForRendering` và chạy xe trên `LaneGraph`. Cung cầu dùng cùng kết quả tạo hình và tìm đường. Lưu cùng ID và cờ của từng đoạn để kiểm tra lại sau tải.

| Tên tiếng Việt | Mã | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---|---|
| Đường 2 chiều, 2 làn | `Street`, `EncodeLaneFlags` 2, cây bật/tắt | Hai phố khu ở, mỗi cấu hình một đoạn | Đúng số làn và cờ cây, xe đi được hai chiều, vỉa hè tới nhà |
| Đường 2 chiều, 4 làn | `Street`, `EncodeLaneFlags` 4, cây bật/tắt | Hai đường gom khác nhau | Có dải phân cách, đúng số làn/cờ cây và có lưu lượng hai chiều |
| Đường 2 chiều, 6 làn | `Street`, `EncodeLaneFlags` 6, cây bật/tắt | Hai trục liên khu | Đúng làn, nối đoạn thu làn 6 → 4 và đi được qua điểm nối |
| Đường hàng cây | `Boulevard` | Trục xanh nối công viên | Có cây và mạng làn đúng profile; đường đi bộ nối được |
| Đại lộ 4 làn | `Avenue`, 4 làn | Đường chính trung tâm | Đúng dải phân cách và làn cho từng chiều; xe và khách tới trung tâm |
| Đại lộ 6 làn | `Avenue`, 6 làn | Trục ngoài trung tâm | Đúng làn trên đoạn và khi nối phần 4 làn |
| Đường 1 chiều, 1 làn | `OneWay`, 1 làn | Hẻm thương mại | Đúng một làn xe và tuyến đi ngược bị từ chối |
| Đường 1 chiều, 2 làn | `OneWay`, 2 làn, `ReverseOneWay` trên cặp phố | Cặp đường quanh chợ và đường quay về | Cả chiều mặc định và đảo chiều được xử lý theo cờ |
| Đường 1 chiều, 3 làn | `OneWay`, 3 làn | Đường gom trong cụm ga | Đúng ba làn cùng chiều, kết nối tới đường đích |
| Phố đi bộ | `Pedestrian`, cỡ chuẩn và `WidePedestrianFlag` | Hai đường dạo nối khu ở với trung tâm | Có lối đi bộ liên tục và chặn tác nhân ô tô thường |
| Cao tốc 4 làn | `Highway`, 4 làn | Tuyến vào từ biên, có đường dẫn vào đô thị | `IsMapGate` và tuyến hai chiều từ mạng ngoài vào đường địa phương |
| Cao tốc 6 làn | `Highway`, 6 làn | Trục vành đai | Xe chạy hai chiều và có tuyến qua chỗ đổi 4 ↔ 6 |
| Cao tốc một chiều | `EncodeOneWayHighwayFlags` | Hai thân tách chiều, theo cấu hình công cụ | Mỗi thân chấp nhận đúng chiều xe và khớp làn nhập/tách |
| Nhánh cao tốc | `HighwayRamp` | Một nhánh vào và một nhánh ra vẽ từ thân cao tốc | Làn giảm tốc/tăng tốc đúng hướng; chạy hết cao tốc → nhánh → phố và chiều ngược tương ứng |
| Nút giao kim cương | `TryPlaceDiamond` | Một nút cao tốc mặt đất và một nút cao tốc trên cao | Mỗi nút có bốn đường vào/ra đúng chiều và đường đi thẳng qua cả hai tuyến |
| Nút giao loa kèn | `TryPlaceTrumpet` | Đầu nhánh vành đai | Đủ hướng rẽ theo mẫu; xe chạy qua ramp vòng |
| Nút giao hoa thị | `TryPlaceCloverleaf` | Hành lang ngoài đô thị đủ bán kính | Rẽ qua từng nhánh và đi thẳng qua cả hai trục |
| Vòng xoay nhỏ | `TryConvertJunctionToRoundabout`, 14 m | Giao khu ở với nhánh 2 làn | Xe chạy đúng chiều, nhánh vào nhường đường, mép đảo tròn |
| Vòng xoay vừa | Cùng API, 20 m | Nút đường gom 4 làn | Tìm được lối vào/ra, không có vết lõm nối vỉa hè |
| Vòng xoay lớn | Cùng API, 28 m | Nút cửa ngõ 4–6 làn | Nhánh rộng không tạo vết lõm; xe qua từng nhánh |
| Ngã ba T/Y, ngã tư và nút năm nhánh | `QuoteRoad`, `JunctionKind.Intersection` | Trên các tuyến địa phương, có góc xiên và đoạn cong | Miệng nối khớp thân, không chồng mặt đường, có connector cho các hướng hợp lệ |
| Đường song song | `QuoteParallelRoad`, `CommitParallelRoad` | Đường dịch vụ tách khỏi trục chính | Cả hai thân tồn tại riêng và nối vào đúng tuyến dự kiến |
| Đường mặt đất, đường trên cao và hầm | `Ground`, `Elevated`, `Tunnel` | Một dốc lên, một dốc xuống và một cửa hầm nối mặt đất | Cao độ tiếp giáp khớp, các tầng tách riêng, xe đi qua được; hầm hiện ở lớp ngầm |
| Tự chọn mẫu cầu | `RoadBridgeStyle.Automatic` | Vượt nhánh sông có hai bờ và chiều dài phù hợp | Quote chọn một kiểu hợp lệ cho nhịp, kiểm tra kiểu cụ thể sau xây |
| Dầm bê tông | `ConcreteGirder` | Qua kênh hoặc nhánh hẹp, nhịp tối đa 44 m | Kiểu nhịp tồn tại sau tải, xe qua được và tĩnh không đạt nếu có tàu |
| Vòm thép | `SteelArch` | Nhịp 28–165 m, nơi không bị cong quá gấp | Nhịp có kiểu đúng, đường dẫn có độ dốc hợp lệ |
| Giàn thép | `SteelTruss` | Nhịp 35–100 m có đủ bờ đặt mố | Giàn và mặt đường đúng kiểu, xe đi qua được |
| Dây văng hai tháp | `TwinTowerCableStayed` | Nhịp 120–280 m ở cửa sông hoặc vịnh, chừa chân tháp ngoài luồng | Hai chân tháp hợp lệ, xe chạy phía trên và tàu/phà qua được phía dưới |
| Cầu kiểu cũ | `RoadBridgeStyle.Legacy` | Xem sơ đồ ghi chú bên dưới; ưu tiên kiểu hiện hành với nhịp xây mới | Save V2 cũ còn cầu kiểu này phải nạp được |
| Làn buýt và vịnh dừng hai phía | `BusLane`, `BusBayLeft`, `BusBayRight` | Trục xe buýt nối ga với khu ở | Tuyến đi vào đúng phía điểm dừng; làn và vịnh hoạt động đúng quyền đi |
| Làn xe đạp | `BikeLane` | Dọc công viên và khu dân cư gần ga | Mạng làn cho phép nhận tác nhân xe đạp; có tuyến hoặc tác nhân đi qua |
| Ray xe điện | `TramTrack` | Trên phố nối trung tâm cũ và ga | Có làn xe điện và tuyến hoàn thành lượt chở khách |
| Đèn giao thông | `ForceTrafficLightStart/End`, `SetJunctionSignalConfig` | Nút chính có pha xe và pha đi bộ | Pha đổi theo cấu hình, xe và người đi bộ chỉ qua khi được phép |
| Nhường đường và biển Stop | `YieldStart/End`, `StopSignStart/End` | Miệng vòng xoay và ngã ba khu ở | Tác nhân tuân theo quyền ưu tiên và rời nút khi rảnh |
| Vạch tim liền, cấm rẽ trái và hướng làn | `SolidCenterLine`, `NoLeftTurnStart/End`, `LaneTurnMask` | Tổ chức giao thông quanh chợ và nút lớn | Connector phù hợp với hạn chế, kiểm chứng cả tuyến chạy được lẫn tuyến bị chặn |
| Lối mở dải phân cách | `OpenMedian`, `OpenMedianFull` | Một cửa mở giữa đoạn dài, một cửa mở phủ đoạn ngắn | Các cờ/chiều dài mở tồn tại và xe qua được tại đúng vị trí |
| Cầu vượt bộ hành và bỏ vạch đi bộ | `PedestrianOverpassStart/End`, `NoCrosswalkStart/End` | Điểm vượt trục lớn; một nhánh không vạch ở nút bên | Mạng đi bộ có lối vượt và không nối qua vạch đã bỏ |
| Đỗ xe ven đường, cấm đỗ | `NoCurbParking`, `VehicleSimulationV2.ParkingSlots` | Chợ phố có giữ chỗ; đối diện bến để trống | Đặt/trả chỗ được cạnh có đỗ, không sinh chỗ ở đoạn cấm |

## Tuyến và đầu mối giao thông

Đếm hành trình đúng đối tượng. Tàu hàng và xe chở hàng đo lượng hàng, còn tuyến khách đo lượt lên và xuống. Tạo tuyến qua `TransitSystemV2.TryCreateRoute`; tuyến ray dùng thêm bộ dựng hành trình qua các ga trung gian. Kiểm tra `ActiveVehicles`, thống kê tuyến và sự kiện cập bến hoặc ga. Dữ liệu đếm đang có theo tuyến hoặc theo loại phương tiện, sẽ cần bổ sung điểm đo nếu thiếu riêng cho từng hành trình.

| Tên tiếng Việt | Mã | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---|---|
| Tuyến xe buýt | `TransitModeV2.Bus`, `FindOrAddStop` | Đề-pô, trạm hai phía và tuyến nối khu ở ↔ ga ↔ trung tâm | Có xe chạy, có lượt đón và trả khách tại hai điểm trở lên |
| Tuyến metro và hầm metro | `TransitModeV2.Metro`, ray `isUnderground` | Hai hoặc nhiều ga ngầm, có lối bộ hành từ mặt đất | Tàu chạy trên đường ngầm và có khách lên xuống |
| Tuyến xe điện | `TransitModeV2.Tram`, `TramTrack` | Tuyến đường phố qua khu dạo và ga | Có chuyến hoàn thành và khách lên xuống tại trạm |
| Đường ray đơn, ray đôi | `RailNetworkV2`, công cụ `TryBuildTrack` | Đường gom hàng ray đơn, đoạn ga khách dùng ray đôi | Nối đúng ray và xem được tàu chạy qua cả hai dạng |
| Tàu khách và ga vùng | `TransitModeV2.RailPassenger`, ga khách, `TryBuyTrainConsist`, `IsMapGate` | Tuyến khách nội đô và kết nối ray vùng | Có lượt khách lên/xuống tuyến nội đô và có chuyến tàu vùng tới/rời ga |
| Tàu hàng, ga hàng và bãi container | `TransitModeV2.RailFreight`, `FreightStation`, `ContainerYard` | Ga hàng nối cảng/khu công nghiệp; đoàn tàu có toa hàng | Có khối lượng hàng xếp/dỡ và giao được; không dùng bộ đếm khách |
| Tuyến phà | `TransitModeV2.Ferry`, `HarborDockV2.TryPlanFerry` | Bến khách hai bờ; luồng sâu liên thông dưới cầu | Có hành trình hai chiều, có hành khách và vào được bến |
| Cảng xuất khẩu | `HarborDockV2`, `FreightLogisticsV2` | Một cảng có đường vào, bãi hàng và cổng nước ở biên | Xe tải giao hàng, tàu rời biên và lượng hàng xuất tăng |
| Sân bay và chuyến bay | `RegionalAirport`, `AircraftSimulationV2` | Cụm ngoại ô nối cổng vùng bằng hoạt động sân bay tự động | Có máy bay tới/rời, `CompletedFlights` tăng và `AirportPassengers > 0`; không có tuyến do người chơi vẽ |
| Quản lý tuyến | `TrySetRouteLoop`, `TrySetRouteVehicles`, `TrySetRouteColor`, `TrySetRouteTicketPrice` | Một tuyến vòng, một tuyến hai đầu, cấu hình giá vé và đội xe | Giá vé/màu/cấu hình còn sau tải, vòng chạy đủ trạm và tiền vé đúng chính sách |

## Công cụ và hệ thống dùng chung

| Tên tiếng Việt | Mã | Cách đưa vào mẫu | Điều kiện hoạt động |
|---|---|---|---|
| Tô khu dân cư | `ZoneStripSystem`, `Residential`, các lựa chọn nhà vườn/nhà ống/căn hộ | Tô các lô sâu phù hợp ở ba khu khác nhau, để lại một số lô trống | Mỗi nhóm có nhà mọc đúng loại, lô giáp đường và chủ lô còn sau tải |
| Tô khu thương mại | `Commercial`, `Low/Medium/High` | Chợ & phố cửa hàng, cụm mua sắm, trục cao tầng | Cả ba mật độ có tăng trưởng hợp luật và có kết nối giao hàng |
| Tô khu công nghiệp | `Industrial`, `Low/Medium/High` | Khu nhẹ, vừa và nặng tại ba dải tách khỏi nhà ở | Cả ba nhóm tăng trưởng, vị trí qua kiểm tra ô nhiễm và có đường hàng |
| Dây điện | `UtilityLineKind.PowerLine` | Nối hai cụm đường không liền nhau qua một tuyến dây | Điện tới vùng nhận; ngắt dây trong bản test làm vùng nhận mất nguồn |
| Ống nước | `UtilityLineKind.WaterPipe` | Nối vùng trạm bơm với khu ở qua một tuyến ống | Nước sạch và thoát nước hoạt động theo kết nối; thử ngắt và nối lại |
| Cánh trường, cánh bệnh viện và gara | `TryAttachSchoolWing`, `TryAttachExtension`, `CampusCatalog` | Thêm phòng học, khoang dịch vụ và gara đúng slot được catalog chấp nhận | Thực thể con đúng chủ, sức chứa hoặc số xe của chủ tăng theo slot |
| Cụm nâng cấp tiện ích và rác | `PumpModule`, `GarbageGarage`, `ProcessingHall`, `EcoTreatmentWing` | Gắn từng nhánh đúng cơ sở mẹ và chừa lối xe hợp lệ | Công suất, môi trường hoặc số xe thay đổi theo mô-đun; thử tháo và tải lại |
| Nâng cấp khu dân cư, thương mại và công nghiệp | `FactoryAnnex`, `LogisticsYard`, `ParkingTowerAnnex`, `RetailAnnex`, `ResidentialTowerAnnex`, `CommunityAmenityWing` | Dành lô/cụm bên cạnh chủ đủ điều kiện | Tra đúng slot, tồn tại quan hệ cha/con và có hiệu ứng sức chứa hoặc năng lực |
| Sân đội xe, bãi chờ phà, cánh bến du thuyền và cánh ke ga | `Garage`, `BusShed`, `ContainerYard`, `FerryStagingLot`, `MarinaPierWing`, `PassengerPlatformWing`, `FreightPlatformWing` | Bố trí các phụ trợ cạnh cơ sở vận tải đúng loại | Có tăng công suất theo catalog và kết quả còn sau tải |
| Cánh đồng, gara máy kéo và silô | `TryAttachFarmField`, `FarmField`, `TractorGarage`, `Silo` | Tạo đa giác ruộng trong vùng đất nông nghiệp, gắn kho và gara | Lô thuộc đúng nông trại và tăng sản lượng/sức chứa tương ứng |
| Nâng cấp tại chỗ | `TryApplyInPlaceUpgrade`, `SolarRoof`, `ParkingOrDockBoost`, `EfficiencyOrGlow` | Áp dụng cho các mẫu có hỗ trợ thực tế | Cờ vẫn có sau tải và kiểm tra đúng hiệu ứng được mô phỏng |
| Nâng ga nhỏ thành ga lớn | `TryUpgradeRailStation` | Ga nhỏ có mô-đun điều kiện; giữ một ga nhỏ khác để đủ mẫu | Đổi được mô hình, ke mới và tuyến hiện hữu dùng được sau nâng cấp |
| Công viên và quảng trường tự vẽ | `TryPlaceCustomPark`, `TryPlaceCustomPlaza` | Hai đa giác cạnh bờ nước và phố đi bộ | `CustomPolygon` giữ hình sau tải, hành khách đi bộ tới được |
| Cọ cây & cảnh quan | `BeginPropBrushStroke` / `StampPropBrush` / `EndPropBrushStroke` | Cây xanh, bụi cây, đá cảnh dọc kè; ca kiểm thử tẩy riêng | Có đủ các loại vật trang trí, lưu/tải và hoàn tác đúng |
| Kè bờ sông | `TryPlaceStandaloneQuay` | Dọc bờ trung tâm, tránh miệng bến và luồng hàng | Kè bám bờ, giữ lối dạo và không lấn luồng; bản ghi tồn tại sau tải |
| Nâng, hạ, san phẳng, tạo dốc, làm mượt | `TerrainTerraformV2`, `TerrainPatchDiff` | San nền khu dân cư/sân bay, làm dốc đường xuống bến, làm mượt đồi | Mỗi thao tác tạo thay đổi cao độ có kiểm tra, lưu/tải và hoàn tác khớp |
| Nguồn nước | `WaterSourceV2`, `ContinuousHeightmap.AddWaterSource` | Hồ công viên có mực nước khác sông chính | Mực và rìa hồ đúng cấu hình, giữ dữ liệu sau tải |
| Sông và đất nông nghiệp | `MapSpec`, `ContinuousHeightmap.FromMapSpec`, `WaterDepth` | Chọn seed có sông, dải đất phù sa, luồng qua biên | Sông liên tục đến cửa xuất, hạ lưu thông thuyền, có dải ruộng dùng được |
| Quận đa giác | `DistrictManagerV2.CreateDistrict` | Vẽ trung tâm cũ, khu ở xanh, công nghiệp, vùng nông nghiệp | Công trình gán đúng quận, ranh và chính sách giữ sau tải |
| Nông nghiệp | `DistrictSpecialization.Agriculture` | Khu ruộng ngoại vi | Truy vấn trả về đúng chuyên môn; có ruộng hoạt động và kiểm tra hiệu ứng chuyên môn |
| Công nghiệp công nghệ cao | `HighTechIndustry` | Cụm nhà máy công nghệ cao | Đúng chuyên môn và kiểm tra hiệu ứng ở đối tượng đủ điều kiện |
| Du lịch & giải trí | `TourismLeisure` | Quận văn hóa quanh sông | Đúng chuyên môn và chỉ số thu hút/tác động tương ứng tăng |
| Đô thị sinh thái | `EcoUrban` | Quận khu ở xanh | Đúng chuyên môn và chỉ số liên quan thay đổi trên khu liền kề có đối chứng |
| Giảm thuế | `CityPolicy.TaxIncentive` | Bật trên bản sao thử kinh tế | Kiểm tra chênh thuế thương mại/công nghiệp và chi phí được ghi |
| Tái chế | `CityPolicy.Recycling` | Bật trong ca đối chứng có cùng số dân và cơ sở rác | Rác phát sinh giảm, chi phí chính sách xuất hiện |
| Cấm xe tải nặng | `NoHeavyTraffic` / `BanHeavyTrucks` | Áp dụng quận trung tâm với tuyến hàng thay thế | Xe hàng đi vòng, vẫn tới cảng hoặc ga |
| Xe buýt/công cộng miễn phí | `FreePublicTransit` | Một tuyến có điểm dừng trong quận | Giá vé và thu vé thể hiện miễn phí, có khách |
| Tập trung công nghệ cao | `HighTechFocus` | Ca đối chứng có văn phòng và công nghiệp sạch | Kiểm tra thuế/giá trị đất và phí chính sách |
| Quận xanh tiết kiệm | `GreenConservation` | Khu ở xanh | Nhu cầu điện/nước giảm theo luật hiện hành |
| Hạn chế cao tầng | `HighRiseBan` | Quận phố cũ có nhóm lô đối chứng | Nhà thuộc phạm vi giữ mức cấp được giới hạn |
| Hỗ trợ kinh doanh | `SmallBusinessBoost` | Khu thương mại truyền thống | Kiểm tra thay đổi thuế thương mại và trợ cấp |
| Chuỗi nông sản | `FarmLogisticsV2` | Nông trại → Kho → Xay xát → Chợ | `DeliveredShipments` và `DeliveredUnits` tăng, đối chiếu cả ba chặng |
| Chuỗi hàng và xuất nhập khẩu | `SupplyChainV2`, `FreightLogisticsV2` | Giao dịch qua đường bộ, ray và cảng; có nhà máy và thị trường | Có sản lượng, giao nhận theo từng phương thức, thống kê xuất/nhập phản ánh kết quả |
| Thu gom rác | `WasteCollectionV2`, `ServiceCoverageV2` | Đội xe từ cả ba loại cơ sở, lộ trình có điểm thu gom | Xe hoàn thành ca, `GarbageCollected` tăng và tồn rác được xử lý |
| Xe khẩn cấp và trực thăng | `EmergencyDispatchV2`, dịch vụ `Fire/Medical/Police` | Tạo sự cố có kiểm soát trên bản sao thành phố; chọn ca trong tầm với của sân đỗ trực thăng | Xe đến/xử lý/về trạm; trực thăng nhận đúng vị trí công trình khi ca đủ điều kiện |
| Tang lễ | `DeathcareDispatchV2` | Tạo ca có nhu cầu hộ tang lễ và đường đi hợp lệ | Hoàn tất lấy người mất, không tồn nhu cầu sau thời gian xử lý |
| Thuế, phí dịch vụ và tài trợ dịch vụ | `SetTaxRate`, `SetPowerFeePercent`, `SetWaterFeePercent`, `SetFunding` | Duy trì ngân sách mẫu dương, dùng bản sao để thử thay đổi theo ngày/đêm | Thu chi đổi đúng nguồn và các giá trị còn sau tải |
| Vay vốn ngân hàng | `TryTakeBankLoan`, `TryRepayLoanEarly` | Chạy ba gói vay trên bản sao mẫu | Giải ngân, nghĩa vụ trả nợ và tất toán được hạch toán |
| Cột mốc và mở đất | `TryConsumePendingMilestone`, `TryBuyTile` | Để mẫu tăng dân qua mốc; chọn vùng biên phù hợp cho thử mua đất | Phần thưởng ghi đúng một lần và ô mở được xây sau tải |
| Nắng nóng, mưa bão, lễ hội | `CityEventSystemV2`, `Heatwave/Storm/Festival` | Bật chạy sự kiện trên bản sao, từng ca một | Thông báo bắt đầu/kết thúc và biến động nhu cầu/giao thông/doanh thu tương ứng |
| Thiên tai, ngập và cháy lan | `CityDisasterSystemV2`, `TriggerFlashFlood`, `TriggerIndustrialWildfire` | Chạy hai ca riêng với nhà trong/ngoài phạm vi trú ẩn | Xác nhận thiệt hại, bảo vệ, điều động xe và kết thúc sự cố |
| Cứu kẹt xe | `ScenarioKindV2.TrafficRescue` | Chạy màn chơi riêng bằng `ScenarioFactoryV2` | Khởi tạo đúng mục tiêu, theo dõi lưu lượng và kết quả |
| Đô thị Quần đảo | `ScenarioKindV2.IslandMetropolis` | Chạy màn chơi riêng qua menu | Kiểm tra mục tiêu dân số và kết nối qua nước |
| Thoát khủng hoảng nợ | `ScenarioKindV2.DebtRecovery` | Chạy màn chơi riêng qua menu | Kiểm tra tiến độ tiền và điều kiện kết thúc |
| Lớp phủ điện, cấp nước, thoát nước và nước ô nhiễm | `CityOverlayMode.Power/Water/Sewage/PollutedWater` | Mở trên vùng nguồn, mạng phục vụ, điểm xả | Lớp phủ khớp dữ liệu nguồn/mạng và bấm × đóng được |
| Lớp phủ rác, dịch vụ và giáo dục | `Garbage/Services/Education` | Mở ở khu ở, trường học và khu xử lý rác | Thấy đúng vùng phủ, phân biệt khu đủ/thiếu |
| Lớp phủ giao thông, tuyến, công cộng và ngầm | `Traffic/TrafficRoutes/PublicTransit/Underground` | Mở ở nút lớn, ga, phố có xe buýt và hầm | Thấy tuyến thật và trạng thái ngầm, dữ liệu đổi khi chọn hướng |
| Lớp phủ tuổi, hài lòng, giá đất, môi trường và tăng trưởng nhà ở | `Age/Happiness/LandValue/Environment/ResidentialGrowth` | Mở ở các quận có mật độ và mức ô nhiễm khác nhau | Màu và số liệu phản ánh trường dữ liệu thực của từng vùng |
| Lớp phủ quận, đất nông nghiệp và bản đồ vùng | `District/FarmSoil`, màn hình `WorldMap` | Mở ở quận, đồng ruộng và cổng ngoại vi | Phân biệt ranh, đất và liên kết ngoài bản đồ |
| Phá bỏ, hoàn tác và làm lại | Thao tác thay đổi đường, lô, công trình và địa hình | Chạy trên bản sao mẫu, lưu rồi tải lại | Gỡ đúng đối tượng, không sót hình; hoàn tác khôi phục tiền, mạng và cao độ, làm lại tái hiện cùng kết quả |

## Các mục cần quyết định hoặc đo thêm

| Mục | Giới hạn đã thấy trong mã | Đề xuất nghiệm thu |
|---|---|---|
| Nhà ở mặc định và các mẫu đời trước | `Default` là kiểu nhà mặc định trong `BuildingManagerV2.Create`. Thanh xây hiện tại thiếu thẻ riêng cho kiểu này và một số mẫu cũ như `RowHouse`, `GasPlant`, `Harbor`, `SewagePlant`. | Giữ đủ 97 giá trị qua lệnh đặt công trình công khai có xác nhận hợp lệ. Nếu model bị từ chối hoặc thiếu luồng vận hành, ghi ID, lý do từ chối và mở lỗi riêng. |
| Cầu kiểu cũ | `RoadBridgeDesign.IsSelectable` chỉ có bốn kết cấu hiện hành. `Legacy` dùng để đọc hoặc xử lý cầu cũ. `Automatic` là lựa chọn lúc báo giá. | Mẫu mới có đủ bốn kết cấu và một nhịp đặt bằng Auto. Giữ ca hồi quy cầu kiểu cũ trên save tương thích. |
| Cảng tàu thuyền và bến du thuyền | `HarborDockV2.FromTerminal` dựng điểm bến, nhưng luồng khách định tuyến theo bến phà và xuất khẩu theo cảng hàng. Cần xác định hành vi riêng của hai mẫu bến này khi đến bước dựng, vì một điểm bến hợp lệ chưa chứng minh có tàu chạy. | Đặt đủ hai mẫu. Nếu không có điều độ tàu riêng, ghi nhận khả năng hiện tại và tách lỗi/tính năng trước khi ghi đạt hoạt động vận tải. |
| Máy bay và tàu hàng | `AircraftSimulationV2` đếm chuyến hoàn thành còn `CityEconomyV2` tính hành khách sân bay riêng. Máy bay không nằm trong `TransitModeV2`. Tàu hàng vận chuyển hàng thay cho hành khách. | Chấp nhận kết hợp số chuyến bay và khách sân bay, dùng khối lượng hàng cho tàu hàng. Nếu cần chứng minh hành khách lên/xuống trên từng chuyến bay, bổ sung điểm đo trong PR riêng. |
| Nhân công từng công trình | `CityEconomyV2` cộng việc làm, dân trong độ tuổi lao động và thất nghiệp cấp thành phố; `BuildingEntity` không có trường người làm việc thực tế theo công trình. | Đo tổng việc làm, lực lượng lao động và kết nối đường của từng nơi làm việc. Nếu yêu cầu từng nơi có người được phân công, cần thêm khả năng quan sát/phân công trong PR riêng. |
| Đếm lên xuống từng tuyến | `TransitOperationsV2.Delivered` đếm theo loại phương tiện. `SavedTransitRoute.LastRidership` là số liệu tuyến trong phiên chạy. Một số chuyến cần theo dõi thêm điểm dừng và lượt lên/xuống, nhất là phà. | Đo theo ID tuyến và điểm dừng; tách điểm đo bổ sung thành PR riêng nếu hệ thống chưa trả dữ liệu cần thiết. Sau tải, xác minh tuyến chạy lại rồi đo từ đầu. |
| Ray, tô khu, utility, kè và cọ cây | Một số đường thực thi của người chơi ở `CityWorldV2` hoặc nội bộ assembly, như `TryBuildTrack`, dịch vụ `UtilityLinesV2.QuoteLine/AddLine` và công cụ lưu trang trí. Bộ sinh nằm trong simulation thuần C#. | Dùng chung lệnh mà game sử dụng. Nếu lệnh nằm trong lớp Unity hoặc chỉ có API nội bộ, tách phần lệnh mô phỏng và kiểm thử riêng trước khi gọi từ bộ sinh. Không ghép tay snapshot để tạo dữ liệu thiếu. |
| Tình huống độc lập | Snapshot chỉ có một `Scenario` và một thiên tai đang chạy tại một thời điểm; chỉ số vay, phá bỏ và sự cố thay đổi trạng thái thành phố. | Mẫu phát hành mở ở trạng thái vận hành bình thường. Chạy ba thử thách trong màn chơi riêng và kiểm chứng thiên tai, phá bỏ hoặc vay trên các bản sao. |
| Vòng 14 m bốn nhánh rộng | PR #366 đã bỏ vết lõm; ca bốn nhánh 6 làn có vùng bo ngắn và nhìn gần vuông. | Mẫu có vòng 14 m với nhánh 2 làn, minh họa 4–6 làn trên vòng 20–28 m. |

## Ngưỡng kiểm chứng đề xuất cho Bước 3–4

1. **Tất định và lưu/tải.** Dựng mới hai lần trong cùng môi trường cho cùng JSON. Dùng cách so giá trị đã có trong kiểm thử asset khi đối chiếu runner khác kiến trúc. So dữ liệu V2 và chạy lại một đoạn sau tải để bắt lỗi ở đường, quận, lô, tiện ích và tuyến. Sinh lại bằng `XCITY_REGENERATE_DEMO_V2=1 dotnet test Tests/XCity.Simulation.Tests --filter DemoAssetHasStablePopulationAndMatchesGenerator` trước khi tách test cũ.
2. **Dịch vụ sau bảy ngày.** Chạy `7 * GameClock.TicksPerDay` = **6.720 tick**, kèm bước thời gian của xe, tàu, người đi bộ và điều động. Trong thành phố vận hành bình thường, yêu cầu không có vùng thiếu điện/nước, đều có đường hợp lệ và có phủ đúng dịch vụ theo nhóm nhu cầu. Dùng ca sự cố có kiểm soát để đo thu gom rác, chữa cháy, cấp cứu, công an và tang lễ.
3. **Xe đứng ở nút.** Đề xuất **15 phút trong game**. Đo một lần đứng liên tục của xe đang di chuyển hợp lệ trước/qua cùng một nút theo ID xe và nút. Loại thời gian đỗ đúng chỗ, dừng đón trả khách và dừng xử lý sự cố. Lưu ID, loại nút, làn, vị trí, đèn và số giây để tái hiện. `VehicleSimulationV2` theo dõi thời gian chờ nội bộ, cần thêm điểm đo nếu bộ test không đọc được đủ dữ liệu.
4. **Ngân sách và dân.** Khi các hệ thống đã chạy ổn định, đặt mốc và chạy thêm 48 tick. Tiền và kết quả vận hành tăng, không dùng khoản vay hay thưởng cột mốc để đạt. Sau bảy ngày dân số vẫn **ít nhất 10.000**, thành phố không phá sản.
5. **Mốc đo hôm nay.** JSON hiện tại **768.379 byte**. Trên Linux x64, AMD EPYC 9V74, .NET 8, đo `CityEconomyV2.Tick()` sau nạp, bỏ 64 tick đầu, lấy 256 tick tiếp theo, được **p50 2,893 ms và p95 24,817 ms**. Đây là lần đo cục bộ có suite khác đang chạy, chỉ gồm kinh tế và các hệ thống được gọi từ tick đó. Đề xuất đo lại trên runner cố định trước khi khóa ngưỡng theo thời gian, lấy kích thước asset hiện tại làm ngân sách ban đầu; nếu cần tăng để phủ đủ, báo số chênh và xin duyệt. Dùng **iPhone đời A13, tối thiểu 30 FPS ở mức Thấp và Trung bình** để nghiệm thu runtime, với cùng bản lưu và đường lia camera.
6. **Unity và iOS.** Chạy [Road Ribbon Evidence](../.github/workflows/road-ribbon-evidence.yml) và các ảnh thành phố mẫu. Soi nút giao, dải vỉa hè, bốn kiểu cầu, đường kè và công trình chồng lấn. Dùng [workflow iOS qua Codemagic](../.github/workflows/build-ios-codemagic.yml) để chủ dự án mở bản mẫu và xác nhận trên thiết bị.

**Cần chủ dự án duyệt trước Bước 2** về việc giữ 97 mẫu bao gồm các model cũ qua API, kiểm thử các thử thách/sự cố ở bản sao, và tiêu chí thay thế khi mã chưa đo được nhân công từng công trình hoặc hành khách từng chuyến bay. Bước này chỉ có bảng đối chiếu mã và bản mẫu cũ.

## Kết quả dựng mẫu Bước 2

Bản lưu mới mở ở Bờ Tây, nhìn về trung tâm và sông. Có ba quận gồm Bờ Tây, Đồng Bãi và Cửa Sông. Dân vào ở khi chạy mô phỏng. Luật khoảng cách ô nhiễm được áp dụng trong suốt quá trình đặt công trình.

- Bản lưu có **35.137 dân**, **$5.923.356**, **311 công trình thuộc đủ 97 mẫu**, 156 đoạn đường và 771.187 byte JSON.
- Kiểm thử lưu và tải khớp với bộ sinh. Sau 48 tick, tiền tăng và toàn bộ công trình chính có mạng đường lân cận, điện, nước sạch và thoát nước.
- Có bốn kiểu cầu xây mới, vòng xoay 28 m, nút kim cương nối cao tốc, phố đi bộ, ray xe điện, ray metro ngầm, trục dân cư, lô tô khu, cánh đồng, công viên và quảng trường vẽ tay.
- Kiểm thử mô phỏng thuần C# sau tải ghi nhận lượt khách dương trên buýt, metro, xe điện, tàu khách và phà, cùng lượng hàng dương trên tàu hàng. Sân bay hoàn thành chuyến và có 320 khách theo bộ đếm kinh tế.

### Các mục còn mở

- Lấy mẫu ở tick đầu sau tải, các nhóm còn thiếu phủ gồm 5 nhà thiếu y tế, 10 thiếu cứu hỏa, 9 thiếu giáo dục và 27 thiếu công an. Các nhóm có thể trùng nhau. Kết quả phân công lao động theo từng công trình và nghiệm thu rác, cấp cứu, cứu hỏa, tang lễ trong 7 ngày vẫn cần ở Bước 3.
- Có 12 công trình chính nhận được kết nối tiện ích qua đường lân cận nhưng API đặt không cấp `RoadAccessPoint`, gồm nhóm công viên, nông trại, tua-bin gió và một số công trình văn hóa. Cần kiểm tra tuyến bộ hành đến từng nơi trong Unity.
- Mẫu còn thiếu một số biến thể đường và nút giao, cấu hình chi tiết của công cụ đường, dây/ống riêng, các mô-đun phụ trợ ngoài ví dụ bãi container và ruộng, cùng sản phẩm trang trí lưu được. Những dòng đó trong bảng vẫn là tiêu chí cần phủ. Rail và tiện ích cần dùng chung các lệnh hiện chỉ có ở lớp điều khiển Unity hoặc API nội bộ trước khi thể hiện đủ hành vi xây.
- Bộ báo giá phân loại 22 đoạn nông trên nền cao độ sát mực nước thành cầu kiểu cũ, ngoài bốn nhịp có kết cấu được chọn. Cần soi lại các đoạn này và luồng xe, kiểm chứng bằng cảnh Unity trước khi coi phần hình học đã đạt.
- Kiểm chứng số khách theo từng điểm dừng với người đi bộ thực, kẹt xe, hình ảnh, thời gian tick mục tiêu và FPS trên iPhone A13 thuộc Bước 3–4.

## Nghiệm thu Bước 3

Đối chiếu bản lưu phát hành tại `fe7cccd`. Phép đo dùng bộ mô phỏng C# trên Linux x64, .NET 8, AMD EPYC 9V74. Một tick kinh tế đi kèm 15 bước tác nhân 100 ms. Lượt chạy dùng trần 700 xe của mức Trung bình và đồng hồ ngày/đêm, nối người đi bộ vào mạng vận tải và giữ thứ tự cập nhật tín hiệu, xe, tàu, phà, sân bay, thu gom và điều động. Phép đo thời gian tick gồm riêng `CityEconomyV2.Tick()`, bỏ 64 tick đầu. Chi phí vẽ hình và FPS thuộc ca kiểm tra trên thiết bị.

```bash
XCITY_SAMPLE_CITY_AUDIT=1 XCITY_SAMPLE_CITY_REPORT=/tmp/xcity-sample-audit.json \
  dotnet test Tests/XCity.Simulation.Tests \
  --filter AuditSevenDaysWithRoadRailWaterAndPedestrianAgents
```

Ca kiểm tra lưu kết quả từng ngày vào file `.progress` và kết quả cuối vào JSON. Nếu không đặt đường dẫn, đọc báo cáo trong đầu ra của test. Ca chạy dài mặc định được bỏ qua trong suite thường. [Mã ca kiểm tra](../Tests/XCity.Simulation.Tests/V2SampleCityAcceptanceTests.cs)

### Đối chiếu các mục có trong bản lưu

| Nhóm | Phạm vi đã xác nhận trong dữ liệu khi nạp | Mục còn cần phủ |
|---|---|---|
| Công trình | Đủ 97 model trong bảng, gồm 12 loại trường, các cơ sở y tế, công an, cứu hỏa, rác, tang lễ, sân bay, cảng và hầm trú ẩn | Độ phủ dịch vụ và cách tiếp cận của từng cơ sở đọc theo kết quả chạy bên dưới. Game tổng hợp việc làm đang hoạt động theo thành phố, chưa lưu người làm được phân công theo từng công trình. |
| Đường và cầu | Phố hai làn, boulevard, đại lộ bốn và sáu làn, đường một chiều hai làn, phố đi bộ, cao tốc bốn làn có cổng biên, nút kim cương, vòng xoay 28 m, đường trên cao và đủ bốn kiểu cầu mới. Có cấu hình đèn, làn buýt, làn xe đạp, ray xe điện, nhường đường và đoạn cấm đỗ. | Các biến thể phố bốn/sáu làn, một chiều một/ba làn và đảo chiều, phố đi bộ rộng, cao tốc sáu làn và cao tốc một chiều, loa kèn/hoa thị, vòng 14/20 m, hầm ô tô, cửa mở dải phân cách, cầu vượt bộ hành và vịnh buýt chưa có ca trong mẫu. Hai mươi hai đoạn cầu kiểu cũ sát mực nước vẫn cần soi hình học. |
| Giao thông | Sáu tuyến, bốn trạm đường bộ, ba đoạn ray gồm đơn, đôi và metro ngầm. Hai đoàn tàu có đầu máy và toa. Sân bay, bến phà, cảng hàng, cảng tàu thuyền và marina có trong mẫu. | Không có cổng ray vùng. Không có dữ liệu khách theo từng điểm lên/xuống hay khách từng chuyến bay. Chuyến riêng cho cảng tàu thuyền và marina chưa được xác nhận. |
| Phân khu, quận và chính sách | 141 ô tô khu lúc mở gồm 42 nhà ở tự động, 42 thương mại trung bình và 57 công nghiệp trung bình. Có ba quận, ba chuyên môn nông nghiệp/công nghệ cao/sinh thái và chính sách tái chế. | Chưa đủ mật độ và chuyên môn du lịch. Các chính sách khác, thay đổi thuế/phí và vay vốn cần chạy luồng đối chứng riêng trên bản sao. |
| Công cụ xây | Hai đa giác ruộng, một công viên, một quảng trường và một mô-đun bãi container. Có dữ liệu sửa địa hình và sông. | Bản lưu không có dây điện, ống nước độc lập, nguồn nước bổ sung, kè độc lập, cây cọ lưu được hay đầy đủ các loại cánh/gara/nâng cấp. Mua đất, ba kịch bản, phá bỏ và hoàn tác thuộc ca chức năng riêng. |
| Unity và lớp phủ | Có dữ liệu điện, nước, ô nhiễm, dịch vụ, quận và giao thông để đối chiếu trong bản mô phỏng. | Hiển thị lớp phủ, hình học, trực thăng, hiệu ứng cháy và FPS trên iPhone cần ca Unity hoặc thiết bị. |

### Kết quả 7 ngày

Chạy đủ **6.720 tick**, từ tick 140 đến 6.860. Hai lần dựng bộ sinh tạo JSON giống từng byte với asset. Ca lưu tại checkpoint rồi chạy tiếp cho kết quả khớp với lượt chạy liên tục. Sau ngày 7, đủ **311 công trình thuộc 97 mẫu** và ba quận.

| Sau ngày | Dân | Ngân quỹ | Chuyến rác giao xong, lũy kế | Lượt lấy người mất xong, lũy kế |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 35.138 | $34.024.037 | 1.429 | 17 |
| 2 | 35.138 | $62.170.924 | 2.894 | 37 |
| 3 | 35.138 | $90.451.551 | 4.338 | 54 |
| 4 | 35.138 | $118.589.928 | 5.794 | 60 |
| 5 | 35.138 | $146.802.073 | 7.283 | 81 |
| 6 | 35.138 | $175.013.661 | 8.643 | 101 |
| 7 | 35.138 | $203.363.544 | 10.103 | 116 |

- **Đạt mốc dân và ngân sách.** Dân số thấp nhất là 35.131. Không phá sản. Trong 48 tick cuối, tiền mặt và kết quả vận hành cùng tăng **$1.406.995**. GDP hay mức tăng tiền hợp lý nằm ngoài phép kiểm tra ngân sách dương này. Thành phố có 20.495 lao động, 14.828 vị trí đủ điều kiện vận hành theo phép đếm catalog và tỷ lệ thất nghiệp do game tính là 27%.
- **Chưa đạt cấp điện liên tục.** Cuối mỗi ngày, mọi công trình chính có điện, nước sạch, thoát nước và mạng đường. Khi kiểm ở mọi tick, có lúc **7 lô thiếu điện**. Số lô thiếu nước tối đa bằng 0.
- **Chưa đạt phủ dịch vụ.** Trong 50 nhà có dân ở cuối ngày 7, thiếu giáo dục 6, y tế 2, công an 24, cứu hỏa 7, rác 18, tang lễ 50 và công viên 19. Một nhà có thể thuộc nhiều nhóm. Bộ đếm phủ rác cuối lượt là 5.197/11.020 đơn vị. Xe rác và xe tang vẫn hoàn thành các chuyến trong lượt thường. Ca tang lễ chủ động chưa tìm được nhà phù hợp theo cờ phủ dịch vụ.
- **Điều động xe đạt trong ba ca có kiểm soát.** Xe cứu hỏa, cứu thương và công an đều đến công trình `36:1`, xử lý và quay lại. Ca thuần C# kiểm tra điều động và trạng thái xử lý. Phần dập lửa theo hiệu ứng, trực thăng và các ca thiên tai riêng cần thử trong Unity.
- **Chưa đạt đi bộ đến từng công trình.** Ở cuối lượt, 12 công trình chính chưa có `RoadAccessPoint`. Tìm theo nút đồ thị trong 100 m cho thấy 222 công trình chính chưa có nút gần điểm tiếp cận được khảo sát. Đây là số đo theo vị trí nút, cần khảo sát thêm cạnh vỉa hè và tuyến thực tế dọc những đoạn dài.
- **Chưa đạt ngưỡng kẹt nút 15 phút.** Xe con `475:3` dừng liên tục khoảng **9.572 phút trong game** tại nút `82:1` của nút giao kim cương, làn 301, tọa độ khoảng `(4079,6; 3023,4)`. Nút nhập/tách nhánh này không có pha đèn. Phép đo lấy xe hoạt động ở cuối làn hoặc trên connector, bỏ xe đỗ, tấp lề và đang dừng theo đồng hồ đón/trả. Xe điện đứng trong trạng thái đỗ được kiểm riêng.
- **Đo tick và dung lượng.** Kinh tế p50 **2,745 ms**, p95 **16,099 ms** trong lượt này, thấp hơn mốc đối chiếu 2,893 / 24,817 ms. Asset **771.187 byte**, vượt mốc dung lượng ban đầu **2.808 byte**. FPS trên thiết bị vẫn cần kết quả riêng.

| Vận tải | Kết quả sau 7 ngày | Đối chiếu |
|---|---:|---|
| Buýt Trung Tâm | 2.440 lượt khách | Lượt khách tăng qua các ngày và có số liệu tuyến. |
| Metro Bờ Tây | 24.671 lượt khách | Lượt khách tăng qua các ngày và có số liệu tuyến. |
| Tàu Khách Trung Tâm | 18.818 lượt khách | Tuyến nội đô vận hành. Bản lưu chưa có cổng ray vùng để kiểm chứng chuyến liên vùng. |
| Tàu Hàng Cửa Sông | 2.024 đơn vị hàng | Có giao hàng bằng tàu. |
| Phà Hai Bờ | 10.571 lượt khách | Bộ đếm vận hành ghi nhận khách. `LastRidership` và `LastRevenue` của tuyến vẫn bằng 0. |
| Xe Điện Bờ Tây | 5 lượt khách | Chỉ chở khách ở chuyến đầu. Tái hiện xe `22:1` đỗ tại khoảng `(1218; 597,4)`, làn 32. Hai trạm cùng phía trên đoạn `14:1` và phép tìm đường trên ray không tìm được vòng quay về trạm đầu. |
| Sân bay | 280 chuyến hoàn thành | Bộ đếm khách sân bay là 320 ở cuối lượt. Cần dữ liệu theo chuyến nếu nghiệm thu số khách thực từng chuyến. |
| Chuỗi nông sản và cảng | 6 chuyến nông sản, 60 đơn vị. Nhập 32, giao thương mại 3.856, xuất 0 theo bộ đếm logistics. | Ca xuất khẩu qua cảng chưa đạt. |
