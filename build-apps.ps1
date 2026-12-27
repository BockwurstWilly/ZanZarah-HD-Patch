# Builds out\launcher\ZanZarahHD.exe and out\setup\ZanZarahHD_Setup.exe with everything inside (C# 5, .NET Framework 4,
# no game artwork). Needs out\version.dll and out\ZanZarahHD from build.ps1, which calls this script.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src\launcher'; $out = Join-Path $PSScriptRoot 'out\launcher'
New-Item -ItemType Directory -Force $out | Out-Null
$csc = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
if (-not (Test-Path $csc)) { throw 'csc.exe (Roslyn) of the Visual Studio Build Tools not found' }

# own icon, drawn by a small program
& $csc /nologo /langversion:5 /warnaserror+ "/reference:$fw\System.Drawing.dll" "/out:$out\IconMaker.exe" "$PSScriptRoot\src\ui\icon\IconMaker.cs"
if ($LASTEXITCODE) { throw 'icon maker failed' }
& "$out\IconMaker.exe" "$out\launcher.ico"
if ($LASTEXITCODE) { throw 'icon failed' }

$refs = 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Web.Extensions', 'Microsoft.CSharp' | ForEach-Object { "/reference:$fw\$_.dll" }
$shared = (Get-ChildItem "$PSScriptRoot\src\common\*.cs", "$PSScriptRoot\src\ui\*.cs").FullName
$common = '/nologo', '/target:winexe', '/optimize+', '/langversion:5', '/warnaserror+', '/platform:anycpu', '/codepage:65001', '/utf8output', "/win32manifest:$PSScriptRoot\src\ui\app.manifest", "/win32icon:$out\launcher.ico"
$files = (Get-ChildItem "$src\*.cs").FullName + $shared
& $csc @common "/resource:$PSScriptRoot\src\ui\res\labs.png,labs.png" "/out:$out\ZanZarahHD.exe" @refs @files
if ($LASTEXITCODE) { throw 'launcher failed' }

# files for the game folder, compressed one by one into the setup
$set = Join-Path $PSScriptRoot 'out\setup'; $gz = "$set\gz"
if (Test-Path $gz) { Remove-Item $gz -Recurse -Force }
New-Item -ItemType Directory -Force $gz | Out-Null
$payload = [ordered]@{
    'ZanZarahHD.exe' = "$out\ZanZarahHD.exe"
    'System/version.dll' = "$PSScriptRoot\out\version.dll"
    'System/ZanZarahHD.ini' = "$PSScriptRoot\payload\game\ZanZarahHD.ini"
    'System/ZanZarahHD/Readme.txt' = "$PSScriptRoot\payload\Readme.txt"
    'System/ZanZarahHD/Licenses/THIRD-PARTY.txt' = "$PSScriptRoot\payload\THIRD-PARTY.txt"
    'System/ZanZarahHD/Licenses/HD-Patch-License.txt' = "$PSScriptRoot\LICENSE"
}
$snd = "$PSScriptRoot\out\ZanZarahHD"
Get-ChildItem $snd -Recurse -File | ForEach-Object { $payload['System/ZanZarahHD/' + $_.FullName.Substring($snd.Length + 1).Replace('\', '/')] = $_.FullName }
$version = (Get-Item "$out\ZanZarahHD.exe").VersionInfo.FileVersion
if ((Get-Item "$PSScriptRoot\out\version.dll").VersionInfo.FileVersion + '.0' -ne $version) { throw 'version.dll and launcher differ in version' }
$res = @(); $n = 0
foreach ($k in $payload.Keys) {
    $from = [IO.File]::OpenRead($payload[$k]); $to = [IO.File]::Create("$gz\$n")
    $z = New-Object IO.Compression.GZipStream $to, ([IO.Compression.CompressionLevel]::Optimal)
    $from.CopyTo($z); $z.Dispose(); $to.Dispose(); $from.Dispose()
    $res += "/resource:$gz\$n,payload/$k"; $n++
}
$files = (Get-ChildItem "$PSScriptRoot\src\setup\*.cs").FullName + $shared
# the setup does not use every control of the shared window code (CS0649: field never assigned)
& $csc @common /nowarn:649 "/out:$set\ZanZarahHD_Setup.exe" @refs @res @files
if ($LASTEXITCODE) { throw 'setup failed' }
if ((Get-Item "$set\ZanZarahHD_Setup.exe").VersionInfo.FileVersion -ne $version) { throw 'setup and launcher differ in version' }
Remove-Item $gz -Recurse -Force
Remove-Item "$out\IconMaker.exe", "$out\launcher.ico"
$sha = (Get-FileHash "$set\ZanZarahHD_Setup.exe" -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$set\ZanZarahHD_Setup.exe.sha256", "$sha  ZanZarahHD_Setup.exe`n")
Get-Item "$out\ZanZarahHD.exe", "$set\ZanZarahHD_Setup.exe" | Select-Object Name, Length

& "$PSScriptRoot\build-zip.ps1"
