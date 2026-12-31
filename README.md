# PC Guard + Phone Guard

Stops other people from playing Roblox, or any other game or app you choose, on your PC or phone while you're away, and tells you when they try. Your PC stays on, so things like remote Claude sessions keep running.

You choose what's blocked: Roblox is on the list to start with, you can add any app, and a **Block all games** switch covers games without listing them one by one. On a PC, **Game websites** also blocks browser games such as Poki, CrazyGames, Coolmath Games, now.gg and "unblocked games" sites.

When someone opens a blocked app:

1. It's stopped straight away. On a PC it's closed. On a phone it's covered by the warning and sent off the screen, because Android 14 and later don't let one app close another.
2. A full-screen red warning names the app, says it isn't allowed and that the owner has been told.
3. You get an alert on your phone through the free [ntfy](https://ntfy.sh) app: which device, what time, how many times today.
4. The device locks.

## Install

### Windows PC

Open **PowerShell** (Start → type `PowerShell` → Enter), paste this and press Enter:

```powershell
irm https://raw.githubusercontent.com/jjdlabee/Unattended-/main/setup.ps1 | iex
```

PC Guard opens and asks **what to block**: add apps, turn on **Block all games** and edit the warning message. Then it shows your **alert code**. The block is already on and starts with Windows. You can open PC Guard again from the Start menu or desktop.

> **Why a command and not an .exe?** Windows 11's Smart App Control blocks unsigned programs, and PowerShell isn't affected. If Smart App Control is off on your PC, you can use [`PCGuard-Setup.exe`](https://github.com/jjdlabee/Unattended-/releases/latest/download/PCGuard-Setup.exe) instead. Windows may say "Windows protected your PC": click **More info → Run anyway**.

### Android phone (Samsung and others)

1. On the phone, download **[PhoneGuard.apk](https://github.com/jjdlabee/Unattended-/releases/latest/download/PhoneGuard.apk)** and open it.
2. If asked, allow your browser or My Files to **install unknown apps**, then tap **Install**. Play Protect may say it doesn't recognise the app. That's normal for apps that aren't from the Play Store: tap **More details → Install anyway**.
3. Open **Phone Guard** and go through the checklist:
   - **Choose what to block**: Roblox is on the list. Switch on other apps, or **Block all games**.
   - **Usage access**: lets it see when a blocked app opens. If the switch is greyed out ("Controlled by Restricted Setting" / "App was denied access"), tap **Close**, go to **Settings → Apps → Phone Guard → ⋮ → Allow restricted settings**, confirm, then come back and turn it on.
   - **Appear on top**: shows the warning over the blocked app.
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
- **App block**: on or off. It's on after install and starts with Windows.
- **Game websites**: an on/off switch and a list of sites (Poki, CrazyGames, Coolmath Games, Friv, Miniclip, now.gg, the .io games, "unblocked games" and more). If a browser tab showing one is open, the tab is closed, then the warning, alert and lock follow as for apps. Add a site by typing its name or words from its tab title. Works in Chrome, Edge, Firefox, Brave, Opera and Vivaldi. To see what it would catch without closing anything, run `powershell -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\PCGuard\roblox-guard.ps1" -Sites`.
- **Choose apps and message**: the block list. Add a game that's running (open it first), or browse to its `.exe`. **Block all games** covers anything installed by Steam, Epic, EA, Ubisoft, Riot, GOG, Battle.net, Rockstar or the Xbox app; games installed elsewhere need adding. In the warning message, `{app}` becomes the app's name.
- **Auto-lock**: locks the PC after N minutes idle. It's off by default, so you can catch people in the act.
- **Open log**: every catch, with the time.
- **Uninstall**: removes everything.

**Phone Guard (Android)**
- **App block** and **Lock the phone after the warning** switches.
- **Choose apps**: switch on any installed app, or **Block all games** (every app Android lists as a game, including ones installed later).
- **Preview warning** and **Edit message** (`{app}` becomes the app's name).
- **Recent catches**.

## If you block the wrong thing (fail-safes)

Some apps can never be blocked, whatever the list says, so you can't lock yourself out:

- **PC:** anything that's part of Windows (everything in `C:\Windows`), File Explorer, Task Manager, Settings, PowerShell, Command Prompt, Windows Terminal, PC Guard, Claude and ntfy.
- **Phone:** Settings, the Phone app, your home screen, the system UI, the package installer, Phone Guard, Claude and ntfy.

Pages from Claude, GitHub and ntfy are never closed by **Game websites**, whatever the list says.

If something still goes wrong, these emergency resets put the list back to just Roblox and turn **Block all games** (and on a PC, **Game websites**) off:

| | Reset the list | Turn the block off completely |
|---|---|---|
| **PC** | Press **Win+R**, type `pcguard-reset`, press Enter | Win+R → `pcguard-reset off` |
| **Phone** | Dial `*#*#4357#*#*` in the Phone app | Turn off **App block** in Phone Guard |
| **Phone, over USB** | `adb shell am broadcast -a com.unattended.guard.RESET -p com.unattended.guard` | the same, plus `--ez off true` |

On the PC your old list is kept as `block-list.backup.txt`. Some phone makers' Phone apps ignore `*#*#` codes; if yours does, start the phone in **Safe mode** (hold the power-off button), which stops all downloaded apps, then open Phone Guard after restarting normally.

## Limits

- A locked device can only trigger this if someone unlocks it. If you get an alert while the device was locked, **change your PIN**.
- On a PC, someone who knows Task Manager can end the guard (it shows as *Windows PowerShell*). On a phone, someone who knows how can turn off Usage access in Settings.
- The power button still works from the lock screen. Restarting the PC ends anything that was running.
- If PC Guard can't close a blocked app (for example, someone ran it as administrator), you get a **"… could NOT be closed"** alert and the PC locks once. It won't keep locking you out. End the app in Task Manager.
- **Game websites** reads the title of the tab that's showing, so a game in a background tab is caught when someone switches to it. A site that doesn't put its name in the tab title isn't caught until you add words that are in it. A browser not listed above isn't checked. The tab is closed with Ctrl+W. If that doesn't work, the whole browser window is closed, and if even that fails you get a **"… could NOT be closed"** alert.
- **Block all games** on a PC works from the folders the big launchers install to, so a game installed somewhere else isn't covered until you add it. On a phone it relies on the app marking itself as a game, which nearly all games do.
- Phone Guard pauses while the screen is off or locked, so it uses almost no battery then. While the phone is in use it checks every 1.5 seconds.

## For developers

| Path | What it is |
|---|---|
| `roblox-guard.ps1` | The Windows guard loop (`-Test` simulates a catch, `-NoLock` skips the lock, `-Sites` lists browser tabs and what they match). Reads `block-list.txt` (one app per line, `Name|process,process`, `*` allowed), `site-list.txt` (one site per line, `Name|words,words`, matched as whole words against browser window titles, `*` allowed) and `guard-config.json`, and picks up changes without a restart |
| `reset-guard.ps1` | Emergency reset behind `pcguard-reset` (`off` turns the block off) |
| `install-guard.ps1` | Turns the guard on or off (`-Uninstall`), makes the config and shortcuts |
| `enable-autolock.ps1` | Auto-lock on (`-Minutes N`) or `-Off` |
| `setup.ps1` | Windows installer (one-liner above, or run from a clone) |
| `windows-app/` | PC Guard window (C#, .NET Framework 4, WinForms). `build.ps1` makes the .exe; `PCGuard.ps1` runs it without an .exe |
| `android/` | Phone Guard (Kotlin, Material 3, minSdk 28). A foreground service polls UsageStatsManager for blocked packages (or `ApplicationInfo.CATEGORY_GAME`); the warning is a full-screen activity started over it; locking uses a device-admin force-lock policy |
| `.github/workflows/release.yml` | Builds the APK and .exe and publishes a release when a `v*` tag is pushed |

The Windows files install to `%LOCALAPPDATA%\PCGuard`. `guard-config.json` there holds the alert code, warning text, `blockAllGames` and `blockSites`; `block-list.txt` holds the block list and `site-list.txt` the game websites. See `guard-config.example.json`.

Build the APK locally with JDK 17 and the Android SDK: `cd android && ./gradlew assembleRelease`. Release signing uses the `GUARD_KEYSTORE*` and `GUARD_KEY_*` environment variables, or the repo secrets in CI. Without them it falls back to the debug key.
