param(
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$vendor = Join-Path $root 'vendor\ffmpeg'
New-Item -ItemType Directory -Force -Path $vendor | Out-Null
$ffmpeg = Join-Path $vendor 'ffmpeg.exe'
$ffprobe = Join-Path $vendor 'ffprobe.exe'
$expected = @{
    'ffmpeg.exe' = '04E1307997530F9CF2FE35CBA2CA7E8875CA91DA02F89D6C7243DF819C94AD00'
    'ffprobe.exe' = 'F28C4751E7367205267025AAF0FCFC921E34D9B7EDAA46BD9C8ABAF367FC9051'
}
if (-not $Force -and (Test-Path -LiteralPath $ffmpeg) -and (Test-Path -LiteralPath $ffprobe)) {
    $ok = ((Get-FileHash -LiteralPath $ffmpeg -Algorithm SHA256).Hash -eq $expected['ffmpeg.exe']) -and
          ((Get-FileHash -LiteralPath $ffprobe -Algorithm SHA256).Hash -eq $expected['ffprobe.exe'])
    if ($ok) { Write-Host 'FFmpeg and ffprobe are already present with the expected SHA256 hashes.'; exit 0 }
    Write-Host 'Existing FFmpeg binaries differ from the pinned hashes; re-fetching.'
}

$tmp = Join-Path $root '.tools\ffmpeg-fetch'
if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$ffgz = Join-Path $tmp 'ffmpeg-win32-x64.gz'
$probeTgz = Join-Path $tmp 'ffprobe-win32-x64.tgz'
$ffUrl = 'https://github.com/eugeneware/ffmpeg-static/releases/download/b6.1.1/ffmpeg-win32-x64.gz'
$probeUrl = 'https://registry.npmjs.org/@ffprobe-installer/win32-x64/-/win32-x64-5.1.0.tgz'
Write-Host 'Downloading FFmpeg 6.1.1 (libx264 / libvpx-vp9 / libwebp / gif)...'
& curl.exe -L --fail --retry 3 --connect-timeout 30 -sS -o $ffgz $ffUrl
if ($LASTEXITCODE -ne 0) { throw "FFmpeg download failed ($LASTEXITCODE)" }
Write-Host 'Downloading ffprobe 5.1.0...'
& curl.exe -L --fail --retry 3 --connect-timeout 30 -sS -o $probeTgz $probeUrl
if ($LASTEXITCODE -ne 0) { throw "ffprobe download failed ($LASTEXITCODE)" }

$tmpFfmpeg = Join-Path $tmp 'ffmpeg.exe'
$inputStream = [IO.File]::OpenRead($ffgz)
$outputStream = [IO.File]::Create($tmpFfmpeg)
$gzip = New-Object IO.Compression.GZipStream($inputStream, [IO.Compression.CompressionMode]::Decompress)
try { $gzip.CopyTo($outputStream) } finally { $gzip.Dispose(); $outputStream.Dispose(); $inputStream.Dispose() }

$probeDir = Join-Path $tmp 'probe-pkg'
New-Item -ItemType Directory -Force -Path $probeDir | Out-Null
& tar.exe -xf $probeTgz -C $probeDir
if ($LASTEXITCODE -ne 0) { throw "ffprobe archive extraction failed ($LASTEXITCODE)" }
$foundProbe = Get-ChildItem -LiteralPath $probeDir -Recurse -Filter 'ffprobe.exe' -File | Select-Object -First 1
if (-not $foundProbe) { throw 'ffprobe.exe not found inside the downloaded package.' }

if ((Get-FileHash -LiteralPath $tmpFfmpeg -Algorithm SHA256).Hash -ne $expected['ffmpeg.exe']) { throw 'ffmpeg.exe SHA256 does not match the pinned hash.' }
if ((Get-FileHash -LiteralPath $foundProbe.FullName -Algorithm SHA256).Hash -ne $expected['ffprobe.exe']) { throw 'ffprobe.exe SHA256 does not match the pinned hash.' }
Copy-Item -LiteralPath $tmpFfmpeg -Destination $ffmpeg -Force
Copy-Item -LiteralPath $foundProbe.FullName -Destination $ffprobe -Force
& $ffmpeg -version | Select-Object -First 3
Write-Host 'FFmpeg and ffprobe are ready in vendor\ffmpeg\. See README.txt and LICENSE.txt there for provenance and GPL v3 terms.'
