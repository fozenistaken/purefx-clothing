param(
    [switch]$Cloud,
    [string]$Python = 'python',
    [string]$Lua = ''
)
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if (-not $Lua) { $Lua = Join-Path $root 'third_party\lua.exe' }

$needsGraphics = @('test_syscheck')
$failed = @()

& $Python -I tools\leakscan.py .
if ($LASTEXITCODE -ne 0) { $failed += 'leakscan' }

& $Lua tests/lua/run_all.lua
if ($LASTEXITCODE -ne 0) { $failed += 'lua' }

$Lua55 = Join-Path $root 'third_party\lua55.exe'
if (Test-Path $Lua55) {
    & $Lua55 tests/lua/run_all.lua
    if ($LASTEXITCODE -ne 0) { $failed += 'lua 5.5' }
} else { Write-Host 'Lua 5.5 tests skipped: run tools\get-lua.ps1 -Line 5.5 first' }

foreach ($js in Get-ChildItem app\ui\*.js, resource\purefx_wardrobe\html\*.js, resource\purefx_wardrobe\html\*\*.js) {
    $type = if ((Get-Content $js -Raw) -match '(?m)^(import|export) ') { 'module' } else { 'commonjs' }
    Get-Content $js -Raw | node --input-type=$type --check -
    if ($LASTEXITCODE -ne 0) { $failed += $js.Name }
}

foreach ($test in Get-ChildItem tests\test_*.py) {
    if ($Cloud -and $needsGraphics -contains $test.BaseName) { Write-Host "$($test.BaseName): skipped, needs a graphics card"; continue }
    Write-Host "== $($test.BaseName)"
    & $Python -I $test.FullName
    if ($LASTEXITCODE -ne 0) { $failed += $test.BaseName }
}

Push-Location app
cargo test --release --locked
if ($LASTEXITCODE -ne 0) { $failed += 'cargo test' }
Pop-Location

if ($failed) { Write-Host "FAILED: $($failed -join ', ')"; exit 1 }
Write-Host 'All tests passed.'
exit 0
