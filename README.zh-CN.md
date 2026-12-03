<p align="center"><img src="assets/logo.png" width="96" alt="CWM 图标"></p>
<h1 align="center">Cronox Wallpaper Manager</h1>
<p align="center">为 ROG Cronox GR801 幻世神机箱小屏打造的视频壁纸管理与自动轮播工具。</p>
<p align="center"><a href="https://github.com/ZhangSanbaoo/CronoxWallpaperManager/releases"><img src="https://img.shields.io/github/v/release/ZhangSanbaoo/CronoxWallpaperManager?include_prereleases&label=release" alt="版本"></a> <img src="https://img.shields.io/badge/Windows-x64-blue" alt="Windows x64"> <img src="https://img.shields.io/badge/.NET-8-512BD4" alt=".NET 8"> <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT"></a></p>
<p align="center"><a href="README.md">English</a> · 简体中文</p>

> 非官方社区项目。v0.1.5 为早期公开测试版，面向 GR801 与 CyberView Portal 1.0.5；其他设备、固件及官方软件版本尚未验证。

![main-zh](C:\Users\ZhangSanbao\Desktop\CronoxWallpaperManager-v0.1.5-GitHub\assets\screenshots\main-zh.png)

## 功能

- 导入视频壁纸或关联已有目录，支持搜索、预览及显示名称修改，不删除原视频。
- 多个独立播放列表，可调整顺序，单独选择轮播列表。支持 Ctrl/Shift 多选。
- 顺序与随机轮播，顺序模式显示下一张壁纸。
- 本地 FFmpeg 转换、有效缓存复用、批量转换、进度及取消操作。
- 恢复上次播放状态、系统托盘、可选开机自启及 CyberView 自动连接和模式切换。
- 深色界面、简体中文与英文即时切换。

![settings-zh](C:\Users\ZhangSanbao\Desktop\CronoxWallpaperManager-v0.1.5-GitHub\assets\screenshots\settings-zh.png)

## 下载与运行要求

从 [Releases](https://github.com/ZhangSanbaoo/CronoxWallpaperManager/releases) 下载 Windows x64 压缩包，完整解压到可信且可写的目录，不要直接在压缩包内运行 EXE。

- Windows x64、ROG Cronox GR801 小屏及已安装的 CyberView Portal 1.0.5。
- FFmpeg 和 FFprobe：从 [FFmpeg 官网下载页](https://ffmpeg.org/download.html) 获取，将可信的 `ffmpeg.exe` 和 `ffprobe.exe` 放入软件 `tools/` 目录，或添加到 PATH。程序亦可搜索 CyberView 安装目录。例如执行 `winget install --id Gyan.FFmpeg --exact` 安装。
- 管理员权限：启动 CWM 时会请求提升权限。独立运行发行版无需另行安装 .NET SDK。

本项目不分发 CyberView 或 FFmpeg 二进制文件。

## 快速使用

1. 启动 `CronoxWallpaperManager.exe` 并确认 UAC，点击「启动 CyberView」并连接本机兼容（调试）模式。若普通模式已经运行，可开启设置中的自动切换，或完全退出官方软件（包括托盘）。
2. 导入视频或关联目录，选中视频并使用默认本地 FFmpeg 提前转换。单选视频后点击「立即应用」。
3. 新建播放列表，在全部壁纸中选中视频并加入当前列表，再切换至当前列表视图调整顺序或移出成员。
4. 在自动轮播区域选择轮播列表、切换间隔与顺序／随机模式，开始轮播。设置可在重启后恢复壁纸、列表、模式与轮播状态。

## 开机启动与兼容模式

在设置中启用开机自动启动，将注册以最高权限运行的 Windows 登录计划任务。可选择启动时最小化至托盘。开启自动连接、自动启动及自动切换后，CWM 可关闭普通模式 CyberView 并以本机调试模式重新启动；若正常退出失败，可能终止已验证身份的官方进程，因此可能中断官方任务。CWM 不修改华硕计划任务。移动或删除软件前，请先关闭 CWM 开机自启。

## 转换与安全说明

默认本地转换居中裁剪至 1440×346，H.264 High / Level 3.2、yuv420p、无音轨，最高 60 FPS，输出上限 20 MiB；输入与输出均进行解码验证。华硕原生转换为实验功能，仍可能报错且无法保证取消正在运行的官方任务。取消 USB 传输也可能仅停止 CWM 等待。遇到保护提示请彻底退出并重启 CyberView，不要绕过未完成任务保护。

软件通过 `127.0.0.1:9222` 的 Electron CDP 接口通信，该接口没有身份认证。不要对外暴露或转发端口；仅在可信电脑上使用可信 FFmpeg 工具（子进程可能继承管理员权限）。不要同时使用官方软件转换视频。API 成功不代表小屏实际显示成功。如果官方壁纸也黑屏，请停止传输、检查官方软件；必要时正常关机、彻底断电后重新开机。此前黑屏的底层原因尚未确定。

## 数据保存与更新

便携目录包含 `config.json`、`wallpapers/`、`cache/`、`logs/` 及可选 `tools/`。更新前备份，关闭两个软件后迁移配置、壁纸及确认有效的缓存，并保留外部关联路径。无效或缺失缓存重新转换。删除库记录不会删除原视频，移出播放列表不会删除库记录。

## 源码构建

安装 .NET 8 SDK，克隆仓库后运行 `build.cmd`，输出在 `dist/CronoxWallpaperManager/`。GitHub Actions 也可生成 Windows 构建产物。更新及验证记录见 [CHANGELOG.md](CHANGELOG.md)。

## 反馈与开源协议

通过 [GitHub Issues](https://github.com/ZhangSanbaoo/CronoxWallpaperManager/issues) 提交可复现问题，附上软件版本、CyberView 版本及脱敏日志。请勿公开个人路径、私人媒体或凭据。安全问题见 [SECURITY.md](SECURITY.md)。

作者：**张三包（Zhang Sanbao）**。源码采用 [MIT](LICENSE) 协议，第三方说明见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。本项目与 ASUS / ROG 无隶属关系，未经其官方背书。
