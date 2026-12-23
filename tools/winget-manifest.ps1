# Preenche os modelos de winget/ para uma versão já publicada no GitHub e devolve a pasta com os arquivos prontos.
# O SHA-256 é calculado do instalador baixado e precisa bater com o .sha256 da release.
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot
$name = "LauncherAPP-$Version-setup.exe"
$url = "https://github.com/JohnG-404/LauncherAPP/releases/download/v$Version/$name"
$setup = Join-Path ([IO.Path]::GetTempPath()) $name
Invoke-WebRequest $url -OutFile $setup
Invoke-WebRequest "$url.sha256" -OutFile "$setup.sha256"

$hash = (Get-FileHash $setup -Algorithm SHA256).Hash
$published = (Get-Content "$setup.sha256" -Raw).Trim().Split(' ')[0]
if ($hash -ne $published) { throw "O SHA-256 de $name não bate com o publicado: $hash e $published" }

$date = (Invoke-RestMethod "https://api.github.com/repos/JohnG-404/LauncherAPP/releases/tags/v$Version" -Headers $(
    if ($env:GH_TOKEN) { @{ Authorization = "Bearer $env:GH_TOKEN" } } else { @{} })).published_at
$date = ([datetime]$date).ToUniversalTime().ToString('yyyy-MM-dd')

# A mesma estrutura de pastas do repositório microsoft/winget-pkgs.
$folder = Join-Path $root "dist/winget/manifests/j/JohnG-404/LauncherAPP/$Version"
New-Item $folder -ItemType Directory -Force | Out-Null
Get-ChildItem (Join-Path $root 'winget') -Filter *.yaml | ForEach-Object {
    $text = (Get-Content $_ -Raw -Encoding utf8).Replace("`r`n", "`n").Replace('{{VERSION}}', $Version).Replace('{{SHA256}}', $hash).Replace('{{DATE}}', $date)
    [IO.File]::WriteAllText((Join-Path $folder $_.Name), $text)
}
$folder
