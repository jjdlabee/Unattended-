# Installs the Roblox guard so it starts hidden every time you sign in, and starts it now.
# Also creates guard-config.json (with a new private ntfy topic) if missing,
# and the four on/off shortcuts in this folder.
#   -Uninstall   remove it from startup and stop it
#   -Popup       show a confirmation box (used by the shortcuts)
param([switch]$Uninstall, [switch]$Popup)

function Show-Done([string]$msg) {
    if ($Popup) {
        Add-Type -AssemblyName System.Windows.Forms
        [void][System.Windows.Forms.MessageBox]::Show($msg, 'Roblox block')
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
    'Roblox guard removed from startup and stopped.'
    Show-Done 'Roblox block is OFF. Roblox can run normally.'
    return
}

if (-not (Test-Path $cfgPath)) {
    $chars = 'abcdefghijkmnpqrstuvwxyz23456789'.ToCharArray()
    $topic = 'pcguard-' + (-join (1..20 | ForEach-Object { $chars | Get-Random }))
    [ordered]@{
        ntfyTopic      = $topic
        warningSeconds = 12
        warningText    = "This is not your PC.`n`nDon't use it without permission.`n`nRoblox has been closed and the owner has been notified."
    } | ConvertTo-Json | Set-Content -Path $cfgPath -Encoding UTF8
}

$ws = New-Object -ComObject WScript.Shell

# On/off shortcuts in this folder (rebuilt each install so they match this PC's path)
$folderShortcuts = @(
    @{ Name = 'Roblox Block - ON';  Script = 'install-guard.ps1';   Args = '-Popup';            Icon = 'imageres.dll,101' }
    @{ Name = 'Roblox Block - OFF'; Script = 'install-guard.ps1';   Args = '-Uninstall -Popup'; Icon = 'imageres.dll,100' }
    @{ Name = 'Auto-Lock - ON';     Script = 'enable-autolock.ps1'; Args = '-Popup';            Icon = 'imageres.dll,54'  }
    @{ Name = 'Auto-Lock - OFF';    Script = 'enable-autolock.ps1'; Args = '-Off -Popup';       Icon = 'imageres.dll,55'  }
)
foreach ($s in $folderShortcuts) {
    $l = $ws.CreateShortcut((Join-Path $here ($s.Name + '.lnk')))
    $l.TargetPath       = 'C:\Windows\System32\conhost.exe'
    $l.Arguments        = '--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + (Join-Path $here $s.Script) + '" ' + $s.Args
    $l.WorkingDirectory = $here
    $l.IconLocation     = 'C:\Windows\System32\' + $s.Icon
    $l.Save()
}

# Startup shortcut so the guard runs at every sign-in
$launchArgs = '--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $guard + '"'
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
'Roblox guard installed and running. It will start automatically when you sign in.'
"Startup shortcut: $shortcut"
"On/off shortcuts created in: $here"
''
"Phone setup: install the 'ntfy' app, tap +, and subscribe to this topic:"
"    $topic"
"(server: ntfy.sh). Keep the topic name private: anyone who knows it can read the alerts."
Show-Done 'Roblox block is ON. Roblox will be closed, your phone pinged, and the PC locked.'
