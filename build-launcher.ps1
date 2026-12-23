# Builds the launcher draft "fairylight": out\launcher-fairylight\ZanZarahHD.exe (C# 5, .NET Framework 4, one file, no game artwork inside).
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src\launcher-fairylight'; $out = Join-Path $PSScriptRoot 'out\launcher-fairylight'
New-Item -ItemType Directory -Force $out | Out-Null
$csc = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
if (-not (Test-Path $csc)) { throw 'csc.exe (Roslyn) of the Visual Studio Build Tools not found' }

# own icon, drawn by a small program
& $csc /nologo /langversion:5 /warnaserror+ "/reference:$fw\System.Drawing.dll" "/out:$out\IconMaker.exe" "$src\icon\IconMaker.cs"
if ($LASTEXITCODE) { throw 'icon maker failed' }
& "$out\IconMaker.exe" "$out\launcher.ico"
if ($LASTEXITCODE) { throw 'icon failed' }

$refs = 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions', 'Microsoft.CSharp' | ForEach-Object { "/reference:$fw\$_.dll" }
$files = (Get-ChildItem "$src\*.cs").FullName + "$PSScriptRoot\src\common\GameCfg.cs"
& $csc /nologo /target:winexe /optimize+ /langversion:5 /warnaserror+ /platform:anycpu /codepage:65001 /utf8output "/win32manifest:$src\app.manifest" "/win32icon:$out\launcher.ico" "/resource:$src\res\labs.png,labs.png" "/out:$out\ZanZarahHD.exe" @refs @files
if ($LASTEXITCODE) { throw 'launcher failed' }
Remove-Item "$out\IconMaker.exe", "$out\launcher.ico"
Get-Item "$out\ZanZarahHD.exe" | Select-Object Name, Length
