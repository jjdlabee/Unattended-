# PC Guard: watches for blocked apps (Roblox by default, see block-list.txt). When one starts it is
# closed at once, your phone is pinged via ntfy, a full-screen warning names the app, then the PC locks.
#   -Test     simulate one catch (warning + ping + lock) without anything running
#   -NoLock   skip the lock (for testing)
param([switch]$Test, [switch]$NoLock)

$ErrorActionPreference = 'Continue'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$cfgPath  = Join-Path $here 'guard-config.json'
$listPath = Join-Path $here 'block-list.txt'
$logPath  = Join-Path $here 'guard-log.txt'

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$DefaultList = "# PC Guard block list: one app per line, as  Name|process names (without .exe, * allowed, comma-separated)`r`n" +
               "# Edit it in PC Guard. Locked out? Press Win+R and type  pcguard-reset`r`n" +
               "Roblox|*roblox*,bloxstrap,fishstrap`r`n"

# Never blocked, whatever the list says: Windows itself, PC Guard, and the tools you'd use to fix things.
$Protected = @(
    'explorer','taskmgr','systemsettings','applicationframehost','control','mmc','regedit','msconfig',
    'powershell','pwsh','powershell_ise','cmd','conhost','openconsole','windowsterminal','wt',
    'pcguard','pcguard-setup','claude','ntfy',
    'winlogon','logonui','lockapp','dwm','csrss','lsass','services','smss','wininit','svchost','sihost',
    'ctfmon','fontdrvhost','dllhost','rundll32','runtimebroker','shellexperiencehost','startmenuexperiencehost',
    'searchhost','searchapp','searchui','textinputhost','securityhealthsystray','securityhealthservice',
    'msmpeng','audiodg','system','idle','registry','memory compression','secure system'
)
$WinDir = [Environment]::GetFolderPath('Windows').TrimEnd('\') + '\'

# Folders games are installed to by the common launchers ("Block all games")
$GameFolders = '\\steamapps\\common\\|\\Epic Games\\|\\EA Games\\|\\Origin Games\\|\\Ubisoft Game Launcher\\games\\|' +
               '\\Riot Games\\|\\GOG Galaxy\\Games\\|\\GOG Games\\|\\XboxGames\\|\\Battle\.net\\|\\Rockstar Games\\'

function Write-GuardLog([string]$text) {
    "{0:yyyy-MM-dd HH:mm:ss}  {1}" -f (Get-Date), $text | Add-Content -Path $logPath -Encoding UTF8
}

# ---- settings (re-read whenever the files change, so edits apply without a restart)

$cfg = $null; $apps = @(); $allGames = $false; $stamp = ''
function Update-Settings {
    if (-not (Test-Path $listPath)) { Set-Content -Path $listPath -Value $DefaultList -Encoding UTF8 -NoNewline }
    $s = '{0}|{1}' -f (Get-Item $cfgPath).LastWriteTimeUtc.Ticks, (Get-Item $listPath).LastWriteTimeUtc.Ticks
    if ($s -eq $script:stamp) { return $false }
    $script:stamp = $s
    $script:cfg = Get-Content $cfgPath -Raw | ConvertFrom-Json
    $script:allGames = [bool]$script:cfg.blockAllGames
    $list = @()
    foreach ($line in (Get-Content $listPath -Encoding UTF8)) {
        $line = $line.Trim()
        if (-not $line -or $line.StartsWith('#') -or $line -notmatch '\|') { continue }
        $name, $pats = $line -split '\|', 2
        $pats = @($pats -split ',' | ForEach-Object { $_.Trim().ToLower() } | Where-Object { $_ })
        if ($name.Trim() -and $pats) { $list += [pscustomobject]@{ Name = $name.Trim(); Patterns = $pats } }
    }
    $script:apps = $list
    return $true
}

function Get-WarningText([string]$app) {
    $t = [string]$cfg.warningText
    if (-not $t) { $t = "{app} isn't allowed to be played on this PC.`n`nDon't use it without permission.`n`nIt has been closed and the owner has been notified." }
    elseif ($t -notmatch '\{app\}') { $t = $t -replace 'Roblox', '{app}' }   # text saved by older versions
    $t.Replace('{app}', $app)
}

# ---- which app (if any) a process is

function Get-ProcKey($p) {
    $start = try { $p.StartTime.Ticks } catch { '?' }
    "{0}|{1}" -f $p.Id, $start
}

function Get-BlockedName($p) {
    $n = $p.ProcessName.ToLower()
    if ($p.Id -eq $PID -or $Protected -contains $n) { return '' }
    $path = $p.Path
    if ($path -and $path.StartsWith($WinDir, [StringComparison]::OrdinalIgnoreCase)) { return '' }
    foreach ($a in $apps) {
        foreach ($pat in $a.Patterns) {
            if ($n -like $pat) { return $a.Name }
            # Store apps (e.g. Roblox from the Microsoft Store) run as Windows10Universal: match the folder
            if ($n -eq 'windows10universal' -and $path -and $path.ToLower() -like "*$pat*") { return $a.Name }
        }
    }
    if ($allGames -and $path -and $path -match $GameFolders) {
        $title = try { $p.MainModule.FileVersionInfo.FileDescription } catch { '' }
        if (-not $title) { $title = $p.ProcessName }
        return $title
    }
    return ''
}

$known   = @{}   # process key -> blocked app name ('' = allowed)
$ignored = @{}   # blocked processes that survived being closed: one alert and one lock, then left alone

function Find-Blocked {
    $hits = @()
    foreach ($p in Get-Process -ErrorAction SilentlyContinue) {
        $k = Get-ProcKey $p
        if (-not $known.ContainsKey($k)) { $known[$k] = Get-BlockedName $p }
        if ($known[$k] -and -not $ignored.ContainsKey($k)) {
            $hits += [pscustomobject]@{ Proc = $p; Key = $k; App = $known[$k] }
        }
    }
    $hits
}

# ---- alert, warning, lock

function Send-PhonePing([string]$body, [string]$title) {
    try {
        Invoke-RestMethod -Method Post -Uri ("https://ntfy.sh/" + $cfg.ntfyTopic) -TimeoutSec 10 `
            -Body ([Text.Encoding]::UTF8.GetBytes($body)) -Headers @{
            Title    = $title
            Priority = 'high'
            Tags     = 'rotating_light'
        } | Out-Null
        return $true
    } catch {
        Write-GuardLog ("Phone ping failed: " + $_.Exception.Message)
        return $false
    }
}

function Show-Warning([string]$text) {
    $form = New-Object System.Windows.Forms.Form
    $form.FormBorderStyle = 'None'
    $form.WindowState     = 'Maximized'
    $form.TopMost         = $true
    $form.ShowInTaskbar   = $false
    $form.BackColor       = [System.Drawing.Color]::FromArgb(150, 0, 0)
    $form.KeyPreview      = $true

    $label = New-Object System.Windows.Forms.Label
    $label.Dock      = 'Fill'
    $label.TextAlign = 'MiddleCenter'
    $label.ForeColor = [System.Drawing.Color]::White
    $label.Font      = New-Object System.Drawing.Font('Segoe UI', 40, [System.Drawing.FontStyle]::Bold)
    $label.Text      = $text
    $form.Controls.Add($label)

    $script:allowClose = $false
    $form.Add_FormClosing({ if (-not $script:allowClose) { $_.Cancel = $true } })

    $timer = New-Object System.Windows.Forms.Timer
    $timer.Interval = [Math]::Max(1, [int]$cfg.warningSeconds) * 1000
    $timer.Add_Tick({ $timer.Stop(); $script:allowClose = $true; $form.Close() })
    $form.Add_Shown({ $form.Activate(); [System.Media.SystemSounds]::Hand.Play(); $timer.Start() })

    [void]$form.ShowDialog()
    $form.Dispose()
}

function Invoke-Catch([string[]]$appNames, [string[]]$procNames, [bool]$stuck = $false) {
    $when  = Get-Date
    $app   = (@($appNames | Sort-Object -Unique)) -join ' and '
    $what  = (@($procNames | Sort-Object -Unique)) -join ', '
    $today = 1
    if (Test-Path $logPath) {
        $today += @(Select-String -Path $logPath -Pattern ("^{0:yyyy-MM-dd}.*CAUGHT" -f $when)).Count
    }
    $at = "{0:h:mm tt} ({0:ddd d MMM})" -f $when
    if ($stuck) {
        $title = "PC guard: $app could NOT be closed"
        $body  = "$app was opened on $env:COMPUTERNAME at $at but could not be closed (it may be running as administrator). The PC is locked once and won't lock again for it. End it in Task Manager."
        Write-GuardLog ("CAUGHT  $app  (process: $what, signed in as $env:USERNAME)  COULD NOT CLOSE")
    } else {
        $title = "PC guard: $app blocked"
        $body  = "$app was opened on $env:COMPUTERNAME at $at and was closed. The PC is now locked."
        Write-GuardLog ("CAUGHT  $app  (process: $what, signed in as $env:USERNAME)")
    }
    $body += "`nProcess: $what`nTimes today: $today"
    $title = $title -replace '[^\x20-\x7E]', ''   # HTTP headers must be plain ASCII

    $sent = Send-PhonePing $body $title
    Show-Warning (Get-WarningText $app)
    if (-not $NoLock) { rundll32.exe user32.dll,LockWorkStation }
    Write-GuardLog ("Warning shown, " + $(if ($NoLock) { 'not locked (test)' } else { 'PC locked' }) + ", phone ping " + $(if ($sent) { 'sent' } else { 'FAILED' }))
}

[void](Update-Settings)

if ($Test) {
    Invoke-Catch @('Test app') @('TEST (nothing was running)')
    return
}

# One guard at a time
$created = $false
$mutex = New-Object System.Threading.Mutex($true, 'Local\RobloxGuard', [ref]$created)
if (-not $created) { return }

function Get-Blocking { (@($apps | ForEach-Object { $_.Name }) + @(if ($allGames) { 'all games' })) -join ', ' }

Write-GuardLog ('Guard started. Blocking: ' + (Get-Blocking))
while ($true) {
    if (Update-Settings) {
        $known.Clear()
        Write-GuardLog ('Block list changed. Blocking: ' + (Get-Blocking))
    }

    $hits = @(Find-Blocked)
    if ($hits.Count -gt 0) {
        $appNames  = $hits | ForEach-Object { $_.App }
        $procNames = $hits | ForEach-Object { $_.Proc.ProcessName }
        $hits | ForEach-Object { $_.Proc } | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
        Find-Blocked | ForEach-Object { $_.Proc } | Stop-Process -Force -ErrorAction SilentlyContinue  # catch relaunchers
        Start-Sleep -Milliseconds 1000
        $left = @(Find-Blocked)                                                                     # did they really close?
        foreach ($h in $left) { $ignored[$h.Key] = $true }
        if ($left.Count -gt 0) { Write-GuardLog ("Could not close: " + (($left | ForEach-Object { "$($_.Proc.ProcessName) ($($_.Proc.Id))" }) -join ', ')) }
        Invoke-Catch $appNames $procNames ($left.Count -gt 0)
    }

    # forget processes that have ended
    if ($known.Count -gt 2000 -or $ignored.Count) {
        $live = @{}; foreach ($p in Get-Process -ErrorAction SilentlyContinue) { $live[(Get-ProcKey $p)] = $true }
        foreach ($k in @($ignored.Keys)) { if (-not $live.ContainsKey($k)) { $ignored.Remove($k) } }
        if ($known.Count -gt 2000) { foreach ($k in @($known.Keys)) { if (-not $live.ContainsKey($k)) { $known.Remove($k) } } }
    }
    Start-Sleep -Seconds 2
}
