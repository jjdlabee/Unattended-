package com.unattended.guard

import android.os.Bundle
import android.os.CountDownTimer
import android.view.WindowManager
import android.widget.TextView
import androidx.activity.OnBackPressedCallback
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat

/** Full-screen red warning. Can't be dismissed with Back; when the countdown ends the phone locks. */
class WarningActivity : AppCompatActivity() {

    private var timer: CountDownTimer? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_warning)
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        WindowInsetsControllerCompat(window, window.decorView).apply {
            hide(WindowInsetsCompat.Type.systemBars())
            systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        }

        val prefs = Prefs(this)
        val preview = intent.getBooleanExtra(EXTRA_PREVIEW, false)
        val app = intent.getStringExtra(EXTRA_APP) ?: (if (preview) "Roblox" else "This app")
        val pkg = intent.getStringExtra(EXTRA_PACKAGE)
        findViewById<TextView>(R.id.warningText).text = prefs.warningFor(app)
        val countdown = findViewById<TextView>(R.id.countdown)

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() { /* ignored on purpose */ }
        })

        val willLock = prefs.lockAfter && !preview && Guard.canLock(this)
        timer = object : CountDownTimer(prefs.warningSeconds * 1000L, 250) {
            override fun onTick(ms: Long) {
                val s = (ms / 1000) + 1
                countdown.text = if (willLock) "Locking in $s" else if (preview) "Preview, closing in $s" else "Closing in $s"
            }

            override fun onFinish() {
                if (!preview) {
                    Guard.goHome(this@WarningActivity)
                    if (pkg != null) {
                        val ctx = applicationContext
                        android.os.Handler(mainLooper).postDelayed({ Guard.close(ctx, pkg) }, 1500)
                    }
                }
                if (willLock) Guard.lockNow(this@WarningActivity)
                finishAndRemoveTask()
            }
        }.start()
    }

    override fun onDestroy() {
        timer?.cancel()
        super.onDestroy()
    }

    companion object {
        const val EXTRA_PREVIEW = "preview"
        const val EXTRA_APP = "app"
        const val EXTRA_PACKAGE = "package"
    }
}
