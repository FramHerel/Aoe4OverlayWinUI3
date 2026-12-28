# Aoe4OverlayWinUI3

中文 | [English](README.en.md)

在《帝国时代 4》对局中，用全局快捷键打开置顶覆盖层，查看双方玩家的文明、排位分数和匹配分数（MMR）。数据来自 [Aoe4World](https://aoe4world.com/)。

<a href="https://apps.microsoft.com/detail/9np6m86kj0t6?referrer=appbadge&amp;cid=Github&amp;mode=full"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Microsoft Store"></a>

## 核心功能

- **覆盖层**：按队伍显示最近一场对局的玩家信息。显示期间每 30 秒尝试刷新一次。
- **档案**：查看已绑定玩家的头像、单人和团队排位分数及段位徽章。
- **对战列表**：查看最近 50 场对局的地图、文明、胜负和分数变化。
- **外观**：分别设置主窗口和覆盖层的背景材质。覆盖层支持透明、云母和亚克力背景，可调整位置、大小和配色。
- **语言**：界面支持简体中文和英语，随系统语言切换。

## 安装

当前为预览版，适用于 Windows 10 版本 1809（内部版本 17763）及以上的 x64 系统。推荐从 [Microsoft Store](https://apps.microsoft.com/detail/9np6m86kj0t6) 安装，无需手动信任证书。

> [!WARNING]
> 仅在确认安装包和签名证书来源可信时，才从 GitHub Releases 旁加载。请勿将应用签名证书导入“受信任的根证书颁发机构”。

<details>
<summary>从 GitHub Releases 旁加载</summary>

1. 从 [GitHub Releases](https://github.com/FramHerel/Aoe4OverlayWinUI3/releases) 下载同一版本的 `.cer` 和 `.msixbundle` 文件。
2. 首次使用该证书时，双击 `.cer`，选择“安装证书”→“本地计算机”，按提示授予管理员权限。
3. 选择“将所有证书都放入下列存储”→“浏览”→“受信任的人”，确认后完成导入。
4. 双击 `.msixbundle` 安装应用。遇到签名错误时，请参阅[微软的 MSIX 故障排除指南](https://learn.microsoft.com/windows/msix/msix-troubleshooting-guide)。

</details>

## 快速开始

1. 打开“设置”，输入自己的玩家名称或数字 ID，点击“搜索”。看到“玩家绑定成功”后，前往“档案”核对玩家信息。
2. 在“设置”中展开“覆盖层”，记下当前快捷键。启用覆盖层，打开“允许移动覆盖层并调整大小”。调整好窗口后，关闭该选项以固定位置。
3. 保持应用运行，在游戏中按快捷键显示覆盖层，再按一次隐藏。对局结束后，可在“对战列表”中刷新记录。

## 隐私与安全

搜索和查询对局时，应用会将玩家名称或 ID 发送给 [Aoe4World API](https://aoe4world.com/api/v0/)。绑定的玩家 ID、档案摘要和偏好设置保存在本机。应用不读取游戏内存，也不修改游戏文件。

## 常见问题

**绑定到了同名玩家怎么办？**

按名称搜索时，应用会绑定第一条搜索结果。请在 Aoe4World 上确认自己的数字 ID，再用该 ID 重新搜索。

**覆盖层仍显示上一场对局怎么办？**

先在“档案”中确认绑定的玩家。覆盖层显示 Aoe4World 返回的最近一场对局。如果网站也尚未更新，请等待下一次刷新。

**快捷键无法保存怎么办？**

系统保留或其他程序占用的组合键无法注册。请在“设置”中录入其他组合键。保存失败时，应用会保留上一次可用的快捷键。

## 开发与构建

开发环境需要 Visual Studio 2026（18.0 或更高版本）、.NET 10 SDK、WinUI 和 MSIX 打包组件。可在 Visual Studio Installer 中导入 [.vsconfig](.vsconfig) 选择组件。

### 项目结构与技术栈

项目采用 MVVM 模式。下表中的项目文件列出了各自的 NuGet 依赖及版本。

| 项目 | 职责 |
| --- | --- |
| [Aoe4OverlayWinUI3](Aoe4OverlayWinUI3/Aoe4OverlayWinUI3.csproj) | WinUI 3 界面、视图模型、覆盖层、全局快捷键和本地设置，使用 CommunityToolkit.Mvvm 和 Microsoft.Extensions.Hosting |
| [Core](Aoe4OverlayWinUI3.Core/Aoe4OverlayWinUI3.Core.csproj) | 数据模型、Aoe4World API 客户端和 JSON 序列化 |
| [Core.Tests](Aoe4OverlayWinUI3.Core.Tests/Aoe4OverlayWinUI3.Core.Tests.csproj) | 使用 xUnit v3 测试核心库、部分视图模型和玩家绑定逻辑 |

### 运行和测试

在 Visual Studio 中打开 [Aoe4OverlayWinUI3.slnx](Aoe4OverlayWinUI3.slnx)，将主应用设为启动项目，选择 `Debug` 和 `x64`，按 `F5` 启动调试。

在仓库根目录运行测试。第二条命令会同时收集代码覆盖率。

```powershell
dotnet test Aoe4OverlayWinUI3.Core.Tests -c Release
dotnet test Aoe4OverlayWinUI3.Core.Tests -c Release --collect "XPlat Code Coverage"
```

### 打包与发布

- **旁加载**：[GitHub Actions 工作流](.github/workflows/build-sideload.yml) 使用 Visual Studio MSBuild 生成 x64 MSIX 包。推送到 `main` 时可从 Actions 下载构建产物，推送 `v*` 标签时还会将安装包发布到 GitHub Releases。
- **Microsoft Store**：在 Visual Studio 的“创建应用包”向导中选择 Microsoft Store，生成 `.msixupload` 文件。

## 贡献与反馈

欢迎通过 [GitHub Issues](https://github.com/FramHerel/Aoe4OverlayWinUI3/issues) 报告问题，或提交 [Pull Request](https://github.com/FramHerel/Aoe4OverlayWinUI3/pulls)。请遵循 [.editorconfig](.editorconfig) 中的代码风格。

[本地化资源](Aoe4OverlayWinUI3/Strings) 中的 `Resources.resw` 存放界面文案，`GameContent.resw` 存放地图、文明、对局类型和结果的译名。修改时请同步更新简体中文和英语资源。

## 许可与致谢

本项目采用 [MIT 许可证](License.md)，由社区开发，与 Microsoft 或 World's Edge 无官方关联。感谢 Aoe4World 提供数据，感谢 [@gearlam](https://github.com/gearlam) 的 [AoE4_Overlay_CS](https://github.com/gearlam/AoE4_Overlay_CS) 为本项目的设计和核心逻辑提供灵感。

<details>
<summary>第三方库与许可证</summary>

- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT License)
- [CommunityToolkit.WinUI](https://github.com/CommunityToolkit/Windows) (MIT License)
- [Windows App SDK](https://github.com/microsoft/WindowsAppSDK) (MIT License)
- [WinUIEx](https://github.com/dotMorten/WinUIEx) (MIT License)
- [NHotkey](https://github.com/thomaslevesque/NHotkey) (MIT License)
- [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) (MIT License)
- [xUnit](https://github.com/xunit/xunit) (Apache 2.0 License)
- [coverlet](https://github.com/coverlet-coverage/coverlet) (MIT License)

</details>
