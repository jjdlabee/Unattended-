# PC Guard + Phone Guard

Stops other people from playing Roblox on your PC or phone while you're away, and tells you when they try. Your PC stays on, so things like remote Claude sessions keep running.

When someone opens Roblox:

1. Roblox is stopped straight away. On a PC it's closed. On a phone it's covered by the warning and sent off the screen, because Android 14 and later don't let one app close another.
2. A full-screen red warning says it's not their device and the owner has been told.
3. You get an alert on your phone through the free [ntfy](https://ntfy.sh) app: which device, what time, how many times today.
4. The device locks.

## Install

### Windows PC

Open **PowerShell** (Start → type `PowerShell` → Enter), paste this and press Enter:

```powershell
irm https://raw.githubusercontent.com/jjdlabee/Unattended-/main/setup.ps1 | iex
```

PC Guard opens and shows your **alert code**. The Roblox block is already on and starts with Windows. You can open PC Guard again from the Start menu or desktop.

> **Why a command and not an .exe?** Windows 11's Smart App Control blocks unsigned programs, and PowerShell isn't affected. If Smart App Control is off on your PC, you can use [`PCGuard-Setup.exe`](https://github.com/jjdlabee/Unattended-/releases/latest/download/PCGuard-Setup.exe) instead. Windows may say "Windows protected your PC": click **More info → Run anyway**.

### Android phone (Samsung and others)

1. On the phone, download **[PhoneGuard.apk](https://github.com/jjdlabee/Unattended-/releases/latest/download/PhoneGuard.apk)** and open it.
2. If asked, allow your browser or My Files to **install unknown apps**, then tap **Install**. Play Protect may say it doesn't recognise the app. That's normal for apps that aren't from the Play Store: tap **More details → Install anyway**.
3. Open **Phone Guard** and tap **Allow** on each step of the checklist:
   - **Usage access**: lets it see when Roblox opens. If the switch is greyed out ("Controlled by Restricted Setting" / "App was denied access"), tap **Close**, go to **Settings → Apps → Phone Guard → ⋮ → Allow restricted settings**, confirm, then come back and turn it on.
   - **Appear on top**: shows the warning over Roblox.
   - **Notifications**: keeps it running in the background, with a quiet "Phone Guard is on" notification.
   - **Battery: unrestricted**: stops Samsung from putting it to sleep.
   - **Lock the phone** (optional): lets it lock the screen after the warning. Turn this off in Phone Guard before you uninstall.
4. The badge at the top turns green: **Protecting**.

Phone Guard doesn't use Accessibility, SMS or notification access. Those are the permissions Play Protect blocks in apps installed outside the Play Store.

### Alerts on your phone

1. Install **ntfy** from Google Play or the App Store.
2. Tap **+**, enter the alert code from PC Guard (or Phone Guard), keep the server as `ntfy.sh` and tap **Subscribe**.
3. Use **Send test alert** in PC Guard or Phone Guard to check it works.

To get PC and phone alerts in one place, use the same code on both. In Phone Guard, paste the PC's code and tap **Save**. In PC Guard, use **Use a different code**.

Keep the code private. Anyone who has it can read your alerts or send you fake ones.

## Using it

**PC Guard (Windows)**
- **Roblox block**: on or off. It's on after install and starts with Windows.
- **Auto-lock**: locks the PC after N minutes idle. It's off by default, so you can catch people in the act.
- **Open log**: every catch, with the time.
- **Uninstall**: removes everything.

**Phone Guard (Android)**
- **Roblox block** and **Lock the phone after the warning** switches.
- **Preview warning** and **Edit message**.
- **Recent catches**.

## Limits

- A locked device can only trigger this if someone unlocks it. If you get an alert while the device was locked, **change your PIN**.
- On a PC, someone who knows Task Manager can end the guard (it shows as *Windows PowerShell*). On a phone, someone who knows how can turn off Usage access in Settings.
- The power button still works from the lock screen. Restarting the PC ends anything that was running.
- If PC Guard can't close Roblox (for example, someone ran it as administrator), you get a **"Roblox could NOT be closed"** alert and the PC locks once. It won't keep locking you out. End Roblox in Task Manager.
- Phone Guard pauses while the screen is off or locked, so it uses almost no battery then. While the phone is in use it checks every 1.5 seconds.

## For developers

| Path | What it is |
|---|---|
| `roblox-guard.ps1` | The Windows guard loop (`-Test` simulates a catch, `-NoLock` skips the lock) |
| `install-guard.ps1` | Turns the guard on or off (`-Uninstall`), makes the config and shortcuts |
| `enable-autolock.ps1` | Auto-lock on (`-Minutes N`) or `-Off` |
| `setup.ps1` | Windows installer (one-liner above, or run from a clone) |
| `windows-app/` | PC Guard window (C#, .NET Framework 4, WinForms). `build.ps1` makes the .exe; `PCGuard.ps1` runs it without an .exe |
| `android/` | Phone Guard (Kotlin, Material 3, minSdk 28). A foreground service polls UsageStatsManager for `com.roblox.client`; the warning is a full-screen activity started over it; locking uses a device-admin force-lock policy |
| `.github/workflows/release.yml` | Builds the APK and .exe and publishes a release when a `v*` tag is pushed |

The Windows files install to `%LOCALAPPDATA%\PCGuard`. `guard-config.json` there holds the alert code and warning text. See `guard-config.example.json`.

Build the APK locally with JDK 17 and the Android SDK: `cd android && ./gradlew assembleRelease`. Release signing uses the `GUARD_KEYSTORE*` and `GUARD_KEY_*` environment variables, or the repo secrets in CI. Without them it falls back to the debug key.
