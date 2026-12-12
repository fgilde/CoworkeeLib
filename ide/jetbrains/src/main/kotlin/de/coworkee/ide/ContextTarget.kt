package de.coworkee.ide

import java.nio.file.Path

/** The module a Solution Explorer item belongs to, for "Add entity here" (the same rules as the Visual Studio shell). */
object ContextTarget {
    // the app's own projects that are no module
    private val libraries = setOf("contracts", "application", "infrastructure", "web", "web.client", "api", "auth", "apphost", "migrations", "servicedefaults")

    /**
     * `src/{app}.{Module}/…` and `src/{app}.Contracts/{Module}/…` give the module; the app's other projects (`Contracts`, `Web`,
     * `Widgets*`, …) and everything else give null.
     */
    fun moduleOf(path: Path, solutionDir: Path, appName: String): String? {
        val parts = try {
            val separators = charArrayOf('\\', '/')
            val root = solutionDir.toAbsolutePath().normalize().toString().trimEnd(*separators)
            val full = (if (path.isAbsolute) path else solutionDir.resolve(path)).toAbsolutePath().normalize().toString()
            if (!full.startsWith(root, ignoreCase = true) || (full.length > root.length && full[root.length] !in separators)) return null
            full.substring(root.length).split(*separators).filter { it.isNotEmpty() }
        } catch (e: Exception) {
            return null
        }
        val prefix = "$appName."
        if (parts.size < 2 || !parts[0].equals("src", true) || !parts[1].startsWith(prefix, true)) return null
        val project = parts[1].substring(prefix.length)
        if (project.equals("Contracts", true)) {
            // a folder of Contracts (not a file in it, not the texts)
            val folder = parts.getOrNull(2) ?: return null
            return if (!folder.contains('.') && !folder.equals("Localization", true)) folder else null
        }
        if (project.isEmpty() || project.lowercase() in libraries || project.startsWith("Widgets", true) || project.contains('.')) return null
        return project
    }
}
