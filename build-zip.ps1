# Builds out\setup\ZanZarahHD_Linux.zip: the patch without launcher and setup, to be unpacked into the game folder.
# Needs out\version.dll and out\ZanZarahHD from build.ps1; build-apps.ps1 calls this script.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
$zip = Join-Path $PSScriptRoot 'out\setup\ZanZarahHD_Linux.zip'; $linux = Join-Path $PSScriptRoot 'payload\linux'
$utf8 = New-Object Text.UTF8Encoding $false

# the explained settings must be the ones of the setup
function Get-Setting([string]$file) { $s = ''; foreach ($l in [IO.File]::ReadAllLines($file, $utf8)) { if ($l -match '^\[') { $s = $l } elseif ($l -match '^[^;].*=') { "$s$l" } } }
if (Compare-Object @(Get-Setting "$linux\ZanZarahHD.ini") @(Get-Setting "$PSScriptRoot\payload\game\ZanZarahHD.ini")) { throw 'payload\linux\ZanZarahHD.ini has other settings than payload\game\ZanZarahHD.ini' }

$version = (Get-Item "$PSScriptRoot\out\version.dll").VersionInfo.FileVersion
$readme = [IO.File]::ReadAllText("$linux\ZanZarahHD_Linux.txt", $utf8).Replace('@VERSION@', $version)
$files = [ordered]@{
    'ZanZarahHD_Linux.txt' = $utf8.GetBytes($readme)
    'System/version.dll' = [IO.File]::ReadAllBytes("$PSScriptRoot\out\version.dll")
    'System/ZanZarahHD.ini' = [IO.File]::ReadAllBytes("$linux\ZanZarahHD.ini")
    'System/ZanZarahHD/Licenses/THIRD-PARTY.txt' = [IO.File]::ReadAllBytes("$PSScriptRoot\payload\THIRD-PARTY.txt")
    'System/ZanZarahHD/Licenses/HD-Patch-License.txt' = [IO.File]::ReadAllBytes("$PSScriptRoot\LICENSE")
}
$snd = "$PSScriptRoot\out\ZanZarahHD"
Get-ChildItem $snd -Recurse -File | ForEach-Object { $files['System/ZanZarahHD/' + $_.FullName.Substring($snd.Length + 1).Replace('\', '/')] = [IO.File]::ReadAllBytes($_.FullName) }

# entry by entry: forward slashes, which Compress-Archive of PowerShell 5 does not write
if (Test-Path $zip) { Remove-Item $zip }
$to = [IO.File]::Create($zip); $z = New-Object IO.Compression.ZipArchive $to, ([IO.Compression.ZipArchiveMode]::Create)
foreach ($k in $files.Keys) { $s = $z.CreateEntry($k, [IO.Compression.CompressionLevel]::Optimal).Open(); $s.Write($files[$k], 0, $files[$k].Length); $s.Dispose() }
$z.Dispose(); $to.Dispose()
Get-Item $zip | Select-Object Name, Length
