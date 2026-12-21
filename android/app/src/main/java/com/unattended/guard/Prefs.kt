package com.unattended.guard

import android.content.Context
import java.security.SecureRandom
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** Settings and the catch log, kept on the phone. */
class Prefs(context: Context) {
    private val p = context.getSharedPreferences("guard", Context.MODE_PRIVATE)

    var blockOn: Boolean
        get() = p.getBoolean("blockOn", true)
        set(v) = p.edit().putBoolean("blockOn", v).apply()

    var lockAfter: Boolean
        get() = p.getBoolean("lockAfter", true)
        set(v) = p.edit().putBoolean("lockAfter", v).apply()

    var warningSeconds: Int
        get() = p.getInt("warningSeconds", 10)
        set(v) = p.edit().putInt("warningSeconds", v).apply()

    var warningText: String
        get() = p.getString("warningText", null) ?: DEFAULT_WARNING
        set(v) = p.edit().putString("warningText", v).apply()

    /** The ntfy topic. A private random one is made the first time. */
    var topic: String
        get() {
            val t = p.getString("topic", null)
            if (!t.isNullOrBlank()) return t
            val made = newTopic()
            p.edit().putString("topic", made).apply()
            return made
        }
        set(v) = p.edit().putString("topic", v.trim()).apply()

    val log: List<String>
        get() = (p.getString("log", "") ?: "").split('\n').filter { it.isNotBlank() }

    fun addLog(line: String) {
        val stamp = SimpleDateFormat("EEE d MMM, h:mm a", Locale.getDefault()).format(Date())
        val all = listOf("$stamp  $line") + log
        p.edit().putString("log", all.take(50).joinToString("\n")).apply()
    }

    fun catchesToday(): Int {
        val today = SimpleDateFormat("EEE d MMM", Locale.getDefault()).format(Date())
        return log.count { it.startsWith(today) && it.contains("Roblox blocked") }
    }

    companion object {
        const val DEFAULT_WARNING =
            "This is not your phone.\n\nDon't use it without permission.\n\nRoblox has been blocked and the owner has been notified."

        fun validTopic(t: String) = Regex("^[A-Za-z0-9_-]{6,64}$").matches(t.trim())

        fun newTopic(): String {
            val chars = "abcdefghijkmnpqrstuvwxyz23456789"
            val r = SecureRandom()
            return "pcguard-" + (1..20).map { chars[r.nextInt(chars.length)] }.joinToString("")
        }
    }
}
