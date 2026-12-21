<p align="center">
  <img src="docs/readme/cover.svg" alt="Logo XCity bên thành phố ban đêm, có đường cong sáng vệt đèn xe" width="100%">
</p>

<p align="center">
  <b>Vẽ đường. Dựng phố. Điều hành cả thành phố 3D ngay trên điện thoại và máy tính bảng.</b>
</p>

<p align="center">
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/Android-T%E1%BA%A3i_APK-2E7D32?style=for-the-badge&logo=android&logoColor=white" alt="Tải APK cho Android"></a>
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/iPhone-T%E1%BA%A3i_IPA-1565C0?style=for-the-badge&logo=apple&logoColor=white" alt="Tải IPA cho iPhone và iPad"></a>
</p>

<p align="center"><b>Tiếng Việt</b> · <a href="README.en.md">English</a></p>

<!-- screenshots -->

## Trong game có gì?

- **Đường không giới hạn ô vuông.** Kéo thẳng, uốn cong, đặt vòng xoay và nút giao cao tốc.
- **Thành phố tỷ lệ 1:1.** Từ nhà ống, nhà vườn đến chung cư và khu đô thị quy hoạch.
- **Xe chạy có đích.** Ô tô vào bãi, xuống hầm. Xe tải nhận và giao hàng tận nơi.
- **Cảng container hoạt động.** Tàu cập bến, cẩu bốc dỡ, hàng vào thành phố.
- **Mạng lưới của bạn.** Tự mở tuyến xe buýt, metro, tàu hỏa và phà.
- **Bạn là người quyết định.** Ngân sách, điện nước, trường học, bệnh viện và chính sách từng quận.

Trong Cài đặt có thể chọn giới hạn 30, 60 hoặc 120 khung hình/giây. Tốc độ thực tế tùy máy và độ lớn của thành phố.

## Cài đặt

Mở trang **[Releases](https://github.com/nikvn2105/XCity/releases)** và chọn bản trên cùng. Các tệp nằm trong mục **Assets**.

### Android

Cần Android 7.1 trở lên, máy 64-bit (ARM64).

1. Tải tệp có đuôi `.apk`.
2. Mở tệp vừa tải. Nếu máy hỏi, hãy cho phép trình duyệt hoặc ứng dụng quản lý tệp **cài ứng dụng không rõ nguồn gốc**.
3. Bấm **Cài đặt**, rồi mở XCity.

Khi có bản mới, cài đè lên bản cũ. Đừng gỡ game trước, vì gỡ game sẽ xóa thành phố đã lưu.

### iPhone và iPad

Cần iOS hoặc iPadOS 15 trở lên. Tệp IPA **chưa được ký**, nên iPhone không cài trực tiếp được. Bạn cần ký tệp bằng Apple ID của mình; cách dưới đây dùng [Sideloadly](https://sideloadly.io) trên máy tính Windows hoặc Mac.

1. Trên máy tính, tải tệp có đuôi `-unsigned.ipa` và cài Sideloadly. Trên Windows, cài thêm iTunes và iCloud bản tải từ trang của Apple, không dùng bản Microsoft Store.
2. Nối iPhone với máy tính bằng cáp và chọn **Tin cậy** máy tính này trên iPhone.
3. Mở Sideloadly, kéo tệp IPA vào, nhập Apple ID rồi bấm **Start**. Sideloadly sẽ ký và cài game.
4. Trên iPhone, vào **Cài đặt → Cài đặt chung → VPN & Quản lý thiết bị**, chọn Apple ID vừa dùng và bấm **Tin cậy**.
5. Với iOS 16 trở lên, vào **Cài đặt → Quyền riêng tư & Bảo mật → Chế độ nhà phát triển**, bật lên và khởi động lại máy.
6. Mở XCity.

Với Apple ID miễn phí, game chạy được **7 ngày**; sau đó hãy làm lại bước 3 với cùng Apple ID, không cần gỡ game. Apple cũng giới hạn 3 ứng dụng cài kiểu này trên một máy.

Bạn cũng có thể ký bằng [AltStore](https://altstore.io) hoặc [SideStore](https://sidestore.io). Đây đều là công cụ của bên thứ ba, không thuộc XCity.

## Tình trạng dự án

XCity đang được phát triển. Mọi bản tải về hiện là **bản thử nghiệm (pre-release)**: có thể còn lỗi và tính năng có thể thay đổi.

**Gặp lỗi?** Hãy báo tại [GitHub Issues](https://github.com/nikvn2105/XCity/issues), kèm tên máy, phiên bản Android hoặc iOS, tên tệp đã tải, các bước gây lỗi và ảnh chụp màn hình nếu có.

Dành cho người phát triển: [cách build và phát hành](docs/release.md).

## Ghi công

**Âm thanh.** Nhạc nền được tạo bằng Suno; âm thanh môi trường, hiệu ứng và giao diện được tạo bằng Gemini. Tiếng bước chân cắt từ hai bản ghi CC0: [“Hiking boot footsteps on stone”](https://freesound.org/s/521590) của Fission9 và [“Wet footsteps sidewalk metro pass”](https://freesound.org/s/354129) của sean_sd2007. Chi tiết: [nguồn âm thanh](docs/audio-credits.md).

**Dữ liệu bản đồ.** XCity đã chỉnh sửa dữ liệu độ cao [Copernicus DEM GLO-30](https://registry.opendata.aws/copernicus-dem/) và lớp phủ [ESA WorldCover 2021](https://registry.opendata.aws/esa-worldcover/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)). Các tổ chức cung cấp dữ liệu không bảo trợ XCity. Chi tiết: [nguồn dữ liệu và giấy phép](Tools/MapData/ATTRIBUTION.md).

> produced using Copernicus WorldDEM-30 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.
>
> The organisations in charge of the Copernicus programme by law or by delegation do not incur any liability for any use of the Copernicus WorldDEM-30.
>
> © ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data (2021) processed by ESA WorldCover consortium
