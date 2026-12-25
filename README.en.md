<p align="center">
  <img src="docs/readme/cover.svg" alt="XCity logo beside a city at night, with light trails along a curving road" width="100%">
</p>

<p align="center">
  Draw roads, build streets and run a whole 3D city from your phone or tablet.
</p>

<p align="center">
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/Android-Download_APK-2E7D32?style=for-the-badge&logo=android&logoColor=white" alt="Download the APK for Android"></a>
  <a href="https://github.com/nikvn2105/XCity/releases"><img src="https://img.shields.io/badge/iPhone-Download_IPA-1565C0?style=for-the-badge&logo=apple&logoColor=white" alt="Download the IPA for iPhone and iPad"></a>
</p>

<p align="center"><a href="README.md">Tiếng Việt</a> | <b>English</b></p>

<p align="center">
  <img src="docs/readme/screenshot-gameplay.jpeg" alt="An overview of central Lăng Cô with the in-game construction toolbar, budget, and population display." width="49%">
  <img src="docs/readme/screenshot-residential.jpeg" alt="Vehicles and pedestrians pass tube houses with apartment blocks in the distance, viewed from 14 metres above ground." width="49%">
  <img src="docs/readme/screenshot-night.jpeg" alt="Streetlights and apartment windows light up the city center at night." width="49%">
  <img src="docs/readme/screenshot-port.jpeg" alt="A cargo ship berths beneath the cranes beside Lăng Cô's container yard." width="49%">
</p>

## What's in the game?

- Roads don't snap to a grid. Run them straight, bend them, add roundabouts or motorway interchanges.
- The city is built at 1:1 scale, with tube houses, garden houses, apartment blocks and master-planned townships.
- Every vehicle is going somewhere. Cars park in lots or go down to basements, and trucks pick up and deliver door to door.
- The container port actually works: ships dock, cranes unload them and the goods are driven into the city.
- You open the bus, metro, train and ferry routes yourself.
- You handle the budget, power, water, schools and hospitals, and set policies for each district.

In Settings you can cap the frame rate at 30, 60 or 120 frames per second. What you actually get depends on your device and how big your city is.

The game's interface is currently in Vietnamese.

## Installation

Go to the [Releases](https://github.com/nikvn2105/XCity/releases) page, pick the release at the top and scroll down to Assets for the files.

### Android

You need Android 7.1 or later on a 64-bit (ARM64) device.

1. Download the file ending in `.apk`.
2. Open it. If your phone asks, allow your browser or file manager to "install unknown apps".
3. Tap **Install**, then open XCity.

To update, install the new version over the old one. Don't uninstall first, because that deletes your saved cities.

### iPhone and iPad

You need iOS or iPadOS 15 or later. The IPA is unsigned, so an iPhone won't install it as it is. You have to sign it with your own Apple ID. The steps below use [Sideloadly](https://sideloadly.io) on a Windows PC or Mac.

1. On your computer, download the file ending in `-unsigned.ipa` and install Sideloadly. On Windows, also install iTunes and iCloud from Apple's website, not the Microsoft Store versions.
2. Plug your iPhone into the computer with a cable. When the iPhone asks, tap **Trust**.
3. Open Sideloadly, drag in the IPA, enter your Apple ID and click **Start**. Sideloadly signs and installs the game.
4. On the iPhone, go to **Settings > General > VPN & Device Management**, select the Apple ID you used and tap **Trust**.
5. On iOS 16 or later, go to **Settings > Privacy & Security > Developer Mode**, turn it on and restart the phone.
6. Open XCity.

Signed with a free Apple ID, the game runs for 7 days. When it stops, repeat step 3 with the same Apple ID. You don't need to uninstall. Apple also allows at most 3 apps installed this way on one device.

Besides Sideloadly, you can sign with [AltStore](https://altstore.io) or [SideStore](https://sidestore.io). All three are third-party tools and are not part of XCity.

## Project status

XCity is still being built. Every download right now is a test build (pre-release), so expect bugs and features that may change.

If you hit a bug, report it on [GitHub Issues](https://github.com/nikvn2105/XCity/issues). Please include your device model, Android or iOS version, the name of the file you downloaded and the steps that cause it. A screenshot helps if you have one.

If you want to build or release it yourself, see [how to build and release](docs/release.md) (in Vietnamese).

## Credits

### Audio

The music was made with Suno. Ambience, effects and interface sounds were made with Gemini. Footsteps are cut from two CC0 recordings: ["Hiking boot footsteps on stone"](https://freesound.org/s/521590) by Fission9 and ["Wet footsteps sidewalk metro pass"](https://freesound.org/s/354129) by sean_sd2007. Full list: [audio sources](docs/audio-credits.md) (in Vietnamese).

### Map data

XCity uses modified elevation data from [Copernicus DEM GLO-30](https://registry.opendata.aws/copernicus-dem/) and modified land cover from [ESA WorldCover 2021](https://registry.opendata.aws/esa-worldcover/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)). The data providers do not endorse XCity. Details: [data sources and licences](Tools/MapData/ATTRIBUTION.md) (in Vietnamese).

> produced using Copernicus WorldDEM-30 © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union and ESA; all rights reserved.
>
> The organisations in charge of the Copernicus programme by law or by delegation do not incur any liability for any use of the Copernicus WorldDEM-30.
>
> © ESA WorldCover project 2021 / Contains modified Copernicus Sentinel data (2021) processed by ESA WorldCover consortium
