# Build và phát hành bản thử nghiệm

[Về trang giới thiệu](../README.md)

## Phát hành bằng tag

Tạo tag dạng `vX.Y.Z` từ `main` và đẩy lên GitHub. Workflow [Demo release (APK + IPA)](../.github/workflows/demo-release.yml) sẽ:

1. Build APK Android đã ký và project Xcode trên máy Linux của GitHub.
2. Đóng gói IPA chưa ký trên máy Mac của GitHub. Nếu máy Mac phải chờ hơn 20 phút hoặc build lỗi, workflow chuyển sang Codemagic.
3. Tạo một pre-release chứa `XCity-vX.Y.Z.apk` và `XCity-vX.Y.Z-unsigned.ipa`, rồi thêm hai nút tải.

Tag kiểu cũ `vX.Y.Zdemo` và `vX.Y.Z-demo.N` vẫn dùng được. Tag sai dạng sẽ bị workflow từ chối.

Cũng có thể tạo tag ngay trên giao diện GitHub: **Releases > Draft a new release**, tạo tag mới trên `main`, chọn **Set as a pre-release**, rồi **Publish release**. Workflow dùng lại release đó và thêm hai tệp vào.

Nếu bấm **Run workflow** trên một nhánh, workflow chỉ tạo tệp để kiểm tra (`XCity-validation-<mã lượt chạy>`). Nó không tạo hay sửa release nào.

Workflow [Update latest demo downloads](../.github/workflows/latest-demo-downloads.yml) sửa nút tải ở mọi release cho trỏ tới bản mới nhất có đủ APK và IPA. Nó chạy mỗi khi release thay đổi, và thêm một lần mỗi giờ.

## Build riêng từng nền tảng

Mở tab **Actions**, chọn workflow rồi bấm **Run workflow**. Tệp build xong nằm trong mục Artifacts của lượt chạy đó, không tự lên trang Releases.

| Workflow | Kết quả | Giữ tệp |
|---|---|---|
| [Build XCity Android APK](../.github/workflows/build-android-apk.yml) | APK | 30 ngày |
| [Build XCity Android App Bundle](../.github/workflows/build-android-aab.yml) | AAB để thử hoặc để đưa lên Google Play | 30 ngày |
| [Build XCity iOS (.ipa)](../.github/workflows/build-ios-ipa.yml) | IPA chưa ký, đóng gói trên máy Mac của GitHub | 14 ngày |
| [Build XCity iOS via Codemagic (.ipa)](../.github/workflows/build-ios-codemagic.yml) | IPA chưa ký, đóng gói trên Codemagic | 14 ngày |

Riêng workflow AAB còn tự chạy khi pull request sửa cấu hình build Android hoặc danh sách package. Ba workflow kia chỉ chạy bằng tay.

APK và IPA build trên GitHub có tên tệp gồm phiên bản trong Unity và mã commit ngắn: `XCity-v<phiên bản>-<commit>.apk`. IPA qua Codemagic dùng tên nhánh và mã commit: `XCity-<nhánh>-<commit>-unsigned.ipa`.

## Secrets cần có

Đặt trong **Settings > Secrets and variables > Actions**. Không ghi giá trị vào repo.

| Dùng cho | Secrets |
|---|---|
| Unity | `UNITY_LICENSE`, `UNITY_SERIAL`, `UNITY_EMAIL`, `UNITY_PASSWORD` |
| Ký APK phát hành và AAB cho Google Play | `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASS`, `ANDROID_KEYALIAS_NAME`, `ANDROID_KEYALIAS_PASS` |
| Codemagic | `CODEMAGIC_API_TOKEN`, `CODEMAGIC_APP_ID` |
