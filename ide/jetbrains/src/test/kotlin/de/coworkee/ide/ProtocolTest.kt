package de.coworkee.ide

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ProtocolTest {
    @Test
    fun everyHostMessageParses() {
        assertEquals(HostMessage.Url("http://127.0.0.1:5000/?token=abc"), Protocol.parse("""{"url":"http://127.0.0.1:5000/?token=abc"}"""))
        assertEquals(HostMessage.Open("C:/a/b.cs", 12), Protocol.parse("""{"open":"C:/a/b.cs","line":12}"""))
        assertEquals(HostMessage.Open("C:/a/b.cs", null), Protocol.parse("""{"open":"C:/a/b.cs"}"""))
        assertEquals(HostMessage.Notify("Größe", "warning"), Protocol.parse("""{"notify":"Größe","level":"warning"}"""))
        assertEquals(HostMessage.ReloadSolution(listOf("x", "y")), Protocol.parse("""{"reloadSolution":true,"files":["x","y"]}"""))
        assertEquals(HostMessage.Version("0.1.56", "0.1.57"), Protocol.parse("""{"version":"0.1.56","latest":"0.1.57"}"""))
        assertEquals(HostMessage.Version("0.1.56", null), Protocol.parse("""{"version":"0.1.56"}"""))
    }

    @Test
    fun onlyTheHostItselfIsTheSameOrigin() {
        val host = "http://127.0.0.1:5123/?token=t"
        assertTrue(Protocol.sameOrigin("http://127.0.0.1:5123/texts?x=1", host))
        assertTrue(Protocol.sameOrigin("HTTP://127.0.0.1:5123/", host))
        for (target in listOf("http://127.0.0.1:51234/", "http://127.0.0.1:5123@evil.example/", "https://127.0.0.1:5123/", "http://localhost:5123/", "about:blank", "not a url")) {
            assertFalse(target, Protocol.sameOrigin(target, host))
        }
        assertFalse(Protocol.sameOrigin("http://127.0.0.1:5123/", null))
    }

    @Test
    fun brokenLinesAreUnknown() {
        for (line in listOf("x", "{}", """{"open":1}""", "[1]", """{"somethingNew":true}""")) {
            assertEquals(HostMessage.Unknown(line), Protocol.parse(line))
        }
    }

    @Test
    fun themeIsOneLine() {
        assertEquals(
            """{"theme":"dark","accent":"#0078d4","background":"#1e1e1e","foreground":"#f1f1f1","font":"Segoe UI","fontSize":12}""",
            Protocol.theme(ThemeInfo(true, "#0078d4", "#1e1e1e", "#f1f1f1", "Segoe UI", 12.0)),
        )
        assertTrue(Protocol.theme(ThemeInfo(false, "#000000", "#ffffff", "#000000", "Inter", 9.5)).contains("\"theme\":\"light\""))
        assertTrue(Protocol.theme(ThemeInfo(false, "#000000", "#ffffff", "#000000", "Inter", 9.5)).contains("\"fontSize\":9.5"))
        assertEquals("""{"navigate":"/entities/new?module=Sales"}""", Protocol.navigate("/entities/new?module=Sales"))
    }
}
