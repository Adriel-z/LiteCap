$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$distRoot = Join-Path $root 'dist'
$dist = Join-Path $distRoot 'LiteCap'
$dotnet = Join-Path $env:LOCALAPPDATA 'Programs\dotnet11\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'dotnet SDK not found.' }
    $dotnet = $cmd.Source
}
New-Item -ItemType Directory -Force -Path $distRoot | Out-Null
if (-not ([IO.Path]::GetFullPath($dist)).StartsWith([IO.Path]::GetFullPath($distRoot) + [IO.Path]::DirectorySeparatorChar)) {
    throw 'Refusing to clean an unexpected dist path.'
}
if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }

Write-Host '== Publish LiteCap GUI (framework-dependent, win-x64) =='
& $dotnet publish (Join-Path $root 'src\LiteCap.App\LiteCap.App.csproj') -c Release -r win-x64 --self-contained false `
    -p:DebugType=None -p:DebugSymbols=false -o $dist -v:minimal
if ($LASTEXITCODE -ne 0) { throw "App publish failed ($LASTEXITCODE)" }

Write-Host '== Publish LiteCap CLI =='
$tmp = Join-Path $root '.tools\publish-cli'
if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
& $dotnet publish (Join-Path $root 'src\LiteCap.Cli\LiteCap.Cli.csproj') -c Release -r win-x64 --self-contained false `
    -p:DebugType=None -p:DebugSymbols=false -o $tmp -v:minimal
if ($LASTEXITCODE -ne 0) { throw "CLI publish failed ($LASTEXITCODE)" }
foreach ($f in @('LiteCap.Cli.exe', 'LiteCap.Cli.dll', 'LiteCap.Cli.deps.json', 'LiteCap.Cli.runtimeconfig.json')) {
    Copy-Item -LiteralPath (Join-Path $tmp $f) -Destination (Join-Path $dist $f) -Force
}

# Extra material: examples, Readme, license.
$examples = Join-Path $dist 'examples'
if (Test-Path -LiteralPath $examples) { Remove-Item -LiteralPath $examples -Recurse -Force }
Copy-Item -LiteralPath (Join-Path $root 'examples') -Destination $examples -Recurse -Force
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination (Join-Path $dist 'README.md') -Force
Copy-Item -LiteralPath (Join-Path $root 'README.en.md') -Destination (Join-Path $dist 'README.en.md') -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $dist 'LICENSE') -Force

# Sanity checks for required runtime files.
foreach ($f in @('LiteCap.exe', 'LiteCap.dll', 'LiteCap.Core.dll', 'LiteCap.runtimeconfig.json', 'LiteCap.Cli.exe',
                 'ffmpeg\ffmpeg.exe', 'ffmpeg\ffprobe.exe', 'ffmpeg\LICENSE.txt', 'ffmpeg\README.txt',
                 'assets\litecap.ico', 'assets\logo.png', 'README.md', 'README.en.md', 'LICENSE', 'docs')) {
    if (-not (Test-Path -LiteralPath (Join-Path $dist $f))) { throw "Publish output is missing $f" }
}

$zip = Join-Path $distRoot 'LiteCap-1.0.0-win-x64.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
& tar.exe -a -c -f $zip -C $distRoot LiteCap
if ($LASTEXITCODE -ne 0) { throw "ZIP creation failed ($LASTEXITCODE)" }
Write-Host "Created $zip ($([math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1)) MB)"
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = "$hash  $([IO.Path]::GetFileName($zip))`n"
[IO.File]::WriteAllText((Join-Path $distRoot 'SHA256SUMS.txt'), $sums, (New-Object Text.UTF8Encoding($false)))
Write-Host "SHA256: $hash"

Write-Host 'Publish complete.'
