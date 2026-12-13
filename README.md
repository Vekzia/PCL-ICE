# PCL Ice Edition

<img src="PCL.Launcher/Assets/Images/icon.svg" width="96" height="96" alt="PCL Ice Edition ice crystal icon">

**[English](README-EN.md)** · [繁體中文](README-ZH_TW.md)

PCL Ice Edition（Plain Craft Launcher Ice Edition）是基于 [PCL](https://github.com/Meloong-Git/PCL) 与 [PCL Community Edition](https://github.com/PCL-Community/PCL-CE) 独立开发的第三方修改版，由本仓库维护；问题反馈请提交到 [Vekzia/PCL-ICE](https://github.com/Vekzia/PCL-ICE/issues)。

原版作者：**龙腾猫跃**。感谢原作者与 PCL Community 的长期贡献；[支持原作者](https://ifdian.net/a/LTCat)。

## 本版本方向

- Windows 便携数据目录，账号凭证使用独立密码账号库。
- 完整英文界面，保留中文及原有语言切换。
- 离线账号独立使用，以及 Minecraft AT、Microsoft AT／RT 等高级登录。
- Full 与 Lite 发行形态：Full 自带 .NET 运行时，Lite 使用系统 .NET 10；Java 和辅助依赖按需保存在便携目录。
- 蓝色 Ice 图标和独立运营配置，更新、公告、帮助、反馈均使用本 Fork 的来源。

源码处于开发中；以上是正在实现的产品范围，平台和真实登录验收状态以构建测试记录为准。

## 使用与开发

[帮助与便携说明](docs/README.md) · [翻译](docs/TRANSLATING.md) · [主页格式](docs/HOMEPAGE.md) · [隐私与网络服务](docs/PRIVACY.md) · [运营文档](ops/README.md)

首版重点验证 Windows x64／ARM64。保留 Linux／macOS 代码和编译支持，跨操作系统搬迁与平台实测单独记录。构建使用仓库规定的 .NET SDK；Full／Lite 的具体发布命令与产物清单以脚本为准。

Ice 更新目录严格区分 `flavor`、`rid`、`runtime`、文件大小和 SHA-256。当前采用整包手动升级：替换程序文件时保留 `IceData`。发布页入口为 [本仓库 Releases](https://github.com/Vekzia/PCL-ICE/releases)，不会回退至 CE 发行包。默认运营数据尚未发布时显示未配置或暂无对应版本。

## 许可证与来源

- [PCL.Launcher/LICENCE](PCL.Launcher/LICENCE) 与 [PCL.Launcher.Core/LICENCE](PCL.Launcher.Core/LICENCE) 保留 PCL 自定义许可和使用指南。
- 其余目录按 [Apache License 2.0](LICENSE) 分发，第三方内容遵循各自许可。
- 原作者署名、赞助链接、版权声明及第三方致谢继续保留。Ice 不代表原版或社区版官方发行。

## Ice 图标

图标为重新绘制的蓝色冰晶／双峰冰山与播放三角，SVG 为纯路径母版。`scripts/branding/generate_icons.py` 可重建 PNG、ICO、ICNS；加 `--check` 只验证尺寸、容器与编码结构，无需图形依赖。
