package de.coworkee.ide

/** What the plugin found before it starts the host. */
enum class CliState { MISSING, TOO_OLD, OK, NO_SDK }

/** Is the Coworkee CLI there and new enough for `coworkee ide`; how to install or update it. */
object CliCheck {
    /** The first CLI with `coworkee ide` (the Visual Studio shell has the same constant). */
    const val MINIMUM = "0.1.57"

    const val SDK_DOWNLOAD = "https://dotnet.microsoft.com/download"

    // 0.1.57, 0.1.57-preview.1; CLIs before 0.1.57 print the build metadata too (0.1.56+04d191b2)
    private val versionLine = Regex("""^(\d+)\.(\d+)\.(\d+)(-[\w.]+)?(\+[\w.]+)?$""")

    /** The version of the last line of `coworkee --version` that is one (major, minor, patch); prerelease and build suffix ignored. */
    fun parseVersion(output: String): List<Int>? =
        output.lines().mapNotNull { versionLine.matchEntire(it.trim()) }.lastOrNull()?.let { m -> (1..3).map { m.groupValues[it].toInt() } }

    /** [exitCode] of `coworkee --version`, null when it could not start; [dotnetFound]: whether `dotnet --version` ran. */
    fun evaluate(dotnetFound: Boolean, exitCode: Int?, output: String): CliState {
        if (!dotnetFound) return CliState.NO_SDK
        val version = parseVersion(output)
        if (exitCode != 0 || version == null) return CliState.MISSING
        return if (compare(version, parseVersion(MINIMUM)!!) < 0) CliState.TOO_OLD else CliState.OK
    }

    /** The `dotnet` arguments that fix the state; empty when there is nothing to run. */
    fun dotnetArgs(state: CliState): List<String> = when (state) {
        CliState.MISSING -> listOf("tool", "install", "-g", "coworkee.cli")
        CliState.TOO_OLD -> listOf("tool", "update", "-g", "coworkee.cli")
        else -> emptyList()
    }

    /** Whether [latest] is a newer version than [current] (both as printed, suffixes ignored). */
    fun isNewer(latest: String?, current: String?): Boolean {
        val l = latest?.let(::parseVersion) ?: return false
        val c = current?.let(::parseVersion) ?: return true
        return compare(l, c) > 0
    }

    private fun compare(a: List<Int>, b: List<Int>): Int = a.zip(b).map { (x, y) -> x.compareTo(y) }.firstOrNull { it != 0 } ?: 0
}
