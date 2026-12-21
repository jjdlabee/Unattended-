package com.unattended.guard

import android.accessibilityservice.AccessibilityService
import android.app.ActivityManager
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.provider.Settings
import android.view.accessibility.AccessibilityEvent

/**
 * Watches for Roblox coming to the screen (the service config only lets Roblox's events through).
 * When it does: back to the home screen, Roblox is closed, a warning shows, the owner is pinged,
 * then the phone locks.
 */
class GuardService : AccessibilityService() {

    private val handler = Handler(Looper.getMainLooper())
    private var lastCatch = 0L

    override fun onServiceConnected() {
        instance = this
    }

    override fun onUnbind(intent: Intent?): Boolean {
        instance = null
        return super.onUnbind(intent)
    }

    override fun onDestroy() {
        instance = null
        super.onDestroy()
    }

    override fun onInterrupt() {}

    override fun onAccessibilityEvent(event: AccessibilityEvent) {
        if (event.eventType != AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) return
        val pkg = event.packageName?.toString() ?: return
        if (pkg !in BLOCKED) return
        val prefs = Prefs(this)
        if (!prefs.blockOn) return

        performGlobalAction(GLOBAL_ACTION_HOME)
        handler.postDelayed({ closeApp(pkg) }, 700)

        // Reopened while a warning is already up: just send it home again.
        val now = SystemClock.elapsedRealtime()
        if (now - lastCatch < (prefs.warningSeconds + 5) * 1000L) return
        lastCatch = now

        prefs.addLog("Roblox blocked")
        val count = prefs.catchesToday()
        Ntfy.send(
            prefs.topic,
            "Phone guard: Roblox blocked",
            "Roblox was opened on ${deviceName(this)} at ${java.text.DateFormat.getTimeInstance(java.text.DateFormat.SHORT).format(java.util.Date())} and was closed. " +
                (if (prefs.lockAfter) "The phone is now locked." else "") + "\nTimes today: $count",
            "rotating_light"
        )
        startActivity(
            Intent(this, WarningActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TASK or Intent.FLAG_ACTIVITY_NO_ANIMATION)
        )
    }

    private fun closeApp(pkg: String) {
        try {
            (getSystemService(Context.ACTIVITY_SERVICE) as ActivityManager).killBackgroundProcesses(pkg)
        } catch (_: Exception) {
        }
    }

    fun lockScreen() = performGlobalAction(GLOBAL_ACTION_LOCK_SCREEN)

    companion object {
        val BLOCKED = setOf("com.roblox.client")

        @Volatile
        var instance: GuardService? = null

        fun isEnabled(context: Context): Boolean {
            val enabled = Settings.Secure.getString(
                context.contentResolver, Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES
            ) ?: return false
            return enabled.split(':').any { it.startsWith(context.packageName + "/") }
        }

        fun deviceName(context: Context): String =
            Settings.Global.getString(context.contentResolver, "device_name")?.takeIf { it.isNotBlank() }
                ?: "${Build.MANUFACTURER} ${Build.MODEL}"
    }
}
