# LiteCap — Windows Screenshot & Screen Recorder

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
English · [简体中文](README.md)

LiteCap is a Windows screenshot and screen-recording toolkit: a native WinForms app with one-click capture/recording, global hotkeys, preset regions in arbitrary shapes, text/image/time/tiled/hidden watermarks, native-resolution recording in multiple formats, plus a CLI, a loopback-only HTTP JSON API and a .NET core library for automation and secondary development.

> **Quality defaults**: screenshots capture the region pixel-for-pixel. Recordings default to the region's **native physical resolution**, target 30 fps and H.264 CRF 18, with no upscaling. Recording uses wall-clock timestamps and VFR: on slower hardware the actual frame rate may be below target, while the timeline stays true to real elapsed time.

## Download & Install

- **Latest release**: v1.0.0 — [Gitee Releases](https://gitee.com/takiet/LiteCap/releases/tag/v1.0.0)
- **Package**: `LiteCap-1.0.0-win-x64.zip` (Windows x64; bundles FFmpeg / ffprobe and full documentation)
- **Requirements**: Windows 10 / 11 x64 with the .NET 8 Windows Desktop Runtime installed. The package is framework-dependent; no .NET SDK needed to run it.
- Unzip and run `LiteCap.exe`. After launch LiteCap lives in the notification area. Captures go to `Pictures\LiteCap\Screenshots` and `Pictures\LiteCap\Recordings` by default.

## Quick Start

| Action | How |
|---|---|
| One-click screenshot | Home → **Screenshot**, or global hotkey `F1` |
| One-click recording / stop | Home → **Record**, or `F2`; you can also click the floating Stop pill outside the capture region or use the tray menu |
| Pick a region | Home → **Pick new region**, or **Region presets → New preset**, choose Rectangle / Rounded rectangle / Ellipse / Freeform lasso, then **Pick on screen** |
| Switch / edit watermark | Home watermark dropdown, **Edit watermark**, or the **Watermark presets** page; stack text, time, image and hidden watermarks |
| Settings & automation | **Settings** for output folder, formats, fps, quality, countdown and hotkeys; **API** page for the key, endpoints and examples |

Screenshots are saved as PNG and copied to the clipboard by default. Same-second filename conflicts automatically get `_2`, `_3`, and auto-named outputs from concurrent processes use atomic collision avoidance so they never overwrite one another. Default names are `shot_yyyyMMdd_HHmmss.<ext>` and `rec_yyyyMMdd_HHmmss.<ext>`.

## Features

- **UI & hotkeys**: Home, Region presets, Watermark presets, Settings, API pages; tray icon; single instance; close to tray; configurable global screenshot / recording hotkeys with conflict rollback; countdown; optional mouse cursor.
- **Regions & shapes**: rectangle, rounded rectangle, ellipse / circle and freeform lasso; on-screen drag selection, numeric editing and virtual-desktop physical-pixel coordinates.
- **Watermarks**: text, live time, image/pattern, diagonal tiling and hidden watermarks; multiple layers per preset with live preview.
- **Screenshots**: PNG / JPEG / BMP / TIFF / GIF / WebP / PDF; transparent shape masks, matte compositing, clipboard as PNG plus a compatible bitmap.
- **Recordings**: MP4 / MKV / MOV (H.264), WebM (VP9 with alpha), GIF (animated, with alpha); CRF 12–35; target 15 / 24 / 30 / 60 fps; optional cursor.
- **Hidden watermark**: RGB LSB + CRC32 for PNG / BMP / TIFF; GIF comment extension; container `comment` metadata for MP4 / MKV / MOV / WebM; extraction via CLI / API.
- **Automation**: `LiteCap.Cli.exe`, a local HTTP JSON API bound to `127.0.0.1` (API-key auth, CORS, explicit error codes) and the `LiteCap.Core.dll` .NET library — all share settings and presets.
- **Works offline**: the release bundles FFmpeg 6.1.1 (libx264 / libvpx-vp9 / libwebp / gif) and ffprobe 5.1.0; no network or external service is required, and API requests stay on the local machine.

### Output format capabilities

| Kind | Format | Transparency | Hidden watermark |
|---|---|---|---|
| Screenshot | PNG / TIFF | preserved | LSB |
| Screenshot | BMP | composited on matte | LSB |
| Screenshot | GIF | composited on matte | GIF comment extension |
| Screenshot | JPEG / WebP / PDF | composited on matte | not supported (the result includes a note) |
| Recording | WebM / GIF | preserved | comment / container metadata |
| Recording | MP4 / MKV / MOV | composited on matte | container `comment` metadata |

H.264 4:2:0 and VP9 4:2:0 need even dimensions: if a region has an odd width or height, recording crops one pixel from the right / bottom and reports the actual output size (e.g. 301×201 → 300×200). GIF keeps its original dimensions. Screenshots are unaffected.

## Repository Layout

```
src/LiteCap.Core/      core library: shapes, watermarks, GDI capture, exporters, FFmpeg engine, API server, settings
src/LiteCap.App/       WinForms desktop application (LiteCap.exe)
src/LiteCap.Cli/       command-line tool (LiteCap.Cli.exe)
tests/LiteCap.Tests/   dependency-free console test runner (15 groups)
assets/                app icon and built-in logo watermark
vendor/ffmpeg/         FFmpeg / ffprobe provenance, GPL license and placement notes (binaries are not committed to Git)
docs/                  user & developer manual, test & review report, verification logs
examples/              PowerShell and Python integration examples
scripts/               asset generation, FFmpeg fetch, release packaging and shortcuts
```

## Build & Test

Requires the .NET SDK 8 or newer (this project is built with .NET SDK 11.0.100, targeting `net8.0-windows`) on Windows x64.

```powershell
# 1. Fetch FFmpeg / ffprobe (binaries are not committed; they are also in the release zip)
powershell -ExecutionPolicy Bypass -File .\scripts\fetch-ffmpeg.ps1

# 2. Build the source
dotnet build .\src\LiteCap.Core\LiteCap.Core.csproj
dotnet build .\src\LiteCap.App\LiteCap.App.csproj
dotnet build .\src\LiteCap.Cli\LiteCap.Cli.csproj
dotnet build .\tests\LiteCap.Tests\LiteCap.Tests.csproj

# 3. Run 15 automated test groups (~20 s; briefly captures the desktop and records small regions)
.\tests\LiteCap.Tests\bin\Debug\net8.0-windows\LiteCap.Tests.exe

# 4. Rebuild the release directory, ZIP and SHA256SUMS
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

The release script writes `dist\LiteCap\`, `dist\LiteCap-1.0.0-win-x64.zip` and `dist\SHA256SUMS.txt`. `dist\`, build outputs, local `.tools` / `.scratch` and FFmpeg binaries are ignored by `.gitignore`.

## Documentation & Secondary Development

- [User Manual & Developer Guide (Chinese)](docs/用户手册与开发指南.md): full UI instructions, format matrix, hidden-watermark internals, settings schema, CLI options and exit codes, HTTP API endpoints and request/response examples, .NET samples, build and extension guidance.
- [Test & Review Report (Chinese)](docs/测试与复核报告.md): 15 automated test groups, 31 GUI + API integration checks and every independent-review finding with its fix.
- CLI help: run `LiteCap.Cli.exe help`. The API page shows the current API key and a generated curl sample.

```powershell
# Screenshot with hidden watermark in a lossless PNG
LiteCap.Cli.exe screenshot --region rounded-demo --watermark wm-hidden --output C:\shots\demo.png --json

# Record 10 seconds using native-resolution H.264
LiteCap.Cli.exe record --duration 10 --region primary --format mp4 --fps 30 --crf 18 --json

# Extract the hidden watermark from a file
LiteCap.Cli.exe extract-watermark C:\shots\demo.png --json
```

HTTP API overview (default `http://127.0.0.1:37621`, API-key auth; see the manual for every field):

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/v1/health` | Health check (no key required) |
| GET | `/api/v1/presets` | Regions, watermarks and defaults |
| POST | `/api/v1/screenshot` | Capture; save / clipboard / `returnBase64` |
| POST | `/api/v1/recording/start` | Start recording; optional `durationSeconds` auto-stop |
| GET | `/api/v1/recording/status` | Recording progress / state |
| POST | `/api/v1/recording/stop` | Stop and finalize; returns the actual file path |
| POST | `/api/v1/watermark/extract` | Extract a hidden watermark |

## Known Boundaries

- Recording is **video-only** (no system audio or microphone). Editing, scrolling capture and cloud upload are not included.
- Capture uses GDI. DRM-protected content, exclusive full-screen games and some HDR / hardware overlays may not be captured or may appear black.
- On older CPUs (e.g. 1080p full-screen with a tiling watermark) actual frame rate may be below target. The VFR timeline stays accurate; a smaller region or lower target frame rate makes motion smoother.
- Hidden watermarks are provenance aids, **not encryption or tamper-proof signatures**. Lossy compression, resizing or remuxing may remove them. See the manual for the full support matrix.
- Only capture content you are authorized to capture, and protect the API key — it grants local screenshot capability.

## License

This project is licensed under **MITNC-1.0 (MIT + NO CLAUDE License)**, SPDX `LicenseRef-MITNC-1.0` — see [LICENSE](LICENSE). It is a **source-available** license derived from MIT, **not an OSI-approved open-source license**: it keeps MIT-style permissive terms while excluding Anthropic, PBC, its affiliates, personnel acting on its behalf, and its crawlers, training/evaluation pipelines, models and products. The full definition and terms in `LICENSE` control. The license text comes from [the-shop/mitnc](https://github.com/the-shop/mitnc).

The bundled **FFmpeg / ffprobe binaries** remain under their own GPL v3 terms (invoked as separate processes and not changing this project's license). Provenance, build details and redistribution notes are in [vendor/ffmpeg/README.txt](vendor/ffmpeg/README.txt) and [vendor/ffmpeg/LICENSE.txt](vendor/ffmpeg/LICENSE.txt). .NET and its desktop runtime are owned by Microsoft and governed by their respective licenses.
