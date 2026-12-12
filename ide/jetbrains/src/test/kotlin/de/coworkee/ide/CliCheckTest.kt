package de.coworkee.ide

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class CliCheckTest {
    @Test
    fun versionsCompareWithTheMinimum() {
        mapOf(
            "0.1.57" to CliState.OK, "0.1.56" to CliState.TOO_OLD, "0.1.57-preview.1" to CliState.OK, "1.0.0" to CliState.OK,
            "0.1.56+04d191b2339dad09e36892349b5ad8f1b3219898" to CliState.TOO_OLD, "Welcome to .NET\r\n0.1.58\r\n" to CliState.OK,
        ).forEach { (output, state) -> assertEquals(output, state, CliCheck.evaluate(true, 0, output)) }
    }

    @Test
    fun aMissingToolOrSdkIsToldApart() {
        assertEquals(CliState.NO_SDK, CliCheck.evaluate(false, null, ""))
        assertEquals(CliState.MISSING, CliCheck.evaluate(true, null, ""))
        assertEquals(CliState.MISSING, CliCheck.evaluate(true, 1, "Could not execute because the specified command or file was not found."))
        assertEquals(CliState.MISSING, CliCheck.evaluate(true, 0, "no version here"))
    }

    @Test
    fun theLastVersionLineCounts() {
        assertEquals(listOf(0, 3, 4), CliCheck.parseVersion("0.1.2\n0.3.4\nnot a version"))
        assertNull(CliCheck.parseVersion(""))
        assertNull(CliCheck.parseVersion("v0.1.57"))
    }

    @Test
    fun installAndUpdateUseTheDotnetToolCommands() {
        assertEquals(listOf("tool", "install", "-g", "coworkee.cli"), CliCheck.dotnetArgs(CliState.MISSING))
        assertEquals(listOf("tool", "update", "-g", "coworkee.cli"), CliCheck.dotnetArgs(CliState.TOO_OLD))
        assertEquals(emptyList<String>(), CliCheck.dotnetArgs(CliState.OK))
    }

    @Test
    fun aNewerVersionIsToldByNumbersNotText() {
        assertTrue(CliCheck.isNewer("0.1.10", "0.1.9"))
        assertTrue(CliCheck.isNewer("0.1.57", null))
        assertFalse(CliCheck.isNewer("0.1.56", "0.1.56"))
        assertFalse(CliCheck.isNewer(null, "0.1.56"))
        assertFalse(CliCheck.isNewer("0.1.55", "0.1.56-preview.1"))
    }
}
