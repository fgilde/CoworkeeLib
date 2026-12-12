package de.coworkee.ide

import java.nio.file.Files
import java.nio.file.Path

/** Tells a Coworkee solution from any other: the plugin stays silent in the others. */
object CoworkeeSolution {
    /**
     * True when `.coworkee/app.json` is in the folder, or the nearest `Directory.Packages.props` at or above it has
     * `<CoworkeeVersion>` or `Coworkee.*` packages.
     */
    fun isCoworkee(dir: Path?): Boolean {
        if (dir == null || !Files.isDirectory(dir)) return false
        if (Files.isRegularFile(dir.resolve(".coworkee").resolve("app.json"))) return true
        var folder: Path? = dir.toAbsolutePath()
        while (folder != null) {
            val props = folder.resolve("Directory.Packages.props")
            if (Files.isRegularFile(props)) {
                val text = Files.readString(props)
                return text.contains("<CoworkeeVersion>") || text.contains("Include=\"Coworkee.")
            }
            folder = folder.parent
        }
        return false
    }
}
