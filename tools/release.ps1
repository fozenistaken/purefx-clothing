param(
    [string]$Out = '',
    [string]$Python = 'python',
    [switch]$NoInstaller
)
$ErrorActionPreference = 'Stop'

# the newest stable Velopack; the velopack crate in app\Cargo.toml has the same version
$velopack = '1.2.161'

$root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root 'dist' }
$Out = [IO.Path]::GetFullPath($Out)
$stage = Join-Path $Out 'app'
$packages = Join-Path $Out 'installer'
$work = Join-Path $Out 'work'
$version = [regex]::Match((Get-Content (Join-Path $root 'app\Cargo.toml') -Raw), '(?m)^version = "([^"]+)"').Groups[1].Value

function Run([string]$what, [scriptblock]$step) {
    Write-Host "== $what"
    & $step
    if ($LASTEXITCODE -ne 0) { throw "$what failed" }
}

foreach ($name in 'poses_m.json', 'poses_m_calm.json', 'poses_f.json') {
    if (-not (Test-Path (Join-Path $root "data\$name"))) { throw "data\$name is missing. Copy it from an installed PureFX." }
}
if ((Test-Path $stage) -or (Test-Path $packages)) { throw "$Out already holds a build" }
New-Item -ItemType Directory -Force -Path $stage, $work | Out-Null

$global:LASTEXITCODE = 0
Run 'CodeWalker.Core' { & (Join-Path $PSScriptRoot 'get-codewalker.ps1') }
Run 'texconv' { & (Join-Path $PSScriptRoot 'get-texconv.ps1') -Into (Join-Path $root 'third_party\texconv'); $global:LASTEXITCODE = 0 }

Run 'app' {
    $cargoHome = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $env:USERPROFILE '.cargo' }
    $env:CARGO_ENCODED_RUSTFLAGS = @('-Ctarget-feature=+crt-static', "--remap-path-prefix=$root=.", "--remap-path-prefix=$cargoHome=cargo",
        '-Clink-arg=/PDBALTPATH:%_PDB%', '-Clink-arg=/Brepro') -join [char]0x1f
    $env:CARGO_TARGET_DIR = Join-Path $work 'target'
    Push-Location (Join-Path $root 'app')
    try { cargo build --release --locked } finally { Pop-Location; Remove-Item Env:CARGO_ENCODED_RUSTFLAGS, Env:CARGO_TARGET_DIR }
}
Copy-Item (Join-Path $work 'target\release\PureFX.exe') $stage

Run 'engine' {
    dotnet publish (Join-Path $root 'engine\engine.csproj') -c Release -r win-x64 --self-contained --nologo -v quiet -o (Join-Path $stage 'engine') `
        -p:DebugType=none -p:DebugSymbols=false "-p:PathMap=$root=." -p:ContinuousIntegrationBuild=true
}
Get-ChildItem (Join-Path $stage 'engine') -Recurse -Filter *.pdb | Remove-Item
Copy-Item (Join-Path $root 'third_party\texconv\texconv.exe') (Join-Path $stage 'engine')

Copy-Item (Join-Path $root 'data') $stage -Recurse
Copy-Item (Join-Path $root 'resource\purefx_wardrobe') (Join-Path $stage 'data') -Recurse
foreach ($name in 'LICENSE', 'LICENSE-EXCEPTION.md', 'docs\PRIVACY.md', 'docs\TRADEMARKS.md') { Copy-Item (Join-Path $root $name) $stage }
Run 'notices' { & $Python -I (Join-Path $PSScriptRoot 'notices.py') (Join-Path $stage 'THIRD_PARTY_NOTICES.md') }
Run 'leak scan' { & $Python -I (Join-Path $PSScriptRoot 'leakscan.py') --built $stage }

if ($NoInstaller) { Write-Host "Ready: $stage"; return }

$tools = Join-Path $work 'vpk'
Run 'Velopack' { dotnet tool install vpk --version $velopack --tool-path $tools }
$env:DOTNET_ROLL_FORWARD = 'Major'
Run 'installer' {
    & (Join-Path $tools 'vpk.exe') pack --packId PureFX --packVersion $version --packDir $stage --mainExe PureFX.exe --packTitle 'PureFX Clothing System' `
        --packAuthors PureFX --icon (Join-Path $root 'app\assets\purefx.ico') --framework webview2 --runtime win-x64 --shortcuts StartMenuRoot --delta None --outputDir $packages
}
Remove-Item Env:DOTNET_ROLL_FORWARD
Rename-Item (Join-Path $packages 'PureFX-win-Setup.exe') 'PureFX-Setup.exe'
Remove-Item (Join-Path $packages 'assets.win.json') -ErrorAction SilentlyContinue
Get-ChildItem $packages -File | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name } |
    Set-Content -Encoding ascii (Join-Path $packages 'SHA256SUMS.txt')
Remove-Item $work -Recurse -Force
Write-Host "Ready: $packages"
