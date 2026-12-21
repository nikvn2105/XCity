<p align="center">
  <img src="docs/readme/cover.svg" alt="XCity logo beside a city at night, with light trails along a curving road" width="100%">
</p>

<p align="center">
  <b>Draw the roads. Build the streets. Run a whole 3D city on your phone or tablet.</b>
</p>

<p align="center">
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/Android-Download_APK-2E7D32?style=for-the-badge&logo=android&logoColor=white" alt="Download the APK for Android"></a>
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/iPhone-Download_IPA-1565C0?style=for-the-badge&logo=apple&logoColor=white" alt="Download the IPA for iPhone and iPad"></a>
</p>

<p align="center"><a href="README.md">Tiếng Việt</a> · <b>English</b></p>

<!-- screenshots -->

## What's in the game?

- **Roads without a grid.** Go straight, bend them, drop in roundabouts and motorway interchanges.
- **A city at 1:1 scale.** From tube houses and garden houses to apartments and master-planned townships.
- **Traffic with a destination.** Cars park in lots and basements. Trucks collect and deliver door to door.
- **A working container port.** Ships dock, cranes unload, goods reach the city.
- **Your network.** Set up your own bus, metro, train and ferry routes.
- **Your call.** Budget, power, water, schools, hospitals and policies for each district.

Settings offer a frame-rate limit of 30, 60 or 120 frames per second. The actual rate depends on your device and the size of your city.

The game's interface is currently in Vietnamese.

## Installation

Open the **[Releases](https://github.com/nikvn2105/XCity/releases)** page and pick the release at the top. The files are under **Assets**.

### Android

You need Android 7.1 or later on a 64-bit (ARM64) device.

1. Download the file ending in `.apk`.
2. Open it. If your phone asks, allow your browser or file manager to **install unknown apps**.
3. Tap **Install**, then open XCity.

To update, install the new version over the old one. Don't uninstall first: uninstalling deletes your saved cities.

### iPhone and iPad

You need iOS or iPadOS 15 or later. The IPA is **unsigned**, so an iPhone can't install it directly. You have to sign it with your own Apple ID; the steps below use [Sideloadly](https://sideloadly.io) on a Windows PC or Mac.

1. On your computer, download the file ending in `-unsigned.ipa` and install Sideloadly. On Windows, also install iTunes and iCloud from Apple's website, not the Microsoft Store versions.
2. Connect your iPhone with a cable and tap **Trust** on the iPhone when asked about the computer.
3. Open Sideloadly, drag in the IPA, enter your Apple ID and click **Start**. Sideloadly signs and installs the game.
4. On the iPhone, go to **Settings → General → VPN & Device Management**, select the Apple ID you used and tap **Trust**.
5. On iOS 16 or later, go to **Settings → Privacy & Security → Developer Mode**, turn it on and restart the phone.
6. Open XCity.

With a free Apple ID the game runs for **7 days**. After that, repeat step 3 with the same Apple ID; you don't need to uninstall. Apple also limits you to 3 apps installed this way per device.

You can also sign with [AltStore](https://altstore.io) or [SideStore](https://sidestore.io). These are all third-party tools and are not part of XCity.

## Project status

XCity is in active development. Every download is currently a **test build (pre-release)**: expect some bugs, and features may change.

**Found a bug?** Report it on [GitHub Issues](https://github.com/nikvn2105/XCity/issues) with your device model, Android or iOS version, the name of the file you downloaded, the steps that cause the bug, and a screenshot if you have one.

For developers: [how to build and release](docs/release.md) (in Vietnamese).

## Credits

**Audio.** The music was made with Suno; ambience, effects and interface sounds were made with Gemini. Footsteps are cut from two CC0 recordings: [“Hiking boot footsteps on stone”](https://freesound.org/s/521590) by Fission9 and [“Wet footsteps sidewalk metro pass”](https://freesound.org/s/354129) by sean_sd2007. Details: [audio sources](docs/audio-credits.md) (in Vietnamese).

**Map data.** XCity uses modified elevation data from [Copernicus DEM GLO-30](https://registry.opendata.aws/copernicus-dem/) and modified land cover from [ESA WorldCover 2021](https://registry.opendata.aws/esa-worldcover/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)). The data providers do not endorse XCity. Details: [data sources and licences](Tools/MapData/ATTRIBUTION.md) (in Vietnamese).

> produced using Copernicus WorldDEM-30 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.
>
> The organisations in charge of the Copernicus programme by law or by delegation do not incur any liability for any use of the Copernicus WorldDEM-30.
>
> © ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data (2021) processed by ESA WorldCover consortium
