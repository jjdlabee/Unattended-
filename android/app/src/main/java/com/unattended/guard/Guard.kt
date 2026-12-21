package com.unattended.guard

import android.Manifest
import android.app.ActivityManager
import android.app.AppOpsManager
import android.app.admin.DeviceAdminReceiver
import android.app.admin.DevicePolicyManager
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.ApplicationInfo
import android.content.pm.PackageManager
import android.os.Build
import android.os.PowerManager
import android.os.Process
import android.provider.Settings
import android.util.Log
import androidx.core.content.ContextCompat

/** Permission checks and actions shared by the screens and the monitor. */
object Guard {
    const val TAG = "PhoneGuard"

    /** Never blocked, whatever the list says: so you can always get back in and fix things. */
    private val ALWAYS_ALLOWED = setOf(
        "com.android.settings", "com.android.systemui", "com.android.phone", "com.android.server.telecom",
        "com.android.dialer", "com.google.android.dialer", "com.samsung.android.dialer", "com.samsung.android.app.telephonyui",
        "com.android.emergency", "com.samsung.android.emergency", "com.google.android.apps.safetyhub",
        "com.android.packageinstaller", "com.google.android.packageinstaller", "com.google.android.permissioncontroller",
        "com.android.permissioncontroller", "com.sec.android.app.launcher", "com.google.android.apps.nexuslauncher",
        "io.heckel.ntfy", "com.anthropic.claude"
    )

    fun isProtected(c: Context, pkg: String): Boolean {
        if (pkg == c.packageName || pkg in ALWAYS_ALLOWED) return true
        val pm = c.packageManager
        val home = pm.resolveActivity(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME), PackageManager.MATCH_DEFAULT_ONLY)
        if (home?.activityInfo?.packageName == pkg) return true
        val dialer = try { (c.getSystemService(Context.TELECOM_SERVICE) as android.telecom.TelecomManager).defaultDialerPackage } catch (_: Exception) { null }
        return dialer == pkg
    }

    private val labels = HashMap<String, String>()
    private val games = HashMap<String, Boolean>()

    fun label(c: Context, pkg: String): String = labels.getOrPut(pkg) {
        try {
            val pm = c.packageManager
            pm.getApplicationLabel(pm.getApplicationInfo(pkg, 0)).toString()
        } catch (_: Exception) {
            if (pkg == Prefs.ROBLOX) "Roblox" else pkg
        }
    }

    fun isGame(c: Context, pkg: String): Boolean = games.getOrPut(pkg) {
        try {
            val ai = c.packageManager.getApplicationInfo(pkg, 0)
            @Suppress("DEPRECATION")
            (Build.VERSION.SDK_INT >= 26 && ai.category == ApplicationInfo.CATEGORY_GAME) ||
                (ai.flags and ApplicationInfo.FLAG_IS_GAME) != 0
        } catch (_: Exception) {
            false
        }
    }

    /** The app's name if it's blocked, otherwise null. */
    fun blockedName(c: Context, prefs: Prefs, pkg: String): String? {
        if (isProtected(c, pkg)) return null
        if (pkg in prefs.blocked || (prefs.allGames && isGame(c, pkg))) return label(c, pkg)
        return null
    }

    fun hasUsageAccess(c: Context): Boolean {
        val ops = c.getSystemService(Context.APP_OPS_SERVICE) as AppOpsManager
        val mode = if (Build.VERSION.SDK_INT >= 29)
            ops.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), c.packageName)
        else
            @Suppress("DEPRECATION") ops.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, Process.myUid(), c.packageName)
        return mode == AppOpsManager.MODE_ALLOWED
    }

    fun canShowOverApps(c: Context) = Settings.canDrawOverlays(c)

    fun canNotify(c: Context) = Build.VERSION.SDK_INT < 33 ||
        ContextCompat.checkSelfPermission(c, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED

    fun ignoresBattery(c: Context) =
        (c.getSystemService(Context.POWER_SERVICE) as PowerManager).isIgnoringBatteryOptimizations(c.packageName)

    fun admin(c: Context) = ComponentName(c, AdminReceiver::class.java)
    fun canLock(c: Context) = (c.getSystemService(Context.DEVICE_POLICY_SERVICE) as DevicePolicyManager).isAdminActive(admin(c))
    fun removeLock(c: Context) = (c.getSystemService(Context.DEVICE_POLICY_SERVICE) as DevicePolicyManager).removeActiveAdmin(admin(c))

    fun lockNow(c: Context) {
        if (canLock(c)) (c.getSystemService(Context.DEVICE_POLICY_SERVICE) as DevicePolicyManager).lockNow()
    }

    /** Ready to block: can see Roblox open and can put the warning over it. */
    fun ready(c: Context) = hasUsageAccess(c) && canShowOverApps(c)

    fun start(c: Context) {
        if (!Prefs(c).blockOn || !hasUsageAccess(c)) {
            Log.i(TAG, "not starting: blockOn=${Prefs(c).blockOn} usage=${hasUsageAccess(c)}")
            return
        }
        try {
            ContextCompat.startForegroundService(c, Intent(c, MonitorService::class.java))
        } catch (e: Exception) {
            Log.w(TAG, "could not start monitor", e)
        }
    }

    fun stop(c: Context) = c.stopService(Intent(c, MonitorService::class.java))

    fun goHome(c: Context) {
        c.startActivity(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
    }

    fun close(c: Context, pkg: String) {
        try {
            (c.getSystemService(Context.ACTIVITY_SERVICE) as ActivityManager).killBackgroundProcesses(pkg)
        } catch (_: Exception) {
        }
    }

    fun deviceName(c: Context): String =
        Settings.Global.getString(c.contentResolver, "device_name")?.takeIf { it.isNotBlank() }
            ?: "${Build.MANUFACTURER} ${Build.MODEL}"
}

/**
 * Emergency reset, for when the wrong app was blocked:
 *  - dial  *#*#4357#*#*  (H-E-L-P) in the Phone app, or
 *  - adb shell am broadcast -a com.unattended.guard.RESET -p com.unattended.guard            (list back to Roblox)
 *  - adb shell am broadcast -a com.unattended.guard.RESET -p com.unattended.guard --ez off true  (block off)
 */
class ResetReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        // the Phone app sends the code several times at once: act on it once
        val now = android.os.SystemClock.elapsedRealtime()
        if (now - lastReset < 3000) return
        lastReset = now
        val prefs = Prefs(context)
        val off = intent.getBooleanExtra("off", false)
        Log.i(TAG_RESET, "reset (${intent.action}) off=$off")
        val msg = if (off) {
            prefs.blockOn = false
            prefs.addLog("App block turned off (emergency reset)")
            Guard.stop(context)
            "Phone Guard: app block turned off"
        } else {
            prefs.resetBlockList()
            "Phone Guard reset: only Roblox is blocked now"
        }
        android.widget.Toast.makeText(context, msg, android.widget.Toast.LENGTH_LONG).show()
        try {
            context.startActivity(Intent(context, MainActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP))
        } catch (_: Exception) {
        }
    }

    companion object {
        private const val TAG_RESET = "PhoneGuard"
        private var lastReset = 0L
    }
}

/** Lets the app lock the screen (only the force-lock policy). */
class AdminReceiver : DeviceAdminReceiver()

/** Starts watching again after a restart or an app update. */
class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        Log.i(Guard.TAG, "received ${intent.action}")
        Guard.start(context)
    }
}
