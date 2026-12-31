# PC Guard emergency reset. Run it from anywhere: press Win+R, type  pcguard-reset  and press Enter.
#   pcguard-reset        block list back to just Roblox, "Block all games" and game websites off (your
#                        old list is kept as block-list.backup.txt; the website list is left as it is)
#   pcguard-reset off    turn the app block off completely (turn it back on in PC Guard)
param([string]$Mode = '', [switch]$Quiet)   # -Quiet: no message box (for testing)

$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$cfgPath  = Join-Path $here 'guard-config.json'
$listPath = Join-Path $here 'block-list.txt'
$logPath  = Join-Path $here 'guard-log.txt'
$startup  = Join-Path ([Environment]::GetFolderPath('Startup')) 'Roblox Guard.lnk'
Add-Type -AssemblyName System.Windows.Forms
function Show-Box([string]$text) {
    if ($Quiet) { $text } else { [void][System.Windows.Forms.MessageBox]::Show($text, 'PC Guard reset', 'OK', 'Information') }
}

function Write-GuardLog([string]$text) {
    "{0:yyyy-MM-dd HH:mm:ss}  {1}" -f (Get-Date), $text | Add-Content -Path $logPath -Encoding UTF8
}

if ($Mode -match '^(off|stop|disable)$') {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'install-guard.ps1') -Uninstall | Out-Null
    Write-GuardLog 'RESET  pcguard-reset off: app block turned off'
    Show-Box "PC Guard's app block is OFF. Nothing will be closed.`n`nTurn it back on in PC Guard when you're ready."
    return
}

if (Test-Path $listPath) { Copy-Item $listPath (Join-Path $here 'block-list.backup.txt') -Force }
Set-Content -Path $listPath -Encoding UTF8 -NoNewline -Value (
    "# PC Guard block list: one app per line, as  Name|process names (without .exe, * allowed, comma-separated)`r`n" +
    "# Edit it in PC Guard. Locked out? Press Win+R and type  pcguard-reset`r`n" +
    "Roblox|*roblox*,bloxstrap,fishstrap`r`n")

if (Test-Path $cfgPath) {
    $text = Get-Content $cfgPath -Raw
    $text = $text -replace '("blockAllGames"\s*:\s*)true', '${1}false'
    $text = $text -replace '("blockSites"\s*:\s*)true', '${1}false'
    Set-Content -Path $cfgPath -Value $text -Encoding UTF8 -NoNewline
}

# The guard re-reads the list by itself; restart it anyway in case it was stuck
if (Test-Path $startup) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'install-guard.ps1') | Out-Null
}
Write-GuardLog 'RESET  pcguard-reset: block list back to Roblox only, all games and game websites off'
Show-Box ("PC Guard was reset: only Roblox is blocked now, and `"Block all games`" and game websites are off.`n`nYour old list was saved as block-list.backup.txt in $here.`n`nTo turn the block off completely, press Win+R and type:  pcguard-reset off")
