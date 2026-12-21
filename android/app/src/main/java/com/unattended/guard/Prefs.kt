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

    /** The warning message; {app} stands for the name of the app that was opened. */
    var warningText: String
        get() {
            val t = p.getString("warningText", null) ?: return DEFAULT_WARNING
            return if (t.contains("{app}")) t else t.replace("Roblox", "{app}") // saved by an older version
        }
        set(v) = p.edit().putString("warningText", v).apply()

    fun warningFor(app: String) = warningText.replace("{app}", app)

    /** Package names of the apps to block. Roblox to start with. */
    var blocked: Set<String>
        get() = p.getStringSet("blocked", null)?.toSet() ?: setOf(ROBLOX)
        set(v) = p.edit().putStringSet("blocked", v.toSet()).apply()

    /** Also block every app Android lists as a game. */
    var allGames: Boolean
        get() = p.getBoolean("allGames", false)
        set(v) = p.edit().putBoolean("allGames", v).apply()

    /** The owner has looked at the block list (first setup step). */
    var appsChosen: Boolean
        get() = p.getBoolean("appsChosen", false)
        set(v) = p.edit().putBoolean("appsChosen", v).apply()

    /** Emergency reset: back to just Roblox, games off. */
    fun resetBlockList() {
        blocked = setOf(ROBLOX)
        allGames = false
        addLog("Block list reset (only Roblox)")
    }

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
        return log.count { it.startsWith(today) && it.endsWith(" blocked") }
    }

    companion object {
        const val ROBLOX = "com.roblox.client"
        const val DEFAULT_WARNING =
            "{app} isn't allowed to be played on this phone.\n\nDon't use it without permission.\n\nIt has been blocked and the owner has been notified."

        fun validTopic(t: String) = Regex("^[A-Za-z0-9_-]{6,64}$").matches(t.trim())

        fun newTopic(): String {
            val chars = "abcdefghijkmnpqrstuvwxyz23456789"
            val r = SecureRandom()
            return "pcguard-" + (1..20).map { chars[r.nextInt(chars.length)] }.joinToString("")
        }
    }
}
