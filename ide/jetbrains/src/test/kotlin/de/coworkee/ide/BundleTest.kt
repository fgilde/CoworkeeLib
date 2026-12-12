package de.coworkee.ide

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File
import java.util.Properties

class BundleTest {
    private val languages = listOf("de", "fr", "es", "it", "nl", "pl", "pt")

    private fun load(suffix: String): Properties = Properties().apply {
        // the source file (Gradle runs tests in the project folder): what DynamicBundle reads as UTF-8
        File("src/main/resources/messages/CoworkeeBundle$suffix.properties").reader(Charsets.UTF_8).use { load(it) }
    }

    private fun placeholders(text: String) = Regex("""\{\d}""").findAll(text).map { it.value }.sorted().toList()

    @Test
    fun everyKeyExistsInEveryLanguage() {
        val english = load("")
        assertTrue(english.stringPropertyNames().containsAll(listOf("cli.missing", "cli.tooOld", "no.sdk", "install", "update", "host.stopped", "restart")))
        for (language in languages) {
            val texts = load("_$language")
            assertEquals(language, english.stringPropertyNames(), texts.stringPropertyNames())
            for (key in english.stringPropertyNames()) {
                val text = texts.getProperty(key)
                assertFalse("$language $key", text.isNullOrBlank())
                assertEquals("$language $key", placeholders(english.getProperty(key)), placeholders(text))
                // MessageFormat drops a single ASCII apostrophe: the texts use the typographic one
                assertFalse("$language $key has an ASCII apostrophe", text.contains('\''))
            }
        }
    }

    @Test
    fun germanSaysDuAndSentencesAreTranslated() {
        assertTrue(load("_de").getProperty("host.stopped").contains("Starte es neu"))
        val english = load("")
        for (language in languages) {
            assertNotEquals(language, english.getProperty("cli.missing"), load("_$language").getProperty("cli.missing"))
        }
    }
}
