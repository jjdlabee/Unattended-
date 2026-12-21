package com.unattended.guard

import android.content.Intent
import android.graphics.drawable.Drawable
import android.os.Bundle
import android.text.Editable
import android.text.TextWatcher
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.BaseAdapter
import android.widget.ImageView
import android.widget.ListView
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import com.google.android.material.button.MaterialButton
import com.google.android.material.materialswitch.MaterialSwitch
import com.google.android.material.textfield.TextInputEditText

/** Pick which apps are blocked, and "Block all games". Changes are saved as you tap. */
class AppPickerActivity : AppCompatActivity() {

    private class App(val pkg: String, val name: String, val icon: Drawable?, val game: Boolean)

    private lateinit var prefs: Prefs
    private var all = listOf<App>()
    private var shown = listOf<App>()
    private val adapter = Adapter()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_apps)
        prefs = Prefs(this)
        if (!intent.getBooleanExtra(EXTRA_SETUP, false)) findViewById<TextView>(R.id.appsTitle).text = "Blocked apps"

        findViewById<ListView>(R.id.appList).apply {
            adapter = this@AppPickerActivity.adapter
            setOnItemClickListener { _, _, pos, _ ->
                val a = shown[pos]
                prefs.blocked = if (a.pkg in prefs.blocked) prefs.blocked - a.pkg else prefs.blocked + a.pkg
                this@AppPickerActivity.adapter.notifyDataSetChanged()
            }
        }
        findViewById<MaterialSwitch>(R.id.allGames).apply {
            isChecked = prefs.allGames
            setOnCheckedChangeListener { _, on ->
                prefs.allGames = on
                adapter.notifyDataSetChanged()
            }
        }
        findViewById<TextInputEditText>(R.id.search).addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun afterTextChanged(s: Editable?) = filter(s?.toString().orEmpty())
        })
        findViewById<MaterialButton>(R.id.done).setOnClickListener { finish() }
        prefs.appsChosen = true

        // Load installed apps off the main thread (icons can be slow)
        Thread {
            val pm = packageManager
            val launchable = pm.queryIntentActivities(Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)
            val list = launchable.map { it.activityInfo.packageName }.distinct()
                .filter { !Guard.isProtected(this, it) }
                .map { pkg ->
                    val info = launchable.first { it.activityInfo.packageName == pkg }
                    App(pkg, info.loadLabel(pm).toString(), try { info.loadIcon(pm) } catch (_: Exception) { null }, Guard.isGame(this, pkg))
                }
            val blockedNow = prefs.blocked
            // blocked first, then games, then everything else, each A to Z
            val sorted = list.sortedWith(compareBy<App>({ it.pkg !in blockedNow }, { !it.game }, { it.name.lowercase() }))
            runOnUiThread {
                all = sorted
                filter(findViewById<TextInputEditText>(R.id.search).text?.toString().orEmpty())
            }
        }.start()
    }

    private fun filter(q: String) {
        shown = if (q.isBlank()) all else all.filter { it.name.contains(q.trim(), ignoreCase = true) }
        adapter.notifyDataSetChanged()
    }

    private inner class Adapter : BaseAdapter() {
        override fun getCount() = shown.size
        override fun getItem(position: Int) = shown[position]
        override fun getItemId(position: Int) = position.toLong()
        override fun getView(position: Int, convertView: View?, parent: ViewGroup): View {
            val v = convertView ?: LayoutInflater.from(parent.context).inflate(R.layout.row_app, parent, false)
            val a = shown[position]
            val byList = a.pkg in prefs.blocked
            val byGames = prefs.allGames && a.game
            v.findViewById<ImageView>(R.id.appIcon).setImageDrawable(a.icon)
            v.findViewById<TextView>(R.id.appName).text = a.name
            v.findViewById<TextView>(R.id.appNote).text = when {
                byGames && !byList -> "GAME · blocked by \"Block all games\""
                a.game -> "GAME"
                else -> ""
            }
            v.findViewById<MaterialSwitch>(R.id.appSwitch).isChecked = byList || byGames
            return v
        }
    }

    companion object {
        const val EXTRA_SETUP = "setup"
    }
}
