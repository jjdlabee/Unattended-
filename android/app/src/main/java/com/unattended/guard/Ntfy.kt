package com.unattended.guard

import android.os.Handler
import android.os.Looper
import java.net.HttpURLConnection
import java.net.URL
import kotlin.concurrent.thread

/** Sends a push notification through ntfy.sh to the given topic. */
object Ntfy {
    fun send(topic: String, title: String, body: String, tags: String, done: ((Boolean) -> Unit)? = null) {
        thread(name = "ntfy") {
            val ok = try {
                val c = URL("https://ntfy.sh/$topic").openConnection() as HttpURLConnection
                c.requestMethod = "POST"
                c.connectTimeout = 10_000
                c.readTimeout = 10_000
                c.doOutput = true
                c.setRequestProperty("Title", title)
                c.setRequestProperty("Priority", "high")
                c.setRequestProperty("Tags", tags)
                c.outputStream.use { it.write(body.toByteArray(Charsets.UTF_8)) }
                val code = c.responseCode
                c.disconnect()
                code in 200..299
            } catch (e: Exception) {
                false
            }
            if (done != null) Handler(Looper.getMainLooper()).post { done(ok) }
        }
    }
}
