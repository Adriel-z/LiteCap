param(
    [string]$Region = "rounded-demo",
    [string]$Watermark = "wm-hidden",
    [string]$Output = "",
    [string]$Cli = ""
)
$ErrorActionPreference = "Stop"
if (-not $Cli) {
    $candidates = @(
        (Join-Path $PSScriptRoot "..\dist\LiteCap\LiteCap.Cli.exe"),
        (Join-Path $PSScriptRoot "..\src\LiteCap.Cli\bin\Debug\net8.0-windows\LiteCap.Cli.exe"),
        (Join-Path $PSScriptRoot "LiteCap.Cli.exe")
    )
    $Cli = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Cli) { throw "LiteCap.Cli.exe not found. Pass -Cli <path>." }
if (-not $Output) { $Output = Join-Path $PSScriptRoot "litecap-example.png" }
$json = & $Cli screenshot --region $Region --watermark $Watermark --format png --output $Output --json
if ($LASTEXITCODE -ne 0) { $json; throw "LiteCap.Cli screenshot failed (exit $LASTEXITCODE)" }
$result = $json | ConvertFrom-Json
$result | Format-List saved, path, format, width, height, hiddenEmbedded, bytes
if ($result.hiddenEmbedded) {
    Write-Host "`nHidden watermark check:" -ForegroundColor Cyan
    & $Cli extract-watermark $result.path --json
    if ($LASTEXITCODE -ne 0) { throw "extract-watermark failed" }
}
Write-Host "`nDone. File: $($result.path)"
