$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /target:winexe "/win32icon:$PSScriptRoot\Earritating.ico" /optimize+ "/out:$PSScriptRoot\Earritating.exe" "/reference:$fx\WPF\UIAutomationClient.dll" "/reference:$fx\WPF\UIAutomationTypes.dll" "/reference:$fx\WPF\WindowsBase.dll" "$PSScriptRoot\Mixer.cs" "$PSScriptRoot\Audio.cs" "$PSScriptRoot\Levels.cs" "$PSScriptRoot\Gallery.cs"
if ($LASTEXITCODE) {throw 'Compilation failed'}
