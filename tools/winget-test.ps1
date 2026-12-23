# Valida os manifestos e faz o caminho completo com o winget: instalar, achar na lista e desinstalar.
# Instala o app de verdade: feito para o GitHub Actions, não para o seu computador.
param([Parameter(Mandatory)][string]$Manifest, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $env:GITHUB_ACTIONS) { throw 'Este teste instala e remove o LauncherAPP. Rode no GitHub Actions.' }

function Invoke-Winget {
    "> winget $args" | Out-Host
    & winget @args | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "winget $($args[0]) saiu com o código $LASTEXITCODE" }
}

$exe = "$env:LOCALAPPDATA\Programs\LauncherAPP\LauncherAPP.exe"
Invoke-Winget --version
Invoke-Winget settings --enable LocalManifestFiles

# O winget 1.11 destas máquinas estranha o endereço do esquema 1.12, que é o pedido pelo repositório do WinGet.
# Só esse aviso é aceito; qualquer outro, ou um erro, para o teste.
$report = winget validate --manifest $Manifest
$report | Out-Host
$others = $report | Where-Object { $_ -match 'Manifest (Warning|Error)' -and $_ -notmatch 'schema header URL does not match' }
if ($others -or $LASTEXITCODE -notin 0, -1978335192) { throw 'O manifesto tem problemas.' }

# Só informa: mostra se já há um pacote com este nome no WinGet.
winget search LauncherAPP --accept-source-agreements --disable-interactivity | Out-Host
Invoke-Winget install --manifest $Manifest --accept-package-agreements --accept-source-agreements --disable-interactivity
if (-not (Test-Path $exe)) { throw "O app não foi instalado em $exe" }

Invoke-Winget list --name LauncherAPP --accept-source-agreements --disable-interactivity
Start-Sleep 5
if (Get-Process LauncherAPP -ErrorAction Ignore) {
    Write-Warning 'O app abriu sozinho depois da instalação silenciosa (esperado só até a 1.6.0).'
    Stop-Process -Name LauncherAPP -Force
    Start-Sleep 2
}

Invoke-Winget uninstall --manifest $Manifest --accept-source-agreements --disable-interactivity
Start-Sleep 3
if (Test-Path $exe) { throw 'O app continuou instalado depois de desinstalar.' }
"OK: LauncherAPP $Version"
