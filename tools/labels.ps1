param([Parameter(Mandatory)][string]$Repo)
$ErrorActionPreference = 'Stop'
$labels = Get-Content (Join-Path (Split-Path -Parent $PSScriptRoot) '.github\labels.json') -Raw | ConvertFrom-Json
foreach ($label in $labels) {
    gh label create $label.name --repo $Repo --color $label.color --description $label.description --force
    if ($LASTEXITCODE -ne 0) { throw "label $($label.name) failed" }
}
