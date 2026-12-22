$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /target:winexe /optimize+ "/out:$PSScriptRoot\SpeakerProbe.exe" "/reference:$fx\WPF\UIAutomationClient.dll" "/reference:$fx\WPF\UIAutomationTypes.dll" "/reference:$fx\WPF\WindowsBase.dll" "$PSScriptRoot\SpeakerProbe.cs"
if ($LASTEXITCODE) {throw 'Compilation failed'}
