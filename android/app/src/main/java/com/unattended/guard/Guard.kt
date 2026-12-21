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
    val BLOCKED = setOf("com.roblox.client")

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

/** Lets the app lock the screen (only the force-lock policy). */
class AdminReceiver : DeviceAdminReceiver()

/** Starts watching again after a restart or an app update. */
class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        Log.i(Guard.TAG, "received ${intent.action}")
        Guard.start(context)
    }
}
