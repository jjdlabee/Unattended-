package com.unattended.guard

import android.Manifest
import android.annotation.SuppressLint
import android.app.admin.DevicePolicyManager
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.res.ColorStateList
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.view.LayoutInflater
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import com.google.android.material.button.MaterialButton
import com.google.android.material.card.MaterialCardView
import com.google.android.material.materialswitch.MaterialSwitch
import com.google.android.material.textfield.TextInputEditText
import com.google.android.material.textfield.TextInputLayout

class MainActivity : AppCompatActivity() {

    private lateinit var prefs: Prefs

    /** One line of the setup checklist. */
    private class Step(
        val title: String,
        val body: String,
        val optional: Boolean,
        val done: () -> Boolean,
        val doneLabel: String?,
        val onDone: (() -> Unit)?,
        val allowLabel: String = "Allow",
        val allow: () -> Unit
    )

    private lateinit var steps: List<Step>

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        prefs = Prefs(this)

        steps = listOf(
            Step("Choose what to block", "Roblox is on the list. Add other apps, or block all games.", false,
                { prefs.appsChosen }, "Change", { chooseApps() }, "Choose") { chooseApps(setup = true) },
            Step("Usage access", "Lets Phone Guard see when a blocked app opens.", false,
                { Guard.hasUsageAccess(this) }, null, null) {
                open(Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS, Uri.parse("package:$packageName")),
                    Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS))
            },
            Step("Appear on top", "Shows the warning over the blocked app.", false,
                { Guard.canShowOverApps(this) }, null, null) {
                open(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")))
            },
            Step("Notifications", "Lets Phone Guard keep running in the background.", false,
                { Guard.canNotify(this) }, null, null) {
                if (Build.VERSION.SDK_INT >= 33) requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 1)
            },
            Step("Battery: unrestricted", "Stops Samsung from putting Phone Guard to sleep.", false,
                { Guard.ignoresBattery(this) }, null, null) { askBattery() },
            Step("Lock the phone", "Locks the screen after the warning. Turn this off before uninstalling.", true,
                { Guard.canLock(this) }, "Remove", { Guard.removeLock(this); refreshSoon() }) {
                open(Intent(DevicePolicyManager.ACTION_ADD_DEVICE_ADMIN)
                    .putExtra(DevicePolicyManager.EXTRA_DEVICE_ADMIN, Guard.admin(this))
                    .putExtra(DevicePolicyManager.EXTRA_ADD_EXPLANATION,
                        "Phone Guard only uses this to lock the screen after someone opens a blocked app."))
            }
        )

        // Alerts
        val topicLayout = findViewById<TextInputLayout>(R.id.topicLayout)
        val topicInput = findViewById<TextInputEditText>(R.id.topicInput)
        topicInput.setText(prefs.topic)
        findViewById<MaterialButton>(R.id.saveTopic).setOnClickListener {
            val t = topicInput.text?.toString()?.trim().orEmpty()
            if (!Prefs.validTopic(t)) {
                topicLayout.error = "Letters, numbers, - and _ only (6 to 64)"
            } else {
                topicLayout.error = null
                prefs.topic = t
                toast("Code saved")
            }
        }
        topicLayout.setEndIconOnClickListener {
            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
            cm.setPrimaryClip(ClipData.newPlainText("ntfy code", prefs.topic))
            toast("Code copied")
        }
        findViewById<MaterialButton>(R.id.testAlert).setOnClickListener { btn ->
            btn.isEnabled = false
            Ntfy.send(
                prefs.topic, "Phone guard: test alert",
                "Alerts from ${Guard.deviceName(this)} are working. You'll get a ping here if someone opens a blocked app.",
                "white_check_mark"
            ) { ok ->
                btn.isEnabled = true
                toast(if (ok) "Test alert sent. Check the ntfy app." else "Couldn't send. Check the internet connection.")
            }
        }

        findViewById<MaterialSwitch>(R.id.blockSwitch).apply {
            isChecked = prefs.blockOn
            setOnCheckedChangeListener { _, on ->
                prefs.blockOn = on
                if (on) Guard.start(this@MainActivity) else Guard.stop(this@MainActivity)
                refresh()
            }
        }
        findViewById<MaterialSwitch>(R.id.lockSwitch).apply {
            isChecked = prefs.lockAfter
            setOnCheckedChangeListener { _, on -> prefs.lockAfter = on }
        }

        findViewById<MaterialButton>(R.id.previewWarning).setOnClickListener {
            startActivity(Intent(this, WarningActivity::class.java).putExtra(WarningActivity.EXTRA_PREVIEW, true))
        }
        findViewById<MaterialButton>(R.id.editWarning).setOnClickListener { editWarning() }
        findViewById<MaterialButton>(R.id.chooseApps).setOnClickListener { chooseApps() }
    }

    override fun onResume() {
        super.onResume()
        Guard.start(this)
        refresh()
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        Guard.start(this)
        refresh()
    }

    private fun refresh() {
        val ready = Guard.ready(this)
        val active = ready && prefs.blockOn

        val status = findViewById<TextView>(R.id.statusChip)
        status.text = if (active) "Protecting" else if (!ready) "Needs setup" else "Paused"
        val color = ContextCompat.getColor(this, if (active) R.color.green else if (!ready) R.color.red else R.color.amber)
        status.setTextColor(color)
        status.backgroundTintList = ColorStateList.valueOf(color).withAlpha(40)

        // Checklist
        val list = findViewById<LinearLayout>(R.id.stepList)
        list.removeAllViews()
        var allRequired = true
        steps.forEachIndexed { i, s ->
            val done = s.done()
            if (!done && !s.optional) allRequired = false
            val row = LayoutInflater.from(this).inflate(R.layout.row_step, list, false)
            val icon = row.findViewById<TextView>(R.id.stepIcon)
            val c = ContextCompat.getColor(this, if (done) R.color.green else if (s.optional) R.color.muted else R.color.red)
            icon.text = if (done) "✓" else "${i + 1}"
            icon.setTextColor(c)
            icon.backgroundTintList = ColorStateList.valueOf(c).withAlpha(40)
            row.findViewById<TextView>(R.id.stepTitle).text = s.title + if (s.optional) "  (optional)" else ""
            row.findViewById<TextView>(R.id.stepBody).text = s.body
            val btn = row.findViewById<MaterialButton>(R.id.stepButton)
            when {
                !done -> { btn.text = s.allowLabel; btn.isEnabled = true; btn.setOnClickListener { s.allow() } }
                s.onDone != null -> { btn.text = s.doneLabel; btn.isEnabled = true; btn.setOnClickListener { s.onDone.invoke() } }
                else -> { btn.text = "Done"; btn.isEnabled = false }
            }
            list.addView(row)
        }
        val card = findViewById<MaterialCardView>(R.id.setupCard)
        card.strokeColor = ContextCompat.getColor(this, if (allRequired) R.color.border else R.color.red)
        findViewById<TextView>(R.id.setupTitle).text = if (allRequired) "Setup" else "Set up protection"
        findViewById<TextView>(R.id.setupHint).text = if (allRequired)
            "All set. Phone Guard is watching for blocked apps."
        else
            "Tap the button on each step. Most open a settings page: switch Phone Guard on there, then come back."

        val names = prefs.blocked.map { Guard.label(this, it) }.sorted().toMutableList()
        if (prefs.allGames) names.add("all games")
        findViewById<TextView>(R.id.blockSummary).text =
            if (names.isEmpty()) "Nothing chosen. Tap Choose apps." else "Blocking: " + names.joinToString(", ")

        val log = prefs.log
        findViewById<TextView>(R.id.logText).text =
            if (log.isEmpty()) "Nothing caught yet." else log.take(10).joinToString("\n")
    }

    private fun chooseApps(setup: Boolean = false) {
        startActivity(Intent(this, AppPickerActivity::class.java).putExtra(AppPickerActivity.EXTRA_SETUP, setup))
    }

    private fun refreshSoon() = window.decorView.postDelayed({ refresh() }, 300)

    private fun open(vararg intents: Intent) {
        for (i in intents) {
            try {
                startActivity(i)
                return
            } catch (_: Exception) {
            }
        }
        open(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
    }

    @SuppressLint("BatteryLife")
    private fun askBattery() {
        open(
            Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:$packageName")),
            Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)
        )
    }

    private fun editWarning() {
        val input = TextInputEditText(this).apply {
            setText(prefs.warningText)
            minLines = 3
        }
        val box = TextInputLayout(this).apply {
            setPadding(48, 16, 48, 0)
            addView(input)
        }
        box.helperText = "{app} is replaced by the name of the app that was opened."
        AlertDialog.Builder(this)
            .setTitle("Warning message")
            .setView(box)
            .setPositiveButton("Save") { _, _ ->
                val t = input.text?.toString()?.trim().orEmpty()
                prefs.warningText = t.ifEmpty { Prefs.DEFAULT_WARNING }
            }
            .setNeutralButton("Reset") { _, _ -> prefs.warningText = Prefs.DEFAULT_WARNING }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun toast(s: String) = Toast.makeText(this, s, Toast.LENGTH_SHORT).show()
}
