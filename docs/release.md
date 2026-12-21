# Build và phát hành bản thử nghiệm

[← Về trang giới thiệu](../README.md)

## Phát hành bằng tag

Tạo tag dạng `vX.Y.Z` từ `main` và đẩy lên GitHub. Workflow [Demo release (APK + IPA)](../.github/workflows/demo-release.yml) sẽ:

1. Build APK Android đã ký và project Xcode trên máy Linux của GitHub.
2. Đóng gói IPA chưa ký trên máy Mac của GitHub. Nếu máy Mac phải chờ hơn 20 phút hoặc build lỗi, workflow chuyển sang Codemagic.
3. Tạo một pre-release chứa `XCity-vX.Y.Z.apk` và `XCity-vX.Y.Z-unsigned.ipa`, rồi thêm hai nút tải.

Tag kiểu cũ `vX.Y.Zdemo` và `vX.Y.Z-demo.N` vẫn dùng được. Tag sai dạng sẽ bị workflow từ chối.

Có thể tạo tag trên giao diện GitHub: **Releases → Draft a new release**, tạo tag mới trên `main`, chọn **Set as a pre-release**, rồi **Publish release**. Workflow dùng lại release đó và thêm hai tệp vào.

Chạy workflow này bằng **Run workflow** trên một nhánh chỉ tạo tệp để kiểm tra (`XCity-validation-<mã lượt chạy>`), không tạo hay sửa release.

Workflow [Update latest demo downloads](../.github/workflows/latest-demo-downloads.yml) giữ cho nút tải ở mọi release trỏ tới bản mới nhất có đủ APK và IPA. Nó chạy khi release thay đổi và mỗi giờ một lần.

## Build riêng từng nền tảng

Mở tab **Actions**, chọn workflow rồi bấm **Run workflow**. Các tệp nằm trong mục **Artifacts** của lượt chạy, không tự lên trang Releases.

| Workflow | Kết quả | Giữ tệp |
|---|---|---|
| [Build XCity Android APK](../.github/workflows/build-android-apk.yml) | APK | 30 ngày |
| [Build XCity Android App Bundle](../.github/workflows/build-android-aab.yml) | AAB để thử hoặc để đưa lên Google Play | 30 ngày |
| [Build XCity iOS (.ipa)](../.github/workflows/build-ios-ipa.yml) | IPA chưa ký, đóng gói trên máy Mac của GitHub | 14 ngày |
| [Build XCity iOS via Codemagic (.ipa)](../.github/workflows/build-ios-codemagic.yml) | IPA chưa ký, đóng gói trên Codemagic | 14 ngày |

Workflow AAB còn tự chạy ở pull request có sửa cấu hình build Android hoặc danh sách package. Các workflow còn lại trong bảng chỉ chạy bằng tay.

Tên tệp của APK và IPA build trên GitHub gồm phiên bản trong Unity và mã commit ngắn: `XCity-v<phiên bản>-<commit>.apk`. IPA qua Codemagic dùng tên nhánh và mã commit: `XCity-<nhánh>-<commit>-unsigned.ipa`.

## Secrets cần có

Đặt trong **Settings → Secrets and variables → Actions**. Không ghi giá trị vào repo.

| Dùng cho | Secrets |
|---|---|
| Unity | `UNITY_LICENSE`, `UNITY_SERIAL`, `UNITY_EMAIL`, `UNITY_PASSWORD` |
| Ký APK phát hành và AAB cho Google Play | `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASS`, `ANDROID_KEYALIAS_NAME`, `ANDROID_KEYALIAS_PASS` |
| Codemagic | `CODEMAGIC_API_TOKEN`, `CODEMAGIC_APP_ID` |
