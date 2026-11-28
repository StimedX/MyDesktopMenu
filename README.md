# MyDesktopMenu

[English](README.en.md) | **中文**

[![Platform](https://img.shields.io/badge/platform-Windows_11_x64-blue)](#-项目简介-introduction)
[![License](https://img.shields.io/badge/license-MIT-green)](#-开源协议-license)

一个基于 **WinUI3 + C#** 的 Windows 桌面整理工具：把桌面图标收进开始菜单式的面板，桌面只留壁纸；任务栏真实固定按钮一键开关，退出时自动恢复桌面图标。

## 目录

- [🎯 项目简介 (Introduction)](#-项目简介-introduction)
- [✨ 功能特性 (Features)](#-功能特性-features)
- [🖼️ 界面截图 (Screenshots)](#-界面截图-screenshots)
- [🚀 如何安装/运行 (Installation)](#-如何安装运行-installation)
- [🛠️ 从源码构建 (Build from source)](#-从源码构建-build-from-source)
- [🤝 参与贡献 (Contributing)](#-参与贡献-contributing)
- [📄 开源协议 (License)](#-开源协议-license)

## 🎯 项目简介 (Introduction)

| 项目基本信息 |                                                                                      |
| ------ | ------------------------------------------------------------------------------------ |
| 项目名称   | MyDesktopMenu                                                                        |
| 项目简介   | 基于 WinUI3 和 C# 开发的 Windows 桌面整理工具：原地接管桌面图标，收纳进开始菜单式面板，提供与桌面一致的原生 shell 交互            |
| 技术栈    | C# (82.3%)、WinUI3 (Windows App SDK 2.7)、Inno Setup (安装包工具)                           |
| 适用系统   | Windows 11 x64（22H2+，实测 25H2）；需 .NET 8 Desktop Runtime 与 Windows App SDK 2.7 Runtime |

桌面文件不被移动或复制：接管仅隐藏桌面图标显示，文件保留在 Desktop 目录；关闭接管或退出程序即恢复。面板通过任务栏固定按钮（单实例 IPC）开关，交互对齐开始菜单：点击面板外、任务栏其他按钮或 Esc 即收回。

## ✨ 功能特性 (Features)

- **桌面接管与恢复**：隐藏/恢复桌面图标，文件原地保留；回收站等特殊图标是否进入面板严格跟随系统"桌面图标设置"勾选。
- **开始菜单式面板**：亚克力/云母原生材质与圆角；搜索过滤；小/中/大三种图标视图；名称/大小/类型/修改日期/手动五种排序。
- **与桌面一致的图标**：文件夹内容缩略图、图片预览、快捷方式角标；无缩略图类型回退清晰类型图标。
- **原生 shell 右键菜单**：文件菜单与桌面逐项一致（打开方式/剪切/复制/删除/属性等）；空白处菜单含查看/排序/刷新/粘贴/新建。
- **与桌面同源的新建子菜单**：含 Office/WPS 注册项；新建产物与命名规则（`新建 <类型名>`、重名 `(2)` 后缀）与 Explorer 一致。
- **拖拽手动排序**：拖影实时跟手；落点按视觉意图——目标左半插到其前、右半插到其后；顺序持久化。
- **设置面板**：顶条拖动移动、打开居中；Win11 原生开关；面板宽高/材质/颜色/透明度/图片预览开关；任务栏固定；自定义应用图标（ico/png/jpg/bmp，可一键恢复默认）；检查更新。
- **静默更新**：GitHub Releases 通道；下载后覆盖安装回原安装目录并自动拉起。
- **关于窗口**：托盘菜单入口，展示版本与项目信息。

## 🖼️ 界面截图 (Screenshots)

| 主界面 | 设置 |
| --- | --- |
| ![主界面](screenshots/panel.png) | ![设置](screenshots/settings.png) |

| 背景右键与新建 | 搜索过滤 |
| --- | --- |
| ![背景右键](screenshots/context-blank.png) | ![搜索](screenshots/search.png) |

| 接管桌面 | 恢复桌面 |
| --- | --- |
| ![接管](screenshots/desktop-takeover.png) | ![恢复](screenshots/desktop-restored.png) |

| 任务栏按钮 | 检查更新 |
| --- | --- |
| ![任务栏按钮](screenshots/taskbar-button.png) | ![更新](screenshots/update.png) |

| 关于窗口 |
| --- |
| ![关于](screenshots/about.png) |

## 🚀 如何安装/运行 (Installation)

**普通用户**：到 [Releases](https://github.com/StimedX/MyDesktopMenu/releases) 下载 `MyDesktopMenu-Setup-<版本>.exe` 双击安装。缺少运行时（.NET 8 Desktop / Windows App SDK 2.7）时安装器会提示并联网补装。默认安装到 `{localappdata}\Programs\MyDesktopMenu`；后续更新安装回上次安装目录。

安装完成后任务栏会出现 MyDesktopMenu 固定按钮（首次需在设置中确认固定），点击即开关面板；托盘图标双击亦可打开面板，右键菜单提供打开面板/设置/关于/退出。

**开发者**：见下节从源码构建；产物为 unpackaged WinUI3 应用，可直接运行 exe。

## 🛠️ 从源码构建 (Build from source)

前置条件：

- Windows 11 x64 + .NET 8 SDK
- Windows App SDK 2.7 NuGet 还原（首次 build 自动）
- 可选：Inno Setup 6 便携版置于 `tools\is6\`（打包安装器用，不入库）

仓库根目录的 `build.bat` 封装了当前 WinUI3 工程的 Release 构建：

```bat
build.bat
:: 等价于：
dotnet build winui\MyDesktopMenu.csproj -c Release
```

产物：`winui\bin\Release\net8.0-windows10.0.19041.0\win-x64\MyDesktopMenu.exe`。

打包安装器（可选）：

```bat
tools\is6\ISCC.exe setup.iss
:: 产物：dist\MyDesktopMenu-Setup-<版本>.exe
```

说明：`src/` 为早期 WPF 原型，仅留存不参与构建；旧版 `build.bat` 的 csc/WPF 编译路径已废弃。维护者发布流程：工作区修改验证后经 `publish-to-git.ps1` 同步到 GitHub 镜像并 push，Release 资产单独上传。

## 🤝 参与贡献 (Contributing)

1. 提 [Issue](https://github.com/StimedX/MyDesktopMenu/issues) 描述问题或建议（附复现步骤与系统版本）。
2. Fork 本仓库，从 `main` 切出特性分支。
3. 修改后本地 `build.bat` 通过，并实机验证交互（面板/右键/拖拽/更新）。
4. 提交 PR，说明动机与验证方式；一个 PR 聚焦一件事。

代码风格：与现有文件保持一致（4 空格缩进、显式类型、中文用户界面文案）；WinUI3 代码-only 窗口一律隐藏复用、不要 `Close()`。

## 📄 开源协议 (License)

本项目采用 [MIT 协议](LICENSE)。
