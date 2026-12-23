# Builds the ZanZarah HD Patch. Output so far: out\version.dll (in-memory patch, MSVC x86, static runtime).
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
