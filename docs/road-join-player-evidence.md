# Kiểm tra nối đường trong Unity Player

Harness khởi tạo bản đồ phẳng 512 m và dựng sẵn đường nền. Với đoạn đường cần kiểm tra, harness chiếu điểm thế giới lên màn hình rồi gọi `BeginWorldGestureV2` và `EndWorldGestureV2`, cùng handler mà thao tác chạm dùng. Nút chọn cỡ vòng xuyến và nút Xây được kích bằng sự kiện `NavigationSubmitEvent` của UI Toolkit. Harness tắt Xây nhanh để chụp bản xem trước và xác nhận mạng đường, ngân sách chỉ đổi sau khi bấm Xây. Tọa độ trong bảng là (x, z), tính bằng mét.

| Ca | Thao tác | Điều kiện đạt |
| --- | --- | --- |
| `avenue-oblique` | Nối Street từ (155, 155) xiên vào thân Avenue có dải phân cách đóng tại (240, 240) | Preview snap đúng thân. Có một nút ba nhánh. Xe từ đầu tây vào nhánh, từ nhánh ra đầu đông và đi xuyên Avenue. Hai hướng cắt ngang dải phân cách bị chặn. Một người đi bộ sang vỉa hè Avenue. |
| `oneway-body` | Nối OneWay theo cùng tọa độ vào OneWay hướng tây → đông | Preview snap đúng thân. Có một nút ba nhánh với các làn đúng chiều. Xe từ nhánh tới đầu đông và xe đi xuyên tuyến chính. Cấm xe từ nhánh về đầu tây hoặc từ tuyến chính đi ngược vào nhánh. Người đi bộ vẫn sang được vỉa hè tuyến chính. |
| `highway-merge` | Dùng OneWay từ (50, 180) nhập vào thân cao tốc mặt đất tại (240, 240) | Preview báo ba đoạn ramp. Sau xây có ba đoạn ramp, hai đoạn cao tốc và connector nhập vào làn ngoài hướng đông. Xe từ ramp tới đầu đông. Hai truy vấn ngược chiều trả về không có tuyến. Ramp và cao tốc có 0 cạnh vỉa hè. |
| `roundabout-small` | Chạm nút bốn nhánh Avenue, bấm cỡ hai lần để chọn R14 rồi bấm Xây | Bốn cung một chiều thay nút cũ. Xe từ nhánh nam tới nhánh đông qua cung vòng xuyến. Người đi bộ đi được giữa hai nhánh. |
| `overpass` | Dùng Street theo trục nam–bắc qua Street tây–đông. Sau khi chọn điểm đầu, bấm `+2 m` ba lần | Preview giữ nguyên đường dưới. Sau xây còn hai tuyến và chênh cao tại giao cắt ít nhất 5,5 m. Xe và người đi xuyên mỗi tuyến. Truy vấn giữa hai tầng thất bại theo cả hai chiều. |
| `at-grade-control` | Dùng Street với đúng hai điểm chạm của ca cầu vượt, cao 0 m | Preview có lệnh cắt đường nền. Sau xây có nút chung bốn nhánh. Xe và người đi bộ chuyển giữa hai tuyến theo cả hai chiều. |

## Chạy lại

1. Trên runner có Unity **6000.3.29f1**, mở đúng bản checkout có tài nguyên Git LFS và ghi lại commit hoặc patch dùng để build. Thêm dòng `-define:XCITY_CAPTURE_PREVIEW` vào `Assets/csc.rsp` hoặc tạo tệp nếu chưa có. Build Standalone Player có scene `Assets/Scenes/Main.unity`. Có thể dùng cấu hình build Linux trong `.github/workflows/ui-evidence.yml` làm tham chiếu khi chạy runner được cấp phép.
2. Chạy Player với môi trường đồ họa. Ví dụ trên Linux với Xvfb và Python 3:

   ```bash
   xvfb-run -a -s '-screen 0 2000x923x24' python3 Tools/run-road-join-evidence.py \
     /absolute/path/to/XCity --out /absolute/path/to/evidence
   ```

   Trên Windows được Unity hỗ trợ, chạy cùng script bằng `python` và chỉ đường dẫn đến `XCity.exe`. Thêm `--case overpass --case at-grade-control` để chạy riêng cặp đối chứng. Runner chạy mỗi ca bằng một tiến trình mới ở 2000 × 923, mặc định tối đa 180 giây mỗi ca.
3. Đọc `summary.csv` trong thư mục kết quả mới. Runner thoát mã 1 nếu có ca lỗi, quá thời gian hoặc thiếu bằng chứng. Lưu cả thư mục kết quả cùng mã nguồn đã build. Kiểm tra bằng mắt các ảnh preview và commit tại chỗ nối, đặc biệt mép đường/vỉa hè ở góc xiên và R14, vạch nhập làn và khoảng hở dưới cầu. Các điều kiện tự động bao phủ kết nối và hành trình. Phần hình học hiển thị cần duyệt ảnh.

Mỗi ca ghi `before.png`, `preview.png`, `commit.png`, `evidence.txt`, `player.log` và `launch.log`. Ca lỗi giữ lại bằng chứng đã ghi đến lúc lỗi. `evidence.txt` ghi điểm chạm, giá và trạng thái preview, cấu trúc nút/cạnh, tuyến tìm được hoặc lý do báo lỗi. Sau commit, harness dựng đồ thị từ mạng đường vừa xây, cho từng xe/người chạy bằng bộ mô phỏng thật với bước cố định 0,05 giây và ghi tọa độ xyz mỗi 0,25 giây vào CSV. Ảnh ghi lại trạng thái xây đường. CSV ghi hành vi của tác nhân.

## Kiểm tra ngoài Unity

```bash
dotnet build Tests/XCity.CompileCheck --no-incremental
dotnet build Tests/XCity.CompileCheck --no-incremental -p:CapturePreview=true
dotnet test Tests/XCity.Simulation.Tests
python .github/scripts/verify-unity-meta.py
python Tools/run-road-join-evidence.py --help
```

Các lệnh trên kiểm tra biên dịch, mô phỏng và công cụ chạy. Nghiệm thu vẫn cần đủ sáu ca trên Player, các PNG/CSV do Player sinh ra và duyệt ảnh.

Nếu NuGet trên máy Windows báo `Value cannot be null. (Parameter 'path1')` khi restore và shell thiếu các biến thư mục hệ thống, đặt chúng trong tiến trình PowerShell hiện tại rồi chạy lại:

```powershell
[Environment]::SetEnvironmentVariable('PROGRAMFILES(X86)', [Environment]::GetFolderPath('ProgramFilesX86'), 'Process')
$env:PROGRAMFILES = [Environment]::GetFolderPath('ProgramFiles')
$env:PROGRAMDATA = [Environment]::GetFolderPath('CommonApplicationData')
```
