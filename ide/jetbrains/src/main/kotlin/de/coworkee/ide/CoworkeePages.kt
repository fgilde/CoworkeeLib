package de.coworkee.ide

import com.intellij.openapi.components.service
import com.intellij.openapi.project.Project
import com.intellij.openapi.wm.ToolWindowManager

/** Shows the "Coworkee" tool window, at an app page when given. */
object CoworkeePages {
    fun show(project: Project, path: String?) {
        if (path != null) project.service<CoworkeeHost>().open(path)
        ToolWindowManager.getInstance(project).getToolWindow("Coworkee")?.activate(null)
    }
}
