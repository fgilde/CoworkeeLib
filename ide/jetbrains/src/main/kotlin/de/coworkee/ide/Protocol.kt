package de.coworkee.ide

import com.google.gson.JsonObject
import com.google.gson.JsonParser
import com.google.gson.JsonPrimitive

/** A line the host (`coworkee ide`) wrote to stdout. */
sealed class HostMessage {
    data class Url(val url: String) : HostMessage()
    data class Open(val path: String, val line: Int?) : HostMessage()
    data class Notify(val text: String, val level: String) : HostMessage()
    data class ReloadSolution(val files: List<String>) : HostMessage()
    data class Version(val version: String?, val latest: String?) : HostMessage()
    data class Unknown(val line: String) : HostMessage()
}

/** The IDE's colours (#rrggbb) and UI font (size in points), sent to the host. */
data class ThemeInfo(val dark: Boolean, val accent: String, val background: String, val foreground: String, val font: String, val fontSize: Double)

/** The stdio protocol with `coworkee ide`: one JSON object per line in both directions. */
object Protocol {
    fun parse(line: String): HostMessage {
        val root = try {
            JsonParser.parseString(line)
        } catch (e: Exception) {
            return HostMessage.Unknown(line)
        }
        if (!root.isJsonObject) return HostMessage.Unknown(line)
        val o = root.asJsonObject
        text(o, "url")?.let { return HostMessage.Url(it) }
        text(o, "open")?.let { path ->
            val number = o.get("line")?.takeIf { it.isJsonPrimitive && it.asJsonPrimitive.isNumber }?.asInt
            return HostMessage.Open(path, number)
        }
        text(o, "notify")?.let { return HostMessage.Notify(it, text(o, "level") ?: "info") }
        val reload = o.get("reloadSolution")
        if (reload != null && reload.isJsonPrimitive && reload.asJsonPrimitive.isBoolean && reload.asBoolean) {
            val files = o.get("files")?.takeIf { it.isJsonArray }?.asJsonArray
                ?.filter { it.isJsonPrimitive && it.asJsonPrimitive.isString }?.map { it.asString } ?: emptyList()
            return HostMessage.ReloadSolution(files)
        }
        if (o.has("version") || o.has("latest")) return HostMessage.Version(text(o, "version"), text(o, "latest"))
        return HostMessage.Unknown(line)
    }

    fun theme(t: ThemeInfo): String {
        val o = JsonObject()
        o.addProperty("theme", if (t.dark) "dark" else "light")
        o.addProperty("accent", t.accent)
        o.addProperty("background", t.background)
        o.addProperty("foreground", t.foreground)
        o.addProperty("font", t.font)
        // 12, not 12.0: the same line as the Visual Studio shell sends
        o.add("fontSize", if (t.fontSize % 1.0 == 0.0) JsonPrimitive(t.fontSize.toLong()) else JsonPrimitive(t.fontSize))
        return o.toString()
    }

    /**
     * The host's first url opened at a page: `http://127.0.0.1:5000/?token=t` + `/texts?x=1` = `http://127.0.0.1:5000/texts?x=1&token=t`
     * (the host keeps the page when it turns the token into its cookie).
     */
    fun pageUrl(url: String, path: String): String {
        val start = java.net.URI(url)
        val origin = "${start.scheme}://${start.authority}"
        val page = if (path.startsWith("/")) path else "/$path"
        val query = start.rawQuery ?: return origin + page
        return origin + page + (if (page.contains('?')) "&" else "?") + query
    }

    /**
     * Whether [target] is on the host of [hostUrl]: scheme, host and port parsed, not compared as text
     * (`http://127.0.0.1:5123@evil.example/` and `http://127.0.0.1:51234` start like `http://127.0.0.1:5123`); no host: false.
     */
    fun sameOrigin(target: String, hostUrl: String?): Boolean {
        if (hostUrl == null) return false
        return try {
            val a = java.net.URI(target)
            val b = java.net.URI(hostUrl)
            a.rawUserInfo == null && a.host != null && a.scheme.equals(b.scheme, ignoreCase = true) && a.host.equals(b.host, ignoreCase = true) && port(a) == port(b)
        } catch (e: java.net.URISyntaxException) {
            false
        }
    }

    private fun port(uri: java.net.URI): Int = if (uri.port >= 0) uri.port else if (uri.scheme.equals("https", ignoreCase = true)) 443 else 80

    /** Shows a page of the UI (an app-relative path such as `/texts`). */
    fun navigate(path: String): String = JsonObject().apply { addProperty("navigate", path) }.toString()

    private fun text(o: JsonObject, name: String): String? =
        o.get(name)?.takeIf { it.isJsonPrimitive && it.asJsonPrimitive.isString }?.asString
}
