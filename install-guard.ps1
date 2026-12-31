# Installs the PC Guard app block (roblox-guard.ps1) so it starts hidden every time you sign in,
# and starts it now. Also creates guard-config.json (with a new private ntfy topic) if missing,
# the four on/off shortcuts in this folder, and the emergency command  pcguard-reset  (Win+R).
#   -Uninstall   remove it from startup and stop it
#   -Popup       show a confirmation box (used by the shortcuts)
param([switch]$Uninstall, [switch]$Popup)

function Show-Done([string]$msg) {
    if ($Popup) {
        Add-Type -AssemblyName System.Windows.Forms
        [void][System.Windows.Forms.MessageBox]::Show($msg, 'PC Guard')
    }
}

$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$guard    = Join-Path $here 'roblox-guard.ps1'
$cfgPath  = Join-Path $here 'guard-config.json'
$shortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Roblox Guard.lnk'

function Stop-Guard {
    Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" |
        Where-Object { $_.CommandLine -like '*roblox-guard.ps1*' -and $_.CommandLine -notlike '*-Test*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}

if ($Uninstall) {
    Stop-Guard
    Remove-Item $shortcut -ErrorAction SilentlyContinue
    'App block removed from startup and stopped.'
    Show-Done 'App block is OFF. Blocked apps can run normally.'
    return
}

if (-not (Test-Path $cfgPath)) {
    $chars = 'abcdefghijkmnpqrstuvwxyz23456789'.ToCharArray()
    $topic = 'pcguard-' + (-join (1..20 | ForEach-Object { $chars | Get-Random }))
    [ordered]@{
        ntfyTopic      = $topic
        warningSeconds = 12
        warningText    = "{app} isn't allowed to be played on this PC.`n`nDon't use it without permission.`n`nIt has been closed and the owner has been notified."
        blockAllGames  = $false
        blockSites     = $false
    } | ConvertTo-Json | Set-Content -Path $cfgPath -Encoding UTF8
}

$ws = New-Object -ComObject WScript.Shell

# On/off shortcuts in this folder (rebuilt each install so they match this PC's path)
$folderShortcuts = @(
    @{ Name = 'App Block - ON';     Script = 'install-guard.ps1';   Args = '-Popup';            Icon = 'imageres.dll,101' }
    @{ Name = 'App Block - OFF';    Script = 'install-guard.ps1';   Args = '-Uninstall -Popup'; Icon = 'imageres.dll,100' }
    @{ Name = 'Auto-Lock - ON';     Script = 'enable-autolock.ps1'; Args = '-Popup';            Icon = 'imageres.dll,54'  }
    @{ Name = 'Auto-Lock - OFF';    Script = 'enable-autolock.ps1'; Args = '-Off -Popup';       Icon = 'imageres.dll,55'  }
)
Remove-Item (Join-Path $here 'Roblox Block - O*.lnk') -ErrorAction SilentlyContinue   # old names
foreach ($s in $folderShortcuts) {
    $l = $ws.CreateShortcut((Join-Path $here ($s.Name + '.lnk')))
    $l.TargetPath       = 'C:\Windows\System32\conhost.exe'
    $l.Arguments        = '--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $here $s.Script) + '" ' + $s.Args
    $l.WorkingDirectory = $here
    $l.IconLocation     = 'C:\Windows\System32\' + $s.Icon
    $l.Save()
}

# Emergency command: Win+R -> pcguard-reset  (WindowsApps is on every user's PATH)
$apps = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps'
if (Test-Path $apps) {
    Set-Content -Path (Join-Path $apps 'pcguard-reset.cmd') -Encoding ASCII -Value (
        "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"" + (Join-Path $here 'reset-guard.ps1') + "`" %*`r`n")
}

# Startup shortcut so the guard runs at every sign-in
$launchArgs = '--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + $guard + '"'
$lnk  = $ws.CreateShortcut($shortcut)
$lnk.TargetPath       = 'C:\Windows\System32\conhost.exe'
$lnk.Arguments        = $launchArgs
$lnk.WorkingDirectory = $here
$lnk.WindowStyle      = 7
$lnk.Save()

Stop-Guard
Start-Process -FilePath 'C:\Windows\System32\conhost.exe' -ArgumentList $launchArgs -WorkingDirectory $here

$topic = (Get-Content $cfgPath -Raw | ConvertFrom-Json).ntfyTopic
''
'App block installed and running. It will start automatically when you sign in.'
"Locked out or blocked the wrong thing? Press Win+R and type: pcguard-reset"
"Startup shortcut: $shortcut"
"On/off shortcuts created in: $here"
''
"Phone setup: install the 'ntfy' app, tap +, and subscribe to this topic:"
"    $topic"
"(server: ntfy.sh). Keep the topic name private: anyone who knows it can read the alerts."
Show-Done 'App block is ON. Blocked apps will be closed, your phone pinged, and the PC locked.'
