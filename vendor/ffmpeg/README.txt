LiteCap bundled FFmpeg binaries
================================

ffmpeg.exe
  Version: 6.1.1-essentials_build-www.gyan.dev (Windows x64, GPL build)
  Provider: gyan.dev FFmpeg builds — https://www.gyan.dev/ffmpeg/builds/
  Obtained through the ffmpeg-static release mirror:
    https://github.com/eugeneware/ffmpeg-static/releases/download/b6.1.1/ffmpeg-win32-x64.gz
  License: GNU General Public License version 3 (see LICENSE.txt in this folder).
  Enabled components relevant to LiteCap: libx264, libvpx / libvpx-vp9, libwebp, GIF encoder/muxer.

ffprobe.exe
  Version: 5.1.0 (gyan.dev essentials build, Windows x64)
  Provider: gyan.dev FFmpeg builds, packaged by @ffprobe-installer
  Obtained through:
    https://registry.npmjs.org/@ffprobe-installer/win32-x64/-/win32-x64-5.1.0.tgz
  License: GNU General Public License version 3 (see LICENSE.txt).

Source code
  FFmpeg: https://git.ffmpeg.org/ffmpeg.git (tags n6.1.1 / n5.1)
  The exact build configuration of ffmpeg.exe can be printed with:
    ffmpeg.exe -version
  It includes --enable-gpl --enable-version3 --enable-libx264 --enable-libvpx
  --enable-libwebp and other flags shown by that command.

Redistribution note
  FFmpeg is a separate program invoked by LiteCap as a child process; LiteCap's own
  source is not linked against FFmpeg libraries. If you redistribute the binaries,
  keep this README and LICENSE.txt together with them and comply with GPL v3,
  including providing the corresponding source (or a written offer / link to it).
