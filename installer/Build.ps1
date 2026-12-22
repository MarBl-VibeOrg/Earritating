param(
    [Parameter(Mandatory)][string]$WixTools,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '1.0.1'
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
    $binary = Join-Path $root 'Earritating.exe'
    Add-Type -AssemblyName System.Drawing
    $icon = [Drawing.Icon]::ExtractAssociatedIcon($binary)
    if (!$icon) {throw 'Missing application icon'}
    try {
        $bitmap = $icon.ToBitmap()
        try {
            $sample = $bitmap.GetPixel([int]($bitmap.Width / 2), [int]($bitmap.Height / 8))
            if ($sample.R -ne 87 -or $sample.G -ne 69 -or $sample.B -ne 204) {
                throw 'Expected the purple waveform icon in the executable'
            }
        } finally { $bitmap.Dispose() }
    } finally { $icon.Dispose() }
    $actual = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary).FileVersion
    if ($actual -ne "$Version.0") {throw 'MSI and application versions must match'}
    # Stable for rebuilds of the same release. Each new three-part version gets a new product code.
    $parts = $Version.Split('.')
    $productCode = '97C4B145-BD64-47CC-B394-{0:X4}{1:X4}{2:X4}' -f [int]$parts[0],[int]$parts[1],[int]$parts[2]
    & "$tools\candle.exe" "-dProductCode=$productCode" -nologo -arch x64 "-dAppVersion=$Version" -out "$build\Earritating.wixobj" .\installer\Earritating.wxs
    if ($LASTEXITCODE) {throw 'WiX compilation failed'}
    & "$tools\light.exe" -nologo -ext "$tools\WixUIExtension.dll" -spdb -out "$build\Earritating-$Version-x64.msi" "$build\Earritating.wixobj"
    if ($LASTEXITCODE) {throw 'MSI linking failed'}
} finally {Pop-Location}
