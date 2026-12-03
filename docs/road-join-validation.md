# Kiểm định nối đường trong XCity

![Cùng hai đường Street và góc kéo 30°, bên trái là đầu cụt, bên phải là thân đường. Hàng trên là bản xem trước, hàng dưới là sau khi xác nhận.](road-join-validation/compare-30.png)

**Đã kiểm tra trên main** tại `b7a6fdd`, sau khi #181 gộp. Hai lần chạy riêng cùng thành phố preview, camera và ánh sáng. Cùng kéo từ phía đông bắc về một tọa độ, chỉ khác độ dài đường nền. Ở đầu cụt, bộ hút trả về `Endpoint=true`. Ở thân đường, bộ hút trả về `Endpoint=false`. Game cho xây cả hai. Trong ảnh đầu cụt, nhãn góc trong game là 150°; ở thân đường là 30°. Trong công cụ này 30° là **độ đổi hướng** so với hướng đi tiếp của đường nền. Hai cách đo có thể bù nhau.

## Điểm cần duyệt trước

| Thao tác tái hiện | Mong đợi | Quan sát và trạng thái |
|---|---|---|
| A=Avenue, B=Street, end, 0°, kéo B vào đầu A | Phân biệt đầu đại lộ với điểm trên thân | Trên main, trường Endpoint trả về false trong bố trí này. Kiểm tra lại điểm cuối vật lý của đại lộ ghép đôi sau #182. |
| A=Street, B=Avenue, end, 0° | Xác định có nối tiếp và thu làn hay không | Công cụ đại lộ chỉ trả về hút tim. Luồng này không cung cấp bit nhận đầu cụt. Ảnh và tuyến mô phỏng là bằng chứng riêng. |
| A=Street, B=OneWay, body, −90°, kéo từ nhánh vào đường nền | Nhánh một chiều cho phép xe đi theo hướng vừa vẽ tới đường nền | Cả hai chiều giữa hai điểm lấy mẫu bên trong đều không tìm được tuyến, dù đã xây và authoredMatch=exact. Tái hiện với đúng cặp loại/thứ tự này. Đổi A=OneWay, B=Street, body +90° cho một chiều đi được. Chưa định vị nguyên nhân ở đồ thị hoặc vị trí ô. |
| Hai Street, quét ở −17,5° và +161,80614° | Vỉa hè chừa miệng nối | Phép thử chứa điểm trên polygon phát hiện một mặt vỉa hè chứa tâm nút (kể cả điểm nằm trên biên). Đây là vị trí cần soi ảnh, chưa đủ kết luận cả miệng bị chắn. |
| Hai Street, đoạn nền dài 1,5 ô, end ở 160° | Cần biết bán kính tối thiểu hay cho phép gập | Main cho xây. **Cần anh quyết định** với chiều dài này có cho phép gập hay phải từ chối trước khi xác nhận. |

**Phụ thuộc PR #182.** Chạy lại 2 → 4, 4 → 2, đảo thứ tự xây, tiếp tuyến thẳng/cong, hai mối nối gần nhau, lệch song song, bụng cua có nhà, đầu nối trên ranh chunk, phá và hoàn tác. Kiểm tra nhường làn bằng hai xe cùng lúc. Tuyến tồn tại trong đồ thị chưa chứng minh xe ngoài đã nhường. Giữ nguyên mã sản phẩm và golden UtilityPerfTests trong PR kiểm định. [#181](https://github.com/nikvn2105/XCity/pull/181) · [#182](https://github.com/nikvn2105/XCity/pull/182)

## Mở bản đồ

Dùng Unity 2022.3.47f1. Tải artifact `XCity-road-join-preview-linux` của workflow **XCity Free Street Evidence**, giải nén ZIP rồi giải nén tar.gz. Chạy trong thư mục chứa Player:

```bash
chmod +x XCity
./XCity -screen-fullscreen 0 -screen-width 1560 -screen-height 720 \
  -xcityPreview "$PWD/evidence" -xcityRoadJoinValidation
```

Chọn A, B, kiểu tiếp xúc, góc có dấu, độ cong và thứ tự. **Xem** đặt tình huống rồi dừng ở màn báo giá. **Xây** đi qua nút xác nhận của game. Dòng trạng thái ghi loại hút trước khi xây và kết quả tìm tuyến sau khi xây. Mỗi lần bấm Xem sẽ hoàn tác các giao dịch của ca trước. Muốn lưu riêng nhiều ca, dùng thư mục khác nhau.

```bash
./XCity -screen-fullscreen 0 -screen-width 1560 -screen-height 720 \
  -xcityPreview "$PWD/body-30" -xcityRoadJoinValidation -joinBatch \
  -joinA Street -joinB Street -joinContact body -joinAngle 30
```

Thay `body` bằng `end` để có cặp ảnh đầu trang. Các lựa chọn khác là `cross`, `parallel`, `short`, `blocked`, `chunk`, `undo` và `overpass` (chọn A=Highway ở trên và B=Street ở dưới). `-joinReverse` đặt B trước theo chính tọa độ của B. `-joinBendA 1 -joinBendB 1` đổi độ cong của cả hai đoạn. Đối với đoạn cong, góc nhập là hướng dây cung; game tính góc tiếp tuyến thật. Với `parallel`, hai đoạn nền song song và lệch vị trí, hướng của đoạn nối phụ thuộc khoảng cách giữa hai đầu cố định.

Chỉ hình thành đường nền và vật cản qua API mô phỏng. Đoạn cần kiểm định đi qua `BeginGesture → ContinueGesture → EndGesture`, bảng báo giá và nút xác nhận đang dùng khi chơi. Mỗi ca có `preview.png`, `built.png`, `result.txt` và `player.log`. Sau khi từ chối, built.png chụp trạng thái vẫn đang xem trước. Trường changed so sánh snapshot gồm mạng đường, địa hình và ngân sách. Sandbox đủ tiền để thử các loại đường nên debit có thể bằng 0 dù quote có giá. Trường authoredMatch so sánh toàn bộ RoadSegment của bản xem trước với đoạn mới lưu sau xây; đường ghép ô và cao tốc có biểu diễn riêng. Nó không đo trùng khớp từng pixel của hai mesh. Công cụ chỉ biên dịch với XCITY_CAPTURE_PREVIEW. [Ảnh màn hình chọn ca](road-join-validation/controls.jpg)

## Các loại đường trong mã

| Lựa chọn | Làn và dải giữa | Đi lại và dạng hỗ trợ |
|---|---|---|
| Street | 1+1, vạch tim | Xe và người đi bộ. Mặt đất, cầu qua nước; đường địa phương ở con thoi. |
| Boulevard | 1+1, cây ven đường | Xe và người đi bộ. Cùng nhóm bo đầu với Street và OneWay. Mặt đất và cầu. |
| OneWay | 1 hướng theo OneWayExit, mô phỏng tuyến ô không tách số làn song song | Xe theo hướng vẽ, đi bộ không bị giới hạn bởi chiều xe. Mặt đất và cầu một chiều. |
| Avenue | 2+2; dải giữa trên đại lộ rộng; làn trong và ngoài có quyết định rẽ riêng | Xe, buýt, vỉa hè và điểm qua dải giữa. Đường ghép cặp, cung rộng, cầu và cầu vượt đại lộ. |
| Pedestrian | Đường lát dành cho đi bộ; bản thẳng ghép hai nửa, bản cong có thể rộng một ô | Mạng vẫn cho xe theo bên phải, quay đầu và hỗ trợ buýt. Không đặt cầu nước bằng loại này. |
| Highway | Hai phần đường có phân cách, một vạch chia làn mỗi bên; đồ thị cao tốc lưu luồng theo mỗi hướng | Xe cơ giới, cấm đi bộ trên cao tốc. Mặt đất và cao tốc trên cao có ramp vào/ra. |

RoadCatalog.IsPaired nhóm Avenue/Pedestrian/Highway theo cách chiếm ô. Ba loại này có luật dựng mặt và tìm đường riêng. Luồng chọn mục tiêu chi tiết trong RoadPlacementPoint chỉ chạy khi kéo Street. Nhấn chọn loại khác có thể trả về Centerline mà không lưu RoadSnapCandidate. Loại không dải phân cách rộng bốn làn chưa có mục chọn độc lập. **Cần anh quyết định** xem đây là yêu cầu cho loại đường mới hay chỉ kiểm tra ghép các loại hiện hữu. [RoadCatalog](../Assets/Scripts/Simulation/RoadCatalog.cs) · [Bộ hút](../Assets/Scripts/XCityBootstrap.RoadTaps.cs) · [Renderer](../Assets/Scripts/CityChunkRenderer.Curves.cs) · [Đồ thị](../Assets/Scripts/Simulation/RoadGraph.cs) · [Cầu](../Assets/Scripts/Simulation/CitySimulation.Waterfront.cs)

## Phép quét hình học

```bash
XCITY_JOIN_CSV="$PWD/angles.csv" dotnet test Tests/XCity.Simulation.Tests --filter FullyQualifiedName~RoadJoinSurveyTests
```

Đường nền từ tây sang đông. 0° đi tiếp về đông. Kiểm tra cả hai dấu theo bước 0,5°, thêm ±37,17°, hai phía các ngưỡng cosine −0,01, 0,01 và 0,95. Tại đúng ±180°, đường thử quay ngược trùng cả đoạn nền. Mỗi lượt dựng bằng API mô phỏng, đọc quyết định của game, kiểm tra rồi hoàn tác. Đây là phép quét bổ sung cho luồng chạm trong Unity.

Đã kiểm tra 735 cấu hình. 733 được chấp nhận và có đường đi cả hai chiều; đúng ±180° bị từ chối. 298 trường hợp chọn StreetCorner, 435 trường hợp có StreetJunctionSurface. Kiểm tra mặt đã cắt chỉ áp dụng cho nhóm sau. Không thấy cạnh của từng mặt polygon tự cắt theo tiêu chí giao xuyên nghiêm ngặt. Hai phép thử chứa tâm nút cần xem riêng ở bảng trên. Chưa đo giao nhau giữa hai mặt cách xa trên cùng một đường cong hoặc tiếp tuyến thực của cả hai dải mép trong Player. [Mã phép đo](../Tests/XCity.Simulation.Tests/RoadJoinSurveyTests.cs)

## Các ca có bài kiểm tra chuyên biệt

- **Một chiều**. Tìm tuyến thuận và ngược giữa hai đầu ngoài, đối chiếu với OneWayExit. RoadTypeTests kiểm tra cả khúc cua và cầu một chiều.
- **Nhánh nhập/tách và giao khác tầng**. Dùng công cụ ramp chuyên dụng. `-xcityPreview <thư-mục> -xcityUnifiedRampPreview` chọn hai điểm qua touch, đổi độ cong, xác nhận rồi tìm tuyến. PresetHighwayRampTests và DiamondInterchangeTests bao phủ ramp vào/ra, đường chạy thẳng, lưu và hoàn tác. Cảnh `overpass` của bản đồ này dựng cao tốc trên cao làm nền.
- **Đi bộ**. RoadTypeTests thử vạch qua đường, điểm quay đầu và đường buýt trên phố đi bộ. Muốn kết luận về việc người đi bộ cụ thể bước qua miệng nối phải quan sát tác nhân. Bộ free-street evidence có clip xe và người đi bộ qua nút.
- **Chưa thử trên thiết bị thật**. Ảnh là Unity Linux Player. Cần kiểm tra kích thước nút, thao tác chạm, rung và khả năng đọc mép đường trên iPhone. Chưa có kết luận về cảm giác nhập làn sau #182.

## Đọc kết quả tái hiện

Các ca dưới đây dùng Street cho cả A và B trừ khi bảng ghi khác. Giá là số trên bản xem trước trong game. Với các ca tiếp xúc, hai hướng trong bảng dữ liệu đi từ bên trong nhánh nền tới bên trong nhánh mới và ngược lại. Trường ready chỉ báo nút Xây có thể bấm. Cần đọc thêm changed, authoredMatch và ảnh sau khi bấm. [Bảng góc đầy đủ](road-join-validation/angles.csv)

| Bố trí và thao tác | Mong đợi cần kiểm tra | Bằng chứng |
|---|---|---|
| end/body +30°, rồi body −30° | Đầu đường và thân đường không đổi vai khi lật phía | Bộ ảnh đầu trang, hai ảnh gốc và result.txt từng ca |
| end +30°, bendB=1; end −47°, bendA=bendB=1 | Tiếp tuyến đổi theo độ cong, đầu không rời vị trí đã bám | Ảnh và authoredMatch từng ca. Bằng nhau ở cấp dữ liệu không chứng minh vỉa hè cong mượt. |
| parallel 0°, bendB=1 | Đầu gần của hai đoạn song song lệch trục được nối bằng một đoạn cong | Ảnh hai đầu và tuyến hai chiều. **Cần anh quyết định** có yêu cầu tự tạo chữ S với hai tiếp tuyến song song ngay cả khi người chơi không điều chỉnh độ cong hay không. |
| body 90° Boulevard/Street; body −47° với thân cong | Phân biệt nhánh T với Y xiên, giữ tuyến chính | Kết quả Player ghi loại bám, giá và tuyến. |
| cross 90° so với overpass 90° Highway/Street | Cùng tầng cho phép rẽ; khác tầng không cho chuyển thẳng từ đường dưới lên cao tốc | Hai bản dựng, log forward/backward, test ElevatedHighwayTests |
| body 90° Pedestrian/Street | Đủ thông tin để phân biệt không tìm thấy đường với bị từ chối xây | Trên main tìm được thân đường nhưng báo vướng công trình hoặc đường hiện có. Không đổi snapshot. **Cần anh quyết định** loại kết nối xe nào nên cho phép giữa phố đi bộ và đường thường. |
| blocked 30°; inside 90° | Nhà ở đường kéo phải cản xây; nhà trong góc phải xét theo phần bo thực | Ca blocked có lý do trong UI, snapshot trước/sau bằng nhau. Ca inside dùng nhà cách nút một ô về phía trong, cần chạy lại với hình học #182. |
| end 180°; short 160° | Kiểm tra quay ngược trùng tuyến và còn đủ chỗ lùi miệng bo | 180° trùng đường bị từ chối với thông báo không có ô đường mới. Đoạn ngắn 160° được chấp nhận trên main. |
| chunk 30°; undo 30° | Mép đường đúng vị trí trên biên chunk; hình sau phá biến mất, sau hoàn tác khôi phục | Ảnh built/removed/restored, so sánh các đoạn lưu và đường đi. Mức chi tiết xa chưa được chụp ở cùng ca. |

Bản build phát hành dùng cùng công cụ build của kho nhưng không đặt define preview. Khi chạy lại các kiểm tra tại gốc repo:

```bash
dotnet test Tests/XCity.Simulation.Tests
dotnet build Tests/XCity.CompileCheck
dotnet build Tests/XCity.CompileCheck -p:CapturePreview=true
python3 .github/scripts/verify-unity-meta.py
```

Lần kiểm định dùng Unity Linux Player 2022.3.47f1, Mesa llvmpipe, 1560 × 720. Đã thao tác trên cửa sổ Player để chuyển từ Đầu cụt sang Thân đường, yêu cầu xem lại và bấm Xây ở cả hai ca. Cùng luồng touch có thể dẫn tới hai chỉ báo khác nhau tại giao cắt: snap ghi mục tiêu ngón tay ở **điểm cuối**, còn một ngã tư do hai tuyến **cắt giữa đoạn** phải đọc từ mạng đường sau xây. Hai trường này không thay thế nhau.

Ở −17,5° ảnh Player cho thấy mép gập nhẹ; ở +161,80614° hai mép trong gặp nhau thành mũi nhọn dài. Cả hai chọn đầu cụt và tìm tuyến được hai chiều. Sau khi tắt dấu neo, ảnh không cho thấy một dải vỉa hè cắt ngang hết mặt nhựa ở độ phân giải đã chụp. [Ảnh soi hai góc và hai hướng thu làn](road-join-validation/inspection.png)

Đã chạy riêng cảnh ramp qua Player: chọn cao tốc trên cao, chạm đầu cụt một chiều, chỉnh độ cong, xác nhận và tìm được tuyến thoát. Ca nhập hướng ngược đã kiểm tra ở lớp mô phỏng bằng UnifiedTapOrderJoinsTheOneWayDeadEndAndBuildsOnlyOnConfirmation và FreeRampRejectsADeadEndWithTheWrongOneWayFlow; chưa quay một lượt xe thật nhập làn ở từng góc. [Kiểm thử ramp](../Tests/XCity.Simulation.Tests/PresetHighwayRampTests.cs)

Mã công cụ đã chạy là `919afbc`. Cả 801 kiểm thử mô phỏng đạt. Hai cấu hình CompileCheck đều đạt với 0 cảnh báo và 0 lỗi. Kiểm tra Unity meta đạt với 324 GUID. [22 ca Unity, ảnh PNG và nhật ký](https://github.com/nikvn2105/XCity/actions/runs/47027226692/artifacts/15681129038) · [Bảng kết quả Player](road-join-validation/player.csv) · [Ảnh ramp trên Player](road-join-validation/ramp.jpg)
