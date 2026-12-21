# Roblox guard: watches for Roblox. When it starts it is closed at once,
# your phone is pinged via ntfy, a full-screen warning is shown, then the PC locks.
#   -Test     simulate one catch (warning + ping + lock) without Roblox running
#   -NoLock   with -Test: skip the lock (for checking the warning)
param([switch]$Test, [switch]$NoLock)

$ErrorActionPreference = 'Continue'
$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$cfgPath = Join-Path $here 'guard-config.json'
$logPath = Join-Path $here 'guard-log.txt'
$cfg     = Get-Content $cfgPath -Raw | ConvertFrom-Json

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

function Write-GuardLog([string]$text) {
    "{0:yyyy-MM-dd HH:mm:ss}  {1}" -f (Get-Date), $text | Add-Content -Path $logPath -Encoding UTF8
}

function Get-RobloxProcess {
    Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -match 'roblox|bloxstrap|fishstrap' -or
        ($_.ProcessName -eq 'Windows10Universal' -and $_.Path -match 'roblox')
    }
}

# A Roblox process that survived being closed (for example one run as administrator) is
# remembered here, so it gets one alert and one lock instead of locking you out on every unlock.
$ignored = @{}
function Get-ProcKey($p) {
    $start = try { $p.StartTime.Ticks } catch { '?' }
    "{0}|{1}" -f $p.Id, $start
}

function Send-PhonePing([string]$body, [string]$title = 'PC guard: Roblox blocked') {
    try {
        Invoke-RestMethod -Method Post -Uri ("https://ntfy.sh/" + $cfg.ntfyTopic) -Body $body -TimeoutSec 10 -Headers @{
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

function Show-Warning {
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
    $label.Text      = $cfg.warningText
    $form.Controls.Add($label)

    $script:allowClose = $false
    $form.Add_FormClosing({ if (-not $script:allowClose) { $_.Cancel = $true } })

    $timer = New-Object System.Windows.Forms.Timer
    $timer.Interval = [int]$cfg.warningSeconds * 1000
    $timer.Add_Tick({ $timer.Stop(); $script:allowClose = $true; $form.Close() })
    $form.Add_Shown({ $form.Activate(); [System.Media.SystemSounds]::Hand.Play(); $timer.Start() })

    [void]$form.ShowDialog()
    $form.Dispose()
}

function Invoke-Catch([string[]]$names, [bool]$stuck = $false) {
    $when  = Get-Date
    $what  = ($names | Sort-Object -Unique) -join ', '
    $today = 1
    if (Test-Path $logPath) {
        $today += @(Select-String -Path $logPath -Pattern ("^{0:yyyy-MM-dd}.*CAUGHT" -f $when)).Count
    }
    if ($stuck) {
        $title = 'PC guard: Roblox could NOT be closed'
        $body  = "Roblox was opened on {3} at {0:h:mm tt} ({0:ddd d MMM}) but could not be closed (it may be running as administrator). The PC is locked once and won't lock again for this Roblox. End it in Task Manager.`nOpened: {1}`nTimes today: {2}" -f $when, $what, $today, $env:COMPUTERNAME
        Write-GuardLog ("CAUGHT  opened: $what  (signed in as $env:USERNAME)  COULD NOT CLOSE")
    } else {
        $title = 'PC guard: Roblox blocked'
        $body  = "Roblox was opened on {3} at {0:h:mm tt} ({0:ddd d MMM}) and was closed. The PC is now locked.`nOpened: {1}`nTimes today: {2}" -f $when, $what, $today, $env:COMPUTERNAME
        Write-GuardLog ("CAUGHT  opened: $what  (signed in as $env:USERNAME)")
    }

    $sent = Send-PhonePing $body $title
    Show-Warning
    if (-not $NoLock) { rundll32.exe user32.dll,LockWorkStation }
    Write-GuardLog ("Warning shown, PC locked, phone ping " + $(if ($sent) { 'sent' } else { 'FAILED' }))
}

if ($Test) {
    Invoke-Catch @('TEST (no Roblox was running)')
    return
}

# One guard at a time
$created = $false
$mutex = New-Object System.Threading.Mutex($true, 'Local\RobloxGuard', [ref]$created)
if (-not $created) { return }

Write-GuardLog 'Guard started'
function Get-NewRoblox {
    @(Get-RobloxProcess | Where-Object { -not $ignored.ContainsKey((Get-ProcKey $_)) })
}

while ($true) {
    $all = @(Get-RobloxProcess)
    # forget survivors that have since ended, so a later Roblox is caught normally
    $live = @{}; foreach ($p in $all) { $live[(Get-ProcKey $p)] = $true }
    foreach ($k in @($ignored.Keys)) { if (-not $live.ContainsKey($k)) { $ignored.Remove($k) } }

    $procs = @(Get-NewRoblox)
    if ($procs.Count -gt 0) {
        $names = $procs | ForEach-Object { $_.ProcessName }
        $procs | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 500
        Get-NewRoblox | Stop-Process -Force -ErrorAction SilentlyContinue  # catch relaunchers
        Start-Sleep -Milliseconds 1000
        $left = @(Get-NewRoblox)                                            # did it really close?
        foreach ($p in $left) { $ignored[(Get-ProcKey $p)] = $true }
        if ($left.Count -gt 0) { Write-GuardLog ("Could not close: " + (($left | ForEach-Object { "$($_.ProcessName) ($($_.Id))" }) -join ', ')) }
        Invoke-Catch $names ($left.Count -gt 0)
    }
    Start-Sleep -Seconds 2
}
