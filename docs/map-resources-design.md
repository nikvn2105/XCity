# Bước 6 · Đề xuất luật tài nguyên và kết nối ngoài bản đồ

**Phạm vi được duyệt cho Bước 6.**

Bản đồ địa hình thật dùng Copernicus DEM cho cao độ và ESA WorldCover cho lớp phủ. Hai nguồn này đủ để ước lượng độ màu mỡ, nhận diện rừng và chấm điểm vị trí tuabin theo địa hình. Vị trí và trữ lượng quặng, dầu cần dữ liệu địa chất riêng.

## 1. Tài nguyên và lợi ích cho người chơi

| Tài nguyên | XCity đang có | Luật đề xuất | Có cạn không? |
| --- | --- | --- | --- |
| Đất màu mỡ | `FarmlandSuitability` dùng trong bản xem trước. `ScalarFieldsV2.SampleFertility` cấp điểm cho `SupplyChainV2`. Trại lúa, trại rau và ruộng mở rộng đã có tuyến giao nông sản. | Dùng chung điểm độ màu mỡ cho lớp phủ, báo giá và chuỗi nông sản. Ưu tiên đất thấp thoải, gần nước ngọt. Điểm lấy trên diện tích ruộng, hoặc lô trại khi chưa có ruộng. Giữ trần thưởng hiện tại **+35%** từ độ màu mỡ. Chính sách quận nông nghiệp giữ phần thưởng riêng hiện có. Kho và nhà máy xay xát tiếp tục phụ trách lưu kho, chế biến. | Không cạn. Ruộng mất lợi thế nếu bị ngập hoặc địa hình sau san gạt hết phù hợp. |
| Rừng | WorldCover đã phân loại rừng và rừng ngập mặn. Xưởng nhỏ `Workshop` có mẫu xưởng mộc. `BuildingModel` chưa có lâm trường hoặc xưởng cưa riêng. | Rừng đất liền cấp nguyên liệu cho mẫu xưởng mộc. Đề xuất **một công trình lâm nghiệp nhỏ** dùng lối đặt và vận tải hiện có. Mỗi xưởng đang hoạt động nhận tối đa một chuyến gỗ mỗi ngày. Xe chỉ xuất phát khi xưởng còn nhu cầu, lâm trường còn gỗ và cả hai chiều đều có đường đi. Gỗ giao thành công giảm tối đa **10% chi phí đầu vào** của xưởng nhận. Loại rừng ngập mặn khỏi vùng khai thác. | Có thể cạn tạm thời. Chỉ phần nằm trong vùng rừng gốc và còn đủ mặt bằng cây xanh hồi phục. Hiệu chỉnh ban đầu để khai thác liên tục khoảng **30 ngày game**, rồi mất khoảng **60 ngày** để hồi đầy khi ngừng khai thác. |
| Quặng | `VnMechanicalPlant` và `VnIndustrialComplex` đã dùng nhóm cơ khí trong chuỗi hàng hóa. Catalog chưa có mỏ hoặc lớp dữ liệu địa chất. | Trong bản đầu, lớp phủ đánh dấu **vùng khảo sát** ở sườn núi hoặc nơi có đá lộ. Nhà máy cơ khí dùng hàng nhập qua các cổng hiện có. Khi bổ sung nguồn địa chất, mỏ xác nhận có thể cấp quặng qua một công trình khai thác dùng chung và giảm chi phí đầu vào nhà máy nhận theo lượng giao. | Điểm khảo sát chưa có trữ lượng để khai thác. Mỏ đã xác nhận trong đợt sau sẽ có trữ lượng hữu hạn. |
| Dầu | `DieselPlant`, `GasPlant` và các luồng nhập hàng đã có. Công suất điện hiện tính theo loại nhà máy và mức tài trợ, chưa có nguồn dầu thô riêng. | Bản đầu tiếp tục dùng cơ chế vận hành điện hiện có. Khi có dữ liệu mỏ và công trình xử lý dầu, ưu tiên cho nhiên liệu nội địa giảm chi phí của **nhà máy diesel** theo lượng giao. Điện khí cần nguồn khí riêng nếu mở rộng cơ chế này. | Mỏ dầu đã xác nhận trong đợt sau sẽ có trữ lượng hữu hạn. |
| Gió | `UtilitiesV2` đã cho `WindPlant` thêm tối đa 30% công suất theo độ cao địa hình. | Với map theo luật mới, dùng điểm phơi gió cố định từ cao độ và độ thoáng của địa hình gốc xung quanh. Đỉnh thoáng và bờ biển mở được điểm cao hơn vùng khuất gió. Điểm này thế vào hệ số độ cao hiện tại, cho công suất từ **100% đến 130%** trước hệ số tài trợ. Bảng đặt và Inspector hiển thị cùng số kW. | Không cạn. |

Các con số của lâm nghiệp là giá trị cân bằng đề xuất. Thành phố vẫn phát triển được bằng nhập khẩu khi thiếu rừng và tài nguyên địa phương. Dùng đơn vị hàng và luồng hoàn thành chuyến hiện có cho gỗ. Sổ kho chỉ cấp một lần cho mỗi chuyến, ghi lợi ích khi hàng tới xưởng, và trả lại phần đã giữ nếu hủy chuyến.

## 2. Kết nối ngoài bản đồ

| Kết nối | XCity đang có | Luật đề xuất |
| --- | --- | --- |
| Đường bộ | `StarterHighwayV2` chọn tuyến khởi đầu, đặt cổng `IsMapGate` và nối vào đường địa phương. Cổng phục vụ xe, hàng hóa và tiện ích qua mạng đường. | Chấm điểm các lối ra theo độ dốc, lượng san nền, chiều dài cầu và khả năng nối tới khu khởi đầu. Ưu tiên đèo thấp và thung lũng đủ rộng. Giữ phương án dự phòng của bản đồ đảo, đồng thời xác nhận cả chiều vào lẫn chiều ra trên đồ thị làn. Người chơi vẫn có thể nối những đoạn đường hợp lệ khác tới rìa. |
| Đường sắt | `RailNetworkV2` đã có `IsMapGate`. `FindRailExit` còn chấp nhận đầu ray trong phạm vi 24 m từ rìa. Ga có chức năng hàng hóa dùng mạng ray hiện có. | Hiện gợi ý hành lang ray tại rìa đất khô, ưu tiên thung lũng có đường dốc phù hợp. Cổng hoạt động khi người chơi kéo ray hợp lệ tới rìa và nối được tới ga hàng. Trên map mới, tìm tuyến hàng qua cổng ray hợp lệ đã ghi nhận, thay cho việc chỉ xét khoảng cách tới rìa. Ray ngầm có thể đi trong mạng, còn đầu ray ra ngoài phải nổi trên đất. |
| Đường biển | Bước 4 đã cho `HarborDockV2` dò luồng đủ sâu xuyên qua rìa bằng dữ liệu mảnh thật. `CargoPort` xử lý hàng, `FerryTerminal` phục vụ tuyến khách. | Ưu tiên cửa sông hoặc vịnh có luồng thông ra biển. Bến hàng cần đường xe tới cảng, vị trí cập bến hợp lệ và hành trình liên tục qua rìa theo chuẩn độ sâu sẵn có. Hồ kín có thể chạy tuyến nội địa nếu có luồng, còn tuyến giao thương cần lối ra ngoài đã xác nhận. |

Trong báo cáo thương mại của map mới, bến hoặc ga chỉ cấp lợi ích khi tuyến hàng nối được đến cổng phù hợp. Giá trị thưởng và giá vốn nhập khẩu dùng cơ chế hiện có. Sân bay giữ phạm vi nghiệp vụ của hệ thống vận tải hàng không hiện hành.

## 3. Tính trước, bản lưu và kiểm thử

- Cố định vị trí tài nguyên và gợi ý cổng từ `MapSpec`, mảnh nguồn và cao độ gốc. Chọn ứng viên bằng điểm lượng tử hóa. Với điểm bằng nhau, ưu tiên lần lượt theo tọa độ và hướng để x64 và ARM64 cho cùng kết quả. Quét lúc tạo hoặc tải bản đồ, đọc tại chỗ khi công trình cần báo giá hoặc mô phỏng.
- Map địa hình thật dùng luật tài nguyên mới. Snapshot lưu thưa phần trữ lượng rừng đã thay đổi và khoản tiết kiệm đầu vào chưa hạch toán. Cổng dùng dữ liệu mạng hiện có. Chuyến gỗ đang chạy giữ chỗ trong phiên hiện tại và được lập lại từ nhu cầu khi tải. Trữ lượng và khoản tiết kiệm chỉ thay đổi khi chuyến giao thành công. Nếu có trữ lượng khoáng sản ở đợt sau, lưu theo ID tài nguyên cố định. Mảng trống và `null` đều được đọc là không có thay đổi.
- Kiểm tra các seed của cả năm nhóm bản đồ, gồm đảo, hồ kín, thung lũng dốc và cửa sông. So sánh kết quả giữa x64 và ARM64 trước và sau tải. Kiểm tra luồng xe qua cổng hai chiều, ga hàng mất kết nối, luồng tàu bị cắt, công suất gió hiển thị khớp điện cấp, sản lượng nông nghiệp không nhận thưởng hai lần, rừng cạn và hồi phục, và hàng chỉ được ghi nhận một lần kể cả khi hủy hoặc tải lại chuyến.
- Trước khi mở PR triển khai, chạy `verify-unity-meta.py`, CompileCheck thường và CapturePreview, cùng toàn bộ bộ test mô phỏng. Đích PR là nhánh của Bước 5.

**Phạm vi bản đầu** gồm đất màu mỡ, rừng có hồi phục, điện gió theo vị trí và kết nối đường bộ, ray, biển. Quặng hiện dưới dạng gợi ý khảo sát. Khai thác quặng và dầu bắt đầu sau khi chọn được nguồn dữ liệu địa chất phù hợp.
