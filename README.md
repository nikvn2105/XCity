# XCity

[![Tải bản demo mới nhất](https://img.shields.io/github/v/release/nikvn2105/XCity?include_prereleases&label=T%E1%BA%A3i%20demo&style=for-the-badge&color=1565C0)](https://github.com/nikvn2105/XCity/releases)

**[Tiếng Việt](#tieng-viet) · [English](#english)**

---

<a id="tieng-viet"></a>
## Tiếng Việt

**XCity** là game xây dựng và mô phỏng thành phố 3D mình tự viết hoàn toàn bằng code trên Unity, chạy mượt trên iPhone / iPad ProMotion 120Hz và Android. Game lấy cảm hứng từ *Cities: Skylines*, nhưng thay vì làm thành phố kiểu Âu–Mỹ quen thuộc, mình muốn kéo nó về đúng nhịp sống đô thị Việt Nam ở tỷ lệ thật 1:1 — từ con ngõ nhà ống san sát, khu công nghiệp ngoại ô cho tới bến cảng container và những khu đại đô thị mới.

### XCity hiện đang có gì?

**Đường sá không lưới, vẽ tay tự do**
- Kéo đường cong Bezier 3D mượt mà không bị bó vào ô vuông, đặt vòng xuyến chỉ với 1 chạm, có sẵn các nút giao Kim cương, Kèn và Hoa thị.
- Đường phố có đủ dải đỗ xe riêng rộng `1.8m`, làn xe buýt chuyên biệt, đèn tín hiệu giao thông và biển dừng.

**Kiến trúc Việt Nam chuẩn tỷ lệ 1:1**
- **Khu dân cư từ làng quê tới đại đô thị:** nhà vườn nông thôn, nhà ống `4–5m × 16–20m`, chung cư mini, nhà ở xã hội cho tới các khu đại đô thị kiểu Vinhomes (`160×120m`).
- **Khu công nghiệp:** 6 mẫu khu công nghiệp từ nhỏ đến lớn (`64×48m` → `160×100m`).
- **Thương mại & dịch vụ:** 6 tổ hợp gồm chợ đầu mối, siêu thị, dãy shophouse, trung tâm thương mại, đại siêu thị và tháp văn phòng hạng A.
- **Cảng & đường thủy:** cảng container `128×64m` với cẩu bờ STS bốc dỡ hàng khớp trực tiếp với tải trọng tàu biển thân cao đồ sộ, bên cạnh bến phà Ro-Ro và bến du thuyền.

**Nâng cấp & mở rộng có tính toán**
- Công trình nhỏ nâng cấp trực tiếp tại chỗ.
- Công trình lớn mở rộng sang các ô đất dự phòng kế bên (khi đặt game sẽ báo rõ khoảng trống cần chừa lại).
- Các vùng quy hoạch bôi sẵn tự phát triển lên cấp 1 → 3 theo điều kiện thực tế của khu vực.

**Giao thông & nhịp sống thành phố**
- Xe máy và ô tô đúng tỷ lệ 1:1, chạy thật vào sân công ty, hầm gửi xe và các bãi đỗ thay vì biến mất ngoài lề đường.
- Quản lý tuyến vận tải công cộng gồm xe buýt, metro, tàu hỏa và phà.
- Chia quận để áp chính sách riêng, có chu kỳ ngày–đêm, thời tiết thay đổi, đèn pha xe và đèn đường bật sáng về đêm cùng Photo Mode để chụp lại thành phố.

### Tải và cài bản demo

Vào trang **[Releases](https://github.com/nikvn2105/XCity/releases)** để tải bản mới nhất:
- **Android:** tải file `.apk` (ví dụ `XCity-v2.0.5.apk`) và cài trực tiếp.
- **iOS (iPhone / iPad):** tải file `-unsigned.ipa` (ví dụ `XCity-v2.0.5-unsigned.ipa`). Vì là bản chưa ký nên cần ký lại bằng công cụ ký IPA (AltStore, SideStore, Sideloadly, XSign...) trước khi cài lên 

---

<a id="english"></a>
## English

**XCity** is a 100% code-driven 3D city-builder and simulation game built in Unity, targeting smooth 120Hz ProMotion on iPhone/iPad alongside Android. It takes its cues from *Cities: Skylines*, but everything is built around real 1:1 Vietnamese urban life — from narrow tube houses and suburban industrial parks to towering container ships and master-planned residential complexes.

### What's currently on `main`

**Gridless, freeform roads**
- Draw smooth 3D Bezier curves with no grid lock, drop one-tap roundabouts, and place Diamond, Trumpet, or Cloverleaf interchanges.
- Streets include dedicated `1.8m` parking shoulders, bus lanes, traffic lights, and stop signs.

**1:1 Vietnamese architecture**
- **Residential, rural to metro:** country garden homes, `4–5m × 16–20m` tube houses (*nhà ống*), mini-apartments, social housing, and Vinhomes-style master-planned townships (`160×120m`).
- **Industrial parks:** 6 industrial park layouts scaling from `64×48m` up to `160×100m`.
- **Commercial:** 6 commercial complexes covering wholesale markets, supermarkets, shophouse blocks, shopping malls, hypermarkets, and Grade-A office towers.
- **Ports & waterways:** a `128×64m` container terminal with STS gantry cranes whose loading/unloading matches the cargo capacity of tall, full-scale ocean freighters, plus Ro-Ro ferry terminals and marinas.

**Upgrades & campus expansions**
- Compact buildings upgrade in place.
- Large facilities expand into adjacent reserve plots, with clear footprint indicators when you place them.
- Painted zones organically level up from Tier 1 to Tier 3 as the neighborhood develops.

**Traffic & living city systems**
- 1:1 motorbikes and cars actually pull into office courtyards, underground garages, and parking lots instead of vanishing at the curb.
- Public transit line management across buses, metro, rail, and ferries.
- District policies, day–night cycle, dynamic weather, nighttime headlights and streetlamps, plus a built-in Photo Mode.

### Downloading & installing the demo

Grab the latest pre-release from **[Releases](https://github.com/nikvn2105/XCity/releases)**:
- **Android:** download the `.apk` (e.g. `XCity-v0.1.0-demo.3.apk`) and sideload directly.
- **iOS (iPhone / iPad):** download the `-unsigned.ipa` (e.g. `XCity-v0.1.0-demo.3-unsigned.ipa`) and sign it with your preferred sideloading tool (AltStore, SideStore, Sideloadly, XSign, etc.) before installing.
### Community demo builds & CI/CD

Pushing a tag matching `v2.x.x` (such as `v2.0.5`) from `main` triggers the **Demo release (APK + IPA)** workflow:
- GitHub Actions builds both the APK and the unsigned IPA (on GitHub's macOS runner) and publishes a pre-release containing `XCity-v2.0.5.apk`, `XCity-v2.0.5-unsigned.ipa`, and direct download buttons.
- You can also cut a tag from the GitHub UI via **Releases → Draft a new release → create a new tag on `main` → mark as pre-release → Publish release**; the workflow automatically reuses that release.
- The standalone iOS and Android build workflows are manual-only (**Run workflow**).
- Branch builds use the Unity version plus the short commit hash, e.g. `XCity-v2.0.5-f324ea5.apk`.
