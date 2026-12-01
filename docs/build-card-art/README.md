# Ảnh thẻ công trình

Workflow **XCity Preview Screenshots** chạy chế độ `-xcityBuildCardArt` bằng cùng bản dựng Unity Linux dùng để chụp giao diện. Artifact `XCity-preview-screenshots` có thư mục `build-card-art/` và ảnh thẻ tại `build-bar-phone/`, `build-bar-tablet/`. Dùng **XCity Build Card Art** nếu chỉ cần xuất atlas.

Xem [ảnh mẫu công trình](build-card-samples.png) và [bộ icon ở hai kích cỡ](tool-icon-samples.png).

## Cập nhật atlas

1. Sau khi thêm hoặc đổi mô hình, chạy **Actions → XCity Build Card Art → Run workflow** trên nhánh chứa thay đổi.
2. Tải artifact `XCity-build-card-art` sau khi bước **Capture and verify atlas** thành công. Có thể chạy lại phần kiểm tra với `python3 .github/scripts/verify-build-card-art.py <thư-mục-artifact>`.
3. Cập nhật `build-card-art-*.png` và `build-card-art.json` trong `Assets/Resources/BuildCardArt/`. Giữ file `.meta` của các trang cũ và dùng cùng thiết lập nhập ảnh cho trang mới. Bỏ trang dư nếu số trang giảm. Dùng Git LFS để lưu các file PNG.

Ảnh trong nhóm dùng cùng góc máy và ánh sáng ban ngày. Khung máy tự căn theo kích thước mô hình. Nút giao dùng góc nhìn dốc hơn để thấy các hướng nối. Mỗi trang RGBA rộng 2048 px, ô 160 px có lề 2 px quanh vùng ảnh 156 px. Bản Android và iOS dùng ASTC 6×6.

Trong JSON, `model/<BuildingModel>` dùng giá trị số của enum. Khóa `model/<BuildingModel>/<style>` của biến thể dùng giá trị `CityCell.Style` bắt đầu từ 1. Khóa `zone/<CellType>/<Density>/<size>/<style>` dùng giá trị số của loại khu và mật độ, với chỉ số mẫu bắt đầu từ 0. Công cụ có khóa riêng như `tool/rail-freight-station` và `tool/diamond-interchange`. `page` bắt đầu từ 0. Tọa độ pixel tính từ góc dưới trái của trang. Dùng cùng texture khi đổi mẫu và đổi vùng UV theo chỉ mục.

## Atlas icon

Mỗi ô icon là 64×64 px và dùng cùng hệ tọa độ góc dưới trái. Bản Android và iOS dùng ASTC 4×4. Khi chỉnh [nguồn icon](build-tool-icons.svg), xuất lại PNG bằng Inkscape và cập nhật `build-tool-icons.json` nếu vị trí thay đổi.

```sh
inkscape docs/build-card-art/build-tool-icons.svg \
  --export-filename=Assets/Resources/BuildCardArt/build-tool-icons.png
```
