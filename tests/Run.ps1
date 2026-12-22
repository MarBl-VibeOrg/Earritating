$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /main:SettingsTest "/out:$PSScriptRoot\SettingsTest.exe" "/reference:$fx\WPF\UIAutomationClient.dll" "/reference:$fx\WPF\UIAutomationTypes.dll" "/reference:$fx\WPF\WindowsBase.dll" "$root\Mixer.cs" "$root\Audio.cs" "$root\Levels.cs" "$root\Gallery.cs" "$PSScriptRoot\SettingsTest.cs" "$PSScriptRoot\RegressionTests.cs"
if ($LASTEXITCODE) {throw 'Compilation failed'}
& "$PSScriptRoot\SettingsTest.exe"
if ($LASTEXITCODE) {throw 'Settings tests failed'}
