<p align="center">
  <img src="docs/readme/cover.svg" alt="Logo XCity bên thành phố ban đêm, có đường cong sáng vệt đèn xe" width="100%">
</p>

<p align="center">
  Vẽ đường, xây phố rồi tự điều hành cả một thành phố 3D ngay trên điện thoại hoặc máy tính bảng.
</p>

<p align="center">
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/Android-T%E1%BA%A3i_APK-2E7D32?style=for-the-badge&logo=android&logoColor=white" alt="Tải APK cho Android"></a>
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/iPhone-T%E1%BA%A3i_IPA-1565C0?style=for-the-badge&logo=apple&logoColor=white" alt="Tải IPA cho iPhone và iPad"></a>
</p>

<p align="center"><b>Tiếng Việt</b> | <a href="README.en.md">English</a></p>

<p align="center">
  <img src="docs/readme/screenshot-gameplay.jpeg" alt="Toàn cảnh khu trung tâm Lăng Cô với thanh công cụ xây dựng, ngân sách và dân số trong HUD." width="49%">
  <img src="docs/readme/screenshot-residential.jpeg" alt="Xe và người đi bộ qua phố nhà ống, với các khối chung cư phía xa. Máy ảnh ở 14 m trên mặt đất." width="49%">
  <img src="docs/readme/screenshot-night.jpeg" alt="Đèn đường và cửa sổ chung cư sáng trong khu trung tâm về đêm." width="49%">
  <img src="docs/readme/screenshot-port.jpeg" alt="Tàu hàng cập cảng Lăng Cô dưới dãy cẩu, cạnh bãi container." width="49%">
</p>

## Trong game có gì?

- Đường không bám ô vuông. Kéo thẳng, uốn cong, đặt vòng xoay hay nút giao cao tốc tùy ý.
- Thành phố theo tỷ lệ 1:1, có nhà ống, nhà vườn, chung cư và khu đô thị quy hoạch.
- Xe nào cũng có chỗ để đến. Ô tô vào bãi đỗ hoặc xuống hầm, xe tải tới tận nơi nhận và giao hàng.
- Cảng container chạy thật: tàu cập bến, cẩu bốc dỡ, hàng được chở vào thành phố.
- Tuyến xe buýt, metro, tàu hỏa và phà do bạn tự mở.
- Bạn lo ngân sách, điện nước, trường học, bệnh viện và đặt chính sách cho từng quận.

Trong Cài đặt có thể giới hạn 30, 60 hoặc 120 khung hình/giây. Chạy được bao nhiêu thì còn tùy máy và thành phố lớn cỡ nào.

## Cài đặt

Vào trang [Releases](https://github.com/nikvn2105/XCity/releases), chọn bản trên cùng rồi kéo xuống mục Assets để lấy tệp.

### Android

Cần Android 7.1 trở lên, máy 64-bit (ARM64).

1. Tải tệp có đuôi `.apk`.
2. Mở tệp vừa tải. Nếu máy hỏi, cho phép trình duyệt hoặc ứng dụng quản lý tệp "cài ứng dụng không rõ nguồn gốc".
3. Bấm **Cài đặt**, rồi mở XCity.

Có bản mới thì cứ cài đè lên bản cũ. Đừng gỡ game trước, vì gỡ là mất luôn các thành phố đã lưu.

### iPhone và iPad

Cần iOS hoặc iPadOS 15 trở lên. Tệp IPA chưa được ký nên iPhone không cài thẳng được, bạn phải tự ký bằng Apple ID của mình. Các bước dưới đây dùng [Sideloadly](https://sideloadly.io) trên máy tính Windows hoặc Mac.

1. Trên máy tính, tải tệp có đuôi `-unsigned.ipa` và cài Sideloadly. Trên Windows, cài thêm iTunes và iCloud bản tải từ trang của Apple, không dùng bản Microsoft Store.
2. Cắm cáp nối iPhone với máy tính. iPhone hỏi thì chọn **Tin cậy**.
3. Mở Sideloadly, kéo tệp IPA vào, nhập Apple ID rồi bấm **Start**. Sideloadly tự ký và cài game.
4. Trên iPhone, vào **Cài đặt > Cài đặt chung > VPN & Quản lý thiết bị**, chọn Apple ID vừa dùng và bấm **Tin cậy**.
5. Với iOS 16 trở lên, vào **Cài đặt > Quyền riêng tư & Bảo mật > Chế độ nhà phát triển**, bật lên và khởi động lại máy.
6. Mở XCity.

Ký bằng Apple ID miễn phí thì game chỉ chạy được 7 ngày. Hết hạn thì làm lại bước 3 với đúng Apple ID đó, không cần gỡ game. Apple cũng chỉ cho cài tối đa 3 ứng dụng kiểu này trên một máy.

Ngoài Sideloadly còn có thể ký bằng [AltStore](https://altstore.io) hoặc [SideStore](https://sidestore.io). Cả ba đều là công cụ của bên thứ ba, không thuộc XCity.

## Tình trạng dự án

XCity vẫn đang được làm. Bản nào tải về lúc này cũng là bản thử nghiệm (pre-release), nên còn lỗi và tính năng có thể đổi.

Gặp lỗi thì báo ở [GitHub Issues](https://github.com/nikvn2105/XCity/issues). Ghi giúp tên máy, phiên bản Android hoặc iOS, tên tệp đã tải, các bước làm ra lỗi, có ảnh chụp màn hình càng tốt.

Muốn tự build hay phát hành thì xem [hướng dẫn build và phát hành](docs/release.md).

## Ghi công

### Âm thanh

Nhạc nền được tạo bằng Suno. Âm thanh môi trường, hiệu ứng và âm thanh giao diện được tạo bằng Gemini. Tiếng bước chân cắt từ hai bản ghi CC0: ["Hiking boot footsteps on stone"](https://freesound.org/s/521590) của Fission9 và ["Wet footsteps sidewalk metro pass"](https://freesound.org/s/354129) của sean_sd2007. Xem đầy đủ ở [nguồn âm thanh](docs/audio-credits.md).

### Dữ liệu bản đồ

XCity đã chỉnh sửa dữ liệu độ cao [Copernicus DEM GLO-30](https://registry.opendata.aws/copernicus-dem/) và lớp phủ [ESA WorldCover 2021](https://registry.opendata.aws/esa-worldcover/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)). Các tổ chức cung cấp dữ liệu không bảo trợ XCity. Chi tiết: [nguồn dữ liệu và giấy phép](Tools/MapData/ATTRIBUTION.md).

> produced using Copernicus WorldDEM-30 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.
>
> The organisations in charge of the Copernicus programme by law or by delegation do not incur any liability for any use of the Copernicus WorldDEM-30.
>
> © ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data (2021) processed by ESA WorldCover consortium
