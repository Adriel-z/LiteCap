# LiteCap · 轻影截图录屏

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
[English](README.en.md) · 简体中文

LiteCap 是一套面向 Windows 的截图 / 录屏工具：原生 WinForms 界面、一键截图与录屏、全局热键、任意形状区域预设、文字 / 图案 / 时间 / 平铺 / 隐匿水印、原生分辨率多格式录制，以及供第三方调用的 CLI、本地 HTTP API 与 .NET 核心库。

> **清晰度默认值**：截图按区域物理像素逐像素捕获；录屏默认按区域的原生物理分辨率、目标 30 fps、H.264 CRF 18 录制，不缩放、不放大。录屏采用墙钟时间戳 + VFR，较慢硬件上实际帧率可能低于目标，但视频时长与真实时间保持一致。

## 下载与安装

- **最新版本**：v1.0.0 — [Gitee Releases](https://gitee.com/takiet/LiteCap/releases/tag/v1.0.0)
- **发布包**：`LiteCap-1.0.0-win-x64.zip`（Windows x64，内置 FFmpeg / ffprobe 与完整文档）
- **运行要求**：Windows 10 / 11 x64，已安装 .NET 8 Windows Desktop Runtime。发布包为框架依赖，不需要安装 .NET SDK。
- 解压后运行 `LiteCap.exe`；首次启动后默认在托盘运行。截图与录屏输出到 `图片\LiteCap\Screenshots` 和 `图片\LiteCap\Recordings`。

## 立即使用

| 操作 | 方式 |
|---|---|
| 一键截图 | 首页「一键截图」或全局热键 `F1` |
| 一键录屏 / 停止 | 首页「一键录屏」或 `F2`；录制中也可点击录制区域外的悬浮停止条，或使用托盘菜单 |
| 框选区域 | 首页「框选新区域」，或在「区域预设 → 新建预设」里先选形状（矩形 / 圆角矩形 / 椭圆 / 自由套索）再「屏幕框选」 |
| 切换 / 编辑水印 | 首页「水印」下拉框、「编辑水印」，或「水印预设」页；可叠加文字、时间、图案与隐匿水印 |
| 查看 / 更新 | 左侧 **设置** 可修改输出目录、格式、帧率、质量、倒计时与全局热键；**API 接入** 页显示 API Key、端点与示例 |

默认截图保存为 PNG 并复制到剪贴板；同一秒重名自动追加 `_2`、`_3`，跨进程自动命名以原子方式避让，不会互相覆盖。默认输出文件名为 `shot_yyyyMMdd_HHmmss.<ext>` 与 `rec_yyyyMMdd_HHmmss.<ext>`。

## 功能特性

- **界面与热键**：首页、区域预设、水印预设、设置、API 接入；系统托盘；单实例；关闭到托盘；可配置的全局截图 / 录屏热键与冲突回滚；截图倒计时；可选鼠标指针。
- **区域与形状**：矩形、圆角矩形、椭圆 / 圆形、自由套索形状；支持屏幕拖动框选、坐标编辑、多显示器物理像素坐标。
- **水印**：文字、实时时间水印、图片 / 图案、斜向平铺、隐匿水印；同一预设内多图层叠加与实时预览。
- **截图输出**：PNG / JPEG / BMP / TIFF / GIF / WebP / PDF；透明形状、底色合成、剪贴板 PNG + 兼容位图。
- **录屏输出**：MP4 / MKV / MOV（H.264）、WebM（VP9，支持透明）、GIF（支持透明）；CRF 12–35；目标 15 / 24 / 30 / 60 fps；可选鼠标指针。
- **隐匿水印**：PNG / BMP / TIFF 使用 RGB LSB + CRC；GIF 使用注释扩展；录屏写入 MP4 / MKV / MOV / WebM 容器 `comment` 元数据；CLI / API 可提取。
- **自动化与二次开发**：`LiteCap.Cli.exe` 命令行、仅绑定 `127.0.0.1` 的 HTTP JSON API（API Key 鉴权、CORS、明确错误码）、`LiteCap.Core.dll` .NET 库；三者共享同一份设置与预设。
- **离线可用**：发布包内置 FFmpeg 6.1.1（libx264 / libvpx-vp9 / libwebp / gif）与 ffprobe 5.1.0，不需要联网或外部服务；上传到本机 API 的数据不会离开本机。

### 输出格式能力

| 类型 | 格式 | 透明 | 隐匿水印 |
|---|---|---|---|
| 截图 | PNG / TIFF | 保留 | LSB |
| 截图 | BMP | 底色合成 | LSB |
| 截图 | GIF | 底色合成 | GIF 注释扩展 |
| 截图 | JPEG / WebP / PDF | 底色合成 | 不支持（结果会给出提示） |
| 录屏 | WebM / GIF | 保留 | 注释 / 容器元数据 |
| 录屏 | MP4 / MKV / MOV | 底色合成 | 容器 comment 元数据 |

H.264 4:2:0 与 VP9 4:2:0 需要偶数宽高：区域宽高为奇数时，录屏自动从右 / 下裁去 1 px 并报告实际输出尺寸（例如 301×201 → 300×200）；GIF 保留原始宽高。截图不受此影响。

## 仓库结构

```
src/LiteCap.Core/      核心类库：形状、水印、GDI 捕获、导出、FFmpeg 引擎、API 服务、设置
src/LiteCap.App/       WinForms 桌面程序（LiteCap.exe）
src/LiteCap.Cli/       命令行工具（LiteCap.Cli.exe）
tests/LiteCap.Tests/   无第三方依赖的控制台测试运行器（15 组）
assets/                程序图标与内置 Logo 水印
vendor/ffmpeg/         FFmpeg / ffprobe 的来源、GPL 许可与放置说明（二进制不提交到 Git）
docs/                  用户手册兼开发指南、测试与复核报告、验证日志
examples/              PowerShell、Python 调用示例
scripts/               资源生成、FFmpeg 获取、发布打包与快捷方式脚本
```

## 构建与测试

需要 .NET SDK 8 或更高版本（本项目使用 .NET SDK 11.0.100 编译，目标框架 `net8.0-windows`），Windows x64 环境。

```powershell
# 1. 获取 FFmpeg / ffprobe（二进制不提交到 Git；也可直接从 Release 包中取得）
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-ffmpeg.ps1

# 2. 构建源码
dotnet build .\src\LiteCap.Core\LiteCap.Core.csproj
dotnet build .\src\LiteCap.App\LiteCap.App.csproj
dotnet build .\src\LiteCap.Cli\LiteCap.Cli.csproj
dotnet build .\tests\LiteCap.Tests\LiteCap.Tests.csproj

# 3. 运行 15 组自动化测试（约 20 秒，会短暂捕获当前桌面并录制小区域）
.\tests\LiteCap.Tests\bin\Debug\net8.0-windows\LiteCap.Tests.exe

# 4. 重新生成发布目录、ZIP 与 SHA256SUMS
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

发布脚本输出 `dist\LiteCap\`、`dist\LiteCap-1.0.0-win-x64.zip` 与 `dist\SHA256SUMS.txt`。`dist\`、构建产物、本地 `.tools` / `.scratch` 与 FFmpeg 二进制均被 `.gitignore` 忽略。

## 文档与二次开发

- [用户手册兼开发指南](docs/用户手册与开发指南.md)：全部界面操作、格式矩阵、隐匿水印机制、设置字段、CLI 参数与退出码、HTTP API 端点与请求 / 响应示例、.NET Core 代码示例、构建与扩展方法。
- [测试与复核报告](docs/测试与复核报告.md)：15 组自动测试、31 项 GUI + API 集成检查、独立代码审查发现与逐项修复记录。
- CLI 帮助：`LiteCap.Cli.exe help`；API 接入页提供动态 API Key 与 curl 示例。

```powershell
# 截图（带 GIF/PNG/LSB 隐匿水印示例）
LiteCap.Cli.exe screenshot --region rounded-demo --watermark wm-hidden --output C:\shots\demo.png --json

# 录屏 10 秒，H.264 高保真
LiteCap.Cli.exe record --duration 10 --region primary --format mp4 --fps 30 --crf 18 --json

# 提取隐匿水印
LiteCap.Cli.exe extract-watermark C:\shots\demo.png --json
```

HTTP API 概览（默认 `http://127.0.0.1:37621`，API Key 鉴权；完整字段见手册）：

| 方法 | 路径 | 用途 |
|---|---|---|
| GET | `/api/v1/health` | 健康检查（无需 Key） |
| GET | `/api/v1/presets` | 获取区域、水印与默认配置 |
| POST | `/api/v1/screenshot` | 截图；支持保存 / 剪贴板 / `returnBase64` |
| POST | `/api/v1/recording/start` | 开始录屏；可指定 `durationSeconds` 自动停止 |
| GET | `/api/v1/recording/status` | 获取录制进度 / 状态 |
| POST | `/api/v1/recording/stop` | 停止并封装，返回实际文件路径 |
| POST | `/api/v1/watermark/extract` | 提取隐匿水印 |

## 已知边界与注意事项

- 录屏为**纯视频，不含音频 / 麦克风**；不包含编辑、滚动长截图或云上传。
- 捕获基于 GDI；DRM 保护内容、独占全屏游戏、部分 HDR / 硬件叠加层可能无法捕获或显示为黑色。
- 在较老 CPU 上（例如 1080p 全屏 + 平铺水印）实际帧率可能低于目标；VFR 时间线保持视频时长准确，缩小区域 / 降低帧率可提升平滑度。
- 隐匿水印是溯源辅助标识，不是加密或防篡改签名；有损压缩、缩放或重新封装可能将其移除。详细支持矩阵与限制见手册。
- 请只捕获你有权捕获的内容，并妥善保管 API Key（等同本机截图权限）。

## 许可证

本项目采用 **MITNC-1.0（MIT + NO CLAUDE License）**，SPDX：`LicenseRef-MITNC-1.0` — 见 [LICENSE](LICENSE)。它是基于 MIT 的 **source-available** 许可证，并非 OSI 认可的开源许可证：在保留 MIT 式宽松条款的同时，明确排除 Anthropic, PBC 及其关联方、代表其行事的个人，以及其爬虫、训练 / 评估管线、模型与产品；完整排除定义与条款以 `LICENSE` 原文为准。许可证原文来自 [the-shop/mitnc](https://github.com/the-shop/mitnc)。

随发布包分发的 **FFmpeg / ffprobe 二进制** 采用各自的 GPL v3 许可（独立进程调用，不改变本项目的许可）；来源、构建信息与再分发说明见 [vendor/ffmpeg/README.txt](vendor/ffmpeg/README.txt) 和 [vendor/ffmpeg/LICENSE.txt](vendor/ffmpeg/LICENSE.txt)。.NET 及其桌面运行时归 Microsoft 所有，适用其各自许可。
