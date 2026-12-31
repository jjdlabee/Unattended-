# PC Guard: watches for blocked apps (Roblox by default, see block-list.txt) and, if switched on, game
# websites open in a browser (site-list.txt, matched against the tab's title). When one is found it is
# closed at once, your phone is pinged via ntfy, a full-screen warning names it, then the PC locks.
#   -Test     simulate one catch (warning + ping + lock) without anything running
#   -NoLock   skip the lock (for testing)
#   -Sites    list the browser tabs showing now and which game site each matches; closes nothing
param([switch]$Test, [switch]$NoLock, [switch]$Sites)

$ErrorActionPreference = 'Continue'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$cfgPath  = Join-Path $here 'guard-config.json'
$listPath = Join-Path $here 'block-list.txt'
$sitePath = Join-Path $here 'site-list.txt'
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

# ---- game websites: matched against the titles of browser windows (the tab that's showing)

$DefaultSites = "# PC Guard game websites: one site per line, as  Name|words in its tab title (comma-separated, * allowed)`r`n" +
                "# Words match whole words, in any case. Edit it in PC Guard. Locked out? Press Win+R and type  pcguard-reset`r`n" +
                "Poki|poki`r`n" +
                "CrazyGames|crazygames,crazy games`r`n" +
                "Coolmath Games|coolmath,coolmathgames`r`n" +
                "Friv|friv`r`n" +
                "Miniclip|miniclip`r`n" +
                "Kongregate|kongregate`r`n" +
                "Armor Games|armor games,armorgames`r`n" +
                "Y8|y8 games,y8.com`r`n" +
                "Lagged|lagged.com`r`n" +
                "GamePix|gamepix`r`n" +
                "Silvergames|silvergames`r`n" +
                "Addicting Games|addicting games,addictinggames`r`n" +
                "itch.io|itch.io`r`n" +
                "Roblox website|- roblox,roblox.com`r`n" +
                "now.gg|now.gg`r`n" +
                "Cloud gaming|geforce now,xbox cloud gaming,boosteroid`r`n" +
                ".io games|krunker,slither.io,agar.io,paper.io,diep.io,shell shockers,1v1.lol,zombs royale`r`n" +
                "Unblocked games|unblocked games,unblocked game,free online games,play free online`r`n"

# Browsers whose windows are checked (process name -> name used in alerts)
$Browsers = @{
    chrome = 'Google Chrome'; msedge = 'Microsoft Edge'; firefox = 'Firefox'; brave = 'Brave'; opera = 'Opera'
    vivaldi = 'Vivaldi'; chromium = 'Chromium'; arc = 'Arc'; librewolf = 'LibreWolf'; waterfox = 'Waterfox'
    floorp = 'Floorp'; zen = 'Zen'; thorium = 'Thorium'; iexplore = 'Internet Explorer'
}

# Pages that are never closed, whatever the list says: Claude, GitHub, ntfy and PC Guard's own pages
$ProtectedTitle = '(?i)([-\u2013\u2014|]\s*Claude\b|\bGitHub\b|\bntfy\b|\bPC Guard\b)'

if (-not ('GuardWindows' -as [type])) { Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class GuardWindows
{
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    public class Window { public IntPtr Handle; public int ProcessId; public string Title; }

    // Visible top-level windows that have a title (a browser window's title is its current tab's)
    public static List<Window> List()
    {
        var list = new List<Window>();
        EnumProc proc = delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;   // 4 = GW_OWNER: skip dialogs
            int n = GetWindowTextLength(h);
            if (n <= 0) return true;
            var sb = new StringBuilder(n + 1);
            GetWindowText(h, sb, sb.Capacity);
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            list.Add(new Window { Handle = h, ProcessId = (int)pid, Title = sb.ToString() });
            return true;
        };
        EnumWindows(proc, IntPtr.Zero);
        GC.KeepAlive(proc);
        return list;
    }

    public static string Title(IntPtr h)
    {
        if (!IsWindow(h)) return "";
        int n = GetWindowTextLength(h);
        if (n <= 0) return "";
        var sb = new StringBuilder(n + 1);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    static bool Focus(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9);                      // 9 = SW_RESTORE
        if (GetForegroundWindow() == h) return true;
        uint pid;
        uint me = GetCurrentThreadId();
        uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        bool attached = fg != 0 && fg != me && AttachThreadInput(me, fg, true);
        BringWindowToTop(h);
        SetForegroundWindow(h);
        if (attached) AttachThreadInput(me, fg, false);
        if (GetForegroundWindow() != h)
        {
            // Windows only lets the program that had the last input move the focus: tap F24 (no key uses it) and retry
            keybd_event(0x87, 0, 0, UIntPtr.Zero);
            keybd_event(0x87, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(h);
        }
        for (int i = 0; i < 10 && GetForegroundWindow() != h; i++) Thread.Sleep(30);
        return GetForegroundWindow() == h;
    }

    // Closes the tab that's showing (Ctrl+W). Returns false if the window couldn't be brought forward,
    // in which case nothing was pressed (so the keys can't land in another program).
    public static bool CloseTab(IntPtr h)
    {
        if (!Focus(h)) return false;
        Thread.Sleep(80);
        if (GetForegroundWindow() != h) return false;
        keybd_event(0x11, 0, 0, UIntPtr.Zero);                 // Ctrl down
        keybd_event(0x57, 0, 0, UIntPtr.Zero);                 // W
        keybd_event(0x57, 0, 2, UIntPtr.Zero);
        keybd_event(0x11, 0, 2, UIntPtr.Zero);                 // Ctrl up
        return true;
    }

    // Asks the whole browser window to close (all its tabs)
    public static void CloseWindow(IntPtr h) { PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); }   // WM_CLOSE
}
'@
}

# Folders games are installed to by the common launchers ("Block all games")
$GameFolders = '\\steamapps\\common\\|\\Epic Games\\|\\EA Games\\|\\Origin Games\\|\\Ubisoft Game Launcher\\games\\|' +
               '\\Riot Games\\|\\GOG Galaxy\\Games\\|\\GOG Games\\|\\XboxGames\\|\\Battle\.net\\|\\Rockstar Games\\'

function Write-GuardLog([string]$text) {
    "{0:yyyy-MM-dd HH:mm:ss}  {1}" -f (Get-Date), $text | Add-Content -Path $logPath -Encoding UTF8
}

# ---- settings (re-read whenever the files change, so edits apply without a restart)

$cfg = $null; $apps = @(); $allGames = $false; $siteBlock = $false; $sitesList = @(); $stamp = ''

# A site pattern as a regex: whole words, any case, * matches anything
function ConvertTo-TitleRegex([string]$pat) {
    $rx = [regex]::Escape($pat.Trim()) -replace '\\\*', '.*?'
    New-Object System.Text.RegularExpressions.Regex -ArgumentList ('(?<![\p{L}\p{N}])' + $rx + '(?![\p{L}\p{N}])'),
        ([System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function Read-NameList([string]$path) {
    $list = @()
    foreach ($line in (Get-Content $path -Encoding UTF8)) {
        $line = $line.Trim()
        if (-not $line -or $line.StartsWith('#') -or $line -notmatch '\|') { continue }
        $name, $pats = $line -split '\|', 2
        $pats = @($pats -split ',' | ForEach-Object { $_.Trim().ToLower() } | Where-Object { $_ })
        if ($name.Trim() -and $pats) { $list += [pscustomobject]@{ Name = $name.Trim(); Patterns = $pats } }
    }
    $list
}

function Update-Settings {
    if (-not (Test-Path $listPath)) { Set-Content -Path $listPath -Value $DefaultList -Encoding UTF8 -NoNewline }
    if (-not (Test-Path $sitePath)) { Set-Content -Path $sitePath -Value $DefaultSites -Encoding UTF8 -NoNewline }
    $s = '{0}|{1}|{2}' -f (Get-Item $cfgPath).LastWriteTimeUtc.Ticks, (Get-Item $listPath).LastWriteTimeUtc.Ticks,
                          (Get-Item $sitePath).LastWriteTimeUtc.Ticks
    if ($s -eq $script:stamp) { return $false }
    $script:stamp = $s
    $script:cfg = Get-Content $cfgPath -Raw | ConvertFrom-Json
    $script:allGames = [bool]$script:cfg.blockAllGames
    $script:siteBlock = [bool]$script:cfg.blockSites
    $script:apps = @(Read-NameList $listPath)
    $script:sitesList = @(Read-NameList $sitePath | ForEach-Object {
        [pscustomobject]@{ Name = $_.Name; Regexes = @($_.Patterns | ForEach-Object { ConvertTo-TitleRegex $_ }) }
    })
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

# ---- which game site (if any) a browser window is showing

function Get-BlockedSite([string]$title) {
    if (-not $title -or $title -match $ProtectedTitle) { return '' }
    foreach ($site in $sitesList) {
        foreach ($rx in $site.Regexes) { if ($rx.IsMatch($title)) { return $site.Name } }
    }
    return ''
}

$pidNames   = @{}   # process id -> process name, for the windows seen
$ignoredWin = @{}   # browser windows whose game tab survived being closed: one alert and one lock, then left alone

function Get-BrowserWindows {
    foreach ($w in [GuardWindows]::List()) {
        if ($w.ProcessId -eq $PID) { continue }
        if (-not $pidNames.ContainsKey($w.ProcessId)) {
            $p = Get-Process -Id $w.ProcessId -ErrorAction SilentlyContinue
            $pidNames[$w.ProcessId] = if ($p) { $p.ProcessName.ToLower() } else { '' }
        }
        $browser = $Browsers[$pidNames[$w.ProcessId]]
        if ($browser) { [pscustomobject]@{ Handle = $w.Handle; Title = $w.Title; Browser = $browser; Key = "$($w.Handle)|$($w.Title)" } }
    }
}

function Find-BlockedSites {
    if (-not $siteBlock -or -not $sitesList) { return @() }
    $hits = @()
    foreach ($w in Get-BrowserWindows) {
        if ($ignoredWin.ContainsKey($w.Key)) { continue }
        $site = Get-BlockedSite $w.Title
        if ($site) { $w | Add-Member -NotePropertyName Site -NotePropertyValue $site; $hits += $w }
    }
    $hits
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

function Invoke-Catch([string[]]$appNames, [string[]]$procNames, [bool]$stuck = $false, [string[]]$browsers = @()) {
    $when  = Get-Date
    $app   = (@($appNames | Sort-Object -Unique)) -join ' and '
    $what  = (@($procNames | Sort-Object -Unique)) -join ', '
    $today = 1
    if (Test-Path $logPath) {
        $today += @(Select-String -Path $logPath -Pattern ("^{0:yyyy-MM-dd}.*CAUGHT" -f $when)).Count
    }
    $at = "{0:h:mm tt} ({0:ddd d MMM})" -f $when
    if ($browsers.Count -gt 0) {
        $in = (@($browsers | Sort-Object -Unique)) -join ' and '
        if ($stuck) {
            $title = "PC guard: $app website could NOT be closed"
            $body  = "$app was opened in $in on $env:COMPUTERNAME at $at but the tab could not be closed. The PC is locked once and won't lock again for it. Close the tab yourself."
            Write-GuardLog ("CAUGHT  $app  (website in $in, signed in as $env:USERNAME)  COULD NOT CLOSE")
        } else {
            $title = "PC guard: $app website blocked"
            $body  = "$app was opened in $in on $env:COMPUTERNAME at $at and the tab was closed. The PC is now locked."
            Write-GuardLog ("CAUGHT  $app  (website in $in, signed in as $env:USERNAME)")
        }
        $body += "`nTab: $what`nTimes today: $today"
        $title = $title -replace '[^\x20-\x7E]', ''
        $sent = Send-PhonePing $body $title
        Show-Warning (Get-WarningText $app)
        if (-not $NoLock) { rundll32.exe user32.dll,LockWorkStation }
        Write-GuardLog ("Warning shown, " + $(if ($NoLock) { 'not locked (test)' } else { 'PC locked' }) + ", phone ping " + $(if ($sent) { 'sent' } else { 'FAILED' }))
        return
    }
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

if ($Sites) {
    "Game website block is " + $(if ($siteBlock) { 'ON' } else { 'OFF (turn it on in PC Guard > Game websites)' })
    $tabs = @(Get-BrowserWindows)
    if (-not $tabs) { 'No browser windows are open.' }
    foreach ($w in $tabs) {
        $site = Get-BlockedSite $w.Title
        $why  = if ($w.Title -match $ProtectedTitle) { 'always allowed' } elseif ($site) { "matches: $site" } else { 'allowed' }
        "[{0}] {1}`n    -> {2}" -f $w.Browser, $w.Title, $why
    }
    return
}

if ($Test) {
    Invoke-Catch @('Test app') @('TEST (nothing was running)')
    return
}

# One guard at a time
$created = $false
$mutex = New-Object System.Threading.Mutex($true, 'Local\RobloxGuard', [ref]$created)
if (-not $created) { return }

function Get-Blocking {
    (@($apps | ForEach-Object { $_.Name }) + @(if ($allGames) { 'all games' }) + @(if ($siteBlock) { 'game websites' })) -join ', '
}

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

    $siteHits = @(Find-BlockedSites)
    if ($siteHits.Count -gt 0) {
        foreach ($h in $siteHits) { [void][GuardWindows]::CloseTab($h.Handle); Start-Sleep -Milliseconds 200 }
        Start-Sleep -Milliseconds 1000
        $again = @(Find-BlockedSites)                     # tab didn't close, or the next tab is a game too
        foreach ($h in $again) { [GuardWindows]::CloseWindow($h.Handle) }
        $left = @()
        if ($again.Count -gt 0) { Start-Sleep -Milliseconds 1500; $left = @(Find-BlockedSites) }
        foreach ($h in $left) { $ignoredWin[$h.Key] = $true }
        if ($left.Count -gt 0) { Write-GuardLog ("Could not close tab: " + (($left | ForEach-Object { "$($_.Title) ($($_.Browser))" }) -join ', ')) }
        Invoke-Catch ($siteHits | ForEach-Object { $_.Site }) ($siteHits | ForEach-Object { $_.Title }) ($left.Count -gt 0) ($siteHits | ForEach-Object { $_.Browser })
    }
    if ($ignoredWin.Count) {                              # forget windows that closed or moved to another tab
        $live = @{}; foreach ($w in Get-BrowserWindows) { $live[$w.Key] = $true }
        foreach ($k in @($ignoredWin.Keys)) { if (-not $live.ContainsKey($k)) { $ignoredWin.Remove($k) } }
    }
    if ($pidNames.Count -gt 500) { $pidNames.Clear() }

    # forget processes that have ended
    if ($known.Count -gt 2000 -or $ignored.Count) {
        $live = @{}; foreach ($p in Get-Process -ErrorAction SilentlyContinue) { $live[(Get-ProcKey $p)] = $true }
        foreach ($k in @($ignored.Keys)) { if (-not $live.ContainsKey($k)) { $ignored.Remove($k) } }
        if ($known.Count -gt 2000) { foreach ($k in @($known.Keys)) { if (-not $live.ContainsKey($k)) { $known.Remove($k) } } }
    }
    Start-Sleep -Seconds 2
}
