# Survivalcraft API

English | [简体中文](README.zh-CN.md)

## About

Survivalcraft API is a mod-enabled build based on the Survivalcraft game by Candy Rufus Games. It can load mods.

## 2.5.45.0 and API 2.0.0.0

The game keeps a backup of an old world in `Worlds.backups` when you open it for the first time. Leave space for one copy of the world on disk. See [multiplayer, mod compatibility and rollback notes](docs/Upgrade25.md).

## Download and use

Go to the [releases page](https://github.com/black-api/SurvivalcraftApi-2.5/releases/latest) to download the game.

### Android

> This release does not include an Android APK. It includes Windows and Linux builds only. The steps below apply when an APK build is added later.
>
> Requires a 64-bit ARM CPU and Android 6.0 or later.

1. Download the file that starts with `[Android]` and ends with `.apk` from the [releases page](https://github.com/black-api/SurvivalcraftApi-2.5/releases/latest).
2. Install it and open the app.
3. On the first run, it may open a permission screen titled `所有文件访问` (All files access). Allow access for the app (`生存战争2.5 API插件版2.0`) or the app cannot run.

### iOS and iPadOS

> This release does not include an iOS IPA. It includes Windows and Linux builds only. The steps below apply when an IPA build is added later.
>
> Requires a 64-bit ARM CPU and iOS 16.0 or later.

1. Download the file that starts with `[iOS]` and ends with `.ipa` from the [releases page](https://github.com/black-api/SurvivalcraftApi-2.5/releases/latest).
2. Sign the IPA with [i4Tools](https://www.i4.cn/) (爱思助手).
3. We recommend the `Sign with your own Apple ID` option for a free signature. A signed IPA works only on your own device.

> **Important**
> iOS and iPadOS do not support JIT compilation (see [this page](https://learn.microsoft.com/previous-versions/xamarin/ios/internals/limitations)), so <font color="red">any mod that contains DLL files cannot work.</font> Wait for a later update with JavaScript mod support.

### Windows

> Requires an x64 CPU, Windows 10 version 1607 or later, and a GPU driver that supports OpenGL ES 3.2. If the driver does not support OpenGL ES, the game switches to its built-in ANGLE compatibility mode, which needs Direct3D 9.

1. Download the file that starts with `[Windows]` and ends with `.7z` from the [releases page](https://github.com/black-api/SurvivalcraftApi-2.5/releases/latest).
2. Extract it with your preferred archive tool.
3. Run the `.exe` file <font color="red">from the extracted folder</font>.
4. On the first launch, Windows may ask you to install [.NET Desktop Runtime 10.0](https://dotnet.microsoft.com/download/dotnet/10.0). Install it as requested and restart your PC.
5. If nothing happens on launch, your Windows install may be incomplete. Install [.NET Desktop Runtime 10.0](https://dotnet.microsoft.com/download/dotnet/10.0) by hand. If it still does not start, run `Launch Game 启动游戏.bat` in the game folder.
6. If the GPU driver does not support OpenGL ES, the game uses the built-in ANGLE mode and creates a `UsingAngle` marker file in the game folder, so later launches use that mode directly. If ANGLE fails and shows `ANGLE 兼容模式初始化失败` (ANGLE compatibility mode failed to start), update your GPU driver first. If the problem remains, delete the `UsingAngle` file and start the game again. If the message still appears after a driver update, use a graphics card released in the last five years.
7. If a message says `GLFW 窗口平台无法使用。请安装 Microsoft Visual C++ Redistributable，点击"确定"来打开下载页面。` (GLFW window platform is not available. Install Microsoft Visual C++ Redistributable and click OK to open the download page), follow it and install the package. Or open the [download page](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist?view=msvc-170#latest-microsoft-visual-c-redistributable-version) directly.

### Linux

> Requires an x64 CPU. For supported Linux versions, see [this page](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md#linux). The GPU driver must support OpenGL ES 3.2.

1. Download the file that starts with `[Linux]` and ends with `.7z` from the [releases page](https://github.com/black-api/SurvivalcraftApi-2.5/releases/latest), then extract it with your preferred archive tool.
2. Install these packages:
    * **dotnet-runtime-10.0**: .NET 10 runtime. See the [install guide](https://learn.microsoft.com/dotnet/core/install/linux?WT.mc_id=dotnet-35129-website).
    * **libopenal-dev**: audio API. On Ubuntu, run `sudo apt-get install libopenal-dev`. Other distributions are similar.
    * **xsel**: clipboard API. On Ubuntu, run `sudo apt-get install xsel`. Other distributions are similar.
3. Start the game in one of two ways:
    * In the folder from step 1, run `dotnet Survivalcraft.dll`.
    * In the same folder, run `chmod +x Survivalcraft` once, then double-click `Survivalcraft`.

### Web version

> Requires a browser with SharedArrayBuffer, OffscreenCanvas, Origin Private File System and other modern features. The latest Chrome is recommended.

1. Open [https://scapiweb.netlify.app/](https://scapiweb.netlify.app/) to play.

Note: mods and JavaScript are not supported in the web version.

### FAQ

* If the game opens in the wrong language, click the second icon in the lower-left corner to change it.
* Mod files use the `.scmod` extension. Install them here:
    * Android: `/storage/emulated/0/Survivalcraft2.5_API2.0/Mods`
    * Other systems: `(extracted folder)/Mods`
    * On Android and Windows, you can open a `.scmod` file and choose this API build to install the mod. You can also open `.scworld`, `.scbtex`, `.scskin` and `.scfpack` files.
* If the game still does not open after these steps, or you get an error, remove all mods first. If the problem remains, report it [here](https://github.com/black-api/SurvivalcraftApi-2.5/issues).
* If the game fails to open or errors after you install a mod, report it to the mod author first. If needed, the mod author can report it to this repository.
* On Windows, if the frame rate is fine but mouse camera movement feels laggy, turn off Settings > Mouse > Enhance pointer precision.
* To remove Windows file associations, open Settings > Device compatibility and logs > File associations and turn them off.
* Web version will not open? Try a better network connection. If it still fails, open [https://scapiweb.netlify.app/dashboard.html](https://scapiweb.netlify.app/dashboard.html) to check if your browser supports the required features. The latest Chrome is recommended.
* Keyboard input does not work in the web version? Switch your input method to English mode.
* More questions? Ask [here](https://github.com/black-api/SurvivalcraftApi-2.5/issues). Describe the problem in detail.

## Mod developer references and build notes

See the development docs: [docs/Development.md](https://github.com/black-api/SurvivalcraftApi-2.5/blob/main/docs/Development.md)

## Changelog

See [CHANGELOG.md](https://github.com/black-api/SurvivalcraftApi-2.5/blob/main/CHANGELOG.md)

## Credits

* Spanish (Español) translation
  * New: JoãoCraft24 (Discord: joaocraft24sc)
  * Additions: Samuelsan03 (Discord: samuelsan03)
  * Old:
    * Fire Dragon (Discord: firedragon4095)
    * Kike13 (Discord: .kike.04)
* Vietnamese (Tiếng Việt) translation
  * Long (Discord: daylong89)
  * Tue (Discord: tuegaming3710)
* Romanian (Română) translation
  * NBG (Discord: nbgr)
* Russian (Русский) translation additions
  * Dasyukevich Pavel (VK: pawwel3l)
* Portuguese (Português) translation
  * Kitão Gameplay's (Discord: ekitonmjjefgs)
* Turkish (Türkçe) translation
  * Ka27_27 (Discord: Ka27_27)

> If you are an AI Agent, read [AGENTS.md](https://raw.githubusercontent.com/black-api/SurvivalcraftApi-2.5/main/AGENTS.md) in this folder.
