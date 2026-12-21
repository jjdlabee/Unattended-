# PC Guard

Keeps your Windows PC on (so things like remote Claude sessions keep running) while stopping other people from using it.

- **Roblox block**: whenever Roblox starts, it's closed within about 2 seconds, a full-screen warning is shown, your phone gets an alert through [ntfy](https://ntfy.sh), and the PC locks.
- **Auto-lock**: optionally locks the PC after a few minutes idle. Programs keep running behind the lock screen.

Windows only. Uses the built-in Windows PowerShell 5.1, so there's nothing to install on the PC.

## What a catch looks like

1. Roblox is closed (Roblox Player/Studio, the Microsoft Store version, Bloxstrap, Fishstrap).
2. Your phone gets an alert: *"Roblox was opened on your PC at 3:42 PM (Mon 21 Dec) and was closed. The PC is now locked."* It includes what was opened and how many times today.
3. A red full-screen warning shows for 12 seconds. Alt+F4 doesn't close it.
4. The PC locks.

Every catch is logged in `guard-log.txt`.

## Setup on a new PC

1. **Lock down Windows**
   - Set a PIN: *Settings → Accounts → Sign-in options*.
   - Never sleep: *Settings → System → Power → Screen and sleep → "Make my device sleep after" = Never*.
2. **Get the files**: clone this repo (or copy the folder) anywhere.
3. **Install the guard**: in PowerShell, in this folder:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\install-guard.ps1
   ```
   This:
   - creates `guard-config.json` with a new private ntfy topic (if it doesn't exist yet)
   - starts the guard hidden and adds it to Windows startup
   - creates the four on/off shortcuts in this folder
   - prints your ntfy topic
4. **Set up your phone**
   1. Install **ntfy** (App Store / Google Play).
   2. Tap **+**, enter the topic the installer printed, keep the server as **ntfy.sh**, and tap **Subscribe**.
   3. Allow notifications. On Android, also let ntfy run in the background.

   To use the **same topic as another PC**, copy that PC's `guard-config.json` into this folder *before* step 3.
5. **Test it** (shows the warning, pings your phone, and locks the PC):
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\roblox-guard.ps1 -Test
   ```

## Turning things on and off

Double-click a shortcut in this folder. A popup confirms what it did.

| Shortcut | Does |
|---|---|
| Roblox Block - ON | Starts the guard, and it starts again at every sign-in |
| Roblox Block - OFF | Stops the guard and removes it from startup |
| Auto-Lock - ON | Locks after 5 minutes idle |
| Auto-Lock - OFF | No idle lock |

Or from PowerShell:

```powershell
.\install-guard.ps1              # block on
.\install-guard.ps1 -Uninstall   # block off
.\enable-autolock.ps1 -Minutes 10
.\enable-autolock.ps1 -Off
```

(Add `powershell -NoProfile -ExecutionPolicy Bypass -File` in front if scripts are blocked on your PC.)

## Settings: `guard-config.json`

| Key | Meaning |
|---|---|
| `ntfyTopic` | Your private ntfy topic. **Keep it secret**: anyone with it can read your alerts or send you fake ones. |
| `warningSeconds` | How long the red warning stays up |
| `warningText` | The warning message |

See `guard-config.example.json`. The real `guard-config.json`, `guard-log.txt` and the `.lnk` shortcuts are git-ignored.

## Files

| File | Purpose |
|---|---|
| `roblox-guard.ps1` | The guard loop (`-Test` simulates one catch) |
| `install-guard.ps1` | Install/start, or `-Uninstall`; makes the config and shortcuts |
| `enable-autolock.ps1` | Auto-lock on (`-Minutes N`) or `-Off` |

## Limits

- If the PC is locked, someone can only trigger this by unlocking it, so after a real alert, **change your PIN**.
- Someone who knows Task Manager can end the guard (it shows as *Windows PowerShell*).
- Holding the power button or restarting still works from the lock screen, and that ends anything running.
