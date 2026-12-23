# Confere o que o instalador faz sem ninguém clicar: instalação silenciosa, escolhas de privacidade e atualização.
# Instala o app de verdade: feito para o GitHub Actions, não para o seu computador.
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Este teste instala e remove o LauncherAPP. Rode no GitHub Actions.' }

$Setup = (Resolve-Path $Setup).Path
$app = "$env:LOCALAPPDATA\Programs\LauncherAPP"
$data = "$env:LOCALAPPDATA\LauncherAPP"

function Assert([bool]$Ok, [string]$What) {
    if (-not $Ok) { throw "Falhou: $What" }
    "ok: $What"
}

function Install([string]$Arguments) {
    $p = Start-Process $Setup $Arguments -PassThru
    if (-not $p.WaitForExit(180000)) { $p.Kill(); throw 'O instalador não terminou em 3 minutos.' }
    Assert ($p.ExitCode -eq 0) "instalador com $Arguments"
}

function Wait-App([int]$Seconds) {
    for ($i = 0; $i -lt $Seconds; $i++) {
        if (Get-Process LauncherAPP -ErrorAction Ignore) { return $true }
        Start-Sleep 1
    }
    return $false
}

function Reset {
    Stop-Process -Name LauncherAPP -Force -ErrorAction Ignore
    Start-Sleep 2
    if (Test-Path "$app\unins000.exe") {
        # Sem -Wait: ele espera também tudo o que o desinstalador abrir e não tem limite de tempo.
        $null = Start-Process "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
        for ($i = 0; $i -lt 60 -and (Test-Path "$app\unins000.exe"); $i++) { Start-Sleep 1 }
        if (Test-Path "$app\unins000.exe") {
            Get-Process | Where-Object { $_.MainWindowTitle -or $_.Name -match 'Launcher|unins' } | Format-Table Name, Id, MainWindowTitle | Out-Host
            throw 'O desinstalador não terminou em 1 minuto.'
        }
        Start-Sleep 1
    }
    if (Test-Path $data) { Remove-Item $data -Recurse -Force }
}

Reset
$product = (Get-Item $Setup).VersionInfo
$quiet = '/SP- /SILENT /SUPPRESSMSGBOXES /NORESTART'

# Como o WinGet instala.
Install $quiet
$exe = (Get-Item "$app\LauncherAPP.exe").VersionInfo
Assert ($product.ProductName.Trim() -eq 'LauncherAPP' -and $exe.ProductName -eq 'LauncherAPP') 'nome do produto no instalador e no app'
Assert ($product.ProductVersion.Trim() -eq $exe.ProductVersion) "mesma versão do produto no instalador e no app ($($exe.ProductVersion))"
Assert (-not (Wait-App 8)) 'instalação silenciosa não abre o app'
Assert (-not (Test-Path "$data\settings.json")) 'sem escolha diferente, valem os padrões do app'

# Como o app se atualiza.
Install '/SILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTAPPLICATIONS'
Assert (Wait-App 30) 'a atualização abre o app de novo'
Reset
Assert (-not (Test-Path "$app\LauncherAPP.exe")) 'desinstalar remove o app'

# Acesso à internet desmarcado.
Install "$quiet /TASKS=`"`""
$settings = Get-Content "$data\settings.json" -Raw | ConvertFrom-Json
Assert (-not ($settings.DownloadCovers -or $settings.DownloadIcons -or $settings.CheckUpdates)) 'opções desmarcadas chegam desligadas ao app'
$before = Get-Content "$data\settings.json" -Raw
Install $quiet
Assert ((Get-Content "$data\settings.json" -Raw) -eq $before) 'instalar por cima mantém as configurações'
Reset
