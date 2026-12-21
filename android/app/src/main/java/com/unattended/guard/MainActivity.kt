package com.unattended.guard

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.res.ColorStateList
import android.net.Uri
import android.os.Bundle
import android.provider.Settings
import android.view.View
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

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        prefs = Prefs(this)

        // Step 1: accessibility
        findViewById<MaterialButton>(R.id.openAccessibility).setOnClickListener {
            startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS))
        }
        findViewById<MaterialButton>(R.id.openAppInfo).setOnClickListener {
            startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
        }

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
                "Alerts from ${GuardService.deviceName(this)} are working. You'll get a ping here if someone opens Roblox.",
                "white_check_mark"
            ) { ok ->
                btn.isEnabled = true
                toast(if (ok) "Test alert sent. Check the ntfy app." else "Couldn't send. Check the internet connection.")
            }
        }

        // Switches
        findViewById<MaterialSwitch>(R.id.blockSwitch).apply {
            isChecked = prefs.blockOn
            setOnCheckedChangeListener { _, on -> prefs.blockOn = on; refresh() }
        }
        findViewById<MaterialSwitch>(R.id.lockSwitch).apply {
            isChecked = prefs.lockAfter
            setOnCheckedChangeListener { _, on -> prefs.lockAfter = on }
        }

        findViewById<MaterialButton>(R.id.previewWarning).setOnClickListener {
            startActivity(Intent(this, WarningActivity::class.java).putExtra(WarningActivity.EXTRA_PREVIEW, true))
        }
        findViewById<MaterialButton>(R.id.editWarning).setOnClickListener { editWarning() }
    }

    override fun onResume() {
        super.onResume()
        refresh()
    }

    private fun refresh() {
        val enabled = GuardService.isEnabled(this)
        val active = enabled && prefs.blockOn

        val status = findViewById<TextView>(R.id.statusChip)
        status.text = if (active) "Protecting" else if (!enabled) "Needs setup" else "Paused"
        val color = ContextCompat.getColor(this, if (active) R.color.green else if (!enabled) R.color.red else R.color.amber)
        status.setTextColor(color)
        status.backgroundTintList = ColorStateList.valueOf(color).withAlpha(40)

        findViewById<MaterialCardView>(R.id.setupCard).visibility = if (enabled) View.GONE else View.VISIBLE

        val log = prefs.log
        findViewById<TextView>(R.id.logText).text =
            if (log.isEmpty()) "Nothing caught yet." else log.take(10).joinToString("\n")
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
