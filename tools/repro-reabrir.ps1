# TEMPORÁRIO: repete a atualização com o app aberto e registra o que acontece quando ele não reabre.
param([string]$Setup, [int]$Times = 14, [int]$Delay = 3)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Só no GitHub Actions.' }
$app = "$env:LOCALAPPDATA\Programs\LauncherAPP"; $data = "$env:LOCALAPPDATA\LauncherAPP"
auditpol /set /subcategory:"{0CCE922B-69AE-11D9-BED3-505054503030}" /success:enable | Out-Null
auditpol /set /subcategory:"{0CCE922C-69AE-11D9-BED3-505054503030}" /success:enable | Out-Null
New-Item -ItemType Directory -Force anterior | Out-Null
gh release download v1.7.0 --repo $env:GITHUB_REPOSITORY --pattern '*-setup.exe' --dir anterior
$old = (Get-Item anterior\*-setup.exe).FullName
function Install($file, $log) {
    $p = Start-Process $file '/SILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/RESTARTAPPLICATIONS', "/LOG=$log" -PassThru
    if (-not $p.WaitForExit(180000)) { throw 'não terminou' }
    $p.ExitCode
}
$bad = 0
for ($n = 1; $n -le $Times; $n++) {
    for ($i = 0; $i -lt 40; $i++) {
        Get-Process LauncherAPP -ErrorAction Ignore | Stop-Process -Force
        Start-Sleep -Milliseconds 500
        if (-not (Test-Path "$app\LauncherAPP.dll")) { break }
        try { [IO.File]::Open("$app\LauncherAPP.dll", 'Open', 'ReadWrite', 'None').Dispose(); break } catch { }
    }
    if (Test-Path $data) { Remove-Item $data -Recurse -Force }
    New-Item -ItemType Directory $data | Out-Null
    Set-Content "$data\settings.json" '{"DownloadCovers": false, "DownloadIcons": false, "CheckUpdates": false}' -NoNewline
    $c0 = Install $old "$pwd\old.log"
    for ($i = 0; $i -lt 60 -and -not (Get-Process LauncherAPP -ErrorAction Ignore | Where-Object MainWindowHandle); $i++) { Start-Sleep -Milliseconds 500 }
    Start-Sleep $Delay
    $before = (Get-Process LauncherAPP -ErrorAction Ignore).Id
    $t0 = Get-Date
    $c = Install $Setup "$pwd\new.log"
    $t1 = Get-Date
    Start-Sleep 12
    $p = Get-Process LauncherAPP -ErrorAction Ignore
    $ok = [bool]($p | Where-Object MainWindowHandle)
    "#$n antes=$before códigos=$c0/$c instalação=$([int]($t1 - $t0).TotalSeconds)s depois=$($p.Id) janela=$ok"
    $again = @(Select-String -Path new.log -SimpleMatch 'abrindo de novo').Count
    if ($again) { "    o instalador precisou abrir de novo: $again vez(es)" }
    if (-not $ok) { $bad++ }
    if (-not $ok -or $n -eq 1) {
        "--- processos entre $($t0.ToString('HH:mm:ss.fff')) e agora; instalador saiu $($t1.ToString('HH:mm:ss.fff'))"
        Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 4688, 4689; StartTime = $t0.AddSeconds(-1) } -ErrorAction Ignore | Sort-Object RecordId | ForEach-Object {
            $x = @{}; ([xml]$_.ToXml()).Event.EventData.Data | ForEach-Object { $x[$_.Name] = $_.'#text' }
            $name = "$($x.NewProcessName)$($x.ProcessName)"
            if ("$name $($x.ParentProcessName)" -match 'Launcher|WerFault|is-') { "$($_.TimeCreated.ToString('HH:mm:ss.fff')) $($_.Id) novo=$($x.NewProcessId) proc=$($x.ProcessId) status=$($x.Status) $name" }
        }
        '--- erros do Windows'
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $t0.AddSeconds(-1) } -ErrorAction Ignore | Sort-Object RecordId | ForEach-Object { "$($_.TimeCreated.ToString('HH:mm:ss.fff')) $($_.ProviderName) $($_.Id) $($_.Message)" }
        '--- log do instalador'
        Get-Content "$pwd\new.log" | Where-Object { $_ -notmatch 'Dest filename|Time stamp|Installing the file|Successfully installed|Version of|-- File entry|Dest file|Incrementing' }
        if (Test-Path "$data\crash.log") { Get-Content "$data\crash.log" }
    }
}
"RESULTADO: $bad de $Times não reabriram"
