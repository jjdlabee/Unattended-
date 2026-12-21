package com.unattended.guard

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import java.text.DateFormat
import java.util.Date

/**
 * Runs in the background (with a quiet notification) and checks once a second, using Usage access,
 * whether Roblox has come to the screen. If it has: the warning goes over it, Roblox is closed,
 * the owner gets an alert, and the phone locks.
 */
class MonitorService : Service() {

    private val handler = Handler(Looper.getMainLooper())
    private var lastSeen = 0L
    private var lastCatch = 0L

    private val tick = object : Runnable {
        override fun run() {
            check()
            val screenOn = (getSystemService(Context.POWER_SERVICE) as PowerManager).isInteractive
            handler.postDelayed(this, if (screenOn) 1000L else 5000L)
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        startInForeground()
        if (lastSeen == 0L) lastSeen = System.currentTimeMillis()
        handler.removeCallbacks(tick)
        handler.post(tick)
        return START_STICKY
    }

    override fun onDestroy() {
        handler.removeCallbacks(tick)
        super.onDestroy()
    }

    private fun check() {
        val prefs = Prefs(this)
        if (!prefs.blockOn || !Guard.hasUsageAccess(this)) {
            android.util.Log.i(Guard.TAG, "monitor stopping: blockOn=${prefs.blockOn} usage=${Guard.hasUsageAccess(this)}")
            stopSelf()
            return
        }
        val usm = getSystemService(Context.USAGE_STATS_SERVICE) as UsageStatsManager
        val now = System.currentTimeMillis()
        val events = usm.queryEvents(lastSeen - 1000, now + 1000)
        val e = UsageEvents.Event()
        var opened: String? = null
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            if (e.timeStamp <= lastSeen) continue
            // ACTIVITY_RESUMED (API 29+) has the same value as the older MOVE_TO_FOREGROUND
            if (e.eventType == UsageEvents.Event.ACTIVITY_RESUMED && e.packageName in Guard.BLOCKED) opened = e.packageName
            lastSeen = maxOf(lastSeen, e.timeStamp)
        }
        if (opened != null) onCaught(prefs, opened)
    }

    private fun onCaught(prefs: Prefs, pkg: String) {
        val now = System.currentTimeMillis()
        val showing = now - lastCatch < (prefs.warningSeconds + 3) * 1000L

        if (Guard.canShowOverApps(this)) {
            startActivity(
                Intent(this, WarningActivity::class.java)
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_NO_ANIMATION)
            )
        } else {
            Guard.goHome(this)
        }
        // Android 13 and older let us close Roblox once it has left the screen (Android 14+ only allows
        // closing our own processes, so there Roblox is just covered, sent home and the phone locked).
        val ws = prefs.warningSeconds * 1000L
        for (delay in longArrayOf(800, ws + 2000, ws + 6000, ws + 15000)) {
            handler.postDelayed({ Guard.close(this, pkg) }, delay)
        }
        if (showing) return // reopened while the warning is up: covered again, no second alert

        lastCatch = now
        prefs.addLog("Roblox blocked")
        val locked = prefs.lockAfter && Guard.canLock(this)
        Ntfy.send(
            prefs.topic,
            "Phone guard: Roblox blocked",
            "Roblox was opened on ${Guard.deviceName(this)} at ${DateFormat.getTimeInstance(DateFormat.SHORT).format(Date())} and was blocked." +
                (if (locked) " The phone is now locked." else "") + "\nTimes today: ${prefs.catchesToday()}",
            "rotating_light"
        )
    }

    private fun startInForeground() {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= 26) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL, "Protection", NotificationManager.IMPORTANCE_MIN).apply {
                    description = "Shown while Phone Guard is watching for Roblox"
                    setShowBadge(false)
                }
            )
        }
        val open = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE
        )
        val n: Notification = Notification.Builder(this, CHANNEL)
            .setSmallIcon(R.drawable.ic_notify)
            .setContentTitle("Phone Guard is on")
            .setContentText("Roblox will be blocked if it's opened.")
            .setContentIntent(open)
            .setOngoing(true)
            .build()
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(1, n)
        }
    }

    companion object {
        private const val CHANNEL = "protection"
    }
}
