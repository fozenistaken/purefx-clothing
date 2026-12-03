$ErrorActionPreference = 'Stop'

$repo = 'https://github.com/dexyfex/CodeWalker'
$commit = '485d56bec00262ed7fa472261cce7bbc6202b96e'

$root = Split-Path -Parent $PSScriptRoot
$third = Join-Path $root 'third_party'
$src = Join-Path $third 'src'
$dll = Join-Path $third 'CodeWalker.Core.dll'

if (-not (Test-Path (Join-Path $src '.git'))) {
    New-Item -ItemType Directory -Force -Path $third | Out-Null
    git clone --quiet $repo $src
    if ($LASTEXITCODE -ne 0) { throw 'git clone of CodeWalker failed' }
}

git -C $src checkout --quiet --detach $commit
if ($LASTEXITCODE -ne 0) {
    git -C $src fetch --quiet origin
    git -C $src checkout --quiet --detach $commit
    if ($LASTEXITCODE -ne 0) { throw "CodeWalker commit $commit not found" }
}

dotnet build (Join-Path $src 'CodeWalker.Core\CodeWalker.Core.csproj') -c Release --nologo -v quiet -p:DebugType=none -p:DebugSymbols=false "-p:PathMap=$src=."
if ($LASTEXITCODE -ne 0) { throw 'CodeWalker.Core build failed' }

Copy-Item (Join-Path $src 'CodeWalker.Core\bin\Release\netstandard2.0\CodeWalker.Core.dll') $dll -Force
Copy-Item (Join-Path $src 'CodeWalker.Core\ShadersGen9Conversion.xml') $third -Force
Write-Host "CodeWalker.Core.dll ready: $dll"
