# Auto-lock: after N minutes idle, a blank screen saver starts and you must
# sign in (PIN/password) to get back in. Programs keep running.
#   -Minutes 5   idle time before locking (default 5)
#   -Off         turn auto-lock off
#   -Popup       show a confirmation box (used by the shortcuts)
param([int]$Minutes = 5, [switch]$Off, [switch]$Popup)

$desk = 'HKCU:\Control Panel\Desktop'

Add-Type -Namespace Win32 -Name SPI -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true)]
public static extern bool SystemParametersInfo(uint action, uint param, System.IntPtr vparam, uint flags);
'@
$flags = 3  # SPIF_UPDATEINIFILE | SPIF_SENDCHANGE

if ($Off) {
    [void][Win32.SPI]::SystemParametersInfo(0x0011, 0, [IntPtr]::Zero, $flags)               # screen saver off
    $msg = 'Auto-lock is OFF. The PC will not lock by itself.'
} else {
    Set-ItemProperty $desk -Name 'SCRNSAVE.EXE' -Value 'C:\Windows\System32\scrnsave.scr'
    [void][Win32.SPI]::SystemParametersInfo(0x0011, 1, [IntPtr]::Zero, $flags)               # screen saver on
    [void][Win32.SPI]::SystemParametersInfo(0x000F, $Minutes * 60, [IntPtr]::Zero, $flags)    # timeout
    [void][Win32.SPI]::SystemParametersInfo(0x0077, 1, [IntPtr]::Zero, $flags)               # require sign-in on resume
    $msg = "Auto-lock is ON: the PC locks after $Minutes minutes idle."
}

Get-ItemProperty $desk | Select-Object 'SCRNSAVE.EXE', ScreenSaveActive, ScreenSaveTimeOut, ScreenSaverIsSecure | Format-List
$msg

if ($Popup) {
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show($msg, 'Auto-lock')
}
