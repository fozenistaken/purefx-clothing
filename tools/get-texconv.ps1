param([Parameter(Mandatory)][string]$Into)
$ErrorActionPreference = 'Stop'

# DirectXTex, May 2026
$url = 'https://github.com/microsoft/DirectXTex/releases/download/may2026/texconv.exe'
$hash = 'dcfdec10244e02cf5037fba089c55fb7e1326b1c8181742d77d15fa5cb5eef06'

New-Item -ItemType Directory -Force -Path $Into | Out-Null
$exe = Join-Path $Into 'texconv.exe'
if (-not (Test-Path $exe)) { Invoke-WebRequest -UseBasicParsing $url -OutFile $exe }
if ((Get-FileHash $exe -Algorithm SHA256).Hash -ne $hash) { Remove-Item $exe; throw 'texconv.exe has the wrong hash' }
