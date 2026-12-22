param(
    [Parameter(Mandatory)][string]$WixTools,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '1.0.0'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tools = (Resolve-Path -LiteralPath $WixTools).Path
$build = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $build | Out-Null
Push-Location $root
try {
    & .\tests\Run.ps1
    & .\Build.ps1
    & "$tools\candle.exe" -nologo -arch x64 "-dAppVersion=$Version" -out "$build\Earritating.wixobj" .\installer\Earritating.wxs
    if ($LASTEXITCODE) {throw 'WiX compilation failed'}
    & "$tools\light.exe" -nologo -ext "$tools\WixUIExtension.dll" -spdb -out "$build\Earritating-$Version-x64.msi" "$build\Earritating.wixobj"
    if ($LASTEXITCODE) {throw 'MSI linking failed'}
} finally {Pop-Location}
