package de.coworkee.ide

import java.nio.file.Files
import java.nio.file.Path

/** Finds the Coworkee CLI for `coworkee ide`. */
object CliLocator {
    /** The environment variable that points at a CLI of its own (development, tests). */
    const val VARIABLE = "COWORKEE_CLI"

    /**
     * [VARIABLE] when that file exists, `coworkee(.exe)` in `PATH`, the global tools folder `~/.dotnet/tools` (an IDE started from
     * Dock or Start menu has no shell `PATH`, or the CLI was installed after the IDE started), else `coworkee`.
     */
    fun resolve(env: String?, path: String?, home: Path, windows: Boolean): String {
        if (!env.isNullOrEmpty() && Files.isRegularFile(Path.of(env))) return env
        val name = if (windows) "coworkee.exe" else "coworkee"
        val separator = if (windows) ";" else ":"
        for (folder in (path ?: "").split(separator).map { it.trim().trim('"') }.filter { it.isNotEmpty() }) {
            val candidate = try {
                Path.of(folder, name)
            } catch (e: Exception) {
                continue
            }
            if (Files.isRegularFile(candidate)) return candidate.toString()
        }
        val tools = home.resolve(".dotnet").resolve("tools").resolve(name)
        return if (Files.isRegularFile(tools)) tools.toString() else "coworkee"
    }

    /** The folder that holds `.dotnet/tools`: `DOTNET_CLI_HOME` when set (as dotnet does), else the user's home. */
    fun dotnetHome(): Path = System.getenv("DOTNET_CLI_HOME")?.takeIf { it.isNotEmpty() }?.let { Path.of(it) } ?: Path.of(System.getProperty("user.home"))

    fun current(): String = resolve(
        System.getenv(VARIABLE), System.getenv("PATH"), dotnetHome(),
        System.getProperty("os.name").startsWith("Windows"),
    )
}
