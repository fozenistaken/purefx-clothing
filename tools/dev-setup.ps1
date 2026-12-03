$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$missing = @()
foreach ($tool in @(
        @('git', 'Git, https://git-scm.com'),
        @('dotnet', '.NET 10 SDK, https://dotnet.microsoft.com/download'),
        @('cargo', 'Rust, https://rustup.rs'),
        @('node', 'Node.js 22 or newer, https://nodejs.org'),
        @('python', 'Python 3.12 or newer, https://www.python.org'))) {
    if (-not (Get-Command $tool[0] -ErrorAction SilentlyContinue)) { $missing += $tool[1] }
}
if ($missing) { throw "Install first: $($missing -join '; ')" }

& (Join-Path $PSScriptRoot 'get-codewalker.ps1')
& (Join-Path $PSScriptRoot 'get-lua.ps1')
& (Join-Path $PSScriptRoot 'get-lua.ps1') -Line 5.5

dotnet build -c Release --nologo -v quiet (Join-Path $root 'tests\fixtures')
if ($LASTEXITCODE -ne 0) { throw 'the engine did not build' }
Push-Location (Join-Path $root 'app')
try {
    cargo build --release --locked
    if ($LASTEXITCODE -ne 0) { throw 'the app did not build' }
} finally { Pop-Location }
Write-Host 'Ready. Run tools\test.ps1 next.'
