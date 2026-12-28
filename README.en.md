# Aoe4OverlayWinUI3

[中文](README.md) | English

Use a global hotkey during an *Age of Empires IV* match to see both teams’ civilizations, ratings, and matchmaking ratings (MMR) in an always-on-top overlay. Data comes from [Aoe4World](https://aoe4world.com/).

<a href="https://apps.microsoft.com/detail/9np6m86kj0t6?referrer=appbadge&amp;cid=Github&amp;mode=full"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Microsoft Store"></a>

## Features

- **Overlay** groups players by team for the latest match and checks for updates every 30 seconds while visible.
- **Profile** shows the linked player’s avatar, solo and team ratings, and rank badges.
- **Games List** shows maps, civilizations, results, and rating changes for up to 50 recent matches.
- **Appearance** lets you set separate backdrops for the main window and overlay. Choose a transparent, Mica, or Acrylic overlay and adjust its position, size, and colors.
- **Language** follows your system settings and supports Simplified Chinese and English.

## Installation

This preview requires x64 Windows 10 version 1809 (build 17763) or later. We recommend installing from the [Microsoft Store](https://apps.microsoft.com/detail/9np6m86kj0t6) to avoid manually trusting a certificate.

> [!WARNING]
> Only sideload from GitHub Releases if you trust the source of both the package and the signing certificate. Do not add the app signing certificate to Trusted Root Certification Authorities.

<details>
<summary>Sideload from GitHub Releases</summary>

1. Download the `.cer` and `.msixbundle` files from the same [GitHub release](https://github.com/FramHerel/Aoe4OverlayWinUI3/releases).
2. If the certificate is new to this computer, double-click the `.cer` file. Choose **Install Certificate** → **Local Machine** and approve the administrator prompt.
3. Select **Place all certificates in the following store** → **Browse** → **Trusted People**. Confirm and finish the import.
4. Double-click the `.msixbundle` to install. For signing errors, see [Microsoft’s MSIX troubleshooting guide](https://learn.microsoft.com/windows/msix/msix-troubleshooting-guide).

</details>

## Quick start

1. Open **Settings**, enter your player name or numeric profile ID, and select **Search**. When you see “Player linked successfully”, check your details under **Profile**.
2. Expand **Overlay** in **Settings** and note the hotkey. Turn on the overlay, then enable **Allow moving and resizing the overlay** to position the window, then turn the option off to lock it in place.
3. Keep the app running. Press the hotkey in game to show the overlay and press it again to hide it. After the match, refresh **Games List** to check the result.

## Privacy and security

The app sends your search term or profile ID to the [Aoe4World API](https://aoe4world.com/api/v0/) to look up players and matches. It stores the linked ID, a profile summary, and preferences locally. It does not read game memory or modify game files.

## Troubleshooting

**Why did the app link a different player with the same name?**

Name searches link the first result. Find your numeric profile ID on Aoe4World and search again using that ID.

**Why does the overlay still show my previous match?**

Check the linked player under **Profile**. The overlay shows the latest match reported by Aoe4World. If the website still shows the previous match, wait for the next refresh.

**Why can’t I save a hotkey?**

Windows may reserve the combination, or another app may already use it. Try a different combination in **Settings**. If registration fails, the app keeps the last working hotkey.

## Development and builds

Use Visual Studio 2026 (18.0 or later), the .NET 10 SDK, and the WinUI and MSIX packaging components. Import [.vsconfig](.vsconfig) in Visual Studio Installer to select components.

### Projects and dependencies

The app uses MVVM. Each project file lists its NuGet dependencies and versions.

| Project | Responsibilities |
| --- | --- |
| [Aoe4OverlayWinUI3](Aoe4OverlayWinUI3/Aoe4OverlayWinUI3.csproj) | WinUI 3 views, view models, overlay, hotkeys, and local settings using CommunityToolkit.Mvvm and Microsoft.Extensions.Hosting |
| [Core](Aoe4OverlayWinUI3.Core/Aoe4OverlayWinUI3.Core.csproj) | Data models, Aoe4World API client, and JSON serialization |
| [Core.Tests](Aoe4OverlayWinUI3.Core.Tests/Aoe4OverlayWinUI3.Core.Tests.csproj) | xUnit v3 tests for the core library, selected view models, and player linking |

### Run and test

Open [Aoe4OverlayWinUI3.slnx](Aoe4OverlayWinUI3.slnx) in Visual Studio. Set the main app as the startup project, select `Debug` and `x64`, then press `F5` to start debugging.

Run tests from the repository root. The second command also collects code coverage.

```powershell
dotnet test Aoe4OverlayWinUI3.Core.Tests -c Release
dotnet test Aoe4OverlayWinUI3.Core.Tests -c Release --collect "XPlat Code Coverage"
```

### Packaging and releases

- **Sideloading** uses [GitHub Actions](.github/workflows/build-sideload.yml) and Visual Studio MSBuild to build x64 MSIX packages. Pushes to `main` produce downloadable artifacts. Pushing a `v*` tag also publishes the packages to GitHub Releases.
- **Microsoft Store** packages are generated with Visual Studio’s **Create App Packages** wizard. Choose Microsoft Store to produce an `.msixupload` file.

## Contributions and feedback

Report bugs through [GitHub Issues](https://github.com/FramHerel/Aoe4OverlayWinUI3/issues) or open a [pull request](https://github.com/FramHerel/Aoe4OverlayWinUI3/pulls). Follow the conventions in [.editorconfig](.editorconfig).

The [localization files](Aoe4OverlayWinUI3/Strings) separate interface text in `Resources.resw` from map names, civilizations, match types, and results in `GameContent.resw`. Update both Simplified Chinese and English resources when changing strings.

## License and credits

This community project uses the [MIT License](License.md) and is unaffiliated with Microsoft or World's Edge. Thanks to Aoe4World for the data and to [@gearlam](https://github.com/gearlam) for [AoE4_Overlay_CS](https://github.com/gearlam/AoE4_Overlay_CS), which inspired the design and core logic.

<details>
<summary>Third-party libraries and licenses</summary>

- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT License)
- [CommunityToolkit.WinUI](https://github.com/CommunityToolkit/Windows) (MIT License)
- [Windows App SDK](https://github.com/microsoft/WindowsAppSDK) (MIT License)
- [WinUIEx](https://github.com/dotMorten/WinUIEx) (MIT License)
- [NHotkey](https://github.com/thomaslevesque/NHotkey) (MIT License)
- [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) (MIT License)
- [xUnit](https://github.com/xunit/xunit) (Apache 2.0 License)
- [coverlet](https://github.com/coverlet-coverage/coverlet) (MIT License)

</details>
