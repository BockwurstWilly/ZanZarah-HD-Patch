# Builds the ZanZarah HD Patch: out\version.dll (in-memory patch, MSVC x86, static runtime), the sound files, launcher and setup.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'out'
$obj = Join-Path $out 'obj'
New-Item -ItemType Directory -Force $obj | Out-Null

$vcvars = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars32.bat'
if (-not (Test-Path $vcvars)) { throw 'Visual Studio Build Tools with "Desktop development with C++" not found' }
cmd /c "call `"$vcvars`" >nul 2>nul && cd /d `"$obj`" && rc /nologo /fo zzhd.res `"$src\asi\zzhd.rc`" && cl /nologo /W3 /WX /O2 /LD /GS- /MT `"$src\asi\zzhd.c`" zzhd.res /link /DEF:`"$src\asi\zzhd.def`" user32.lib gdi32.lib kernel32.lib /OUT:..\version.dll"
if ($LASTEXITCODE -ne 0) { throw "version.dll failed (exit $LASTEXITCODE)" }
Get-Item "$out\version.dll" | Select-Object Name, Length

# Sound: DSOAL + OpenAL Soft, unchanged binaries of github.com/kcat/dsoal (release latest-master of 2026-12-23, r699).
# They are not part of this repository; unpack DSOAL.zip to tools\dl\dsoal-2026-12-23\y. -> out\ZanZarahHD
$dsoal = Join-Path $PSScriptRoot 'tools\dl\dsoal-2026-12-23\y\DSOAL+HRTF'
$snd = Join-Path $out 'ZanZarahHD'
$hash = @{ 'dsound.dll' = 'fac5b8bd8c6ec3ce66aa6852776a727262eeb46bf5e7bc478159773b6bbcd7ed'; 'dsoal-aldrv.dll' = '8dbe71bb106b105b7f6409a27fb017de3f6d3f6bb56dbd5c2e8342b3fd10ff1f' }
if (Test-Path $snd) { Remove-Item $snd -Recurse -Force }
New-Item -ItemType Directory -Force "$snd\Licenses" | Out-Null
foreach ($f in $hash.Keys) {
    if ((Get-FileHash "$dsoal\Win32\$f" -Algorithm SHA256).Hash -ne $hash[$f]) { throw "$f is not the expected DSOAL build" }
    Copy-Item "$dsoal\Win32\$f" $snd
}
Copy-Item "$PSScriptRoot\payload\game\ZanZarahHD\*.ini" $snd
Copy-Item "$dsoal\Documentation\*License*.txt", "$dsoal\Documentation\*-Version.txt" "$snd\Licenses"
Get-ChildItem $snd -File | Select-Object Name, Length

& "$PSScriptRoot\build-apps.ps1"
