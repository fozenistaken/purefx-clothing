param([ValidateSet('5.4', '5.5')][string]$Line = '5.4')
$ErrorActionPreference = 'Stop'

# One Lua per FiveM runtime. 5.4: FiveM for GTA V Legacy runs Lua 5.4, and 5.4.8 is its newest release.
# 5.5: FiveM for GTA V Enhanced runs Lua 5.5 since its December 3, 2026 patch (citizenfx/rfc discussion 669), and
# 5.5.1 is its newest release. Hashes from https://www.lua.org/ftp/.
$known = @{
    '5.4' = @{ version = '5.4.8'; hash = '4f18ddae154e793e46eeab727c59ef1c0c0c2b744e7b94219710d76f530629ae'; exe = 'lua.exe' }
    '5.5' = @{ version = '5.5.1'; hash = '1c4b4068d67061f2a2231ad2b5422e77acea1487ea9890f6320af614f4373dce'; exe = 'lua55.exe' }
}
$version = $known[$Line].version
$hash = $known[$Line].hash

$root = Split-Path -Parent $PSScriptRoot
$third = Join-Path $root 'third_party'
$exe = Join-Path $third $known[$Line].exe
if (Test-Path $exe) { Write-Host "Lua ready: $exe"; return }

New-Item -ItemType Directory -Force -Path $third | Out-Null
$archive = Join-Path $third "lua-$version.tar.gz"
Invoke-WebRequest -UseBasicParsing "https://www.lua.org/ftp/lua-$version.tar.gz" -OutFile $archive
if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne $hash) { Remove-Item $archive; throw 'the Lua download has the wrong hash' }
& "$env:SystemRoot\System32\tar.exe" -xzf $archive -C $third
if ($LASTEXITCODE -ne 0) { throw 'unpacking Lua failed' }

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) { throw 'Visual Studio C++ build tools not found' }
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ build tools not found' }
$src = Join-Path $third "lua-$version\src"
$sources = Get-ChildItem $src -Filter *.c | Where-Object { $_.Name -ne 'luac.c' } | ForEach-Object { $_.Name }
$build = Join-Path $src 'build.cmd'
Set-Content -Encoding ascii $build @"
@call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
@cd /d "$src"
@cl /nologo /O2 /MT /Fe:"$exe" $($sources -join ' ') >nul
"@
& $env:ComSpec /c $build
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $exe)) { throw 'building Lua failed' }
Write-Host "Lua ready: $exe"
