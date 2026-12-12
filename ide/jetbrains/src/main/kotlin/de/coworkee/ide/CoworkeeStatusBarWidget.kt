package de.coworkee.ide

import com.intellij.openapi.components.service
import com.intellij.openapi.project.Project
import com.intellij.openapi.wm.StatusBar
import com.intellij.openapi.wm.StatusBarWidget
import com.intellij.openapi.wm.StatusBarWidgetFactory
import com.intellij.openapi.wm.WindowManager
import com.intellij.util.Consumer
import java.awt.Component
import java.awt.event.MouseEvent

/** "Coworkee 0.1.56 · 0.1.57 available" in the status bar of a Coworkee solution; a click opens the tool window (at the update). */
class CoworkeeStatusBarWidgetFactory : StatusBarWidgetFactory {
    override fun getId(): String = ID

    override fun getDisplayName(): String = "Coworkee"

    override fun isAvailable(project: Project): Boolean = project.service<CoworkeeHost>().isCoworkee

    override fun createWidget(project: Project): StatusBarWidget = CoworkeeStatusBarWidget(project)

    companion object {
        const val ID = "CoworkeeStatus"

        fun update(project: Project) = WindowManager.getInstance().getStatusBar(project)?.updateWidget(ID)
    }
}

private class CoworkeeStatusBarWidget(private val project: Project) : StatusBarWidget, StatusBarWidget.TextPresentation {
    override fun ID(): String = CoworkeeStatusBarWidgetFactory.ID

    override fun getPresentation(): StatusBarWidget.WidgetPresentation = this

    override fun install(statusBar: StatusBar) {}

    override fun getText(): String {
        val host = project.service<CoworkeeHost>()
        return StatusText.of(host.appVersion, host.latestVersion) { CoworkeeBundle.message("status.available", it) }
    }

    override fun getAlignment(): Float = Component.LEFT_ALIGNMENT

    override fun getTooltipText(): String = CoworkeeBundle.message("status.tooltip")

    override fun getClickConsumer(): Consumer<MouseEvent> = Consumer {
        val host = project.service<CoworkeeHost>()
        CoworkeePages.show(project, if (CliCheck.isNewer(host.latestVersion, host.appVersion)) "/update" else null)
    }

    override fun dispose() {}
}

/** The status bar text (tested without the platform). */
object StatusText {
    fun of(version: String?, latest: String?, available: (String) -> String): String =
        if (version == null) "Coworkee" else if (CliCheck.isNewer(latest, version)) "Coworkee $version · ${available(latest!!)}" else "Coworkee $version"
}
