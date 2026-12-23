# Testa os instaladores de dist\ numa máquina descartável (GitHub Actions). Não rode no seu computador: ele instala,
# atualiza e fecha o LauncherAPP deste usuário.
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Só no GitHub Actions.' }

$app = "$env:LOCALAPPDATA\Programs\LauncherAPP"
$setup = (Get-Item dist\*-setup.exe).FullName
$update = (Get-Item dist\*-update-*.exe).FullName

# Os mesmos parâmetros que o app usa (DesktopIntegration.cs).
function Install($file) {
    $p = Start-Process $file '/SILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/RESTARTAPPLICATIONS' -PassThru
    if (-not $p.WaitForExit(180000)) { throw "$file não terminou" }
    $p.ExitCode
}

# O instalador abre o app no fim; ele precisa ficar aberto, sem crash.log.
function Assert-Opens($what) {
    for ($i = 0; $i -lt 60 -and -not (Get-Process LauncherAPP -ErrorAction Ignore | Where-Object MainWindowHandle); $i++) { Start-Sleep -Milliseconds 500 }
    Start-Sleep 3
    $running = Get-Process LauncherAPP -ErrorAction Ignore
    $log = "$env:LOCALAPPDATA\LauncherAPP\crash.log"
    if (Test-Path $log) { Get-Content $log; throw "$what`: o app abriu com erro" }
    if (-not $running) {
        # O .NET não chega a gravar o crash.log quando ele mesmo não abre; o motivo fica no log do Windows.
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime', 'Application Error'; StartTime = (Get-Date).AddMinutes(-2) } -ErrorAction Ignore |
            ForEach-Object { "$($_.TimeCreated.ToString('HH:mm:ss.fff')) $($_.Message)" }
        throw "$what`: o app não abriu"
    }
    "$what`: abriu a versão $((Get-Item "$app\LauncherAPP.exe").VersionInfo.ProductVersion)"
}

# O Windows ainda segura os arquivos por um instante depois que o processo some.
function Stop-App {
    for ($i = 0; $i -lt 40; $i++) {
        Get-Process LauncherAPP -ErrorAction Ignore | Stop-Process -Force
        try { [IO.File]::Open("$app\LauncherAPP.dll", 'Open', 'ReadWrite', 'None').Dispose(); return } catch { Start-Sleep -Milliseconds 500 }
    }
    throw 'O app não soltou os arquivos'
}

New-Item -ItemType Directory -Force anterior | Out-Null
gh release download --repo $env:GITHUB_REPOSITORY --pattern '*-setup.exe' --dir anterior
if ($LASTEXITCODE) { throw 'Não deu para baixar a versão publicada' }
if (Install (Get-Item anterior\*-setup.exe).FullName) { throw 'A versão publicada não instalou' }
Assert-Opens 'Versão publicada'

# Com o app aberto, como na atualização automática.
if (Install $setup) { throw 'O instalador completo falhou' }
Assert-Opens 'Completo por cima da publicada'

Stop-App
Remove-Item "$app\LauncherAPP.dll"
if (Install $update) { throw 'O instalador de atualização falhou' }
Assert-Opens 'Atualização pequena'

# Com outro .NET instalado, a atualização pequena se recusa e não toca em nada.
Stop-App
$before = (Get-Item "$app\LauncherAPP.dll").LastWriteTimeUtc
Set-Content "$app\base.id" 'outro' -NoNewline
Set-ItemProperty "$app\LauncherAPP.dll" LastWriteTimeUtc $before.AddDays(-1)
if ((Install $update) -eq 0) { throw 'A atualização pequena aceitou um .NET diferente' }
if ((Get-Item "$app\LauncherAPP.dll").LastWriteTimeUtc -ne $before.AddDays(-1)) { throw 'A atualização recusada trocou arquivos' }
'Atualização pequena com outro .NET: recusada'
Stop-App
