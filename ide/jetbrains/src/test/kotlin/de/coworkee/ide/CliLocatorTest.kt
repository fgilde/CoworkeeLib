package de.coworkee.ide

import org.junit.Assert.assertEquals
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File

class CliLocatorTest {
    @get:Rule
    val temp = TemporaryFolder()

    private fun file(relative: String) = File(temp.root, relative).apply { parentFile.mkdirs(); writeText("") }

    @Test
    fun prefersEnvironment() {
        val own = file("own/coworkee.exe")
        val inPath = file("path/coworkee.exe")
        assertEquals(own.path, CliLocator.resolve(own.path, inPath.parent, temp.root.toPath(), windows = true))
        assertEquals(inPath.toPath().toString(), CliLocator.resolve(File(temp.root, "missing.exe").path, inPath.parent, temp.root.toPath(), windows = true))
    }

    @Test
    fun findsToolInDotnetToolsWithoutPath() {
        val tool = file(".dotnet/tools/coworkee")
        assertEquals(tool.toPath().toString(), CliLocator.resolve(null, null, temp.root.toPath(), windows = false))
    }

    @Test
    fun fallsBackToTheBareCommand() {
        assertEquals("coworkee", CliLocator.resolve(null, "", temp.root.toPath(), windows = false))
    }
}
