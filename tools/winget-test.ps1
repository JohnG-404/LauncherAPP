# Valida os manifestos e faz o caminho completo com o winget: instalar, achar na lista e desinstalar.
# Instala o app de verdade: feito para o GitHub Actions, não para o seu computador.
param([Parameter(Mandatory)][string]$Manifest, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Este teste instala e remove o LauncherAPP. Rode no GitHub Actions.' }

# A saída vai para um arquivo: um app aberto pelo instalador herdaria o canal e o teste esperaria por ele para sempre.
function Invoke-Winget([string]$Arguments, [int[]]$Ok = @(0)) {
    "> winget $Arguments" | Out-Host
    $log = New-TemporaryFile
    $p = Start-Process winget $Arguments -NoNewWindow -PassThru -RedirectStandardOutput $log
    $null = $p.Handle # sem isto o ExitCode pode vir vazio
    $finished = $p.WaitForExit(180000)
    $text = Get-Content $log -Encoding utf8 | Where-Object { $_ -notmatch '[█▒]|^\s*[-\\|/]?\s*$' }
    $text | Out-Host
    if (-not $finished) {
        Get-Process | Where-Object { $_.MainWindowTitle -or $_.Name -match 'Launcher|setup|unins' } | Format-Table Name, Id, MainWindowTitle | Out-Host
        $p.Kill()
        throw "winget $Arguments não terminou em 3 minutos"
    }
    if ($p.ExitCode -notin $Ok) { throw "winget $Arguments saiu com o código $($p.ExitCode)" }
    $text
}

$exe = "$env:LOCALAPPDATA\Programs\LauncherAPP\LauncherAPP.exe"
$null = Invoke-Winget "--version"
$null = Invoke-Winget "settings --enable LocalManifestFiles"

# O winget 1.11 destas máquinas estranha o endereço do esquema 1.12, que é o pedido pelo repositório do WinGet.
# Só esse aviso é aceito; qualquer outro, ou um erro, para o teste.
$report = Invoke-Winget "validate --manifest `"$Manifest`"" 0, -1978335192
$others = $report | Where-Object { $_ -match 'Manifest (Warning|Error)' -and $_ -notmatch 'schema header URL does not match' }
if ($others) { throw 'O manifesto tem problemas.' }

# Só informa: mostra se já há um pacote com este nome no WinGet.
$null = Invoke-Winget 'search LauncherAPP --accept-source-agreements --disable-interactivity' 0, -1978335212

# Num manifesto local, o Windows pergunta antes de abrir um .exe da internet sem assinatura, e aqui não há quem responda.
# Vale só para esta máquina descartável do GitHub.
$policy = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\Associations'
New-Item $policy -Force | Out-Null
Set-ItemProperty $policy LowRiskFileTypes '.exe'

$null = Invoke-Winget "install --manifest `"$Manifest`" --accept-package-agreements --accept-source-agreements --disable-interactivity"
if (-not (Test-Path $exe)) { throw "O app não foi instalado em $exe" }

$null = Invoke-Winget "list --name LauncherAPP --accept-source-agreements --disable-interactivity"
Start-Sleep 5
if (Get-Process LauncherAPP -ErrorAction Ignore) {
    Write-Warning 'O app abriu sozinho depois da instalação silenciosa (esperado só até a 1.6.0).'
    Stop-Process -Name LauncherAPP -Force
    Start-Sleep 2
}

$null = Invoke-Winget "uninstall --manifest `"$Manifest`" --accept-source-agreements --disable-interactivity"
Start-Sleep 3
if (Test-Path $exe) { throw 'O app continuou instalado depois de desinstalar.' }
"OK: LauncherAPP $Version"
