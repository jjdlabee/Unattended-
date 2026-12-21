# PC Guard setup for Windows.
#
# One-line install (paste into PowerShell):
#   irm https://raw.githubusercontent.com/jjdlabee/Unattended-/main/setup.ps1 | iex
#
# Or, from a copy of this repo:  powershell -ExecutionPolicy Bypass -File .\setup.ps1
#
# Installs to %LOCALAPPDATA%\PCGuard, adds "PC Guard" to the Start menu and desktop,
# then opens PC Guard, which asks what to block, turns the block on and shows your phone alert code.

$ErrorActionPreference = 'Stop'
$repoRaw = 'https://raw.githubusercontent.com/jjdlabee/Unattended-/main'
$dir     = Join-Path $env:LOCALAPPDATA 'PCGuard'
$files   = 'roblox-guard.ps1', 'install-guard.ps1', 'enable-autolock.ps1', 'reset-guard.ps1', 'windows-app/PCGuard.cs', 'windows-app/PCGuard.ps1'

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
New-Item -ItemType Directory -Force $dir | Out-Null

$local = $null
if ($PSScriptRoot -and (Test-Path (Join-Path $PSScriptRoot 'windows-app\PCGuard.cs'))) { $local = $PSScriptRoot }

foreach ($f in $files) {
    $dest = Join-Path $dir (Split-Path $f -Leaf)
    if ($local) {
        Copy-Item (Join-Path $local $f) $dest -Force
    } else {
        Write-Host "Downloading $f"
        Invoke-WebRequest -UseBasicParsing -Uri "$repoRaw/$f" -OutFile $dest
    }
}

# Start menu + desktop shortcuts
$launchArgs = '--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $dir 'PCGuard.ps1') + '"'
$ws = New-Object -ComObject WScript.Shell
foreach ($folder in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('DesktopDirectory')) {
    $l = $ws.CreateShortcut((Join-Path $folder 'PC Guard.lnk'))
    $l.TargetPath       = 'C:\Windows\System32\conhost.exe'
    $l.Arguments        = $launchArgs
    $l.WorkingDirectory = $dir
    $l.IconLocation     = 'C:\Windows\System32\imageres.dll,101'
    $l.Description      = 'PC Guard'
    $l.Save()
}

# Updating: restart a running guard so it uses the new files
$startupLink = Join-Path ([Environment]::GetFolderPath('Startup')) 'Roblox Guard.lnk'
if ((Test-Path $startupLink) -and (Test-Path (Join-Path $dir 'guard-config.json'))) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dir 'install-guard.ps1') | Out-Null
}

Start-Process -FilePath 'C:\Windows\System32\conhost.exe' -ArgumentList $launchArgs -WorkingDirectory $dir
Write-Host ''
Write-Host 'PC Guard is installed and opening now. You can also open it from the Start menu or desktop.' -ForegroundColor Green
