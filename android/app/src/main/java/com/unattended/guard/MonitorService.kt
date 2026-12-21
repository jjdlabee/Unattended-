package com.unattended.guard

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.KeyguardManager
import android.app.Service
import android.app.usage.UsageEvents
import android.app.usage.UsageStatsManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import java.text.DateFormat
import java.util.Date

/**
 * Runs in the background (with a quiet notification) and, while the phone is unlocked and in use,
 * checks every 1.5 seconds, using Usage access, whether a blocked app (Roblox, others on the list, or
 * any game if "Block all games" is on) has come to the screen. If it has: the warning goes over it,
 * the app is closed where Android allows, the owner gets an alert, and the phone locks.
 *
 * To save battery it does nothing at all while the screen is off or on the lock screen (nothing can
 * be played then): it sleeps until Android says the phone was unlocked, then catches up at once.
 */
class MonitorService : Service() {

    private val handler = Handler(Looper.getMainLooper())
    private var lastSeen = 0L
    private var lastCatch = 0L

    private var ticks = 0
    private var polling = false
    private var receiverOn = false

    private val tick = object : Runnable {
        override fun run() {
            if (!inUse()) { pause(); return }
            check()
            if (polling) handler.postDelayed(this, POLL_MS)
        }
    }

    /** Screen off / unlocked: stop or restart the checks. */
    private val screenReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            when (intent.action) {
                Intent.ACTION_SCREEN_OFF -> pause()
                Intent.ACTION_USER_PRESENT, Intent.ACTION_SCREEN_ON -> if (inUse()) resume()
            }
        }
    }

    private fun inUse(): Boolean {
        val pm = getSystemService(Context.POWER_SERVICE) as PowerManager
        val km = getSystemService(Context.KEYGUARD_SERVICE) as KeyguardManager
        return pm.isInteractive && !km.isKeyguardLocked
    }

    private fun resume() {
        if (polling) return
        polling = true
        android.util.Log.i(Guard.TAG, "checks on (phone in use)")
        handler.removeCallbacks(tick)
        handler.post(tick)
    }

    private fun pause() {
        if (polling) android.util.Log.i(Guard.TAG, "checks paused (screen off or locked)")
        polling = false
        handler.removeCallbacks(tick)
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        startInForeground()
        if (lastSeen == 0L) lastSeen = System.currentTimeMillis()
        if (!receiverOn) {
            registerReceiver(screenReceiver, IntentFilter().apply {
                addAction(Intent.ACTION_SCREEN_OFF)
                addAction(Intent.ACTION_SCREEN_ON)
                addAction(Intent.ACTION_USER_PRESENT)
            })
            receiverOn = true
        }
        polling = false
        if (inUse()) resume()
        return START_STICKY
    }

    override fun onDestroy() {
        pause()
        if (receiverOn) { unregisterReceiver(screenReceiver); receiverOn = false }
        super.onDestroy()
    }

    private fun check() {
        val prefs = Prefs(this)
        // settings rarely change: re-check the switch every tick (cheap), Usage access every ~15 s
        if (!prefs.blockOn || (ticks++ % 10 == 0 && !Guard.hasUsageAccess(this))) {
            android.util.Log.i(Guard.TAG, "monitor stopping: blockOn=${prefs.blockOn} usage=${Guard.hasUsageAccess(this)}")
            stopSelf()
            return
        }
        val usm = getSystemService(Context.USAGE_STATS_SERVICE) as UsageStatsManager
        val now = System.currentTimeMillis()
        val events = usm.queryEvents(lastSeen - 1000, now + 1000)
        val e = UsageEvents.Event()
        var opened: String? = null
        var name: String? = null
        while (events.hasNextEvent()) {
            events.getNextEvent(e)
            if (e.timeStamp <= lastSeen) continue
            // ACTIVITY_RESUMED (API 29+) has the same value as the older MOVE_TO_FOREGROUND
            if (e.eventType == UsageEvents.Event.ACTIVITY_RESUMED) {
                val blocked = Guard.blockedName(this, prefs, e.packageName)
                if (blocked != null) { opened = e.packageName; name = blocked }
            }
            lastSeen = maxOf(lastSeen, e.timeStamp)
        }
        if (opened != null && name != null) onCaught(prefs, opened, name)
    }

    private fun onCaught(prefs: Prefs, pkg: String, app: String) {
        val now = System.currentTimeMillis()
        val showing = now - lastCatch < (prefs.warningSeconds + 3) * 1000L

        if (Guard.canShowOverApps(this)) {
            startActivity(
                Intent(this, WarningActivity::class.java)
                    .putExtra(WarningActivity.EXTRA_APP, app)
                    .putExtra(WarningActivity.EXTRA_PACKAGE, pkg)
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_NO_ANIMATION)
            )
        } else {
            Guard.goHome(this)
        }
        // Android 13 and older let us close the app once it has left the screen (Android 14+ only allows
        // closing our own processes, so there it is just covered, sent home and the phone locked).
        val ws = prefs.warningSeconds * 1000L
        for (delay in longArrayOf(800, ws + 2000, ws + 6000, ws + 15000)) {
            handler.postDelayed({ Guard.close(this, pkg) }, delay)
        }
        if (showing) return // reopened while the warning is up: covered again, no second alert

        lastCatch = now
        prefs.addLog("$app blocked")
        val locked = prefs.lockAfter && Guard.canLock(this)
        Ntfy.send(
            prefs.topic,
            "Phone guard: $app blocked",
            "$app was opened on ${Guard.deviceName(this)} at ${DateFormat.getTimeInstance(DateFormat.SHORT).format(Date())} and was blocked." +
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
            .setContentText("Blocked apps are covered as soon as they open.")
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
        private const val POLL_MS = 1500L
    }
}
